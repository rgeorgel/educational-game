using EduGame.Api.Common;
using EduGame.Api.Features.Progress;
using EduGame.Api.Features.Sessions;
using EduGame.Domain.Sessions;
using EduGame.Infrastructure;
using Microsoft.EntityFrameworkCore;
using static EduGame.Problems.Lang;

namespace EduGame.Api.Features.Duels;

/// <summary>
/// Desafio entre amigos: quem joga cria um desafio de um jogo e manda o link. Quem abre o link
/// (com conta ou como convidado) responde aos mesmos problemas e entra no placar.
/// O placar completo (apelidos e avatares) só aparece para quem jogou; antes disso, só o de quem criou.
/// </summary>
public static class DuelEndpoints
{
    public sealed record DuelStartResponse(Guid SessionId, int Total, string Mode, string Code);

    /// <summary>Como o jogador aparece no placar: apelido e avatar, nada mais.</summary>
    public sealed record PlayerDto(string Nickname, string Avatar, string AccessoryIcon, string Color)
    {
        public static PlayerDto From(string nickname, string avatar, string accessory, string color) =>
            new(nickname, avatar, EduGame.Domain.Progression.AvatarItems.Accessories.FirstOrDefault(a => a.Slug == accessory)?.Value ?? "", color);
    }

    public sealed record DuelGameDto(string Slug, string Name, string SubjectSlug, string SubjectName, string SubjectIcon, LevelDto Level);

    /// <param name="Rank">Posição no placar (empates dividem a posição); vazio enquanto a pessoa ainda joga.</param>
    /// <param name="Marks">"certo", "dica" ou "erro" de cada problema respondido (sem enunciados nem respostas).</param>
    public sealed record StandingDto(
        int? Rank,
        PlayerDto Player,
        bool Finished,
        int Correct,
        int Answered,
        int HintsUsed,
        int TimeMs,
        IReadOnlyList<string> Marks,
        bool IsCreator,
        bool IsMine);

    /// <summary>Partida de um perfil do visitante neste desafio.</summary>
    public sealed record MyEntryDto(Guid ProfileId, Guid SessionId, bool Finished);

    public sealed record CreatorResultDto(bool Finished, int Correct);

    public sealed record DuelDto(
        string Code,
        DuelGameDto Game,
        int ProblemCount,
        PlayerDto Creator,
        CreatorResultDto CreatorResult,
        DateTimeOffset CreatedAt,
        DateTimeOffset ExpiresAt,
        bool Open,
        bool Full,
        int Players,
        IReadOnlyList<MyEntryDto> Mine,
        IReadOnlyList<StandingDto>? Standings);

    public sealed record MyDuelDto(
        string Code,
        DuelGameDto Game,
        bool IsCreator,
        int Players,
        int? Rank,
        bool Finished,
        int Correct,
        int ProblemCount,
        bool Open,
        DateTimeOffset CreatedAt);

    /// <summary>Quantos desafios aparecem em "Seus desafios".</summary>
    public const int RecentLimit = 10;

    public static void MapDuels(this RouteGroupBuilder api)
    {
        // Cria o desafio de um jogo e já começa a partida de quem criou.
        api.MapPost("/profiles/{profileId:guid}/subjects/{slug}/games/{skill}/duel", async (
            Guid profileId, string slug, string skill, HttpContext http, AppDbContext db, SessionService sessions, CancellationToken ct) =>
        {
            var profile = await db.FindOwnedProfileAsync(http.User, profileId, ct);
            if (profile is null) return ApiResults.NotFound(Tr("Perfil não encontrado.", "Profile not found.", "Perfil no encontrado."));
            var subject = await db.Subjects.SingleOrDefaultAsync(s => s.Slug == slug, ct);
            if (subject is null) return ApiResults.NotFound(Tr("Tópico não encontrado.", "Subject not found.", "Tema no encontrado."));
            try
            {
                var (session, duel) = await sessions.StartDuelAsync(profile, subject, skill, ct);
                return Results.Created($"/api/duels/{duel.Code}", new DuelStartResponse(session.Id, session.ProblemCount, session.Mode, duel.Code));
            }
            catch (SessionException e)
            {
                return ApiResults.NotFound(e.Message);
            }
        }).RequireAuthorization().WithTags("Duels");

        // Aceita um desafio recebido por link (ou continua a partida já começada).
        api.MapPost("/profiles/{profileId:guid}/duels/{code}", async (
            Guid profileId, string code, HttpContext http, AppDbContext db, SessionService sessions, CancellationToken ct) =>
        {
            var profile = await db.FindOwnedProfileAsync(http.User, profileId, ct);
            if (profile is null) return ApiResults.NotFound(Tr("Perfil não encontrado.", "Profile not found.", "Perfil no encontrado."));
            try
            {
                var session = await sessions.JoinDuelAsync(profile, code, ct);
                return Results.Ok(new SessionEndpoints.StartResponse(session.Id, session.ProblemCount, session.Mode));
            }
            catch (SessionException e)
            {
                return e.Error switch
                {
                    SessionError.NotFound => ApiResults.NotFound(e.Message),
                    SessionError.NotAvailable => ApiResults.Forbidden(e.Message),
                    _ => ApiResults.Conflict(e.Message),
                };
            }
        }).RequireAuthorization().WithTags("Duels");

        // Página do link: aberta a todos (quem recebe o link pode ainda não ter conta).
        api.MapGet("/duels/{code}", async (string code, HttpContext http, AppDbContext db, GameClock clock, CancellationToken ct) =>
        {
            var duel = await db.Duels.AsNoTracking().SingleOrDefaultAsync(d => d.Code == code.ToUpperInvariant(), ct);
            if (duel is null) return ApiResults.NotFound(Tr("Desafio não encontrado. Confira o link.", "Challenge not found. Check the link.", "Desafío no encontrado. Revisa el enlace."));

            var myProfiles = http.User.Identity?.IsAuthenticated == true
                ? await db.Profiles.Where(p => p.UserId == http.User.UserId()).Select(p => p.Id).ToListAsync(ct)
                : [];

            var entries = await EntriesAsync(db, [duel.Id], ct);
            var creator = await db.Profiles.AsNoTracking().Where(p => p.Id == duel.CreatorProfileId)
                .Select(p => PlayerDto.From(p.Nickname, p.Avatar, p.Accessory, p.Color)).SingleAsync(ct);
            var creatorEntry = entries.FirstOrDefault(e => e.Score.ProfileId == duel.CreatorProfileId);
            var mine = entries.Where(e => myProfiles.Contains(e.Score.ProfileId))
                .Select(e => new MyEntryDto(e.Score.ProfileId, e.SessionId, e.Score.Finished)).ToList();

            return Results.Ok(new DuelDto(
                duel.Code,
                await GameAsync(db, duel.SkillId, ct),
                duel.Problems.Count,
                creator,
                new CreatorResultDto(creatorEntry?.Score.Finished ?? false, creatorEntry?.Score.Correct ?? 0),
                duel.CreatedAt,
                duel.ExpiresAt,
                duel.IsOpen(clock.Now),
                entries.Count >= Duel.MaxPlayers,
                entries.Count,
                mine,
                // Apelidos dos outros jogadores: só para quem também está no desafio.
                mine.Count > 0 ? Standings(entries, duel.CreatorProfileId, myProfiles) : null));
        }).WithTags("Duels");

        // "Seus desafios": os mais recentes de que o perfil participou, com a posição dele.
        api.MapGet("/profiles/{profileId:guid}/duels", async (Guid profileId, HttpContext http, AppDbContext db, GameClock clock, CancellationToken ct) =>
        {
            var profile = await db.FindOwnedProfileAsync(http.User, profileId, ct);
            if (profile is null) return ApiResults.NotFound(Tr("Perfil não encontrado.", "Profile not found.", "Perfil no encontrado."));

            var duels = await db.Duels.AsNoTracking()
                .Where(d => db.GameSessions.Any(s => s.DuelId == d.Id && s.ProfileId == profileId))
                .OrderByDescending(d => d.CreatedAt).Take(RecentLimit).ToListAsync(ct);
            var entries = await EntriesAsync(db, [.. duels.Select(d => d.Id)], ct);
            var games = new Dictionary<int, DuelGameDto>();
            var now = clock.Now;

            var result = new List<MyDuelDto>();
            foreach (var duel in duels)
            {
                if (!games.TryGetValue(duel.SkillId, out var game)) games[duel.SkillId] = game = await GameAsync(db, duel.SkillId, ct);
                var standings = Standings([.. entries.Where(e => e.DuelId == duel.Id)], duel.CreatorProfileId, [profileId]);
                var me = standings.First(s => s.IsMine);
                result.Add(new MyDuelDto(duel.Code, game, duel.CreatorProfileId == profileId, standings.Count, me.Rank, me.Finished, me.Correct, duel.Problems.Count, duel.IsOpen(now), duel.CreatedAt));
            }
            return Results.Ok(result);
        }).RequireAuthorization().WithTags("Duels");
    }

    private sealed record Entry(Guid DuelId, Guid SessionId, DuelScore Score, PlayerDto Player, IReadOnlyList<string> Marks);

    /// <summary>A partida de cada jogador nos desafios pedidos, com acertos, dicas e tempo somados.</summary>
    private static async Task<List<Entry>> EntriesAsync(AppDbContext db, List<Guid> duelIds, CancellationToken ct)
    {
        var rows = await db.GameSessions.AsNoTracking()
            .Where(s => s.DuelId != null && duelIds.Contains(s.DuelId.Value))
            .Join(db.Profiles, s => s.ProfileId, p => p.Id, (s, p) => new
            {
                DuelId = s.DuelId!.Value,
                s.Id,
                s.ProfileId,
                s.FinishedAt,
                s.CorrectCount,
                s.StartedAt,
                Player = PlayerDto.From(p.Nickname, p.Avatar, p.Accessory, p.Color),
                Attempts = s.Problems.Where(pr => pr.Attempt != null).OrderBy(pr => pr.Order)
                    .Select(pr => new { pr.Attempt!.IsCorrect, pr.Attempt.HintsUsed, pr.Attempt.TimeMs }).ToList(),
            })
            .ToListAsync(ct);

        return [.. rows.Select(r => new Entry(
            r.DuelId,
            r.Id,
            new DuelScore(r.ProfileId, r.FinishedAt != null, r.CorrectCount, r.Attempts.Sum(a => a.HintsUsed), r.Attempts.Sum(a => a.TimeMs), r.StartedAt),
            r.Player,
            [.. r.Attempts.Select(a => !a.IsCorrect ? "erro" : a.HintsUsed > 0 ? "dica" : "certo")]))];
    }

    private static List<StandingDto> Standings(List<Entry> entries, Guid creatorId, IReadOnlyCollection<Guid> myProfiles)
    {
        var byProfile = entries.ToDictionary(e => e.Score.ProfileId);
        var ordered = DuelRanking.Order(entries.Select(e => e.Score));
        var ranks = DuelRanking.Ranks(ordered);
        return [.. ordered.Select((s, i) =>
        {
            var e = byProfile[s.ProfileId];
            return new StandingDto(ranks[i], e.Player, s.Finished, s.Correct, e.Marks.Count, s.HintsUsed, s.TimeMs, e.Marks,
                s.ProfileId == creatorId, myProfiles.Contains(s.ProfileId));
        })];
    }

    private static async Task<DuelGameDto> GameAsync(AppDbContext db, int skillId, CancellationToken ct)
    {
        var s = await db.Skills.AsNoTracking().Where(x => x.Id == skillId)
            .Select(x => new { x.Slug, x.Name, x.SubjectId, LevelSlug = x.Level!.Slug, LevelName = x.Level.Name, LevelIcon = x.Level.Icon })
            .SingleAsync(ct);
        var subject = await db.Subjects.AsNoTracking().SingleAsync(x => x.Id == s.SubjectId, ct);
        return new DuelGameDto(s.Slug, s.Name, subject.Slug, subject.Name, subject.Icon, new LevelDto(s.LevelSlug, s.LevelName, s.LevelIcon));
    }
}
