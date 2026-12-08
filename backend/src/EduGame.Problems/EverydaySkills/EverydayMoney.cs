using static EduGame.Problems.Lang;

namespace EduGame.Problems.EverydaySkills;

/// <summary>Compras do dia a dia: total, quantidade × preço, troco, "leve 3, pague 2" e se o dinheiro dá.</summary>
public sealed class ShoppingGenerator : EverydayGenerator
{
    public override string Key => "dia.compras";
    public override string SkillSlug => "compras-e-troco";

    private sealed record Item(string Emoji, Text Name, int Min, int Max);

    private static readonly Item[] Items =
    [
        new("🍞", new("pão", "bread", "pan"), 2, 6),
        new("🥛", new("leite", "milk", "leche"), 3, 7),
        new("☕", new("café", "coffee", "café"), 8, 18),
        new("🍚", new("arroz", "rice", "arroz"), 5, 12),
        new("🧀", new("queijo", "cheese", "queso"), 10, 25),
        new("🥚", new("ovos", "eggs", "huevos"), 8, 15),
        new("🧼", new("sabonete", "soap", "jabón"), 2, 6),
        new("🍌", new("bananas", "bananas", "plátanos"), 4, 9),
    ];

    /// <param name="One">"Um pacote de biscoito" (com artigo, começa com maiúscula).</param>
    /// <param name="Many">"pacotes" (o que se conta).</param>
    private sealed record Unit(string Emoji, Text One, Text Many, int Min, int Max);

    private static readonly Unit[] Units =
    [
        new("🍪", new("Um pacote de biscoito", "A pack of cookies", "Un paquete de galletas"), new("pacotes", "packs", "paquetes"), 2, 8),
        new("💧", new("Uma garrafa de água", "A bottle of water", "Una botella de agua"), new("garrafas", "bottles", "botellas"), 2, 5),
        new("🥛", new("Uma caixa de leite", "A carton of milk", "Un cartón de leche"), new("caixas", "cartons", "cartones"), 3, 7),
        new("🥫", new("Uma lata de milho", "A can of corn", "Una lata de maíz"), new("latas", "cans", "latas"), 3, 6),
    ];

    private static string Label(Item item) => $"{item.Emoji} {item.Name}";

    public override GeneratedProblem Generate(Random rng) => rng.Next(5) switch
    {
        0 => Total(rng),
        1 => Quantity(rng),
        2 => Change(rng),
        3 => Promo(rng),
        _ => Enough(rng),
    };

    private static (Item[] Items, int[] Prices) Basket(Random rng, int count)
    {
        var items = Items.OrderBy(_ => rng.Next()).Take(count).ToArray();
        var prices = items.Select(i => Between(rng, i.Min, i.Max)).ToArray();
        return (items, prices);
    }

    private static GeneratedProblem Total(Random rng)
    {
        var count = Between(rng, 2, 3);
        var (items, prices) = Basket(rng, count);
        var total = prices.Sum();
        var list = JoinList([.. items.Select((it, k) => $"{Label(it)} ({Money(prices[k])})")]);
        var content = Numeric(
            Tr($"No mercado, você levou {list}. Quanto deu a compra?",
               $"At the store, you bought {list}. What was the total?",
               $"En el mercado compraste {list}. ¿Cuánto fue la compra?"),
            total,
            [
                Tr("Some os preços de todos os itens.", "Add up the prices of all the items.", "Suma los precios de todos los productos."),
                Tr($"Comece por {prices[0]} + {prices[1]} = {prices[0] + prices[1]}.", $"Start with {prices[0]} + {prices[1]} = {prices[0] + prices[1]}.", $"Empieza por {prices[0]} + {prices[1]} = {prices[0] + prices[1]}."),
            ],
            $"{string.Join(" + ", prices.Select(p => Money(p)))} = {Money(total)}");
        return new(content, Math.Clamp(150 + total * 15 + (count - 2) * 100, 250, 950));
    }

    private static GeneratedProblem Quantity(Random rng)
    {
        var unit = Pick(rng, Units);
        var n = Between(rng, 2, 6);
        var p = Between(rng, unit.Min, unit.Max);
        var content = Numeric(
            Tr($"{unit.One} custa {Money(p)}. Quanto custam {n} {unit.Many}?",
               $"{unit.One} costs {Money(p)}. How much do {n} {unit.Many} cost?",
               $"{unit.One} cuesta {Money(p)}. ¿Cuánto cuestan {n} {unit.Many}?"),
            n * p,
            [
                Tr($"Some {p} {n} vezes, ou multiplique.", $"Add {p} {n} times, or multiply.", $"Suma {p} {n} veces, o multiplica."),
                $"{n} × {p} = ?",
            ],
            $"{n} × {Money(p)} = {Money(n * p)}") with { Visual = Repeat(unit.Emoji, n) };
        return new(content, Math.Min(300 + n * p * 9, 900));
    }

    private static GeneratedProblem Change(Random rng)
    {
        var (items, prices) = Basket(rng, 2);
        var total = prices.Sum();
        var note = new[] { 10, 20, 50, 100 }.First(n => n > total);
        var content = Numeric(
            Tr($"Você comprou {Label(items[0])} por {Money(prices[0])} e {Label(items[1])} por {Money(prices[1])} e pagou com uma nota de {Money(note)}. Quanto recebeu de troco?",
               $"You bought {Label(items[0])} for {Money(prices[0])} and {Label(items[1])} for {Money(prices[1])} and paid with a {Money(note)} bill. How much change did you get?",
               $"Compraste {Label(items[0])} por {Money(prices[0])} y {Label(items[1])} por {Money(prices[1])} y pagaste con un billete de {Money(note)}. ¿Cuánto te dieron de cambio?"),
            note - total,
            [
                Tr($"Primeiro some as compras: {prices[0]} + {prices[1]} = {total}.", $"First add up what you bought: {prices[0]} + {prices[1]} = {total}.", $"Primero suma las compras: {prices[0]} + {prices[1]} = {total}."),
                Tr("Depois tire o total do valor da nota.", "Then subtract the total from the bill.", "Luego resta el total al valor del billete."),
            ],
            $"{Money(prices[0])} + {Money(prices[1])} = {Money(total)}; {Money(note)} − {Money(total)} = {Money(note - total)}");
        return new(content, 500 + note switch { 10 => 0, 20 => 100, _ => 250 });
    }

    private static GeneratedProblem Promo(Random rng)
    {
        var unit = Pick(rng, Units);
        var p = Between(rng, unit.Min, unit.Max);
        var take = rng.Next(2) == 0 ? 3 : 6;
        var paid = take / 3 * 2;
        var one = Lower(unit.One);
        var content = Numeric(
            Tr($"Promoção “leve 3, pague 2”: {one} custa {Money(p)}. Quanto você paga levando {take} {unit.Many}?",
               $"Deal “buy 3, pay for 2”: {one} costs {Money(p)}. How much do you pay for {take} {unit.Many}?",
               $"Oferta “lleva 3, paga 2”: {one} cuesta {Money(p)}. ¿Cuánto pagas si llevas {take} {unit.Many}?"),
            paid * p,
            [
                Tr("A cada 3, você paga só 2.", "For every 3, you only pay for 2.", "Por cada 3, solo pagas 2."),
                Tr($"Levando {take}, você paga {paid} {unit.Many}.", $"Taking {take}, you pay for {paid} {unit.Many}.", $"Si llevas {take}, pagas {paid} {unit.Many}."),
            ],
            $"{paid} × {Money(p)} = {Money(paid * p)}") with { Visual = Repeat(unit.Emoji, take) };
        return new(content, take == 3 ? 750 : 950);
    }

    private static GeneratedProblem Enough(Random rng)
    {
        var (items, prices) = Basket(rng, 2);
        var total = prices.Sum();
        var delta = Between(rng, -3, 3);
        var money = total + delta;
        var ok = money >= total;
        var a = $"{Label(items[0])} ({Money(prices[0])})";
        var b = $"{Label(items[1])} ({Money(prices[1])})";
        var content = TrueFalse(
            Tr($"Com {Money(money)} dá para comprar {a} e {b}.",
               $"With {Money(money)} you can buy {a} and {b}.",
               $"Con {Money(money)} alcanza para comprar {a} y {b}."),
            ok,
            [
                Tr("Some os dois preços e compare com o dinheiro que você tem.", "Add the two prices and compare with the money you have.", "Suma los dos precios y compáralo con el dinero que tienes."),
                $"{prices[0]} + {prices[1]} = {total}",
            ],
            ok
                ? Tr($"{prices[0]} + {prices[1]} = {total}, e {total} ≤ {money}: dá.", $"{prices[0]} + {prices[1]} = {total}, and {total} ≤ {money}: it's enough.", $"{prices[0]} + {prices[1]} = {total}, y {total} ≤ {money}: alcanza.")
                : Tr($"{prices[0]} + {prices[1]} = {total}, mais que {money}: faltam {total - money}.", $"{prices[0]} + {prices[1]} = {total}, more than {money}: you're {total - money} short.", $"{prices[0]} + {prices[1]} = {total}, más que {money}: faltan {total - money}."));
        return new(content, 450 + (Math.Abs(delta) <= 1 ? 150 : 0));
    }
}

/// <summary>Porcentagens do dia a dia: taxa de serviço, descontos, cálculo mental (5%, 15%, 30%) e comparar ofertas.</summary>
public sealed class EverydayPercentGenerator : EverydayGenerator
{
    public override string Key => "dia.porcentagem";
    public override string SkillSlug => "porcentagem-no-dia-a-dia";
    public override string Level => "medio";

    public override GeneratedProblem Generate(Random rng) => rng.Next(5) switch
    {
        0 => Service(rng),
        1 => Discount(rng),
        2 => Mental(rng),
        3 => WhichPercent(rng),
        _ => CompareOffers(rng),
    };

    private static GeneratedProblem Service(Random rng)
    {
        var bill = 10 * Between(rng, 3, 25);
        var tip = bill / 10;
        if (rng.Next(2) == 0)
        {
            return new(Numeric(
                Tr($"A conta do restaurante deu {Money(bill)}. Quanto é a taxa de serviço de 10%?",
                   $"The restaurant bill is {Money(bill)}. How much is a 10% tip?",
                   $"La cuenta del restaurante es de {Money(bill)}. ¿Cuánto es la propina del 10 %?"),
                tip,
                [Tr("10% é a décima parte: divida por 10.", "10% is one tenth: divide by 10.", "El 10 % es la décima parte: divide entre 10.")],
                Tr($"10% de {Money(bill)} = {Money(tip)}", $"10% of {Money(bill)} = {Money(tip)}", $"10 % de {Money(bill)} = {Money(tip)}")), 1000);
        }
        return new(Numeric(
            Tr($"A conta do restaurante deu {Money(bill)}. Com a taxa de serviço de 10%, quanto fica a conta?",
               $"The restaurant bill is {Money(bill)}. With a 10% tip, what is the total?",
               $"La cuenta del restaurante es de {Money(bill)}. Con la propina del 10 %, ¿cuánto queda la cuenta?"),
            bill + tip,
            [
                Tr("10% é a décima parte: divida por 10.", "10% is one tenth: divide by 10.", "El 10 % es la décima parte: divide entre 10."),
                Tr("Depois some ao valor da conta.", "Then add it to the bill.", "Luego súmalo a la cuenta."),
            ],
            $"{Money(bill)} + {Money(tip)} = {Money(bill + tip)}"), 1150);
    }

    private static GeneratedProblem Discount(Random rng)
    {
        var price = 20 * Between(rng, 2, 20);
        var pct = Pick(rng, [10, 20, 25, 50]);
        var off = price * pct / 100;
        var content = Numeric(
            Tr($"Um produto de {Money(price)} está com {pct}% de desconto. Por quanto ele sai?",
               $"A {Money(price)} item is {pct}% off. What is the sale price?",
               $"Un producto de {Money(price)} tiene un {pct} % de descuento. ¿A cuánto queda?"),
            price - off,
            [
                Tr($"Calcule o desconto: {pct}% de {price}.", $"Work out the discount: {pct}% of {price}.", $"Calcula el descuento: el {pct} % de {price}."),
                Tr("Depois tire o desconto do preço.", "Then subtract the discount from the price.", "Luego resta el descuento al precio."),
            ],
            Tr($"{pct}% de {Money(price)} = {Money(off)}; {Money(price)} − {Money(off)} = {Money(price - off)}",
               $"{pct}% of {Money(price)} = {Money(off)}; {Money(price)} − {Money(off)} = {Money(price - off)}",
               $"{pct} % de {Money(price)} = {Money(off)}; {Money(price)} − {Money(off)} = {Money(price - off)}"));
        return new(content, 1100 + (pct == 25 ? 100 : 0) + (price > 200 ? 50 : 0));
    }

    private static GeneratedProblem Mental(Random rng)
    {
        var pct = Pick(rng, [5, 15, 30]);
        var b = 20 * Between(rng, 2, 20);
        var ten = b / 10;
        var five = b / 20;
        var answer = b * pct / 100;
        var hint = pct switch
        {
            5 => Tr("5% é a metade de 10%.", "5% is half of 10%.", "El 5 % es la mitad del 10 %."),
            15 => Tr("15% = 10% + 5% (e 5% é a metade de 10%).", "15% = 10% + 5% (and 5% is half of 10%).", "15 % = 10 % + 5 % (y el 5 % es la mitad del 10 %)."),
            _ => Tr("30% = 3 × 10%.", "30% = 3 × 10%.", "30 % = 3 × 10 %."),
        };
        var explanation = pct switch
        {
            5 => $"10% = {ten}; 5% = {ten} ÷ 2 = {five}",
            15 => $"10% = {ten}; 5% = {five}; 15% = {ten} + {five} = {answer}",
            _ => $"10% = {ten}; 30% = 3 × {ten} = {answer}",
        };
        if (Current == Es) explanation = explanation.Replace("%", " %");
        var content = Numeric(
            Tr($"Quanto é {pct}% de {b}?", $"What is {pct}% of {b}?", $"¿Cuánto es el {pct} % de {b}?"),
            answer,
            [hint, Tr($"10% de {b} = {ten}.", $"10% of {b} = {ten}.", $"10 % de {b} = {ten}.")],
            explanation);
        return new(content, pct == 15 ? 1350 : 1250);
    }

    private static GeneratedProblem WhichPercent(Random rng)
    {
        var pct = Pick(rng, [10, 20, 25, 40, 50, 75]);
        var price = 20 * Between(rng, 2, 20);
        var off = price * pct / 100;
        var content = Numeric(
            Tr($"Um produto custava {Money(price)} e entrou em promoção por {Money(price - off)}. De quantos por cento foi o desconto?",
               $"An item cost {Money(price)} and went on sale for {Money(price - off)}. What percent was the discount?",
               $"Un producto costaba {Money(price)} y bajó a {Money(price - off)}. ¿De qué porcentaje fue el descuento?"),
            pct,
            [
                Tr($"O desconto foi de {Money(off)}.", $"The discount was {Money(off)}.", $"El descuento fue de {Money(off)}."),
                Tr($"Que parte de {price} é {off}? Divida e multiplique por 100.", $"What part of {price} is {off}? Divide and multiply by 100.", $"¿Qué parte de {price} es {off}? Divide y multiplica por 100."),
            ],
            $"{off} ÷ {price} = {Num(off / (decimal)price)} = {Pct(pct)}");
        return new(content, 1400);
    }

    private static GeneratedProblem CompareOffers(Random rng)
    {
        var price = 100 * Between(rng, 1, 4);
        var pct = Pick(rng, [10, 20, 25]);
        var offA = price * pct / 100;
        var offB = Math.Max(5, offA + Pick(rng, [-10, -5, 0, 5, 10]));
        var storeA = Tr("Na loja A", "At store A", "En la tienda A");
        var storeB = Tr("Na loja B", "At store B", "En la tienda B");
        var same = Tr("Tanto faz: mesmo preço", "Same price at both", "Da igual: mismo precio");
        var answer = offA > offB ? storeA : offA < offB ? storeB : same;
        var others = new[] { storeA, storeB, same }.Where(c => c != answer);
        var content = MultipleChoice(rng,
            Tr($"Um produto custa {Money(price)} nas duas lojas. A loja A dá {pct}% de desconto e a loja B dá {Money(offB)} de desconto. Onde sai mais barato?",
               $"An item costs {Money(price)} at both stores. Store A takes {pct}% off and store B takes {Money(offB)} off. Where is it cheaper?",
               $"Un producto cuesta {Money(price)} en las dos tiendas. La tienda A hace un {pct} % de descuento y la tienda B, {Money(offB)} de descuento. ¿Dónde sale más barato?"),
            answer, others,
            [
                Tr($"Calcule o desconto da loja A: {pct}% de {price}.", $"Work out store A's discount: {pct}% of {price}.", $"Calcula el descuento de la tienda A: el {pct} % de {price}."),
                Tr("O maior desconto dá o menor preço.", "The bigger discount gives the lower price.", "El mayor descuento da el menor precio."),
            ],
            Tr($"Loja A: {Money(price)} − {Money(offA)} = {Money(price - offA)}; loja B: {Money(price)} − {Money(offB)} = {Money(price - offB)}",
               $"Store A: {Money(price)} − {Money(offA)} = {Money(price - offA)}; store B: {Money(price)} − {Money(offB)} = {Money(price - offB)}",
               $"Tienda A: {Money(price)} − {Money(offA)} = {Money(price - offA)}; tienda B: {Money(price)} − {Money(offB)} = {Money(price - offB)}"),
            count: 3);
        return new(content, offA == offB ? 1450 : 1400);
    }
}

/// <summary>Compras inteligentes: preço por unidade e por quilo, combustível, dividir a conta e desconto à vista.</summary>
public sealed class SmartShoppingGenerator : EverydayGenerator
{
    public override string Key => "dia.compras-inteligentes";
    public override string SkillSlug => "compras-inteligentes";
    public override string Level => "avancado";

    private static readonly Text[] Packs =
    [
        new("Sabonetes", "Bars of soap", "Jabones"),
        new("Rolos de papel-toalha", "Paper towel rolls", "Rollos de papel de cocina"),
        new("Iogurtes", "Yogurts", "Yogures"),
        new("Pilhas", "Batteries", "Pilas"),
    ];

    private static readonly Text[] ByWeight =
    [
        new("queijo", "cheese", "queso"),
        new("café", "coffee", "café"),
        new("carne", "beef", "carne"),
        new("castanhas", "nuts", "nueces"),
    ];

    private static readonly Text[] BigItems =
    [
        new("Uma geladeira", "A fridge", "Una nevera"),
        new("Um celular", "A phone", "Un celular"),
        new("Um sofá", "A couch", "Un sofá"),
    ];

    public override GeneratedProblem Generate(Random rng) => rng.Next(5) switch
    {
        0 => UnitPrice(rng),
        1 => PerKilo(rng),
        2 => Fuel(rng),
        3 => SplitBill(rng),
        _ => CashDiscount(rng),
    };

    private static GeneratedProblem UnitPrice(Random rng)
    {
        var product = Pick(rng, Packs);
        var n1 = Pick(rng, [2, 3, 4, 6]);
        var n2 = Pick(rng, [5, 8, 10, 12]);
        var c1 = 10 * Between(rng, 8, 40); // centavos por unidade
        var c2 = Math.Max(50, c1 + Pick(rng, [-30, -20, -10, 10, 20, 30]));
        if (c2 == c1) c2 += 10;
        decimal u1 = c1 / 100m, u2 = c2 / 100m, p1 = n1 * u1, p2 = n2 * u2;

        var a = Tr($"O pacote com {n1}", $"The pack of {n1}", $"El paquete de {n1}");
        var b = Tr($"O pacote com {n2}", $"The pack of {n2}", $"El paquete de {n2}");
        var tie = Tr("Tanto faz", "They cost the same", "Da igual");
        var cents = p1 != decimal.Truncate(p1) || p2 != decimal.Truncate(p2);
        var content = MultipleChoice(rng,
            Tr($"{product}: pacote com {n1} por {Money(p1)} ou pacote com {n2} por {Money(p2)}. Qual sai mais barato por unidade?",
               $"{product}: a pack of {n1} for {Money(p1)} or a pack of {n2} for {Money(p2)}. Which is cheaper per unit?",
               $"{product}: paquete de {n1} por {Money(p1)} o paquete de {n2} por {Money(p2)}. ¿Cuál sale más barato por unidad?"),
            u1 < u2 ? a : b, [u1 < u2 ? b : a, tie],
            [
                Tr("Divida o preço pela quantidade em cada pacote.", "Divide each pack's price by the number of units.", "Divide el precio de cada paquete entre la cantidad."),
                Tr($"Pacote com {n1}: {Money(p1)} ÷ {n1}.", $"Pack of {n1}: {Money(p1)} ÷ {n1}.", $"Paquete de {n1}: {Money(p1)} ÷ {n1}."),
            ],
            Tr($"{Money(p1)} ÷ {n1} = {Money(u1)} por unidade; {Money(p2)} ÷ {n2} = {Money(u2)} por unidade",
               $"{Money(p1)} ÷ {n1} = {Money(u1)} each; {Money(p2)} ÷ {n2} = {Money(u2)} each",
               $"{Money(p1)} ÷ {n1} = {Money(u1)} por unidad; {Money(p2)} ÷ {n2} = {Money(u2)} por unidad"),
            count: 3);
        return new(content, 1500 + (Math.Abs(c1 - c2) == 10 ? 150 : 0) + (cents ? 100 : 0));
    }

    private static GeneratedProblem PerKilo(Random rng)
    {
        var product = Pick(rng, ByWeight);
        var grams = Pick(rng, [500, 250, 200, 750]);
        var kilo = Between(rng, 8, 60);
        var price = kilo * grams / 1000m;
        var hint = grams switch
        {
            500 => Tr("500 g é meio quilo: dobre o preço.", "500 g is half a kilogram: double the price.", "500 g es medio kilo: duplica el precio."),
            250 => Tr("250 g é um quarto do quilo: multiplique por 4.", "250 g is a quarter of a kilogram: multiply by 4.", "250 g es un cuarto de kilo: multiplica por 4."),
            200 => Tr("1000 g são 5 pacotes de 200 g.", "1000 g is 5 packs of 200 g.", "1000 g son 5 paquetes de 200 g."),
            _ => Tr("Ache primeiro o preço de 250 g (divida por 3) e depois multiplique por 4.", "First find the price of 250 g (divide by 3), then multiply by 4.", "Primero calcula el precio de 250 g (divide entre 3) y luego multiplica por 4."),
        };
        var explanation = grams == 750
            ? $"{Money(price)} ÷ 3 = {Money(price / 3)} (250 g); {Money(price / 3)} × 4 = {Money(kilo)}"
            : $"{Money(price)} × {1000 / grams} = {Money(kilo)}";
        var content = Numeric(
            Tr($"Um pacote de {grams} g de {product} custa {Money(price)}. Quanto custa o quilo (1 kg = 1000 g)?",
               $"A {grams} g pack of {product} costs {Money(price)}. How much is it per kilogram (1 kg = 1000 g)?",
               $"Un paquete de {grams} g de {product} cuesta {Money(price)}. ¿Cuánto cuesta el kilo (1 kg = 1000 g)?"),
            kilo, [hint], explanation, decimals: true);
        return new(content, grams switch { 500 => 1550, 250 => 1650, 200 => 1700, _ => 1800 });
    }

    private static GeneratedProblem Fuel(Random rng)
    {
        var kmPerLiter = Pick(rng, [8, 10, 12, 15]);
        var liters = Between(rng, 5, 40);
        var distance = kmPerLiter * liters;
        var price = Pick(rng, [5m, 5.5m, 6m, 6.5m]);
        var cost = liters * price;
        var content = Numeric(
            Tr($"Um carro faz {kmPerLiter} km por litro. Numa viagem de {distance} km, com o combustível a {Money(price)} o litro, quanto se gasta?",
               $"A car gets {kmPerLiter} km per liter. On a {distance} km trip, with fuel at {Money(price)} a liter, how much does the fuel cost?",
               $"Un coche hace {kmPerLiter} km por litro. En un viaje de {distance} km, con el combustible a {Money(price)} el litro, ¿cuánto se gasta?"),
            cost,
            [
                Tr($"Primeiro, quantos litros: {distance} ÷ {kmPerLiter}.", $"First, how many liters: {distance} ÷ {kmPerLiter}.", $"Primero, cuántos litros: {distance} ÷ {kmPerLiter}."),
                Tr("Depois multiplique os litros pelo preço do litro.", "Then multiply the liters by the price per liter.", "Luego multiplica los litros por el precio del litro."),
            ],
            $"{distance} ÷ {kmPerLiter} = {liters} L; {liters} × {Money(price)} = {Money(cost)}", decimals: true);
        return new(content, 1750 + (price == decimal.Truncate(price) ? 0 : 100));
    }

    private static GeneratedProblem SplitBill(Random rng)
    {
        var people = Between(rng, 2, 6);
        var m = Between(rng, 2, 8);
        var bill = 10 * m * people;
        var total = bill + bill / 10;
        var share = total / people;
        var content = Numeric(
            Tr($"A conta do restaurante deu {Money(bill)}, mais 10% de serviço. Dividindo igualmente entre {people} pessoas, quanto paga cada uma?",
               $"The restaurant bill is {Money(bill)}, plus a 10% tip. Split equally among {people} people, how much does each person pay?",
               $"La cuenta del restaurante es de {Money(bill)}, más un 10 % de propina. Si se divide en partes iguales entre {people} personas, ¿cuánto paga cada una?"),
            share,
            [
                Tr($"Com os 10%: {bill} + {bill / 10} = {total}.", $"With the 10%: {bill} + {bill / 10} = {total}.", $"Con el 10 %: {bill} + {bill / 10} = {total}."),
                Tr($"Depois divida o total por {people}.", $"Then divide the total by {people}.", $"Luego divide el total entre {people}."),
            ],
            $"{Money(bill)} + {Money(bill / 10)} = {Money(total)}; {Money(total)} ÷ {people} = {Money(share)}", decimals: true);
        return new(content, 1800 + (people >= 5 ? 100 : 0));
    }

    private static GeneratedProblem CashDiscount(Random rng)
    {
        var item = Pick(rng, BigItems);
        var price = 100 * Between(rng, 3, 20);
        var pct = Pick(rng, [5, 10, 15]);
        var n = Pick(rng, [2, 4, 5, 10]);
        var installment = price / (decimal)n;
        var save = price * pct / 100m;
        var content = Numeric(
            Tr($"{item} custa {Money(price)} em {n}× de {Money(installment)} sem juros, ou à vista com {pct}% de desconto. Quanto você economiza pagando à vista?",
               $"{item} costs {Money(price)} in {n} interest-free payments of {Money(installment)}, or {pct}% less if you pay up front. How much do you save by paying up front?",
               $"{item} cuesta {Money(price)} en {n} cuotas sin intereses de {Money(installment)}, o con un {pct} % de descuento al contado. ¿Cuánto ahorras pagando al contado?"),
            save,
            [
                Tr($"Parcelado, o total é {n} × {Money(installment)} = {Money(price)}.", $"In installments, the total is {n} × {Money(installment)} = {Money(price)}.", $"En cuotas, el total es {n} × {Money(installment)} = {Money(price)}."),
                Tr($"A economia é {pct}% de {price}.", $"The saving is {pct}% of {price}.", $"El ahorro es el {pct} % de {price}."),
            ],
            Tr($"{pct}% de {Money(price)} = {Money(save)}", $"{pct}% of {Money(price)} = {Money(save)}", $"{pct} % de {Money(price)} = {Money(save)}"), decimals: true);
        return new(content, 1550);
    }
}

/// <summary>Finanças pessoais: juros embutidos no parcelado, ganho real, regra dos 72, orçamento 50/30/20, dívida no cartão e reserva de emergência.</summary>
public sealed class PersonalFinanceGenerator : EverydayGenerator
{
    public override string Key => "dia.financas";
    public override string SkillSlug => "financas-pessoais";
    public override string Level => "expert";

    /// <summary>Aumento do salário, inflação e ganho real (todos em %), com (1 + s) ÷ (1 + i) = 1 + r exato.</summary>
    private static readonly (int Salary, int Inflation, int Real)[] RealGains =
        [(21, 10, 10), (32, 20, 10), (50, 25, 20), (26, 20, 5), (30, 25, 4), (44, 20, 20), (8, 20, -10), (10, 10, 0), (17, 30, -10)];

    public override GeneratedProblem Generate(Random rng) => rng.Next(6) switch
    {
        0 => HiddenInterest(rng),
        1 => RealGain(rng),
        2 => RuleOf72(rng),
        3 => Budget(rng),
        4 => CardDebt(rng),
        _ => EmergencyFund(rng),
    };

    private static GeneratedProblem HiddenInterest(Random rng)
    {
        var price = 100 * Between(rng, 5, 30);
        var rate = Pick(rng, [10, 20, 25, 30]);
        var n = Pick(rng, [5, 10]);
        var total = price * (100 + rate) / 100m;
        var installment = total / n;
        var askPercent = rng.Next(2) == 1;
        var intro = Tr($"Uma TV custa {Money(price)} à vista ou {n}× de {Money(installment)} no cartão.",
                       $"A TV costs {Money(price)} paid up front, or {n} payments of {Money(installment)} on a card.",
                       $"Un televisor cuesta {Money(price)} al contado o {n} cuotas de {Money(installment)} con tarjeta.");
        var totalHint = Tr($"Total parcelado: {n} × {Money(installment)} = {Money(total)}.", $"Total in installments: {n} × {Money(installment)} = {Money(total)}.", $"Total en cuotas: {n} × {Money(installment)} = {Money(total)}.");
        if (!askPercent)
        {
            return new(Numeric(
                intro + Tr(" Quanto você paga a mais no parcelado?", " How much more do you pay in installments?", " ¿Cuánto pagas de más en cuotas?"),
                total - price,
                [totalHint, Tr("Compare com o preço à vista.", "Compare it with the up-front price.", "Compáralo con el precio al contado.")],
                $"{Money(total)} − {Money(price)} = {Money(total - price)}", decimals: true), 2000);
        }
        return new(Numeric(
            intro + Tr(" Quantos por cento a mais você paga no parcelado?", " What percent more do you pay in installments?", " ¿Qué porcentaje de más pagas en cuotas?"),
            rate,
            [totalHint, Tr($"Divida a diferença ({Money(total - price)}) pelo preço à vista.", $"Divide the difference ({Money(total - price)}) by the up-front price.", $"Divide la diferencia ({Money(total - price)}) entre el precio al contado.")],
            $"{Money(total - price)} ÷ {Money(price)} = {Num(rate / 100m)} = {Pct(rate)}", decimals: true), 2150);
    }

    private static GeneratedProblem RealGain(Random rng)
    {
        var (s, i, r) = Pick(rng, RealGains);
        decimal fs = 1 + s / 100m, fi = 1 + i / 100m, fr = 1 + r / 100m;
        var content = Numeric(
            Tr($"Seu salário subiu {s}% no ano, e os preços subiram {i}%. Quanto mudou o seu poder de compra, em %? (Use − se caiu.)",
               $"Your salary went up {s}% this year, and prices went up {i}%. By what percentage did your purchasing power change? (Use − if it fell.)",
               $"Tu sueldo subió un {s} % en el año y los precios subieron un {i} %. ¿Cuánto cambió tu poder adquisitivo, en %? (Usa − si bajó.)"),
            r,
            [
                Tr("Não é só subtrair as porcentagens: divida os fatores de aumento.", "It's not just subtracting the percentages: divide the growth factors.", "No basta con restar los porcentajes: divide los factores de aumento."),
                $"{Num(fs)} ÷ {Num(fi)} = ?",
            ],
            $"{Num(fs)} ÷ {Num(fi)} = {Num(fr)} → {Pct(r)}", negatives: true, decimals: true);
        return new(content, r <= 0 ? 2400 : 2300);
    }

    private static GeneratedProblem RuleOf72(Random rng)
    {
        var rule = Tr("Regra dos 72: anos para dobrar ≈ 72 ÷ taxa anual (em %).", "Rule of 72: years to double ≈ 72 ÷ yearly rate (in %).", "Regla del 72: años para duplicar ≈ 72 ÷ tasa anual (en %).");
        if (rng.Next(2) == 0)
        {
            var rate = Pick(rng, [3, 4, 6, 8, 9, 12]);
            return new(Numeric(
                Tr($"Pela regra dos 72, em quantos anos, mais ou menos, dobra um dinheiro aplicado a {rate}% ao ano?",
                   $"Using the rule of 72, about how many years does it take to double money invested at {rate}% a year?",
                   $"Según la regla del 72, ¿en cuántos años, aproximadamente, se duplica un dinero invertido al {rate} % anual?"),
                72 / rate, [rule],
                Tr($"72 ÷ {rate} = {72 / rate} anos", $"72 ÷ {rate} = {72 / rate} years", $"72 ÷ {rate} = {72 / rate} años"), decimals: true), 2050);
        }
        var years = Pick(rng, [4, 6, 8, 9, 12, 18]);
        return new(Numeric(
            Tr($"Pela regra dos 72, qual taxa ao ano (em %) faz um dinheiro dobrar em {years} anos?",
               $"Using the rule of 72, what yearly rate (in %) doubles money in {years} years?",
               $"Según la regla del 72, ¿qué tasa anual (en %) duplica un dinero en {years} años?"),
            72 / years, [rule],
            $"72 ÷ {years} = {Pct(72 / years)}", decimals: true), 2150);
    }

    private static GeneratedProblem Budget(Random rng)
    {
        var income = 100 * Between(rng, 15, 90);
        var (pct, part) = rng.Next(3) switch
        {
            0 => (50, new Text("as necessidades (casa, comida, contas)", "needs (housing, food, bills)", "necesidades (vivienda, comida, facturas)")),
            1 => (30, new Text("os desejos (lazer, compras)", "wants (fun, shopping)", "deseos (ocio, compras)")),
            _ => (20, new Text("guardar e investir", "savings and investing", "ahorro e inversión")),
        };
        var answer = income * pct / 100;
        var content = Numeric(
            Tr($"Pela regra 50/30/20, 50% da renda vai para as necessidades, 30% para os desejos e 20% para guardar e investir. Com uma renda de {Money(income)}, quanto vai para {part}?",
               $"Under the 50/30/20 rule, 50% of income goes to needs, 30% to wants and 20% to savings and investing. With an income of {Money(income)}, how much goes to {part}?",
               $"Según la regla 50/30/20, el 50 % de los ingresos va a necesidades, el 30 % a deseos y el 20 % a ahorro e inversión. Con ingresos de {Money(income)}, ¿cuánto se destina a {part}?"),
            answer,
            [Tr($"Calcule 10% ({Money(income / 10)}) e multiplique por {pct / 10}.", $"Work out 10% ({Money(income / 10)}) and multiply by {pct / 10}.", $"Calcula el 10 % ({Money(income / 10)}) y multiplica por {pct / 10}.")],
            Tr($"{pct}% de {Money(income)} = {Money(answer)}", $"{pct}% of {Money(income)} = {Money(answer)}", $"{pct} % de {Money(income)} = {Money(answer)}"), decimals: true);
        return new(content, pct == 20 ? 2050 : 2000);
    }

    private static GeneratedProblem CardDebt(Random rng)
    {
        var debt = Pick(rng, [100, 200, 300, 500, 1000, 2000]);
        var months = Pick(rng, [2, 3]);
        var steps = new List<decimal> { debt };
        for (var k = 0; k < months; k++) steps.Add(steps[^1] * 1.1m);
        var content = Numeric(
            Tr($"Uma dívida de {Money(debt)} no cartão cresce 10% ao mês (juros compostos). Sem pagar nada, quanto você vai dever daqui a {months} meses?",
               $"A {Money(debt)} credit card debt grows 10% a month (compound interest). If you pay nothing, how much will you owe in {months} months?",
               $"Una deuda de {Money(debt)} en la tarjeta crece un 10 % al mes (interés compuesto). Si no pagas nada, ¿cuánto deberás dentro de {months} meses?"),
            steps[^1],
            [
                Tr($"A cada mês, multiplique o valor por {Num(1.1m)}.", $"Each month, multiply the amount by {Num(1.1m)}.", $"Cada mes, multiplica el valor por {Num(1.1m)}."),
                Tr($"Depois de 1 mês: {Money(steps[1])}.", $"After 1 month: {Money(steps[1])}.", $"Al cabo de 1 mes: {Money(steps[1])}."),
            ],
            string.Join(" → ", steps.Select(Money)), decimals: true);
        return new(content, months == 2 ? 2300 : 2450);
    }

    private static GeneratedProblem EmergencyFund(Random rng)
    {
        int spending, saving;
        do
        {
            spending = 100 * Between(rng, 10, 40);
            saving = Pick(rng, [200, 300, 400, 500, 600, 800, 1000, 1200]);
        } while (6 * spending % saving != 0);
        var fund = 6 * spending;
        var months = fund / saving;
        var content = Numeric(
            Tr($"Seus gastos são de {Money(spending)} por mês e você quer uma reserva de emergência de 6 meses de gastos. Guardando {Money(saving)} por mês, em quantos meses você junta a reserva?",
               $"You spend {Money(spending)} a month and want an emergency fund worth 6 months of spending. Saving {Money(saving)} a month, how many months will it take?",
               $"Gastas {Money(spending)} al mes y quieres un fondo de emergencia de 6 meses de gastos. Ahorrando {Money(saving)} al mes, ¿en cuántos meses lo juntas?"),
            months,
            [
                Tr($"A reserva é 6 × {Money(spending)} = {Money(fund)}.", $"The fund is 6 × {Money(spending)} = {Money(fund)}.", $"El fondo es 6 × {Money(spending)} = {Money(fund)}."),
                Tr($"Divida a reserva por {Money(saving)}.", $"Divide the fund by {Money(saving)}.", $"Divide el fondo entre {Money(saving)}."),
            ],
            Tr($"6 × {Money(spending)} = {Money(fund)}; {Money(fund)} ÷ {Money(saving)} = {months} meses",
               $"6 × {Money(spending)} = {Money(fund)}; {Money(fund)} ÷ {Money(saving)} = {months} months",
               $"6 × {Money(spending)} = {Money(fund)}; {Money(fund)} ÷ {Money(saving)} = {months} meses"), decimals: true);
        return new(content, 2100);
    }
}
