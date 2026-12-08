namespace EduGame.Domain.Sessions;

/// <summary>
/// Desafio entre amigos: quem cria escolhe um jogo e recebe um link. Todo mundo que abre o link
/// responde aos mesmos problemas (mesmo gerador, semente e dificuldade), e o placar compara os resultados.
/// </summary>
public class Duel
{
    /// <summary>Problemas de um desafio (o mesmo que uma partida de jogo livre).</summary>
    public const int ProblemCount = 8;

    /// <summary>Quantas pessoas podem jogar o mesmo desafio (contando quem criou).</summary>
    public const int MaxPlayers = 30;

    /// <summary>Por quanto tempo o link aceita gente nova. O placar continua visível depois.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>Código curto do link (ex.: /jogar#/desafio/K7M2QX9P).</summary>
    public required string Code { get; set; }

    public Guid CreatorProfileId { get; set; }
    public int SubjectId { get; set; }
    public int SkillId { get; set; }

    /// <summary>A receita de cada problema, na ordem. O conteúdo é gerado de novo no idioma de cada jogador.</summary>
    public List<DuelProblem> Problems { get; set; } = [];

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset ExpiresAt { get; set; }

    public bool IsOpen(DateTimeOffset now) => now < ExpiresAt;
}

/// <summary>
/// Receita de um problema do desafio. <paramref name="Target"/> é a dificuldade pedida ao gerador
/// (já sem a calibração), para que a mesma receita produza sempre o mesmo problema.
/// Nos problemas curados, <paramref name="Seed"/> é o id do problema.
/// </summary>
public sealed record DuelProblem(string GeneratorKey, int Seed, int Target);

/// <summary>Resultado de um jogador no desafio, para montar o placar.</summary>
public sealed record DuelScore(Guid ProfileId, bool Finished, int Correct, int HintsUsed, int TimeMs, DateTimeOffset StartedAt);

public static class DuelRanking
{
    /// <summary>
    /// Ordem do placar: quem terminou vem antes; depois mais acertos, menos dicas e menos tempo.
    /// Quem ainda está jogando fica no fim, na ordem em que começou.
    /// </summary>
    public static IReadOnlyList<DuelScore> Order(IEnumerable<DuelScore> scores) =>
        [.. scores
            .OrderByDescending(s => s.Finished)
            .ThenByDescending(s => s.Finished ? s.Correct : 0)
            .ThenBy(s => s.Finished ? s.HintsUsed : 0)
            .ThenBy(s => s.Finished ? s.TimeMs : 0)
            .ThenBy(s => s.StartedAt)];

    /// <summary>Posição de cada jogador que terminou (empate total divide a posição); quem não terminou fica sem posição.</summary>
    public static IReadOnlyList<int?> Ranks(IReadOnlyList<DuelScore> ordered)
    {
        var ranks = new List<int?>(ordered.Count);
        for (var i = 0; i < ordered.Count; i++)
        {
            var s = ordered[i];
            if (!s.Finished) { ranks.Add(null); continue; }
            var prev = i > 0 ? ordered[i - 1] : null;
            var tie = prev is { Finished: true } && prev.Correct == s.Correct && prev.HintsUsed == s.HintsUsed && prev.TimeMs == s.TimeMs;
            ranks.Add(tie ? ranks[i - 1] : i + 1);
        }
        return ranks;
    }
}
