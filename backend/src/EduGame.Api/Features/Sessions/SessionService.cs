using EduGame.Api.Common;
using EduGame.Api.Features.Map;
using EduGame.Api.Features.Progress;
using EduGame.Domain.Content;
using EduGame.Domain.Players;
using EduGame.Domain.Progression;
using EduGame.Domain.Sessions;
using EduGame.Infrastructure;
using EduGame.Problems;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using static EduGame.Problems.Lang;

namespace EduGame.Api.Features.Sessions;

public sealed record SkillRef(string Slug, string Name);

/// <summary>Problema como o cliente vê: sem resposta e sem dicas ainda não reveladas.</summary>
public sealed record ProblemDto(
    Guid Id,
    int Number,
    int Total,
    string Mode,
    string Type,
    string Prompt,
    string? Visual,
    IReadOnlyList<string>? Choices,
    IReadOnlyList<string?>? Sequence,
    string? Code,
    GridPuzzle? Grid,
    FractionFigure? Figure,
    bool AcceptsNegative,
    bool AcceptsDecimal,
    int HintsTotal,
    IReadOnlyList<string> Hints,
    SkillRef Skill,
    double? SecondsLeft = null);

public sealed record NextProblemResponse(bool Done, ProblemDto? Problem);

public sealed record HintResponse(IReadOnlyList<string> Hints, int HintsTotal);

public sealed record AnswerResponse(
    bool Correct,
    string CorrectAnswer,
    string Explanation,
    int XpEarned,
    int RatingBefore,
    int RatingAfter,
    int Answered,
    int CorrectCount,
    int Total,
    bool SessionFinished);

public sealed record StageRef(int Id, string Name);

public sealed record SessionSummary(
    Guid SessionId,
    string Mode,
    string SubjectSlug,
    string SubjectName,
    StageRef? Stage,
    bool Finished,
    int Correct,
    int Answered,
    int Total,
    int Stars,
    int BestStars,
    int XpEarned,
    StageRef? NextStage,
    bool NextStageUnlocked,
    bool? GuardianPassed,
    LevelDto? ResultLevel,
    IReadOnlyList<AchievementDto> Achievements,
    SubjectProgressDto Progress,
    IReadOnlyList<string> Marks,
    DateOnly? DailyDate,
    SkillRef? Game,
    string? DuelCode,
    TimeAttackResult? TimeAttack = null);

/// <summary>Resultado de uma partida contra o relógio.</summary>
/// <param name="Score">Acertos dentro do tempo.</param>
/// <param name="PreviousBest">Melhor placar neste jogo antes desta partida (null na primeira vez).</param>
public sealed record TimeAttackResult(int Seconds, int Score, int Answered, int? PreviousBest, bool NewRecord);

public enum SessionError { NotFound, Locked, Finished, AlreadyAnswered, NotServed, NoHintsLeft, NotAvailable }

public sealed class SessionException(SessionError error, string message) : Exception(message)
{
    public SessionError Error { get; } = error;
}

/// <summary>
/// Regras de uma sessão de jogo (etapa, Desafio do Guardião ou nivelamento): escolhe o próximo
/// problema perto do nível do jogador, revela dicas, valida respostas, atualiza rating/XP/atividade
/// e fecha a sessão (estrelas, promoção de nível, medalhas).
/// </summary>
public sealed class SessionService(AppDbContext db, ProgressService progress, GameClock clock)
{
    private static readonly ProblemFactory Factory = ProblemFactory.Default;

    // ---------- Início ----------

    public async Task<GameSession> StartStageAsync(PlayerProfile profile, int stageId, CancellationToken ct)
    {
        var stage = await db.Stages.Include(s => s.Region).SingleOrDefaultAsync(s => s.Id == stageId, ct)
            ?? throw new SessionException(SessionError.NotFound, Tr("Etapa não encontrada.", "Stage not found.", "Etapa no encontrada."));

        var subjectId = stage.Region!.SubjectId;
        var ordered = await StageOrder.ForSubjectAsync(db, subjectId, ct);
        var bestStars = await BestStarsAsync(profile.Id, ct);
        var current = await progress.CurrentLevelAsync(profile.Id, subjectId, ct);
        var index = ordered.FindIndex(s => s.Id == stage.Id);
        // Etapa pedida pelo professor (tarefa de uma turma do aluno) pode ser jogada mesmo bloqueada no mapa.
        if (!StageOrder.IsUnlocked(ordered, index, bestStars, current.Order) && !await IsAssignedAsync(profile.Id, stage.Id, ct))
            throw new SessionException(SessionError.Locked, Tr("Esta etapa ainda está bloqueada. Conclua a anterior primeiro!", "This stage is still locked. Finish the previous one first!", "Esta etapa todavía está bloqueada. ¡Termina la anterior primero!"));

        return await CreateAsync(new GameSession
        {
            ProfileId = profile.Id,
            SubjectId = subjectId,
            StageId = stage.Id,
            Mode = SessionModes.Stage,
            SkillIds = [.. stage.SkillIds],
            ProblemCount = stage.ProblemCount,
        }, ct);
    }

    public async Task<GameSession> StartGuardianAsync(PlayerProfile profile, Subject subject, CancellationToken ct)
    {
        var status = await progress.ForSubjectAsync(profile.Id, subject, ct);
        if (!status.GuardianAvailable)
            throw new SessionException(SessionError.NotAvailable, Tr($"O Desafio do Guardião abre quando o avanço do nível chega a {LevelProgress.GuardianThreshold}%.", $"The Guardian Challenge opens when your level progress reaches {LevelProgress.GuardianThreshold}%.", $"El Desafío del Guardián se abre cuando el avance del nivel llega al {LevelProgress.GuardianThreshold} %."));

        var level = await progress.CurrentLevelAsync(profile.Id, subject.Id, ct);
        var skills = await db.Skills.Where(s => s.SubjectId == subject.Id && s.LevelId == level.Id).Select(s => s.Id).ToListAsync(ct);
        return await CreateAsync(new GameSession
        {
            ProfileId = profile.Id,
            SubjectId = subject.Id,
            LevelId = level.Id,
            Mode = SessionModes.Guardian,
            SkillIds = skills,
            ProblemCount = Guardian.ProblemCount,
        }, ct);
    }

    public async Task<GameSession> StartPlacementAsync(PlayerProfile profile, Subject subject, CancellationToken ct)
    {
        var status = await progress.ForSubjectAsync(profile.Id, subject, ct);
        if (!status.PlacementAvailable)
            throw new SessionException(SessionError.NotAvailable, Tr("O teste de nivelamento só pode ser feito antes de começar a trilha.", "The placement test can only be taken before starting the trail.", "La prueba de nivel solo se puede hacer antes de empezar el camino."));

        var skills = await db.Skills.Where(s => s.SubjectId == subject.Id).Select(s => s.Id).ToListAsync(ct);
        return await CreateAsync(new GameSession
        {
            ProfileId = profile.Id,
            SubjectId = subject.Id,
            Mode = SessionModes.Placement,
            SkillIds = skills,
            ProblemCount = Placement.ProblemCount,
            PlacementEstimate = Placement.StartRating(profile.SchoolGrade),
        }, ct);
    }

    /// <summary>Desafio diário do tópico (um por dia). Se já começou hoje e não terminou, retoma.</summary>
    public async Task<GameSession> StartDailyAsync(PlayerProfile profile, Subject subject, CancellationToken ct)
    {
        var today = clock.Today;
        var existing = await db.GameSessions.SingleOrDefaultAsync(s => s.ProfileId == profile.Id && s.SubjectId == subject.Id && s.DailyDate == today, ct);
        if (existing is not null)
        {
            if (existing.IsFinished)
                throw new SessionException(SessionError.Finished, Tr("Você já fez o desafio de hoje. Volte amanhã para um novo!", "You've already done today's challenge. Come back tomorrow for a new one!", "Ya hiciste el desafío de hoy. ¡Vuelve mañana para uno nuevo!"));
            return existing;
        }

        var level = await progress.CurrentLevelAsync(profile.Id, subject.Id, ct);
        var skills = await db.Skills.Where(s => s.SubjectId == subject.Id && s.LevelId == level.Id).Select(s => s.Id).ToListAsync(ct);
        return await CreateAsync(new GameSession
        {
            ProfileId = profile.Id,
            SubjectId = subject.Id,
            LevelId = level.Id,
            Mode = SessionModes.Daily,
            SkillIds = skills,
            ProblemCount = 1,
            DailyDate = today,
        }, ct);
    }

    /// <summary>Revisão: 8 problemas das habilidades que mais precisam de prática.</summary>
    public async Task<GameSession> StartReviewAsync(PlayerProfile profile, Subject subject, CancellationToken ct)
    {
        var current = await progress.CurrentLevelAsync(profile.Id, subject.Id, ct);
        var rows = await db.SkillMasteries
            .Where(m => m.ProfileId == profile.Id)
            .Join(db.Skills, m => m.SkillId, s => s.Id, (m, s) => new { m, s.SubjectId, LevelSlug = s.Level!.Slug, LevelOrder = s.Level.Order })
            .Where(x => x.SubjectId == subject.Id && x.LevelOrder <= current.Order)
            .ToListAsync(ct);
        var picked = Review.PickSkills(
            rows.Select(x => new Review.Candidate(x.m.SkillId, LevelProgress.BySlug(x.LevelSlug), x.m.Rating, x.m.AttemptsCount, x.m.LastPracticedAt)),
            clock.Now);
        if (picked.Count == 0)
            throw new SessionException(SessionError.NotAvailable, Tr("Jogue algumas etapas primeiro: a revisão usa o que você já praticou.", "Play a few stages first: the review uses what you've already practiced.", "Juega algunas etapas primero: el repaso usa lo que ya practicaste."));

        return await CreateAsync(new GameSession
        {
            ProfileId = profile.Id,
            SubjectId = subject.Id,
            Mode = SessionModes.Review,
            SkillIds = [.. picked],
            ProblemCount = Review.ProblemCount,
        }, ct);
    }

    /// <summary>Treino de reforço (plano Família): 8 problemas da habilidade escolhida pelo responsável.</summary>
    public const int ReinforcementProblemCount = 8;

    public async Task<GameSession> StartReinforcementAsync(PlayerProfile profile, PracticeGoal goal, CancellationToken ct)
    {
        var skill = await db.Skills.SingleAsync(s => s.Id == goal.SkillId, ct);
        goal.Attempts++;
        return await CreateAsync(new GameSession
        {
            ProfileId = profile.Id,
            SubjectId = skill.SubjectId,
            Mode = SessionModes.Reinforcement,
            SkillIds = [skill.Id],
            ProblemCount = ReinforcementProblemCount,
        }, ct);
    }

    /// <summary>Jogo livre: quantos problemas tem uma partida de um jogo escolhido no menu de jogos.</summary>
    public const int FreePlayProblemCount = 8;

    /// <summary>
    /// Jogo livre: o jogador escolhe um jogo (uma habilidade) no menu, de qualquer nível, fora da trilha.
    /// A dificuldade segue o domínio dele nessa habilidade; não mexe em estrelas, etapas nem nível.
    /// </summary>
    public async Task<GameSession> StartFreePlayAsync(PlayerProfile profile, Subject subject, string skillSlug, CancellationToken ct)
    {
        var skill = await db.Skills.SingleOrDefaultAsync(s => s.SubjectId == subject.Id && s.Slug == skillSlug && s.Templates.Any(t => t.Active), ct)
            ?? throw new SessionException(SessionError.NotFound, Tr("Jogo não encontrado.", "Game not found.", "Juego no encontrado."));
        return await CreateAsync(new GameSession
        {
            ProfileId = profile.Id,
            SubjectId = subject.Id,
            Mode = SessionModes.FreePlay,
            SkillIds = [skill.Id],
            ProblemCount = FreePlayProblemCount,
        }, ct);
    }

    /// <summary>
    /// Contra o relógio: 60 segundos com os problemas rápidos de um jogo. Jogos só com Sudoku, grades ou
    /// enigmas longos não têm esse modo.
    /// </summary>
    public async Task<GameSession> StartTimeAttackAsync(PlayerProfile profile, Subject subject, string skillSlug, CancellationToken ct)
    {
        var skill = await db.Skills.SingleOrDefaultAsync(s => s.SubjectId == subject.Id && s.Slug == skillSlug && s.Templates.Any(t => t.Active), ct)
            ?? throw new SessionException(SessionError.NotFound, Tr("Jogo não encontrado.", "Game not found.", "Juego no encontrado."));
        if ((await QuickKeysAsync(skill.Id, ct)).Count == 0)
            throw new SessionException(SessionError.NotAvailable, Tr(
                "Este jogo não tem o modo contra o relógio: os problemas dele pedem calma.",
                "This game has no time attack mode: its problems need time to think.",
                "Este juego no tiene el modo contrarreloj: sus problemas piden calma."));
        return await CreateAsync(new GameSession
        {
            ProfileId = profile.Id,
            SubjectId = subject.Id,
            Mode = SessionModes.TimeAttack,
            SkillIds = [skill.Id],
            ProblemCount = TimeAttack.MaxProblems,
        }, ct);
    }

    /// <summary>Geradores ativos da habilidade que entram no contra o relógio.</summary>
    private async Task<List<string>> QuickKeysAsync(int skillId, CancellationToken ct) =>
        [.. (await db.ProblemTemplates.Where(t => t.SkillId == skillId && t.Active).Select(t => t.GeneratorKey).ToListAsync(ct)).Where(Factory.IsQuick)];

    /// <summary>
    /// Desafio entre amigos: cria o desafio de um jogo e já começa a partida de quem criou.
    /// Os problemas são sorteados agora, perto do domínio de quem criou, e ficam iguais para todos.
    /// </summary>
    public async Task<(GameSession Session, Duel Duel)> StartDuelAsync(PlayerProfile profile, Subject subject, string skillSlug, CancellationToken ct)
    {
        var skill = await db.Skills.SingleOrDefaultAsync(s => s.SubjectId == subject.Id && s.Slug == skillSlug && s.Templates.Any(t => t.Active), ct)
            ?? throw new SessionException(SessionError.NotFound, Tr("Jogo não encontrado.", "Game not found.", "Juego no encontrado."));

        var templates = await db.ProblemTemplates.AsNoTracking().Where(t => t.SkillId == skill.Id && t.Active).OrderBy(t => t.GeneratorKey).ToListAsync(ct);
        var curated = templates.Any(t => t.GeneratorKey == ProblemFactory.CuratedKey)
            ? await db.CuratedProblems.AsNoTracking().Where(p => p.SkillId == skill.Id && p.Active).OrderBy(p => p.Id).ToListAsync(ct)
            : [];
        var rating = await RatingOfAsync(profile.Id, skill.Id, ct);

        var specs = new List<DuelProblem>();
        var seen = new HashSet<string>();
        for (var i = 0; i < Duel.ProblemCount; i++)
        {
            DuelProblem? spec = null;
            // Tenta algumas vezes para não repetir problema dentro do desafio.
            for (var attempt = 0; attempt < 12 && spec is null; attempt++)
            {
                var template = templates[Random.Shared.Next(templates.Count)];
                var target = SessionTarget(rating) - template.DifficultyOffset;
                if (template.GeneratorKey == ProblemFactory.CuratedKey)
                {
                    var pick = curated.Where(p => !seen.Contains($"curado:{p.Id}"))
                        .OrderBy(p => Math.Abs(p.Difficulty - target)).ThenBy(_ => Random.Shared.Next()).FirstOrDefault();
                    if (pick is null) continue;
                    seen.Add($"curado:{pick.Id}");
                    spec = new DuelProblem(ProblemFactory.CuratedKey, pick.Id, target);
                }
                else
                {
                    var seed = Random.Shared.Next();
                    var fingerprint = ProblemFactory.Fingerprint(Factory.Generate(template.GeneratorKey, target, seed).Content);
                    if (seen.Add(fingerprint) || attempt == 11) spec = new DuelProblem(template.GeneratorKey, seed, target);
                }
            }
            if (spec is null)
            {
                // Sem opção nova (poucos problemas curados): repete um gerado, se houver gerador.
                var generated = templates.FirstOrDefault(t => t.GeneratorKey != ProblemFactory.CuratedKey);
                spec = generated is not null
                    ? new DuelProblem(generated.GeneratorKey, Random.Shared.Next(), SessionTarget(rating) - generated.DifficultyOffset)
                    : new DuelProblem(ProblemFactory.CuratedKey, curated[Random.Shared.Next(curated.Count)].Id, rating);
            }
            specs.Add(spec);
        }

        var now = clock.Now;
        var duel = new Duel
        {
            Code = await NewDuelCodeAsync(ct),
            CreatorProfileId = profile.Id,
            SubjectId = subject.Id,
            SkillId = skill.Id,
            Problems = specs,
            CreatedAt = now,
            ExpiresAt = now + Duel.Lifetime,
        };
        db.Duels.Add(duel);
        var session = await CreateAsync(DuelSession(profile, duel), ct);
        return (session, duel);
    }

    /// <summary>
    /// Aceita um desafio recebido por link. Se o jogador já começou e não terminou, continua de onde parou.
    /// </summary>
    public async Task<GameSession> JoinDuelAsync(PlayerProfile profile, string code, CancellationToken ct)
    {
        var duel = await db.Duels.SingleOrDefaultAsync(d => d.Code == code.ToUpperInvariant(), ct)
            ?? throw new SessionException(SessionError.NotFound, Tr("Desafio não encontrado. Confira o link.", "Challenge not found. Check the link.", "Desafío no encontrado. Revisa el enlace."));

        var existing = await db.GameSessions.SingleOrDefaultAsync(s => s.DuelId == duel.Id && s.ProfileId == profile.Id, ct);
        if (existing is not null)
        {
            if (existing.IsFinished)
                throw new SessionException(SessionError.Finished, Tr("Você já jogou este desafio. Veja o placar!", "You've already played this challenge. Check the scoreboard!", "Ya jugaste este desafío. ¡Mira el marcador!"));
            return existing;
        }
        if (!duel.IsOpen(clock.Now))
            throw new SessionException(SessionError.NotAvailable, Tr("Este desafio já terminou: cada link vale por 7 dias.", "This challenge is over: each link lasts 7 days.", "Este desafío ya terminó: cada enlace dura 7 días."));
        if (await db.GameSessions.CountAsync(s => s.DuelId == duel.Id, ct) >= Duel.MaxPlayers)
            throw new SessionException(SessionError.NotAvailable, Tr($"Este desafio já tem {Duel.MaxPlayers} jogadores. Crie um novo no menu de jogos!", $"This challenge already has {Duel.MaxPlayers} players. Create a new one from the games menu!", $"Este desafío ya tiene {Duel.MaxPlayers} jugadores. ¡Crea uno nuevo en el menú de juegos!"));

        try
        {
            return await CreateAsync(DuelSession(profile, duel), ct);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Dois toques em "Aceitar" ao mesmo tempo: o índice único barra o segundo; segue com a partida que já existe.
            db.ChangeTracker.Clear();
            return await db.GameSessions.SingleAsync(s => s.DuelId == duel.Id && s.ProfileId == profile.Id, ct);
        }
    }

    private static GameSession DuelSession(PlayerProfile profile, Duel duel) => new()
    {
        ProfileId = profile.Id,
        SubjectId = duel.SubjectId,
        Mode = SessionModes.Duel,
        SkillIds = [duel.SkillId],
        ProblemCount = duel.Problems.Count,
        DuelId = duel.Id,
    };

    private const string DuelCodeAlphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

    private async Task<string> NewDuelCodeAsync(CancellationToken ct)
    {
        string code;
        do code = string.Concat(Enumerable.Range(0, 8).Select(_ => DuelCodeAlphabet[System.Security.Cryptography.RandomNumberGenerator.GetInt32(DuelCodeAlphabet.Length)]));
        while (await db.Duels.AnyAsync(d => d.Code == code, ct));
        return code;
    }

    /// <summary>
    /// Muda o nível do jogador na trilha. Antes de começar a trilha, ele escolhe qualquer nível com conteúdo
    /// (no lugar do teste de nivelamento). Depois, só pode ir para um nível mais fácil: subir é pelo Desafio do Guardião.
    /// </summary>
    public async Task<Level> ChangeLevelAsync(PlayerProfile profile, Subject subject, string levelSlug, CancellationToken ct)
    {
        var level = await db.Levels.SingleOrDefaultAsync(l => l.SubjectId == subject.Id && l.Slug == levelSlug, ct)
            ?? throw new SessionException(SessionError.NotFound, Tr("Nível não encontrado.", "Level not found.", "Nivel no encontrado."));
        var status = await progress.ForSubjectAsync(profile.Id, subject, ct);
        var sp = await GetOrCreateSubjectProgressAsync(profile.Id, subject.Id, ct);

        Level result;
        if (status.PlacementAvailable)
        {
            if (level.Order > await progress.MaxContentLevelOrderAsync(subject.Id, ct))
                throw new SessionException(SessionError.NotFound, Tr("Nível não encontrado.", "Level not found.", "Nivel no encontrado."));
            sp.PlacementDone = true;
            result = await RaiseLevelAsync(sp, level, clock.Now, ct);
        }
        else if (level.Order < status.LevelOrder)
        {
            result = await LowerLevelAsync(sp, level, ct);
        }
        else
        {
            throw new SessionException(SessionError.NotAvailable, Tr(
                "Depois de começar a trilha, só dá para ir para um nível mais fácil. Para subir, passe no Desafio do Guardião.",
                "Once you've started the trail, you can only move to an easier level. To go up, pass the Guardian Challenge.",
                "Después de empezar el camino, solo puedes pasar a un nivel más fácil. Para subir, supera el Desafío del Guardián."));
        }

        await db.SaveChangesAsync(ct);
        return result;
    }

    /// <summary>
    /// Leva o jogador a um nível mais fácil. Apaga o domínio "dado" (habilidades nunca jogadas que contavam como
    /// dominadas por causa do nivelamento ou da escolha) do novo nível para cima: assim a barra do novo nível
    /// começa do zero e o Guardião não abre na hora. O que ele realmente jogou e as estrelas das etapas ficam guardados.
    /// </summary>
    private async Task<Level> LowerLevelAsync(SubjectProgress sp, Level target, CancellationToken ct)
    {
        var given = await db.SkillMasteries
            .Where(m => m.ProfileId == sp.ProfileId && m.AttemptsCount == 0
                && db.Skills.Any(s => s.Id == m.SkillId && s.SubjectId == sp.SubjectId && s.Level!.Order >= target.Order))
            .ToListAsync(ct);
        db.SkillMasteries.RemoveRange(given);

        sp.CurrentLevelId = target.Id;
        sp.LevelReachedAt = clock.Now;
        return target;
    }

    /// <summary>Marca o nivelamento como dispensado: o jogador prefere começar do início.</summary>
    public async Task SkipPlacementAsync(PlayerProfile profile, Subject subject, CancellationToken ct)
    {
        var sp = await GetOrCreateSubjectProgressAsync(profile.Id, subject.Id, ct);
        sp.PlacementDone = true;
        await db.SaveChangesAsync(ct);
    }

    private async Task<GameSession> CreateAsync(GameSession session, CancellationToken ct)
    {
        session.StartedAt = clock.Now;
        db.GameSessions.Add(session);
        await db.SaveChangesAsync(ct);
        return session;
    }

    // ---------- Próximo problema ----------

    public async Task<NextProblemResponse> NextAsync(GameSession session, CancellationToken ct)
    {
        if (session.IsFinished) return new(true, null);

        var problems = await LoadProblemsAsync(session.Id, ct);
        if (session.Mode == SessionModes.TimeAttack && problems.Count > 0 && clock.Now >= TimeAttack.Deadline(problems[0].ServedAt))
        {
            // O tempo acabou: fecha a partida (o cliente chama "próximo" quando o cronômetro zera).
            await FinishAsync(session, await GetOrCreateSubjectProgressAsync(session.ProfileId, session.SubjectId, ct), clock.Now, ct);
            await db.SaveChangesAsync(ct);
            return new(true, null);
        }
        var pending = problems.LastOrDefault(p => p.Attempt is null);
        if (pending is not null) return new(false, await ToDtoAsync(pending, session, ct, problems[0].ServedAt));
        if (problems.Count >= session.ProblemCount) return new(true, null);

        if (session.Mode == SessionModes.Duel)
        {
            var duelProblem = await DuelProblemAsync(session, problems.Count, ct);
            db.SessionProblems.Add(duelProblem);
            await db.SaveChangesAsync(ct);
            return new(false, await ToDtoAsync(duelProblem, session, ct));
        }

        var (skillId, generatorKey, target, fixedSeed) = await ChooseNextAsync(session, problems, ct);

        var template = await db.ProblemTemplates.SingleAsync(t => t.SkillId == skillId && t.GeneratorKey == generatorKey, ct);
        var seed = fixedSeed ?? Random.Shared.Next();
        var avoid = problems.Select(p => ProblemFactory.Fingerprint(p.Content)).ToHashSet();
        // A calibração desloca a dificuldade "real" do gerador.
        GeneratedProblem generated;
        if (generatorKey == ProblemFactory.CuratedKey)
        {
            var curated = await PickCuratedAsync(session, skillId, target - template.DifficultyOffset, fixedSeed, ct);
            seed = curated.Id; // a "semente" de um problema curado é o id dele
            generated = new GeneratedProblem(CuratedCatalog.Translated(curated.Slug) ?? curated.Content, curated.Difficulty);
        }
        else
        {
            generated = Factory.Generate(generatorKey, target - template.DifficultyOffset, seed, avoid);
        }

        var problem = new SessionProblem
        {
            SessionId = session.Id,
            Order = problems.Count,
            SkillId = skillId,
            GeneratorKey = generatorKey,
            Seed = seed,
            Difficulty = generated.Difficulty + template.DifficultyOffset,
            Content = generated.Content,
            ServedAt = clock.Now,
        };
        db.SessionProblems.Add(problem);
        await db.SaveChangesAsync(ct);
        return new(false, await ToDtoAsync(problem, session, ct, problems.FirstOrDefault()?.ServedAt ?? problem.ServedAt));
    }

    /// <summary>Monta o problema <paramref name="order"/> do desafio a partir da receita guardada (igual para todos).</summary>
    private async Task<SessionProblem> DuelProblemAsync(GameSession session, int order, CancellationToken ct)
    {
        var duel = await db.Duels.AsNoTracking().SingleOrDefaultAsync(d => d.Id == session.DuelId, ct)
            ?? throw new SessionException(SessionError.NotFound, Tr("Este desafio não existe mais.", "This challenge no longer exists.", "Este desafío ya no existe."));
        var spec = duel.Problems[order];
        var offset = await db.ProblemTemplates.Where(t => t.SkillId == duel.SkillId && t.GeneratorKey == spec.GeneratorKey)
            .Select(t => t.DifficultyOffset).FirstOrDefaultAsync(ct);

        GeneratedProblem generated;
        if (spec.GeneratorKey == ProblemFactory.CuratedKey)
        {
            var curated = await db.CuratedProblems.AsNoTracking().SingleAsync(p => p.Id == spec.Seed, ct);
            generated = new GeneratedProblem(CuratedCatalog.Translated(curated.Slug) ?? curated.Content, curated.Difficulty);
        }
        else
        {
            // Sem "evitar repetidos": a mesma receita precisa dar o mesmo problema para todo mundo.
            generated = Factory.Generate(spec.GeneratorKey, spec.Target, spec.Seed);
        }

        return new SessionProblem
        {
            SessionId = session.Id,
            Order = order,
            SkillId = duel.SkillId,
            GeneratorKey = spec.GeneratorKey,
            Seed = spec.Seed,
            Difficulty = generated.Difficulty + offset,
            Content = generated.Content,
            ServedAt = clock.Now,
        };
    }

    private async Task<(int SkillId, string GeneratorKey, int Target, int? Seed)> ChooseNextAsync(GameSession session, List<SessionProblem> served, CancellationToken ct)
    {
        var last = served.LastOrDefault();

        // Etapa/revisão/treino: depois de um erro vem um "problema irmão" (mesma habilidade e gerador), um pouco mais fácil.
        if (session.Mode is SessionModes.Stage or SessionModes.Review or SessionModes.Reinforcement or SessionModes.FreePlay && last?.Attempt is { IsCorrect: false })
            return (last.SkillId, last.GeneratorKey, Math.Max(Rating.Min, last.Difficulty - 100), null);

        if (session.Mode == SessionModes.Daily)
        {
            // Mesmo problema para todos do nível: habilidade, gerador e semente vêm da data.
            var level = await db.Levels.SingleAsync(l => l.Id == session.LevelId, ct);
            var subject = await db.Subjects.SingleAsync(x => x.Id == session.SubjectId, ct);
            var daySeed = DailyChallenge.Seed(session.DailyDate!.Value, subject.Slug, level.Slug);
            var skillIds = await db.Skills.Where(x => session.SkillIds.Contains(x.Id)).OrderBy(x => x.Order).Select(x => x.Id).ToListAsync(ct);
            var dailySkill = skillIds[DailyChallenge.Pick(daySeed, skillIds.Count)];
            var dailyKeys = await db.ProblemTemplates.Where(t => t.SkillId == dailySkill && t.Active).OrderBy(t => t.GeneratorKey).Select(t => t.GeneratorKey).ToListAsync(ct);
            return (dailySkill, dailyKeys[DailyChallenge.Pick(daySeed / 7, dailyKeys.Count)], DailyChallenge.TargetDifficulty(LevelProgress.BySlug(level.Slug)), daySeed);
        }

        if (session.Mode == SessionModes.TimeAttack)
        {
            var quickSkill = session.SkillIds.Single();
            var quickKeys = await QuickKeysAsync(quickSkill, ct);
            return (quickSkill, quickKeys[Random.Shared.Next(quickKeys.Count)], TimeAttack.TargetDifficulty(await RatingOfAsync(session.ProfileId, quickSkill, ct), Random.Shared), null);
        }

        var candidates = session.SkillIds;
        int? target = null;

        if (session.Mode == SessionModes.Placement)
        {
            var estimate = session.PlacementEstimate ?? Rating.Initial;
            var maxLevel = await progress.MaxContentLevelOrderAsync(session.SubjectId, ct);
            var level = Placement.LevelToAsk(estimate, maxLevel);
            candidates = await db.Skills.Where(s => session.SkillIds.Contains(s.Id) && s.Level!.Slug == level.Slug).Select(s => s.Id).ToListAsync(ct);
            target = estimate;
        }
        else if (session.Mode == SessionModes.Guardian)
        {
            var level = await db.Levels.SingleAsync(l => l.Id == session.LevelId, ct);
            target = Guardian.TargetDifficulty(LevelProgress.BySlug(level.Slug), Random.Shared);
        }

        var skillId = ChooseSkill(candidates, served);
        var keys = await db.ProblemTemplates.Where(t => t.SkillId == skillId && t.Active).Select(t => t.GeneratorKey).ToListAsync(ct);
        var key = keys[Random.Shared.Next(keys.Count)];

        target ??= SessionTarget(await RatingOfAsync(session.ProfileId, skillId, ct));
        return (skillId, key, target.Value, null);
    }

    /// <summary>
    /// Escolhe um problema curado: prefere os que o jogador ainda não viu e, entre eles,
    /// o de dificuldade mais próxima do alvo. No desafio diário a escolha vem da semente do dia.
    /// </summary>
    private async Task<CuratedProblem> PickCuratedAsync(GameSession session, int skillId, int target, int? daySeed, CancellationToken ct)
    {
        var all = await db.CuratedProblems.Where(p => p.SkillId == skillId && p.Active).OrderBy(p => p.Id).ToListAsync(ct);
        if (daySeed is { } ds) return all[DailyChallenge.Pick(ds, all.Count)];

        var seen = await db.SessionProblems
            .Where(p => p.GeneratorKey == ProblemFactory.CuratedKey && p.SkillId == skillId && db.GameSessions.Any(s => s.Id == p.SessionId && s.ProfileId == session.ProfileId))
            .Select(p => p.Seed).ToListAsync(ct);
        var pool = all.Where(p => !seen.Contains(p.Id)).ToList();
        if (pool.Count == 0)
        {
            var inSession = await db.SessionProblems.Where(p => p.SessionId == session.Id).Select(p => p.Seed).ToListAsync(ct);
            pool = all.Where(p => !inSession.Contains(p.Id)).ToList();
            if (pool.Count == 0) pool = all;
        }
        return pool.OrderBy(p => Math.Abs(p.Difficulty - target)).ThenBy(_ => Random.Shared.Next()).First();
    }

    /// <summary>
    /// Zona de desafio: 70% perto do rating, 20% um pouco abaixo (confiança), 10% um pouco acima (desafio).
    /// </summary>
    public static int SessionTarget(int rating, Random? rng = null)
    {
        rng ??= Random.Shared;
        var roll = rng.NextDouble();
        var offset = roll switch
        {
            < 0.7 => rng.Next(-100, 101),
            < 0.9 => -rng.Next(100, 251),
            _ => rng.Next(100, 251),
        };
        return Math.Clamp(rating + offset, Rating.Min, Rating.Max);
    }

    /// <summary>Equilibra as habilidades: escolhe a menos sorteada até agora (empates ao acaso).</summary>
    private static int ChooseSkill(IReadOnlyList<int> skillIds, IReadOnlyList<SessionProblem> served)
    {
        var counts = skillIds.ToDictionary(id => id, id => served.Count(p => p.SkillId == id));
        var min = counts.Values.Min();
        var candidates = counts.Where(c => c.Value == min).Select(c => c.Key).ToList();
        return candidates[Random.Shared.Next(candidates.Count)];
    }

    private async Task<int> RatingOfAsync(Guid profileId, int skillId, CancellationToken ct)
    {
        var rating = await db.SkillMasteries.Where(m => m.ProfileId == profileId && m.SkillId == skillId).Select(m => (int?)m.Rating).SingleOrDefaultAsync(ct);
        return rating ?? await InitialRatingAsync(skillId, ct);
    }

    private async Task<int> InitialRatingAsync(int skillId, CancellationToken ct)
    {
        var levelSlug = await db.Skills.Where(s => s.Id == skillId).Select(s => s.Level!.Slug).SingleAsync(ct);
        return Rating.InitialFor(LevelProgress.BySlug(levelSlug));
    }

    // ---------- Dicas e respostas ----------

    public async Task<HintResponse> HintAsync(GameSession session, Guid problemId, CancellationToken ct)
    {
        var problem = await FindProblemAsync(session, problemId, ct);
        if (problem.Attempt is not null)
            throw new SessionException(SessionError.AlreadyAnswered, Tr("Este problema já foi respondido.", "This problem has already been answered.", "Este problema ya fue respondido."));
        if (session.Mode == SessionModes.Placement)
            throw new SessionException(SessionError.NoHintsLeft, Tr("No teste de nivelamento não há dicas — tudo bem não saber!", "There are no hints in the placement test — it's okay not to know!", "En la prueba de nivel no hay pistas: ¡no pasa nada por no saber!"));
        if (session.Mode == SessionModes.TimeAttack)
            throw new SessionException(SessionError.NoHintsLeft, Tr("Contra o relógio não tem dicas.", "There are no hints in time attack.", "En contrarreloj no hay pistas."));
        if (problem.HintsRevealed >= problem.Content.Hints.Count)
            throw new SessionException(SessionError.NoHintsLeft, Tr("Não há mais dicas para este problema.", "There are no more hints for this problem.", "No hay más pistas para este problema."));

        problem.HintsRevealed++;
        await db.SaveChangesAsync(ct);
        return new([.. problem.Content.Hints.Take(problem.HintsRevealed)], problem.Content.Hints.Count);
    }

    public async Task<AnswerResponse> AnswerAsync(GameSession session, Guid problemId, string answer, CancellationToken ct)
    {
        if (session.IsFinished)
            throw new SessionException(SessionError.Finished, Tr("Esta sessão já terminou.", "This session is already over.", "Esta sesión ya terminó."));
        var problem = await FindProblemAsync(session, problemId, ct);
        if (problem.Attempt is not null)
            throw new SessionException(SessionError.AlreadyAnswered, Tr("Este problema já foi respondido.", "This problem has already been answered.", "Este problema ya fue respondido."));

        var now = clock.Now;
        var timeAttack = session.Mode == SessionModes.TimeAttack;
        DateTimeOffset? deadline = null;
        if (timeAttack)
        {
            var firstServedAt = await db.SessionProblems.Where(p => p.SessionId == session.Id).MinAsync(p => p.ServedAt, ct);
            deadline = TimeAttack.Deadline(firstServedAt);
            if (now > deadline + TimeAttack.Grace)
            {
                // Resposta depois do tempo (com folga para a rede): não conta, e a partida fecha.
                await FinishAsync(session, await GetOrCreateSubjectProgressAsync(session.ProfileId, session.SubjectId, ct), now, ct);
                await db.SaveChangesAsync(ct);
                throw new SessionException(SessionError.Finished, Tr("O tempo acabou!", "Time's up!", "¡Se acabó el tiempo!"));
            }
        }
        var correct = AnswerChecker.IsCorrect(problem.Content, answer);

        // Domínio da habilidade. No contra o relógio não muda: a pressa e os problemas mais fáceis
        // distorceriam o rating (o recorde do jogo é a medida desse modo).
        var mastery = await db.SkillMasteries.SingleOrDefaultAsync(m => m.ProfileId == session.ProfileId && m.SkillId == problem.SkillId, ct);
        if (mastery is null && !timeAttack)
        {
            mastery = new SkillMastery { ProfileId = session.ProfileId, SkillId = problem.SkillId, Rating = await InitialRatingAsync(problem.SkillId, ct) };
            db.SkillMasteries.Add(mastery);
        }
        var ratingBefore = mastery?.Rating ?? await InitialRatingAsync(problem.SkillId, ct);
        if (mastery is not null && !timeAttack)
        {
            mastery.Rating = Rating.Update(mastery.Rating, problem.Difficulty, Rating.Outcome(correct, problem.HintsRevealed), mastery.AttemptsCount);
            mastery.AttemptsCount++;
            if (correct) mastery.CorrectCount++;
            mastery.LastPracticedAt = now;
        }
        var ratingAfter = mastery?.Rating ?? ratingBefore;

        // XP e atividade do dia
        var xp = timeAttack
            ? (correct ? TimeAttack.XpPerCorrect : 0)
            : Rewards.Xp(correct, problem.Difficulty, problem.HintsRevealed);
        if (session.Mode == SessionModes.Daily && correct) xp *= DailyChallenge.XpMultiplier;
        var subjectProgress = await GetOrCreateSubjectProgressAsync(session.ProfileId, session.SubjectId, ct);
        subjectProgress.Xp += xp;
        await AddDailyActivityAsync(session.ProfileId, correct, xp, ct);

        if (session.Mode == SessionModes.Placement)
        {
            var index = await db.SessionProblems.CountAsync(p => p.SessionId == session.Id && p.Attempt != null, ct);
            session.PlacementEstimate = Placement.Next(session.PlacementEstimate ?? Rating.Initial, correct, index);
        }

        // Adicionado explicitamente: com o Id já preenchido, o EF trataria como registro existente.
        problem.Attempt = new Attempt
        {
            SessionProblemId = problem.Id,
            Answer = answer.Trim()[..Math.Min(answer.Trim().Length, 200)],
            IsCorrect = correct,
            HintsUsed = problem.HintsRevealed,
            TimeMs = (int)Math.Clamp((now - problem.ServedAt).TotalMilliseconds, 0, 600_000),
            RatingBefore = ratingBefore,
            RatingAfter = ratingAfter,
            XpEarned = xp,
            CreatedAt = now,
        };
        db.Attempts.Add(problem.Attempt);

        session.XpEarned += xp;
        if (correct) session.CorrectCount++;

        var answered = await db.Attempts.CountAsync(a => db.SessionProblems.Any(p => p.Id == a.SessionProblemId && p.SessionId == session.Id), ct) + 1;

        try
        {
            await db.SaveChangesAsync(ct);
            // Contra o relógio: uma resposta que chega já no fim do tempo (dentro da folga) fecha a partida.
            if (answered >= session.ProblemCount || (deadline is { } d && now >= d))
            {
                await FinishAsync(session, subjectProgress, now, ct);
                await db.SaveChangesAsync(ct);
            }
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Duas respostas simultâneas para o mesmo problema: o índice único barra a segunda.
            throw new SessionException(SessionError.AlreadyAnswered, Tr("Este problema já foi respondido.", "This problem has already been answered.", "Este problema ya fue respondido."));
        }

        return new AnswerResponse(
            correct,
            problem.Content.Answer,
            problem.Content.Explanation,
            xp,
            ratingBefore,
            ratingAfter,
            answered,
            session.CorrectCount,
            session.ProblemCount,
            session.IsFinished);
    }

    // ---------- Fim da sessão ----------

    private async Task FinishAsync(GameSession session, SubjectProgress subjectProgress, DateTimeOffset now, CancellationToken ct)
    {
        session.FinishedAt = now;
        if (session.Mode == SessionModes.TimeAttack)
        {
            // Sem estrelas: o placar é o número de acertos. O total passa a ser quantos problemas ele respondeu.
            // (A resposta que fecha a partida já foi salva antes de chegar aqui.)
            session.ProblemCount = await db.SessionProblems.CountAsync(p => p.SessionId == session.Id && p.Attempt != null, ct);
            session.Stars = null;
        }
        else
        {
            session.Stars = Rewards.Stars(session.CorrectCount, session.ProblemCount);
        }

        switch (session.Mode)
        {
            case SessionModes.Stage:
            {
                var sp = await db.StageProgresses.SingleOrDefaultAsync(p => p.ProfileId == session.ProfileId && p.StageId == session.StageId, ct);
                if (sp is null)
                {
                    sp = new StageProgress { ProfileId = session.ProfileId, StageId = session.StageId!.Value };
                    db.StageProgresses.Add(sp);
                }
                sp.BestStars = Math.Max(sp.BestStars, session.Stars.Value);
                sp.TimesCompleted++;
                sp.LastCompletedAt = now;
                break;
            }
            // Se o jogador mudou de nível durante o desafio, a prova do nível antigo não promove.
            case SessionModes.Guardian when Guardian.Passed(session.CorrectCount, session.ProblemCount) && session.LevelId == subjectProgress.CurrentLevelId:
            {
                var current = await db.Levels.SingleAsync(l => l.Id == session.LevelId, ct);
                var next = await db.Levels.SingleAsync(l => l.SubjectId == session.SubjectId && l.Order == current.Order + 1, ct);
                await PromoteAsync(session, subjectProgress, next, now, ct);
                break;
            }
            case SessionModes.Reinforcement when session.Stars >= PracticeGoal.StarsToComplete:
            {
                var skillId = session.SkillIds.Single();
                await db.PracticeGoals.Where(g => g.ProfileId == session.ProfileId && g.SkillId == skillId && g.CompletedAt == null)
                    .ExecuteUpdateAsync(g => g.SetProperty(x => x.CompletedAt, now), ct);
                break;
            }
            case SessionModes.Placement:
            {
                var maxLevel = await progress.MaxContentLevelOrderAsync(session.SubjectId, ct);
                var placed = Placement.LevelFor(session.PlacementEstimate ?? Rating.Initial, maxLevel);
                var level = await db.Levels.SingleAsync(l => l.SubjectId == session.SubjectId && l.Slug == placed.Slug, ct);
                subjectProgress.PlacementDone = true;
                await PromoteAsync(session, subjectProgress, level, now, ct);
                break;
            }
        }

        // As medalhas olham o banco: salva o fim da sessão antes de avaliar.
        await db.SaveChangesAsync(ct);
        await progress.AwardAchievementsAsync(session.ProfileId, now, ct);
    }

    /// <summary>Promove o jogador ao fim de uma sessão (Guardião ou nivelamento) e anota o nível em que ele ficou.</summary>
    private async Task PromoteAsync(GameSession session, SubjectProgress sp, Level target, DateTimeOffset now, CancellationToken ct) =>
        session.ResultLevelId = (await RaiseLevelAsync(sp, target, now, ct)).Id;

    /// <summary>
    /// Leva o jogador ao nível indicado (nunca rebaixa) e devolve o nível em que ele ficou. As habilidades
    /// dos níveis anteriores passam a contar como dominadas, e as do novo nível começam no início da faixa dele.
    /// </summary>
    private async Task<Level> RaiseLevelAsync(SubjectProgress sp, Level target, DateTimeOffset now, CancellationToken ct)
    {
        var current = await db.Levels.SingleAsync(l => l.Id == sp.CurrentLevelId, ct);
        if (target.Order <= current.Order) return current;

        sp.CurrentLevelId = target.Id;
        sp.LevelReachedAt = now;

        var lowerSkills = await db.Skills.Where(s => s.SubjectId == sp.SubjectId && s.Level!.Order < target.Order)
            .Select(s => new { s.Id, LevelSlug = s.Level!.Slug }).ToListAsync(ct);
        var ids = lowerSkills.Select(s => s.Id).ToList();
        var masteries = await db.SkillMasteries.Where(m => m.ProfileId == sp.ProfileId && ids.Contains(m.SkillId)).ToDictionaryAsync(m => m.SkillId, ct);
        foreach (var skill in lowerSkills)
        {
            var mastered = LevelProgress.TargetRating(LevelProgress.BySlug(skill.LevelSlug));
            if (!masteries.TryGetValue(skill.Id, out var m))
            {
                m = new SkillMastery { ProfileId = sp.ProfileId, SkillId = skill.Id, Rating = mastered };
                db.SkillMasteries.Add(m);
            }
            m.Rating = Math.Max(m.Rating, mastered);
        }
        return target;
    }

    private async Task<SubjectProgress> GetOrCreateSubjectProgressAsync(Guid profileId, int subjectId, CancellationToken ct)
    {
        var sp = db.SubjectProgresses.Local.SingleOrDefault(p => p.ProfileId == profileId && p.SubjectId == subjectId)
            ?? await db.SubjectProgresses.SingleOrDefaultAsync(p => p.ProfileId == profileId && p.SubjectId == subjectId, ct);
        if (sp is null)
        {
            var firstLevel = await db.Levels.Where(l => l.SubjectId == subjectId).OrderBy(l => l.Order).FirstAsync(ct);
            sp = new SubjectProgress { ProfileId = profileId, SubjectId = subjectId, CurrentLevelId = firstLevel.Id, LevelReachedAt = clock.Now };
            db.SubjectProgresses.Add(sp);
        }
        return sp;
    }

    private async Task AddDailyActivityAsync(Guid profileId, bool correct, int xp, CancellationToken ct)
    {
        var today = clock.Today;
        var day = await db.DailyActivities.SingleOrDefaultAsync(d => d.ProfileId == profileId && d.Date == today, ct);
        if (day is null)
        {
            day = new DailyActivity { ProfileId = profileId, Date = today };
            db.DailyActivities.Add(day);
        }
        day.ProblemsSolved++;
        if (correct) day.Correct++;
        day.Xp += xp;
    }

    // ---------- Resumo ----------

    public async Task<SessionSummary> SummaryAsync(GameSession session, CancellationToken ct)
    {
        var subject = await db.Subjects.SingleAsync(s => s.Id == session.SubjectId, ct);
        var bestStars = await BestStarsAsync(session.ProfileId, ct);
        var answered = await db.SessionProblems.CountAsync(p => p.SessionId == session.Id && p.Attempt != null, ct);
        var subjectProgress = await progress.ForSubjectAsync(session.ProfileId, subject, ct);

        StageRef? stageRef = null, nextRef = null;
        var nextUnlocked = false;
        if (session.StageId is { } stageId)
        {
            var ordered = await StageOrder.ForSubjectAsync(db, subject.Id, ct);
            var index = ordered.FindIndex(s => s.Id == stageId);
            stageRef = new StageRef(stageId, ordered[index].Name);
            if (index + 1 < ordered.Count)
            {
                nextRef = new StageRef(ordered[index + 1].Id, ordered[index + 1].Name);
                nextUnlocked = StageOrder.IsUnlocked(ordered, index + 1, bestStars, subjectProgress.LevelOrder);
            }
        }

        LevelDto? resultLevel = null;
        if (session.ResultLevelId is { } levelId)
        {
            var l = await db.Levels.SingleAsync(x => x.Id == levelId, ct);
            resultLevel = new LevelDto(l.Slug, l.Name, l.Icon);
        }

        var earnedSlugs = await db.ProfileAchievements
            .Where(a => a.ProfileId == session.ProfileId && a.EarnedAt >= session.StartedAt && (session.FinishedAt == null || a.EarnedAt <= session.FinishedAt))
            .Select(a => a.Slug).ToListAsync(ct);
        var achievements = (await progress.AchievementsAsync(session.ProfileId, ct)).Where(a => earnedSlugs.Contains(a.Slug)).ToList();

        // Resultado de cada problema, em ordem, para o "compartilhar" (sem revelar enunciados nem respostas):
        // "certo", "dica" (certo com dica), "erro" ou "pendente".
        var marks = (await LoadProblemsAsync(session.Id, ct)).Select(p => p.Attempt switch
        {
            null => "pendente",
            { IsCorrect: false } => "erro",
            { HintsUsed: > 0 } => "dica",
            _ => "certo",
        }).ToList();

        // Jogo livre: qual jogo foi jogado (para "jogar de novo" e para o título do resultado).
        SkillRef? game = null;
        if (session.Mode is SessionModes.FreePlay or SessionModes.Duel or SessionModes.TimeAttack && session.SkillIds is [var gameSkillId])
            game = await db.Skills.Where(s => s.Id == gameSkillId).Select(s => new SkillRef(s.Slug, s.Name)).SingleAsync(ct);

        return new SessionSummary(
            session.Id,
            session.Mode,
            subject.Slug,
            subject.Name,
            stageRef,
            session.IsFinished,
            session.CorrectCount,
            answered,
            session.ProblemCount,
            session.Stars ?? 0,
            session.StageId is { } sid ? bestStars.GetValueOrDefault(sid) : 0,
            session.XpEarned,
            nextRef,
            nextUnlocked,
            // Só conta como aprovado se a prova promoveu (não promove se o jogador mudou de nível no meio).
            session.Mode == SessionModes.Guardian && session.IsFinished ? session.ResultLevelId is not null : null,
            resultLevel,
            achievements,
            subjectProgress,
            marks,
            session.DailyDate,
            game,
            session.DuelId is { } duelId ? await db.Duels.Where(d => d.Id == duelId).Select(d => d.Code).SingleOrDefaultAsync(ct) : null,
            session.Mode == SessionModes.TimeAttack ? await TimeAttackResultAsync(session, answered, ct) : null);
    }

    private async Task<TimeAttackResult> TimeAttackResultAsync(GameSession session, int answered, CancellationToken ct)
    {
        var skillId = session.SkillIds.Single();
        var previous = await db.GameSessions
            .Where(s => s.ProfileId == session.ProfileId && s.Mode == SessionModes.TimeAttack && s.Id != session.Id
                && s.StartedAt < session.StartedAt && s.SkillIds.Contains(skillId))
            .MaxAsync(s => (int?)s.CorrectCount, ct);
        var newRecord = session.CorrectCount > 0 && session.CorrectCount > (previous ?? 0);
        return new TimeAttackResult(TimeAttack.Seconds, session.CorrectCount, answered, previous, newRecord);
    }

    // ---------- Auxiliares ----------

    private Task<bool> IsAssignedAsync(Guid profileId, int stageId, CancellationToken ct) =>
        db.ClassroomAssignments.AnyAsync(a => a.StageId == stageId
            && db.ClassroomMembers.Any(m => m.ClassroomId == a.ClassroomId && m.ProfileId == profileId), ct);

    private Task<Dictionary<int, int>> BestStarsAsync(Guid profileId, CancellationToken ct) =>
        db.StageProgresses.Where(p => p.ProfileId == profileId).ToDictionaryAsync(p => p.StageId, p => p.BestStars, ct);

    private Task<List<SessionProblem>> LoadProblemsAsync(Guid sessionId, CancellationToken ct) =>
        db.SessionProblems.Include(p => p.Attempt).Where(p => p.SessionId == sessionId).OrderBy(p => p.Order).ToListAsync(ct);

    private async Task<SessionProblem> FindProblemAsync(GameSession session, Guid problemId, CancellationToken ct) =>
        await db.SessionProblems.Include(p => p.Attempt).SingleOrDefaultAsync(p => p.Id == problemId && p.SessionId == session.Id, ct)
        ?? throw new SessionException(SessionError.NotServed, Tr("Problema não encontrado nesta sessão.", "Problem not found in this session.", "Problema no encontrado en esta sesión."));

    private async Task<ProblemDto> ToDtoAsync(SessionProblem p, GameSession session, CancellationToken ct, DateTimeOffset? firstServedAt = null)
    {
        var skill = await db.Skills.Where(s => s.Id == p.SkillId).Select(s => new SkillRef(s.Slug, s.Name)).SingleAsync(ct);
        var c = p.Content;
        var timeAttack = session.Mode == SessionModes.TimeAttack;
        var hintsTotal = session.Mode == SessionModes.Placement || timeAttack ? 0 : c.Hints.Count;
        return new ProblemDto(
            p.Id, p.Order + 1, session.ProblemCount, session.Mode, c.Type, c.Prompt, c.Visual, c.Choices, c.Sequence, c.Code,
            c.Grid, c.Figure, c.AcceptsNegative, c.AcceptsDecimal,
            hintsTotal, [.. c.Hints.Take(p.HintsRevealed)], skill,
            timeAttack ? TimeAttack.SecondsLeft(firstServedAt ?? p.ServedAt, clock.Now) : null);
    }
}
