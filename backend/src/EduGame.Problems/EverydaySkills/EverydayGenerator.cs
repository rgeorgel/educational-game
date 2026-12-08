using System.Globalization;
using EduGame.Problems.Tools;

using static EduGame.Problems.Lang;

namespace EduGame.Problems.EverydaySkills;

/// <summary>
/// Base dos geradores do tópico "Matemática do dia a dia": dinheiro, porcentagens, dados e probabilidade
/// em situações de adulto (mercado, conta do restaurante, previsão do tempo, cartão de crédito…).
/// </summary>
public abstract class EverydayGenerator : ProblemGenerator
{
    /// <summary>"R$ 12,50" em português, "$12.50" em inglês e "$12,50" em espanhol; valores inteiros sem centavos ("R$ 12").</summary>
    protected static string Money(decimal value)
    {
        var text = value == decimal.Truncate(value)
            ? Num(value)
            : value.ToString("0.00", CultureInfo.InvariantCulture).Replace('.', DecimalSeparator);
        return Tr($"R$ {text}", $"${text}", $"${text}");
    }

    /// <summary>"15%" em português e inglês, "15 %" em espanhol.</summary>
    protected static string Pct(decimal value) => Tr($"{Num(value)}%", $"{Num(value)}%", $"{Num(value)} %");

    /// <summary>Número com até 4 casas (para contas intermediárias como 0,5³ = 0,125).</summary>
    protected static string Dec(decimal value) =>
        value.ToString("0.####", CultureInfo.InvariantCulture).Replace('.', DecimalSeparator).Replace("-", "−");

    /// <summary>"a, b e c" / "a, b and c" / "a, b y c".</summary>
    protected static string JoinList(IReadOnlyList<string> items)
    {
        if (items.Count == 1) return items[0];
        var and = Tr(" e ", " and ", " y ");
        return string.Join(", ", items.Take(items.Count - 1)) + and + items[^1];
    }

    protected static string Lower(string text) => text.Length == 0 ? text : char.ToLowerInvariant(text[0]) + text[1..];

    /// <summary>Fração simplificada como texto ("2/6" → "1/3").</summary>
    protected static string Frac(int num, int den) => new Fraction(num, den).Simplify().ToString();

    /// <summary>Distratores de probabilidade: complemento, chance contra (f para n−f), 1/n e frações comuns. Todos simplificados.</summary>
    protected static IEnumerable<string> FractionDistractors(int fav, int total, params string[] extra)
    {
        var list = new List<string>();
        if (fav < total) list.Add(Frac(total - fav, total));
        if (fav < total - fav) list.Add(Frac(fav, total - fav)); // erro comum: favoráveis ÷ desfavoráveis
        if (fav > 1) list.Add(Frac(1, total));
        list.AddRange(extra);
        list.AddRange(["1/2", "1/3", "1/4", "1/6", "2/3"]);
        return list.Where(s => s.Contains('/')); // sem inteiros ("1", "3")
    }
}
