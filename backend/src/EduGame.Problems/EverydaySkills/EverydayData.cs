using EduGame.Problems.Tools;

using static EduGame.Problems.Lang;

namespace EduGame.Problems.EverydaySkills;

/// <summary>Gráfico de barras (pictograma) de uma votação: ler um valor, o mais e o menos votado, diferença e total.</summary>
public sealed class ChartGenerator : EverydayGenerator
{
    public override string Key => "dia.graficos";
    public override string SkillSlug => "tabelas-e-graficos";

    private const string Bar = "🟦";

    private sealed record Option(string Emoji, Text Name)
    {
        public string Label => $"{Emoji} {Name}";
    }

    private sealed record Theme(Text Title, Option[] Options);

    private static readonly Theme[] Themes =
    [
        new(new("fruta preferida", "favorite fruit", "fruta favorita"),
        [
            new("🍎", new("Maçã", "Apple", "Manzana")),
            new("🍌", new("Banana", "Banana", "Plátano")),
            new("🍇", new("Uva", "Grapes", "Uva")),
            new("🍓", new("Morango", "Strawberry", "Fresa")),
            new("🍊", new("Laranja", "Orange", "Naranja")),
        ]),
        new(new("esporte preferido", "favorite sport", "deporte favorito"),
        [
            new("⚽", new("Futebol", "Soccer", "Fútbol")),
            new("🏀", new("Basquete", "Basketball", "Baloncesto")),
            new("🏐", new("Vôlei", "Volleyball", "Voleibol")),
            new("🎾", new("Tênis", "Tennis", "Tenis")),
            new("🏊", new("Natação", "Swimming", "Natación")),
        ]),
        new(new("transporte preferido", "favorite way to get around", "transporte favorito"),
        [
            new("🚌", new("Ônibus", "Bus", "Autobús")),
            new("🚗", new("Carro", "Car", "Coche")),
            new("🚲", new("Bicicleta", "Bike", "Bicicleta")),
            new("🚶", new("A pé", "Walking", "A pie")),
            new("🚆", new("Trem", "Train", "Tren")),
        ]),
    ];

    private static string Votes(int n) => n == 1 ? Tr("1 voto", "1 vote", "1 voto") : Tr($"{n} votos", $"{n} votes", $"{n} votos");

    public override GeneratedProblem Generate(Random rng)
    {
        var theme = Pick(rng, Themes);
        var options = theme.Options.OrderBy(_ => rng.Next()).Take(4).ToArray();
        var squares = Enumerable.Range(1, 8).OrderBy(_ => rng.Next()).Take(4).ToArray(); // sem empates
        var roll = rng.Next(20);
        var scale = roll < 10 ? 1 : roll < 15 ? 2 : roll < 18 ? 5 : 10;
        var votes = squares.Select(s => s * scale).ToArray();
        var bonus = scale switch { 1 => 0, 2 => 200, _ => 300 };

        var visual = string.Join("\n", options.Select((o, i) => $"{o.Emoji} {Repeat(Bar, squares[i])}"));
        var intro = Tr($"Votação: {theme.Title}.", $"Poll: {theme.Title}.", $"Votación: {theme.Title}.")
            + " " + (scale == 1
                ? Tr($"Cada {Bar} é 1 voto.", $"Each {Bar} is 1 vote.", $"Cada {Bar} es 1 voto.")
                : Tr($"Cada {Bar} vale {scale} votos.", $"Each {Bar} is worth {scale} votes.", $"Cada {Bar} vale {scale} votos."));
        string Value(int i) => scale == 1 ? $"{squares[i]} {Bar}" : $"{squares[i]} × {scale} = {votes[i]}";
        var countHint = scale == 1
            ? Tr($"Conte os {Bar} de cada linha.", $"Count the {Bar} in each row.", $"Cuenta los {Bar} de cada fila.")
            : Tr($"Conte os {Bar} e multiplique por {scale}.", $"Count the {Bar} and multiply by {scale}.", $"Cuenta los {Bar} y multiplica por {scale}.");

        switch (rng.Next(4))
        {
            case 0:
            {
                var i = rng.Next(4);
                var content = Numeric(
                    intro + " " + Tr($"Quantos votos teve {options[i].Label}?", $"How many votes did {options[i].Label} get?", $"¿Cuántos votos tuvo {options[i].Label}?"),
                    votes[i], [countHint], $"{options[i].Label}: {Value(i)} → {Votes(votes[i])}");
                return new(content with { Visual = visual }, 250 + bonus);
            }
            case 1:
            {
                var most = rng.Next(2) == 0;
                var target = most ? Array.IndexOf(squares, squares.Max()) : Array.IndexOf(squares, squares.Min());
                var content = MultipleChoice(rng,
                    intro + " " + (most
                        ? Tr("Qual opção teve mais votos?", "Which option got the most votes?", "¿Qué opción tuvo más votos?")
                        : Tr("Qual opção teve menos votos?", "Which option got the fewest votes?", "¿Qué opción tuvo menos votos?")),
                    options[target].Label, options.Where((_, k) => k != target).Select(o => o.Label),
                    [most
                        ? Tr("Procure a barra mais comprida.", "Look for the longest bar.", "Busca la barra más larga.")
                        : Tr("Procure a barra mais curta.", "Look for the shortest bar.", "Busca la barra más corta.")],
                    $"{options[target].Label}: {Votes(votes[target])}");
                return new(content with { Visual = visual }, most ? 300 : 350);
            }
            case 2:
            {
                int a = rng.Next(4), b = (a + 1 + rng.Next(3)) % 4;
                if (votes[a] < votes[b]) (a, b) = (b, a);
                var content = Numeric(
                    intro + " " + Tr($"Quantos votos {options[a].Label} teve a mais que {options[b].Label}?",
                                     $"How many more votes did {options[a].Label} get than {options[b].Label}?",
                                     $"¿Cuántos votos más tuvo {options[a].Label} que {options[b].Label}?"),
                    votes[a] - votes[b],
                    [countHint, Tr("Depois faça a subtração.", "Then subtract.", "Luego resta.")],
                    $"{options[a].Label}: {votes[a]}; {options[b].Label}: {votes[b]}; {votes[a]} − {votes[b]} = {votes[a] - votes[b]}");
                return new(content with { Visual = visual }, 500 + bonus);
            }
            default:
            {
                var total = votes.Sum();
                var content = Numeric(
                    intro + " " + Tr("Quantas pessoas votaram ao todo?", "How many people voted in total?", "¿Cuántas personas votaron en total?"),
                    total,
                    [countHint, Tr("Depois some as quatro opções.", "Then add up the four options.", "Luego suma las cuatro opciones.")],
                    $"{string.Join(" + ", votes)} = {total}");
                return new(content with { Visual = visual }, 600 + bonus);
            }
        }
    }
}

/// <summary>Média, mediana, moda e amplitude de pequenos conjuntos de dados do dia a dia.</summary>
public sealed class StatisticsGenerator : EverydayGenerator
{
    public override string Key => "dia.estatistica";
    public override string SkillSlug => "media-mediana-moda";
    public override string Level => "medio";

    private static readonly Text[] Contexts =
    [
        new("minutos no trânsito em cada dia", "minutes in traffic each day", "minutos en el tráfico cada día"),
        new("temperatura máxima de cada dia, em °C", "high temperature each day, in °C", "temperatura máxima de cada día, en °C"),
        new("pontos de um time em cada partida", "points a team scored in each game", "puntos de un equipo en cada partido"),
        new("pessoas na fila do caixa a cada hora", "people in line at the checkout each hour", "personas en la fila de la caja cada hora"),
    ];

    public override GeneratedProblem Generate(Random rng)
    {
        var context = Pick(rng, Contexts);
        var intro = Tr($"Dados: {context}.", $"Data: {context}.", $"Datos: {context}.");
        return rng.Next(5) switch
        {
            0 => Mean(rng, intro),
            1 => Median(rng, intro),
            2 => Mode(rng, intro),
            3 => Range(rng, intro),
            _ => Missing(rng),
        };
    }

    private static string Show(IEnumerable<int> values) => string.Join("   ", values);

    private static int[] Distinct(Random rng, int count) => [.. Enumerable.Range(5, 36).OrderBy(_ => rng.Next()).Take(count)];

    private static GeneratedProblem Mean(Random rng, string intro)
    {
        var n = Between(rng, 3, 5);
        var mean = Between(rng, 10, 30);
        int[] values;
        do
        {
            values = new int[n];
            for (var k = 0; k < n - 1; k++) values[k] = Between(rng, Math.Max(5, mean - 8), mean + 8);
            values[^1] = n * mean - values.Take(n - 1).Sum();
        } while (values[^1] is < 5 or > 40);
        var sum = values.Sum();
        var content = Numeric(
            intro + " " + Tr("Qual é a média?", "What is the mean (average)?", "¿Cuál es la media?"),
            mean,
            [
                Tr("Some todos os valores e divida pela quantidade de valores.", "Add up all the values and divide by how many there are.", "Suma todos los valores y divide entre la cantidad de valores."),
                Tr($"A soma é {sum}.", $"The sum is {sum}.", $"La suma es {sum}."),
            ],
            $"{string.Join(" + ", values)} = {sum}; {sum} ÷ {n} = {mean}", decimals: true) with { Visual = Show(values) };
        return new(content, 1000 + (n - 3) * 100);
    }

    private static GeneratedProblem Median(Random rng, string intro)
    {
        var odd = rng.Next(2) == 0;
        var values = Distinct(rng, odd ? 5 : 4);
        var sorted = values.Order().ToArray();
        var median = odd ? sorted[2] : (sorted[1] + sorted[2]) / 2m;
        var content = Numeric(
            intro + " " + Tr("Qual é a mediana?", "What is the median?", "¿Cuál es la mediana?"),
            median,
            [
                Tr("Coloque os valores em ordem.", "Put the values in order.", "Ordena los valores."),
                odd
                    ? Tr("A mediana é o valor do meio.", "The median is the middle value.", "La mediana es el valor del medio.")
                    : Tr("Com 4 valores, a mediana é a média dos dois do meio.", "With 4 values, the median is the average of the two middle ones.", "Con 4 valores, la mediana es la media de los dos del medio."),
            ],
            Tr("Em ordem: ", "In order: ", "En orden: ") + string.Join(", ", sorted)
                + (odd ? $" → {median}" : $" → ({sorted[1]} + {sorted[2]}) ÷ 2 = {Num(median)}"),
            decimals: true) with { Visual = Show(values) };
        return new(content, odd ? 1150 : 1350);
    }

    private static GeneratedProblem Mode(Random rng, string intro)
    {
        var n = Between(rng, 5, 7);
        var reps = Between(rng, 2, 3);
        var mode = Between(rng, 5, 40);
        var others = Enumerable.Range(5, 36).Where(v => v != mode).OrderBy(_ => rng.Next()).Take(n - reps);
        var values = others.Concat(Enumerable.Repeat(mode, reps)).OrderBy(_ => rng.Next()).ToArray();
        var content = Numeric(
            intro + " " + Tr("Qual é a moda?", "What is the mode?", "¿Cuál es la moda?"),
            mode,
            [Tr("A moda é o valor que mais aparece.", "The mode is the value that appears most often.", "La moda es el valor que más se repite.")],
            Tr($"{mode} aparece {reps} vezes; os outros, 1 vez.", $"{mode} appears {reps} times; the others, once.", $"{mode} aparece {reps} veces; los demás, 1 vez."),
            decimals: true) with { Visual = Show(values) };
        return new(content, 1050);
    }

    private static GeneratedProblem Range(Random rng, string intro)
    {
        var values = Distinct(rng, 5);
        int max = values.Max(), min = values.Min();
        var content = Numeric(
            intro + " " + Tr("Qual é a amplitude (o maior valor menos o menor)?", "What is the range (largest value minus smallest)?", "¿Cuál es el rango (el mayor valor menos el menor)?"),
            max - min,
            [Tr("Ache o maior e o menor valor.", "Find the largest and the smallest value.", "Encuentra el mayor y el menor valor.")],
            $"{max} − {min} = {max - min}", decimals: true) with { Visual = Show(values) };
        return new(content, 1000);
    }

    private static GeneratedProblem Missing(Random rng)
    {
        var mean = Between(rng, 12, 30);
        int[] first;
        int last;
        do
        {
            first = [Between(rng, Math.Max(5, mean - 8), mean + 8), Between(rng, Math.Max(5, mean - 8), mean + 8), Between(rng, Math.Max(5, mean - 8), mean + 8)];
            last = 4 * mean - first.Sum();
        } while (last is < 5 or > 40);
        var sum = first.Sum();
        var content = Numeric(
            Tr($"Um time fez {first[0]}, {first[1]} e {first[2]} pontos nas 3 primeiras partidas. Quantos pontos precisa fazer na 4ª partida para ficar com média {mean}?",
               $"A team scored {first[0]}, {first[1]} and {first[2]} points in its first 3 games. How many points does it need in the 4th game to average {mean}?",
               $"Un equipo hizo {first[0]}, {first[1]} y {first[2]} puntos en los 3 primeros partidos. ¿Cuántos puntos necesita en el 4.º partido para tener una media de {mean}?"),
            last,
            [
                Tr($"Para ter média {mean} em 4 partidas, o total precisa ser 4 × {mean} = {4 * mean}.", $"To average {mean} over 4 games, the total must be 4 × {mean} = {4 * mean}.", $"Para tener una media de {mean} en 4 partidos, el total debe ser 4 × {mean} = {4 * mean}."),
                Tr($"Até agora: {first[0]} + {first[1]} + {first[2]} = {sum}.", $"So far: {first[0]} + {first[1]} + {first[2]} = {sum}.", $"Hasta ahora: {first[0]} + {first[1]} + {first[2]} = {sum}."),
            ],
            $"4 × {mean} = {4 * mean}; {4 * mean} − {sum} = {last}", decimals: true);
        return new(content, 1450);
    }
}

/// <summary>Probabilidade simples: dado, bolas num saco, rifa, previsão do tempo, soma de dois dados e duas moedas.</summary>
public sealed class ProbabilityGenerator : EverydayGenerator
{
    public override string Key => "dia.probabilidade";
    public override string SkillSlug => "probabilidade";
    public override string Level => "avancado";

    private static readonly (Text Event, int Favorable)[] DieEvents =
    [
        (new("sair 6", "rolling a 6", "que salga 6"), 1),
        (new("sair um número par", "rolling an even number", "que salga un número par"), 3),
        (new("sair um número maior que 4", "rolling a number greater than 4", "que salga un número mayor que 4"), 2),
        (new("sair um número menor que 3", "rolling a number less than 3", "que salga un número menor que 3"), 2),
        (new("sair um múltiplo de 3", "rolling a multiple of 3", "que salga un múltiplo de 3"), 2),
        (new("sair um número maior que 2", "rolling a number greater than 2", "que salga un número mayor que 2"), 4),
        (new("sair um número primo (2, 3 ou 5)", "rolling a prime number (2, 3 or 5)", "que salga un número primo (2, 3 o 5)"), 3),
    ];

    private static readonly (string Emoji, Text Name)[] Colors =
    [
        ("🔴", new("vermelha", "red", "roja")),
        ("🔵", new("azul", "blue", "azul")),
        ("🟢", new("verde", "green", "verde")),
    ];

    public override GeneratedProblem Generate(Random rng) => rng.Next(6) switch
    {
        0 => Die(rng),
        1 => Bag(rng),
        2 => Raffle(rng),
        3 => Complement(rng),
        4 => TwoDice(rng),
        _ => TwoCoins(rng),
    };

    private static GeneratedProblem Die(Random rng)
    {
        var index = rng.Next(DieEvents.Length);
        var (ev, fav) = DieEvents[index];
        var answer = Frac(fav, 6);
        var content = MultipleChoice(rng,
            Tr($"Jogando um dado comum (de 1 a 6), qual é a probabilidade de {ev}?",
               $"Rolling a regular die (1 to 6), what is the probability of {ev}?",
               $"Al lanzar un dado común (del 1 al 6), ¿cuál es la probabilidad de {ev}?"),
            answer, FractionDistractors(fav, 6, "1/6", "5/6"),
            [
                Tr("Conte os resultados que servem e divida por 6.", "Count the outcomes that work and divide by 6.", "Cuenta los resultados que sirven y divide entre 6."),
                Tr($"São {fav} resultados em 6.", $"That's {fav} outcomes out of 6.", $"Son {fav} resultados de 6."),
            ],
            fav == 1 || answer == $"{fav}/6" ? $"{fav}/6" : $"{fav}/6 = {answer}") with { Visual = "🎲" };
        return new(content, 1450 + (fav > 1 ? 50 : 0) + (index == DieEvents.Length - 1 ? 100 : 0));
    }

    private static GeneratedProblem Bag(Random rng)
    {
        int[] counts = [Between(rng, 1, 6), Between(rng, 1, 6), Between(rng, 0, 4)];
        var target = rng.Next(3);
        if (counts[target] == 0) target = 0;
        var total = counts.Sum();
        var fav = counts[target];
        var (emoji, name) = Colors[target];
        var answer = Frac(fav, total);
        var visual = string.Concat(Colors.Select((c, i) => Repeat(c.Emoji, counts[i])));
        var content = MultipleChoice(rng,
            Tr($"Você tira uma bola do saco sem olhar. Qual é a probabilidade de ela ser {name}?",
               $"You draw one ball from the bag without looking. What is the probability that it is {name}?",
               $"Sacas una bola de la bolsa sin mirar. ¿Cuál es la probabilidad de que sea {name}?"),
            answer, FractionDistractors(fav, total),
            [
                Tr($"Há {total} bolas no total.", $"There are {total} balls in all.", $"Hay {total} bolas en total."),
                Tr($"Conte as bolas {emoji}: são {fav}.", $"Count the {emoji} balls: there are {fav}.", $"Cuenta las bolas {emoji}: son {fav}."),
            ],
            Tr($"{fav} bolas {emoji} em {total}: ", $"{fav} {emoji} balls out of {total}: ", $"{fav} bolas {emoji} de {total}: ")
                + (answer == $"{fav}/{total}" ? answer : $"{fav}/{total} = {answer}")) with { Visual = visual };
        return new(content, 1550 + total * 8);
    }

    private static GeneratedProblem Raffle(Random rng)
    {
        var tickets = Pick(rng, [20, 25, 40, 50, 100, 200]);
        var bought = Between(rng, 1, 10);
        var pct = bought * 100m / tickets;
        var content = Numeric(
            Tr($"Numa rifa com {tickets} números, você comprou {bought}. Qual é a sua chance de ganhar, em %?",
               $"In a raffle with {tickets} tickets, you bought {bought}. What is your chance of winning, as a percentage?",
               $"En una rifa con {tickets} números, compraste {bought}. ¿Qué probabilidad tienes de ganar, en %?"),
            pct,
            [
                Tr($"A chance é {bought} em {tickets}.", $"The chance is {bought} in {tickets}.", $"La probabilidad es {bought} de {tickets}."),
                Tr("Para passar para porcentagem, multiplique por 100.", "To turn it into a percentage, multiply by 100.", "Para pasarla a porcentaje, multiplica por 100."),
            ],
            $"{bought} ÷ {tickets} = {Dec(bought / (decimal)tickets)} = {Pct(pct)}", decimals: true);
        return new(content, 1600);
    }

    private static GeneratedProblem Complement(Random rng)
    {
        var p = 5 * Between(rng, 2, 18);
        var content = Numeric(
            Tr($"A previsão do tempo diz que a chance de chover amanhã é de {p}%. Qual é a chance de não chover, em %?",
               $"The forecast says there is a {p}% chance of rain tomorrow. What is the chance that it does not rain, as a percentage?",
               $"El pronóstico dice que la probabilidad de lluvia mañana es del {p} %. ¿Cuál es la probabilidad de que no llueva, en %?"),
            100 - p,
            [Tr("Chover e não chover juntos somam 100%.", "Rain and no rain together add up to 100%.", "Que llueva y que no llueva suman juntos el 100 %.")],
            $"100 − {p} = {Pct(100 - p)}", decimals: true);
        return new(content, 1450);
    }

    private static GeneratedProblem TwoDice(Random rng)
    {
        var sum = Between(rng, 2, 12);
        var pairs = Enumerable.Range(1, 6).Where(a => sum - a is >= 1 and <= 6).Select(a => $"{a}+{sum - a}").ToList();
        var fav = pairs.Count;
        var answer = Frac(fav, 36);
        var content = MultipleChoice(rng,
            Tr($"Jogando dois dados, qual é a probabilidade de a soma dar {sum}?",
               $"Rolling two dice, what is the probability that the sum is {sum}?",
               $"Al lanzar dos dados, ¿cuál es la probabilidad de que la suma sea {sum}?"),
            answer, ["1/11", Frac(fav + 1, 36), "1/36", "1/6", "1/12"],
            [
                Tr("Com dois dados há 6 × 6 = 36 resultados, todos com a mesma chance.", "With two dice there are 6 × 6 = 36 outcomes, all equally likely.", "Con dos dados hay 6 × 6 = 36 resultados, todos igual de probables."),
                Tr($"Liste os pares (1º dado + 2º dado) que somam {sum}.", $"List the pairs (1st die + 2nd die) that add up to {sum}.", $"Haz la lista de los pares (1.er dado + 2.º dado) que suman {sum}."),
            ],
            $"{string.Join(", ", pairs)} → {fav}/36" + (answer == $"{fav}/36" ? "" : $" = {answer}")) with { Visual = "🎲🎲" };
        return new(content, sum is 2 or 7 or 12 ? 1850 : 1900);
    }

    private static GeneratedProblem TwoCoins(Random rng)
    {
        var kind = rng.Next(3);
        var (ev, answer, difficulty) = kind switch
        {
            0 => (new Text("duas caras", "two heads", "dos caras"), "1/4", 1700),
            1 => (new Text("uma cara e uma coroa", "one head and one tail", "una cara y una cruz"), "1/2", 1800),
            _ => (new Text("pelo menos uma cara", "at least one head", "al menos una cara"), "3/4", 1850),
        };
        var count = kind switch { 0 => 1, 1 => 2, _ => 3 };
        var content = MultipleChoice(rng,
            Tr($"Jogando duas moedas, qual é a probabilidade de sair {ev}?",
               $"Tossing two coins, what is the probability of getting {ev}?",
               $"Al lanzar dos monedas, ¿cuál es la probabilidad de obtener {ev}?"),
            answer, ["1/4", "1/2", "3/4", "1/3", "2/3"],
            [Tr("Os resultados possíveis são: cara-cara, cara-coroa, coroa-cara e coroa-coroa.", "The possible outcomes are: heads-heads, heads-tails, tails-heads and tails-tails.", "Los resultados posibles son: cara-cara, cara-cruz, cruz-cara y cruz-cruz.")],
            Tr($"{count} de 4 resultados: {answer}", $"{count} of 4 outcomes: {answer}", $"{count} de 4 resultados: {answer}")) with { Visual = "🪙🪙" };
        return new(content, difficulty);
    }
}

/// <summary>Probabilidade combinada: eventos independentes, "pelo menos um", sem reposição e valor esperado.</summary>
public sealed class CombinedProbabilityGenerator : EverydayGenerator
{
    public override string Key => "dia.probabilidade-combinada";
    public override string SkillSlug => "probabilidade-combinada";
    public override string Level => "expert";

    private static readonly int[] Chances = [10, 20, 30, 40, 50, 60, 70, 80];

    /// <summary>(chance de acertar em %, tentativas).</summary>
    private static readonly (int P, int N)[] AtLeastOnce = [(50, 2), (50, 3), (20, 2), (10, 2), (30, 2), (40, 2), (50, 4)];

    public override GeneratedProblem Generate(Random rng) => rng.Next(6) switch
    {
        0 => Weekend(rng, both: true),
        1 => Weekend(rng, both: false),
        2 => AtLeastOne(rng),
        3 => NoReplacement(rng),
        4 => Raffle(rng),
        _ => DieTwice(rng),
    };

    private static GeneratedProblem Weekend(Random rng, bool both)
    {
        int a = Pick(rng, Chances), b = Pick(rng, Chances);
        var intro = Tr($"A chance de chover no sábado é de {a}% e no domingo é de {b}%, e um dia não depende do outro.",
                       $"There is a {a}% chance of rain on Saturday and a {b}% chance on Sunday, and one day doesn't affect the other.",
                       $"La probabilidad de lluvia el sábado es del {a} % y el domingo del {b} %, y un día no depende del otro.");
        if (both)
        {
            var answer = a * b / 100m;
            return new(Numeric(
                intro + " " + Tr("Qual é a chance de chover nos dois dias, em %?", "What is the chance it rains on both days, as a percentage?", "¿Cuál es la probabilidad de que llueva los dos días, en %?"),
                answer,
                [
                    Tr("Eventos independentes: multiplique as probabilidades.", "Independent events: multiply the probabilities.", "Eventos independientes: multiplica las probabilidades."),
                    $"{Num(a / 100m)} × {Num(b / 100m)} = ?",
                ],
                $"{Num(a / 100m)} × {Num(b / 100m)} = {Dec(answer / 100)} = {Pct(answer)}", decimals: true), 2050);
        }
        int na = 100 - a, nb = 100 - b;
        var none = na * nb / 100m;
        return new(Numeric(
            intro + " " + Tr("Qual é a chance de não chover em nenhum dos dois dias, em %?", "What is the chance it rains on neither day, as a percentage?", "¿Cuál es la probabilidad de que no llueva ninguno de los dos días, en %?"),
            none,
            [
                Tr($"Chance de não chover no sábado: {na}%; no domingo: {nb}%.", $"Chance of no rain on Saturday: {na}%; on Sunday: {nb}%.", $"Probabilidad de que no llueva el sábado: {na} %; el domingo: {nb} %."),
                Tr("Depois multiplique as duas chances.", "Then multiply the two chances.", "Luego multiplica las dos probabilidades."),
            ],
            $"{Num(na / 100m)} × {Num(nb / 100m)} = {Dec(none / 100)} = {Pct(none)}", decimals: true), 2200);
    }

    private static GeneratedProblem AtLeastOne(Random rng)
    {
        var (p, n) = Pick(rng, AtLeastOnce);
        var miss = (100 - p) / 100m;
        var missAll = 1m;
        for (var k = 0; k < n; k++) missAll *= miss;
        var answer = (1 - missAll) * 100;
        var content = Numeric(
            Tr($"Num jogo, a chance de acertar cada arremesso é de {p}%, e um arremesso não influencia o outro. Arremessando {n} vezes, qual é a chance de acertar pelo menos um, em %?",
               $"In a game, each shot has a {p}% chance of going in, and shots don't affect each other. Taking {n} shots, what is the chance of making at least one, as a percentage?",
               $"En un juego, la probabilidad de acertar cada tiro es del {p} %, y un tiro no influye en el otro. Tirando {n} veces, ¿cuál es la probabilidad de acertar al menos uno, en %?"),
            answer,
            [
                Tr("Calcule a chance de errar todos e tire de 100%.", "Work out the chance of missing them all and subtract it from 100%.", "Calcula la probabilidad de fallarlos todos y réstala del 100 %."),
                Tr($"Errar um arremesso: {Num(miss)}. Errar os {n}: {Num(miss)}{MathTools.Superscript(n)}.", $"Missing one shot: {Num(miss)}. Missing all {n}: {Num(miss)}{MathTools.Superscript(n)}.", $"Fallar un tiro: {Num(miss)}. Fallar los {n}: {Num(miss)}{MathTools.Superscript(n)}."),
            ],
            $"{Num(miss)}{MathTools.Superscript(n)} = {Dec(missAll)}; 1 − {Dec(missAll)} = {Dec(1 - missAll)} = {Pct(answer)}", decimals: true);
        return new(content, 2250 + (n - 2) * 100);
    }

    private static GeneratedProblem NoReplacement(Random rng)
    {
        int red = Between(rng, 2, 5), blue = Between(rng, 2, 5), total = red + blue;
        var answer = Frac(red * (red - 1), total * (total - 1));
        var content = MultipleChoice(rng,
            Tr("Você tira 2 bolas do saco, uma depois da outra, sem devolver. Qual é a probabilidade de as duas serem vermelhas?",
               "You draw 2 balls from the bag, one after the other, without putting them back. What is the probability that both are red?",
               "Sacas 2 bolas de la bolsa, una tras otra, sin devolverlas. ¿Cuál es la probabilidad de que las dos sean rojas?"),
            answer,
            [Frac(red * red, total * total), Frac(red, total), Frac(red - 1, total - 1), Frac(red * (red - 1), total * total), "1/2", "1/4"],
            [
                Tr($"1ª bola vermelha: {red}/{total}.", $"1st ball red: {red}/{total}.", $"1.ª bola roja: {red}/{total}."),
                Tr($"Sem devolver, sobram {red - 1} vermelhas em {total - 1} bolas.", $"Without putting it back, {red - 1} red balls are left out of {total - 1}.", $"Sin devolverla, quedan {red - 1} rojas de {total - 1} bolas."),
            ],
            $"{red}/{total} × {red - 1}/{total - 1} = {red * (red - 1)}/{total * (total - 1)} = {answer}")
            with { Visual = Repeat("🔴", red) + Repeat("🔵", blue) };
        return new(content, 2350 + (total >= 8 ? 100 : 0));
    }

    private static GeneratedProblem Raffle(Random rng)
    {
        var tickets = Pick(rng, [100, 200, 500, 1000]);
        var each = Pick(rng, [1, 2, 3, 5]);
        var prize = tickets * each;
        var price = each + Pick(rng, [1, 2, 3, 5]);
        var result = each - price;
        var content = Numeric(
            Tr($"Numa rifa de {tickets} números, cada número custa {Money(price)} e o prêmio é de {Money(prize)}. Em média, quanto você ganha ou perde por número comprado? (Use − para perda.)",
               $"In a raffle with {tickets} tickets, each ticket costs {Money(price)} and the prize is {Money(prize)}. On average, how much do you win or lose per ticket? (Use − for a loss.)",
               $"En una rifa de {tickets} números, cada número cuesta {Money(price)} y el premio es de {Money(prize)}. En promedio, ¿cuánto ganas o pierdes por número? (Usa − para una pérdida.)"),
            result,
            [
                Tr($"Em média, cada número \"vale\" {prize} ÷ {tickets} = {each}.", $"On average, each ticket is \"worth\" {prize} ÷ {tickets} = {each}.", $"En promedio, cada número \"vale\" {prize} ÷ {tickets} = {each}."),
                Tr($"Agora tire o preço do número: {each} − {price}.", $"Now subtract the ticket price: {each} − {price}.", $"Ahora resta el precio del número: {each} − {price}."),
            ],
            $"{prize} ÷ {tickets} − {price} = {each} − {price} = {Num(result)}", negatives: true, decimals: true);
        return new(content, 2300);
    }

    private static GeneratedProblem DieTwice(Random rng)
    {
        var kind = rng.Next(3);
        var (ev, answer, explanation, difficulty) = kind switch
        {
            0 => (new Text("sair 6 nas duas vezes", "getting a 6 both times", "que salga 6 las dos veces"), "1/36", "1/6 × 1/6 = 1/36", 2100),
            1 => (new Text("não sair nenhum 6", "getting no 6 at all", "que no salga ningún 6"), "25/36", "5/6 × 5/6 = 25/36", 2250),
            _ => (new Text("sair pelo menos um 6", "getting at least one 6", "que salga al menos un 6"), "11/36", "1 − 5/6 × 5/6 = 1 − 25/36 = 11/36", 2400),
        };
        var content = MultipleChoice(rng,
            Tr($"Jogando um dado duas vezes, qual é a probabilidade de {ev}?",
               $"Rolling a die twice, what is the probability of {ev}?",
               $"Al lanzar un dado dos veces, ¿cuál es la probabilidad de {ev}?"),
            answer, ["1/36", "11/36", "25/36", "1/3", "1/6", "1/12"],
            [
                Tr("São 6 × 6 = 36 resultados, todos com a mesma chance.", "There are 6 × 6 = 36 outcomes, all equally likely.", "Hay 6 × 6 = 36 resultados, todos igual de probables."),
                Tr("Num lançamento, a chance de não sair 6 é 5/6.", "On one roll, the chance of not getting a 6 is 5/6.", "En un lanzamiento, la probabilidad de que no salga 6 es 5/6."),
            ],
            explanation) with { Visual = "🎲🎲" };
        return new(content, difficulty);
    }
}
