using System.Text.RegularExpressions;
using EduGame.Problems.EverydaySkills;

namespace EduGame.Problems.Tests;

/// <summary>Matemática do dia a dia: as respostas conferem com os dados mostrados ao jogador.</summary>
public partial class EverydayGeneratorTests
{
    private static IEnumerable<ProblemContent> Sample(string key, int count = 3000)
    {
        var generator = ProblemFactory.Default.Get(key);
        var rng = new Random(2026);
        for (var i = 0; i < count; i++) yield return generator.Generate(rng).Content;
    }

    private static decimal Number(string text)
    {
        Assert.True(AnswerChecker.TryParseNumber(text, out var n), $"não é número: {text}");
        return n;
    }

    [Fact]
    public void Statistics_answers_match_the_data_shown()
    {
        var checkedCount = 0;
        foreach (var c in Sample("dia.estatistica"))
        {
            if (c.Visual is null) continue; // "nota que falta": sem lista
            var values = c.Visual.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToArray();
            var sorted = values.Order().ToArray();
            var answer = Number(c.Answer);
            if (c.Prompt.EndsWith("Qual é a média?"))
                Assert.Equal((decimal)values.Sum() / values.Length, answer);
            else if (c.Prompt.EndsWith("Qual é a mediana?"))
                Assert.Equal(sorted.Length % 2 == 1 ? sorted[sorted.Length / 2] : (sorted[1] + sorted[2]) / 2m, answer);
            else if (c.Prompt.EndsWith("Qual é a moda?"))
            {
                var groups = values.GroupBy(v => v).OrderByDescending(g => g.Count()).ToArray();
                Assert.True(groups[0].Count() > groups[1].Count(), "moda precisa ser única");
                Assert.Equal(groups[0].Key, answer);
            }
            else
                Assert.Equal(sorted[^1] - sorted[0], answer);
            Assert.All(values, v => Assert.InRange(v, 5, 40));
            checkedCount++;
        }
        Assert.True(checkedCount > 2000);
    }

    [Fact]
    public void Missing_value_gives_the_requested_mean()
    {
        var checkedCount = 0;
        foreach (var c in Sample("dia.estatistica").Where(c => c.Visual is null))
        {
            var m = MissingPrompt().Match(c.Prompt);
            Assert.True(m.Success, c.Prompt);
            var sum = int.Parse(m.Groups["a"].Value) + int.Parse(m.Groups["b"].Value) + int.Parse(m.Groups["c"].Value);
            Assert.Equal(int.Parse(m.Groups["mean"].Value), (sum + Number(c.Answer)) / 4);
            checkedCount++;
        }
        Assert.True(checkedCount > 300);
    }

    [GeneratedRegex(@"fez (?<a>\d+), (?<b>\d+) e (?<c>\d+) pontos.*média (?<mean>\d+)\?$")]
    private static partial Regex MissingPrompt();

    [Fact]
    public void Chart_totals_and_differences_match_the_bars()
    {
        var checkedCount = 0;
        foreach (var c in Sample("dia.graficos"))
        {
            var rows = c.Visual!.Split('\n');
            Assert.Equal(4, rows.Length);
            var scaleMatch = ScaleText().Match(c.Prompt);
            var scale = scaleMatch.Groups["n"].Success ? int.Parse(scaleMatch.Groups["n"].Value) : 1;
            var votes = rows.Select(r => Regex.Matches(r, "🟦").Count * scale).ToArray();
            Assert.Equal(4, votes.Distinct().Count()); // sem empates: "mais votado" tem uma resposta só

            if (c.Prompt.EndsWith("Quantas pessoas votaram ao todo?"))
            {
                Assert.Equal(votes.Sum(), Number(c.Answer));
                checkedCount++;
            }
            else if (c.Type == ProblemTypes.Numero)
            {
                Assert.Contains((int)Number(c.Answer), votes.Concat(from a in votes from b in votes where a > b select a - b));
                checkedCount++;
            }
        }
        Assert.True(checkedCount > 1500);
    }

    [GeneratedRegex(@"Cada 🟦 vale (?<n>\d+) votos|Cada 🟦 é 1 voto")]
    private static partial Regex ScaleText();

    [Theory]
    [InlineData("dia.probabilidade")]
    [InlineData("dia.probabilidade-combinada")]
    public void Probability_choices_are_simplified_fractions_between_0_and_1(string key)
    {
        foreach (var c in Sample(key).Where(c => c.Type == ProblemTypes.MultiplaEscolha))
        {
            foreach (var choice in c.Choices!)
            {
                var parts = choice.Split('/');
                Assert.Equal(2, parts.Length);
                int num = int.Parse(parts[0]), den = int.Parse(parts[1]);
                Assert.InRange(num, 1, den - 1);
                Assert.Equal(1, Tools.MathTools.Gcd(num, den)); // "2/6" e "1/3" juntos confundiriam
            }
        }
    }

    [Fact]
    public void Two_dice_sums_have_the_right_probability()
    {
        foreach (var c in Sample("dia.probabilidade").Where(c => c.Visual == "🎲🎲"))
        {
            var sum = int.Parse(DiceSum().Match(c.Prompt).Groups["s"].Value);
            var ways = Enumerable.Range(1, 6).Count(a => sum - a is >= 1 and <= 6);
            Assert.Equal(new Tools.Fraction(ways, 36).Simplify().ToString(), c.Answer);
        }
    }

    [GeneratedRegex(@"a soma dar (?<s>\d+)\?$")]
    private static partial Regex DiceSum();

    [Fact]
    public void Money_shows_cents_only_when_needed()
    {
        Assert.Equal("R$ 12", MoneyProbe.Show(12m));
        Assert.Equal("R$ 12,50", MoneyProbe.Show(12.5m));
        using (Lang.Use(Lang.En)) Assert.Equal("$12.50", MoneyProbe.Show(12.5m));
        using (Lang.Use(Lang.Es)) Assert.Equal("$0,75", MoneyProbe.Show(0.75m));
    }

    [Fact]
    public void Every_generator_of_the_topic_is_registered()
    {
        var skills = ProblemFactory.Default.Generators.Where(g => g is EverydayGenerator).Select(g => g.SkillSlug).Order();
        Assert.Equal(
            ["compras-e-troco", "compras-inteligentes", "financas-pessoais", "media-mediana-moda", "porcentagem-no-dia-a-dia", "probabilidade", "probabilidade-combinada", "tabelas-e-graficos"],
            skills);
    }

    /// <summary>Acesso ao formatador de dinheiro (protegido) para teste.</summary>
    private sealed class MoneyProbe : EverydayGenerator
    {
        public override string Key => "teste";
        public override string SkillSlug => "teste";
        public override GeneratedProblem Generate(Random rng) => throw new NotSupportedException();
        public static string Show(decimal value) => Money(value);
    }
}
