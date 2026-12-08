using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using EduGame.Api.Features.Sessions;
using EduGame.Domain.Progression;
using EduGame.Infrastructure.Seeding;
using EduGame.Problems;

namespace EduGame.Api.Features.Games;

/// <summary>
/// Exporta o catálogo de jogos (nomes, descrições, níveis, BNCC e exemplos de problemas, nos três idiomas)
/// para content/jogos/catalogo.json. O scripts/build_games.py lê esse arquivo e gera as páginas públicas
/// de cada jogo (/jogos/…, /en/games/…, /es/juegos/…).
///
/// Não usa o banco: tudo vem do <see cref="ContentCatalog"/>, do <see cref="BnccCatalog"/> e dos geradores.
/// Os exemplos usam sementes fixas, então exportar de novo sem mudar o conteúdo dá o mesmo arquivo.
///
///   dotnet run --project backend/src/EduGame.Api -- catalogo exportar content/jogos/catalogo.json
/// </summary>
public static class CatalogExport
{
    /// <summary>Quantos exemplos de desafio cada página mostra.</summary>
    public const int ExamplesPerGame = 3;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerOptions.Web)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static bool IsInvoked(string[] args) => args.Length > 0 && args[0] == "catalogo";

    public static int Run(string[] args, TextWriter output)
    {
        if (args.ElementAtOrDefault(1) != "exportar" || args.ElementAtOrDefault(2) is not { Length: > 0 } path)
        {
            output.WriteLine("Uso: dotnet EduGame.Api.dll catalogo exportar <arquivo.json>");
            return 1;
        }
        var full = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, ToJson() + "\n");
        output.WriteLine($"Catálogo exportado: {Build().Games.Count} jogos em {full}");
        return 0;
    }

    public static string ToJson() => JsonSerializer.Serialize(Build(), Json);

    public sealed record Texts(string Pt, string En, string Es)
    {
        public static Texts Of(Text t) => new(t.Pt, t.En, t.Es);
    }

    public sealed record LevelEntry(string Slug, string Icon, int Order, Texts Name);

    public sealed record SubjectEntry(string Slug, string Icon, int Order, Texts Name);

    public sealed record BnccEntry(string Code, Texts Grade, Texts Component, Texts Summary);

    public sealed record ExampleEntry(
        string Type,
        string Prompt,
        string Answer,
        string Explanation,
        string? Visual,
        string? Code,
        IReadOnlyList<string>? Choices,
        IReadOnlyList<string?>? Sequence,
        GridPuzzle? Grid,
        FractionFigure? Figure);

    public sealed record GameEntry(
        string Slug,
        string Subject,
        string Level,
        int Order,
        Texts Name,
        Texts Description,
        bool TimeAttack,
        IReadOnlyList<BnccEntry> Bncc,
        Dictionary<string, IReadOnlyList<ExampleEntry>> Examples);

    public sealed record Catalog(
        int ProblemsPerGame,
        int TimeAttackSeconds,
        IReadOnlyList<LevelEntry> Levels,
        IReadOnlyList<SubjectEntry> Subjects,
        IReadOnlyList<GameEntry> Games);

    public static Catalog Build()
    {
        var bncc = BnccCatalog.Habilidades.ToDictionary(h => h.Code);
        var levels = LevelDefinitions.All.ToDictionary(l => l.Slug);
        var games = new List<GameEntry>();

        foreach (var subject in ContentCatalog.Subjects)
        {
            var order = 0;
            foreach (var skill in subject.Skills.OrderBy(s => levels[s.Level].Order))
            {
                order++;
                var generators = ProblemFactory.Default.ForSkill(skill.Slug).OrderBy(g => g.Key, StringComparer.Ordinal).ToList();
                var curated = CuratedCatalog.ForSkill(skill.Slug).OrderBy(p => p.Difficulty).ThenBy(p => p.Slug, StringComparer.Ordinal).ToList();
                if (generators.Count == 0 && curated.Count == 0) continue; // habilidade sem problemas: não vira jogo

                var level = levels[skill.Level];
                var target = level.MinRating == 0 ? 600 : level.MinRating + 200;
                var examples = Lang.All.ToDictionary(lang => lang, lang =>
                {
                    using var _ = Lang.Use(lang);
                    return (IReadOnlyList<ExampleEntry>)[.. Examples(skill.Slug, generators, curated, target, lang)];
                });

                games.Add(new GameEntry(
                    skill.Slug,
                    subject.Slug,
                    skill.Level,
                    order,
                    Texts.Of(skill.Name),
                    Texts.Of(skill.Description),
                    TimeAttack: generators.Any(g => g.Quick),
                    [.. BnccCatalog.ForSkill(skill.Slug).Where(bncc.ContainsKey).Select(c => bncc[c])
                        .Select(h => new BnccEntry(h.Code, Texts.Of(h.Grade), Texts.Of(h.Component), Texts.Of(h.Summary)))],
                    examples));
            }
        }

        return new Catalog(
            SessionService.FreePlayProblemCount,
            TimeAttack.Seconds,
            [.. LevelDefinitions.All.Select(l => new LevelEntry(l.Slug, l.Icon, l.Order, Texts.Of(l.Label)))],
            [.. ContentCatalog.Subjects.Select(s => new SubjectEntry(s.Slug, s.Icon, s.Order, Texts.Of(s.Name)))],
            games);
    }

    /// <summary>
    /// Exemplos variados: um de cada gerador da habilidade (em rodízio), com sementes fixas e sem repetir o enunciado.
    /// Problemas curados (escritos à mão) entram pelos mais fáceis.
    /// </summary>
    private static IEnumerable<ExampleEntry> Examples(string skill, List<IProblemGenerator> generators, List<CuratedProblemDefinition> curated, int target, string lang)
    {
        if (generators.Count == 0)
        {
            foreach (var p in curated.Take(ExamplesPerGame))
                yield return Example(CuratedCatalog.Translated(p.Slug, lang) ?? p.Content);
            yield break;
        }

        var seen = new HashSet<string>();
        var count = 0;
        // Semente estável por habilidade (string.GetHashCode muda a cada execução).
        var baseSeed = skill.Aggregate(17, (h, c) => unchecked(h * 31 + c)) & 0x7fffffff;
        for (var i = 0; i < ExamplesPerGame * 8 && count < ExamplesPerGame; i++)
        {
            var generator = generators[i % generators.Count];
            var content = ProblemFactory.Default.Generate(generator.Key, target, baseSeed + i).Content;
            // O enunciado sozinho não basta ("Qual número é diferente?" muda só nas opções; o Sudoku, só na grade).
            if (!seen.Add(JsonSerializer.Serialize(Example(content), Json))) continue;
            count++;
            yield return Example(content);
        }
    }

    private static ExampleEntry Example(ProblemContent c) =>
        new(c.Type, c.Prompt, c.Answer, c.Explanation, c.Visual, c.Code, c.Choices, c.Sequence, c.Grid, c.Figure);
}
