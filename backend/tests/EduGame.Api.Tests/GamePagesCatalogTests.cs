using System.Text.Json;
using EduGame.Api.Features.Games;
using EduGame.Infrastructure.Seeding;

namespace EduGame.Api.Tests;

/// <summary>
/// As páginas públicas dos jogos (/jogos/…) são geradas a partir de content/jogos/catalogo.json.
/// Estes testes avisam quando o currículo mudou e o catálogo precisa ser exportado de novo.
/// </summary>
public class GamePagesCatalogTests
{
    private const string Reexport =
        "Exporte o catálogo de novo e gere as páginas: dotnet run --project backend/src/EduGame.Api -- catalogo exportar \"$PWD/content/jogos/catalogo.json\" && python3 scripts/build_games.py";

    [Fact]
    public void Export_is_deterministic()
    {
        Assert.Equal(CatalogExport.ToJson(), CatalogExport.ToJson());
    }

    [Fact]
    public void Every_game_has_examples_with_answers_in_every_language()
    {
        var catalog = CatalogExport.Build();
        Assert.Equal(ContentCatalog.Subjects.Sum(s => s.Skills.Count), catalog.Games.Count);
        Assert.All(catalog.Games, game =>
        {
            Assert.Equal(["en", "es", "pt"], game.Examples.Keys.Order());
            Assert.All(game.Examples.Values, examples =>
            {
                Assert.InRange(examples.Count, 1, CatalogExport.ExamplesPerGame);
                Assert.All(examples, e =>
                {
                    Assert.False(string.IsNullOrWhiteSpace(e.Prompt), game.Slug);
                    Assert.False(string.IsNullOrWhiteSpace(e.Answer), game.Slug);
                });
            });
        });
    }

    [Fact]
    public void Committed_catalog_matches_the_curriculum()
    {
        var file = FindRepoFile("content/jogos/catalogo.json");
        using var committed = JsonDocument.Parse(File.ReadAllText(file));
        using var current = JsonDocument.Parse(CatalogExport.ToJson());

        // Compara o que aparece nos títulos, endereços e textos das páginas (os exemplos podem variar com os geradores).
        static string Summary(JsonDocument doc) => string.Join("\n", doc.RootElement.GetProperty("games").EnumerateArray().Select(g =>
            string.Join("|",
                g.GetProperty("slug").GetString(),
                g.GetProperty("subject").GetString(),
                g.GetProperty("level").GetString(),
                g.GetProperty("name").GetRawText(),
                g.GetProperty("description").GetRawText(),
                g.GetProperty("timeAttack").GetBoolean(),
                string.Join(",", g.GetProperty("bncc").EnumerateArray().Select(b => b.GetProperty("code").GetString())))));

        Assert.True(Summary(committed) == Summary(current), Reexport);
    }

    private static string FindRepoFile(string relative)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, relative);
            if (File.Exists(candidate)) return candidate;
        }
        throw new FileNotFoundException($"{relative} não encontrado. {Reexport}");
    }
}
