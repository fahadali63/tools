using System.Globalization;
using System.Numerics;
using System.Text;

namespace Tools.Core.Toolkit;

/// <summary>Number formatting shared by the calculators: invariant culture, thousands separators, trailing zeros dropped.</summary>
public static class Fmt
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string N(double v, int decimals = 2) =>
        double.IsFinite(v) ? Math.Round(v, decimals).ToString("#,0." + new string('#', Math.Max(1, decimals)), Inv) : v.ToString(Inv);

    public static string Money(double v) => double.IsFinite(v) ? v.ToString("#,0.00", Inv) : v.ToString(Inv);
    public static string Pct(double v, int decimals = 2) => N(v, decimals) + "%";

    /// <summary>"Label: value" lines.</summary>
    public static string Report(params (string Label, string Value)[] rows) => string.Join("\n", rows.Select(r => $"{r.Label}: {r.Value}"));

    public static List<double> Numbers(string text)
    {
        var list = new List<double>();
        foreach (var token in text.Split([' ', '\t', '\n', '\r', ',', ';'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (!double.TryParse(token, NumberStyles.Float, Inv, out var v)) throw new ToolException($"\"{token}\" is not a number.");
            list.Add(v);
        }
        if (list.Count == 0) throw new ToolException("Type some numbers, separated by spaces, commas or new lines.");
        return list;
    }
}

/// <summary>Maths calculators.</summary>
public static class MathTools
{
    public const string Category = "Math";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private static ToolParam Num(string name, string label, string def = "0", double? min = null, double? max = null) =>
        new(name, label, ParamType.Number, def, Min: min, Max: max);

    public static IEnumerable<ITool> All()
    {
        yield return new TextTool("scientific-calculator", "Scientific calculator", Category, (t, a) =>
        {
            var v = Expression.Evaluate(t, a.Choice("angles") == "degrees");
            return Fmt.N(v, 12).Replace(",", "");
        }, new ToolParam("angles", "Angles in", ParamType.Choice, "degrees", ["degrees", "radians"]));
        yield return new TextTool("scientific-calculator-pro", "Scientific calculator (several lines)", Category, (t, a) =>
            string.Join("\n", TextTools.SplitLines(t).Where(l => l.Trim().Length > 0).Select(l =>
            {
                try { return $"{l.Trim()} = {Fmt.N(Expression.Evaluate(l, a.Choice("angles") == "degrees"), 12).Replace(",", "")}"; }
                catch (ToolException e) { return $"{l.Trim()} : {e.Message}"; }
            })), new ToolParam("angles", "Angles in", ParamType.Choice, "degrees", ["degrees", "radians"]));

        yield return new GeneratorTool("percentage-calculator", "Percentage calculator", Category, a =>
        {
            double x = a.Number("x"), y = a.Number("y");
            return a.Choice("mode") switch
            {
                "x% of y" => $"{Fmt.N(x, 6)}% of {Fmt.N(y, 6)} = {Fmt.N(x / 100 * y, 6)}",
                "x is what % of y" => y == 0 ? throw new ToolException("Y can't be 0.") : $"{Fmt.N(x, 6)} is {Fmt.Pct(x / y * 100, 6)} of {Fmt.N(y, 6)}",
                "x is y% of what" => y == 0 ? throw new ToolException("Y can't be 0.") : $"{Fmt.N(x, 6)} is {Fmt.N(y, 6)}% of {Fmt.N(x / (y / 100), 6)}",
                "y plus x%" => $"{Fmt.N(y, 6)} + {Fmt.N(x, 6)}% = {Fmt.N(y * (1 + x / 100), 6)}",
                _ => $"{Fmt.N(y, 6)} - {Fmt.N(x, 6)}% = {Fmt.N(y * (1 - x / 100), 6)}",
            };
        }, new ToolParam("mode", "Question", ParamType.Choice, "x% of y", ["x% of y", "x is what % of y", "x is y% of what", "y plus x%", "y minus x%"]),
           Num("x", "X", "15"), Num("y", "Y", "200"));

        yield return new GeneratorTool("percentage-change", "Percentage change", Category, a =>
        {
            double from = a.Number("from"), to = a.Number("to");
            if (from == 0) throw new ToolException("The starting value can't be 0.");
            var change = (to - from) / Math.Abs(from) * 100;
            return Fmt.Report(("Change", (change >= 0 ? "+" : "") + Fmt.Pct(change, 4)), ("Difference", Fmt.N(to - from, 6)),
                ("Direction", change > 0 ? "increase" : change < 0 ? "decrease" : "no change"));
        }, Num("from", "From", "80"), Num("to", "To", "100"));

        yield return new TextTool("average-calculator", "Average calculator", Category, (t, _) =>
        {
            var n = Fmt.Numbers(t);
            var s = Stats.Of(n);
            return Fmt.Report(("Mean", Fmt.N(s.Mean, 6)), ("Median", Fmt.N(s.Median, 6)), ("Mode", s.Mode), ("Count", n.Count.ToString(Inv)), ("Sum", Fmt.N(n.Sum(), 6)));
        });
        yield return new TextTool("statistics-calculator", "Statistics calculator", Category, (t, _) => Stats.Of(Fmt.Numbers(t)).Report());
        yield return new TextTool("standard-deviation", "Standard deviation", Category, (t, _) =>
        {
            var s = Stats.Of(Fmt.Numbers(t));
            return Fmt.Report(("Sample standard deviation", Fmt.N(s.SampleSd, 6)), ("Population standard deviation", Fmt.N(s.PopulationSd, 6)),
                ("Sample variance", Fmt.N(s.SampleSd * s.SampleSd, 6)), ("Population variance", Fmt.N(s.PopulationSd * s.PopulationSd, 6)), ("Mean", Fmt.N(s.Mean, 6)));
        });
        yield return new TextTool("percentile-calculator", "Percentile calculator", Category, (t, a) =>
        {
            var n = Fmt.Numbers(t);
            var p = a.Number("percentile");
            return $"{Fmt.N(p, 4)}th percentile = {Fmt.N(Stats.Percentile(n, p), 6)}";
        }, Num("percentile", "Percentile", "90", 0, 100));
        yield return new TextTool("weighted-average", "Weighted average", Category, (t, _) =>
        {
            double sum = 0, weights = 0;
            foreach (var line in TextTools.SplitLines(t).Where(l => l.Trim().Length > 0))
            {
                var nums = Fmt.Numbers(line);
                if (nums.Count != 2) throw new ToolException($"Write each line as: value weight (got \"{line.Trim()}\").");
                sum += nums[0] * nums[1];
                weights += nums[1];
            }
            if (weights == 0) throw new ToolException("Type lines of: value weight.");
            return Fmt.Report(("Weighted average", Fmt.N(sum / weights, 6)), ("Total weight", Fmt.N(weights, 6)));
        });
        yield return new TextTool("gcd-lcm", "GCD and LCM", Category, (t, _) =>
        {
            var n = Fmt.Numbers(t).Select(v => v == Math.Floor(v) ? BigInteger.Abs(new BigInteger(v)) : throw new ToolException("Use whole numbers.")).ToList();
            var gcd = n.Aggregate(BigInteger.GreatestCommonDivisor);
            var lcm = n.Aggregate((x, y) => x == 0 || y == 0 ? 0 : x / BigInteger.GreatestCommonDivisor(x, y) * y);
            return Fmt.Report(("GCD", gcd.ToString(Inv)), ("LCM", lcm.ToString(Inv)));
        });

        yield return new GeneratorTool("ratio-calculator", "Ratio calculator", Category, a =>
        {
            double x = a.Number("a"), y = a.Number("b"), c = a.Number("c");
            var simple = Simplify(x, y);
            var rows = new List<(string, string)> { ("Simplest form", simple), ("As a decimal", y == 0 ? "undefined" : Fmt.N(x / y, 6)) };
            if (c != 0 && x != 0) rows.Add(($"{Fmt.N(x, 6)} : {Fmt.N(y, 6)} = {Fmt.N(c, 6)} : ?", Fmt.N(c * y / x, 6)));
            return Fmt.Report([.. rows]);
        }, Num("a", "A", "16"), Num("b", "B", "9"), Num("c", "Scale A to (optional)", "1920"));

        yield return new GeneratorTool("proportion-calculator", "Proportion calculator (a/b = c/x)", Category, a =>
        {
            double x = a.Number("a"), y = a.Number("b"), c = a.Number("c");
            if (x == 0) throw new ToolException("A can't be 0.");
            return $"{Fmt.N(x, 6)} / {Fmt.N(y, 6)} = {Fmt.N(c, 6)} / {Fmt.N(c * y / x, 6)}\nx = {Fmt.N(c * y / x, 6)}";
        }, Num("a", "A", "3"), Num("b", "B", "4"), Num("c", "C", "9"));

        yield return new GeneratorTool("fraction-calculator", "Fraction calculator", Category, a =>
        {
            var x = Fraction.Parse(a.Text("a"));
            var y = Fraction.Parse(a.Text("b"));
            var r = a.Choice("operation") switch { "+" => x + y, "-" => x - y, "×" => x * y, _ => x / y };
            return Fmt.Report(("Result", r.ToString()), ("Mixed number", r.Mixed()), ("Decimal", Fmt.N((double)r.Num / (double)r.Den, 10)));
        }, new ToolParam("a", "First fraction (e.g. 1/2 or 1 1/2)", ParamType.Text, "1/2"),
           new ToolParam("operation", "Operation", ParamType.Choice, "+", ["+", "-", "×", "÷"]),
           new ToolParam("b", "Second fraction", ParamType.Text, "1/3"));

        yield return new GeneratorTool("prime-checker", "Prime checker", Category, a =>
        {
            var text = a.Text("number").Trim();
            if (!BigInteger.TryParse(text, NumberStyles.Integer, Inv, out var n) || n < 0) throw new ToolException("Type a whole number, 0 or more.");
            if (n > ulong.MaxValue) throw new ToolException("That number is too large to check here.");
            var v = (ulong)n;
            var factors = Factor(v);
            var prime = v > 1 && factors.Count == 1;
            var next = v + 1;
            while (!IsPrime(next)) next++;
            return Fmt.Report(("Prime", prime ? "yes" : "no"),
                ("Prime factors", v < 2 ? "none" : string.Join(" × ", factors.GroupBy(f => f).Select(g => g.Count() > 1 ? $"{g.Key}^{g.Count()}" : g.Key.ToString(Inv)))),
                ("Next prime", next.ToString(Inv)));
        }, new ToolParam("number", "Number", ParamType.Text, "97"));

        yield return new GeneratorTool("factorial-calculator", "Factorial calculator", Category, a =>
        {
            var n = a.Int("n");
            var f = BigInteger.One;
            for (var i = 2; i <= n; i++) f *= i;
            var digits = f.ToString(Inv);
            return Fmt.Report(($"{n}!", digits.Length > 2000 ? digits[..60] + $"... ({digits.Length} digits)" : digits), ("Digits", digits.Length.ToString(Inv)));
        }, Num("n", "n", "20", 0, 10000));

        yield return new GeneratorTool("exponent-calculator", "Exponent calculator", Category, a =>
        {
            double b = a.Number("base"), e = a.Number("exponent");
            if (b == Math.Floor(b) && e == Math.Floor(e) && e >= 0 && e <= 2000 && Math.Abs(b) < 1e15)
            {
                var exact = BigInteger.Pow(new BigInteger(b), (int)e).ToString(Inv);
                if (exact.Length <= 400) return Fmt.Report(($"{Fmt.N(b, 6)}^{Fmt.N(e, 6)}", exact), ("Digits", exact.TrimStart('-').Length.ToString(Inv)));
            }
            return $"{Fmt.N(b, 6)}^{Fmt.N(e, 6)} = {Math.Pow(b, e).ToString("G15", Inv)}";
        }, Num("base", "Base", "2"), Num("exponent", "Exponent", "10"));

        yield return new GeneratorTool("logarithm-calculator", "Logarithm calculator", Category, a =>
        {
            var x = a.Number("value");
            if (x <= 0) throw new ToolException("The value must be more than 0.");
            var baseText = a.Text("base").Trim().ToLowerInvariant();
            var b = baseText == "e" ? Math.E : double.TryParse(baseText, NumberStyles.Float, Inv, out var bb) && bb > 0 && bb != 1 ? bb : throw new ToolException("The base must be a positive number other than 1, or e.");
            return Fmt.Report(($"log base {baseText}", Fmt.N(Math.Log(x) / Math.Log(b), 12)), ("ln", Fmt.N(Math.Log(x), 12)), ("log10", Fmt.N(Math.Log10(x), 12)), ("log2", Fmt.N(Math.Log2(x), 12)));
        }, Num("value", "Value", "1000"), new ToolParam("base", "Base (number or e)", ParamType.Text, "10"));

        yield return new GeneratorTool("modulo-calculator", "Modulo calculator", Category, a =>
        {
            double x = a.Number("a"), m = a.Number("b");
            if (m == 0) throw new ToolException("Can't divide by 0.");
            var rem = x % m;
            var mod = ((x % m) + m) % m;
            return Fmt.Report(($"{Fmt.N(x, 6)} mod {Fmt.N(m, 6)}", Fmt.N(mod, 10)), ("Remainder (sign of a, like C# and JavaScript)", Fmt.N(rem, 10)), ("Whole times", Fmt.N(Math.Floor(x / m), 0)));
        }, Num("a", "A", "17"), Num("b", "B", "5"));

        yield return new GeneratorTool("quadratic-solver", "Quadratic equation solver", Category, a =>
        {
            double qa = a.Number("a"), qb = a.Number("b"), qc = a.Number("c");
            if (qa == 0) throw new ToolException("A can't be 0 (that is not a quadratic).");
            var d = qb * qb - 4 * qa * qc;
            var rows = new List<(string, string)> { ("Discriminant", Fmt.N(d, 10)) };
            if (d > 0) { rows.Add(("x1", Fmt.N((-qb + Math.Sqrt(d)) / (2 * qa), 10))); rows.Add(("x2", Fmt.N((-qb - Math.Sqrt(d)) / (2 * qa), 10))); }
            else if (d == 0) rows.Add(("x", Fmt.N(-qb / (2 * qa), 10)));
            else
            {
                var re = Fmt.N(-qb / (2 * qa), 10);
                var im = Fmt.N(Math.Sqrt(-d) / (2 * Math.Abs(qa)), 10);
                rows.Add(("x1", $"{re} + {im}i")); rows.Add(("x2", $"{re} - {im}i"));
            }
            var vx = -qb / (2 * qa);
            rows.Add(("Vertex", $"({Fmt.N(vx, 10)}, {Fmt.N(qa * vx * vx + qb * vx + qc, 10)})"));
            return Fmt.Report([.. rows]);
        }, Num("a", "a", "1"), Num("b", "b", "-3"), Num("c", "c", "2"));

        yield return new GeneratorTool("golden-ratio", "Golden ratio", Category, a =>
        {
            const double Phi = 1.6180339887498949;
            var v = a.Number("value");
            return Fmt.Report(("Longer part (value / φ)", Fmt.N(v / Phi, 4)), ("Shorter part", Fmt.N(v - v / Phi, 4)), ("Value × φ", Fmt.N(v * Phi, 4)), ("φ", "1.6180339887"));
        }, Num("value", "Value", "100"));

        yield return new GeneratorTool("rule-of-72", "Rule of 72", Category, a =>
        {
            var r = a.Number("rate");
            if (r <= 0) throw new ToolException("The rate must be more than 0.");
            return Fmt.Report(("Years to double (rule of 72)", Fmt.N(72 / r, 2)), ("Exact years to double", Fmt.N(Math.Log(2) / Math.Log(1 + r / 100), 2)));
        }, Num("rate", "Yearly return (%)", "8", 0.01, 1000));

        yield return new GeneratorTool("number-base-converter", "Number base converter", Category, a =>
        {
            var n = Bases.Parse(a.Text("value"), a.Int("from"));
            var to = a.Int("to");
            return Fmt.Report(("Binary", Bases.Format(n, 2)), ("Octal", Bases.Format(n, 8)), ("Decimal", n.ToString(Inv)), ("Hex", Bases.Format(n, 16)),
                ($"Base {to}", Bases.Format(n, to)));
        }, new ToolParam("value", "Number", ParamType.Text, "255"), Num("from", "From base", "10", 2, 36), Num("to", "Also show base", "36", 2, 36));

        yield return new TextTool("roman-numerals", "Roman numerals", Category, (t, _) =>
        {
            var s = t.Trim();
            return int.TryParse(s, NumberStyles.Integer, Inv, out var n) ? Roman.To(n) : Roman.From(s).ToString(Inv);
        });

        yield return new GeneratorTool("number-to-words", "Number to words", Category, a =>
            Words.Number(a.Text("number"), a.Choice("system") == "south asian"),
            new ToolParam("number", "Number", ParamType.Text, "1234567.89"),
            new ToolParam("system", "Large numbers", ParamType.Choice, "international", ["international", "south asian"]));

        yield return new GeneratorTool("amount-in-words", "Amount in words (cheques, invoices)", Category, a =>
            Words.Amount(a.Text("amount"), a.Text("major"), a.Text("minor"), a.Choice("system") == "south asian"),
            new ToolParam("amount", "Amount", ParamType.Text, "1250.50"), new ToolParam("major", "Currency", ParamType.Text, "dollars"),
            new ToolParam("minor", "Cents name", ParamType.Text, "cents"),
            new ToolParam("system", "Large numbers", ParamType.Choice, "international", ["international", "south asian"]));
    }

    private static string Simplify(double a, double b)
    {
        if (a == Math.Floor(a) && b == Math.Floor(b) && a != 0 && b != 0)
        {
            var g = (double)BigInteger.GreatestCommonDivisor(new BigInteger(a), new BigInteger(b));
            return $"{Fmt.N(a / g, 0).Replace(",", "")} : {Fmt.N(b / g, 0).Replace(",", "")}";
        }
        return b == 0 ? "undefined" : $"{Fmt.N(a / b, 4)} : 1";
    }

    public static bool IsPrime(ulong n)
    {
        if (n < 2) return false;
        foreach (var p in new ulong[] { 2, 3, 5, 7, 11, 13, 17, 19, 23, 29, 31, 37 })
        {
            if (n == p) return true;
            if (n % p == 0) return false;
        }
        var d = n - 1;
        var s = 0;
        while (d % 2 == 0) { d /= 2; s++; }
        foreach (ulong w in new ulong[] { 2, 3, 5, 7, 11, 13, 17, 19, 23, 29, 31, 37 }) // deterministic for 64-bit
        {
            var x = (ulong)BigInteger.ModPow(w, d, n);
            if (x == 1 || x == n - 1) continue;
            var composite = true;
            for (var r = 1; r < s && composite; r++)
            {
                x = (ulong)BigInteger.ModPow(x, 2, n);
                if (x == n - 1) composite = false;
            }
            if (composite) return false;
        }
        return true;
    }

    /// <summary>Prime factors in order. Trial division up to a million, then the rest is checked for primality.</summary>
    public static List<ulong> Factor(ulong n)
    {
        var f = new List<ulong>();
        if (n < 2) return f;
        for (ulong p = 2; p <= 1_000_000 && p * p <= n; p += p == 2 ? 1UL : 2UL)
            while (n % p == 0) { f.Add(p); n /= p; }
        if (n > 1) f.Add(n); // prime, or a product of two large primes (shown as one factor)
        return f;
    }
}

public sealed record Stats(List<double> Sorted, double Mean, double Median, string Mode, double SampleSd, double PopulationSd)
{
    public static Stats Of(List<double> values)
    {
        var sorted = values.Order().ToList();
        var mean = sorted.Average();
        var n = sorted.Count;
        var median = n % 2 == 1 ? sorted[n / 2] : (sorted[n / 2 - 1] + sorted[n / 2]) / 2;
        var groups = sorted.GroupBy(v => v).Select(g => (g.Key, Count: g.Count())).ToList();
        var top = groups.Max(g => g.Count);
        var mode = top == 1 ? "none (every value appears once)" : string.Join(", ", groups.Where(g => g.Count == top).Select(g => Fmt.N(g.Key, 6)));
        var ss = sorted.Sum(v => (v - mean) * (v - mean));
        return new Stats(sorted, mean, median, mode, n > 1 ? Math.Sqrt(ss / (n - 1)) : 0, Math.Sqrt(ss / n));
    }

    /// <summary>Linear interpolation between closest ranks (the method spreadsheets use for PERCENTILE.INC).</summary>
    public static double Percentile(List<double> values, double p)
    {
        var s = values.Order().ToList();
        var rank = p / 100 * (s.Count - 1);
        var lo = (int)Math.Floor(rank);
        var hi = Math.Min(lo + 1, s.Count - 1);
        return s[lo] + (s[hi] - s[lo]) * (rank - lo);
    }

    public string Report() => Fmt.Report(
        ("Count", Sorted.Count.ToString(CultureInfo.InvariantCulture)), ("Sum", Fmt.N(Sorted.Sum(), 6)), ("Mean", Fmt.N(Mean, 6)),
        ("Median", Fmt.N(Median, 6)), ("Mode", Mode), ("Min", Fmt.N(Sorted[0], 6)), ("Max", Fmt.N(Sorted[^1], 6)),
        ("Range", Fmt.N(Sorted[^1] - Sorted[0], 6)), ("Q1", Fmt.N(Percentile(Sorted, 25), 6)), ("Q3", Fmt.N(Percentile(Sorted, 75), 6)),
        ("Sample standard deviation", Fmt.N(SampleSd, 6)), ("Population standard deviation", Fmt.N(PopulationSd, 6)),
        ("Sample variance", Fmt.N(SampleSd * SampleSd, 6)));
}

public readonly record struct Fraction(BigInteger Num, BigInteger Den)
{
    public static Fraction Of(BigInteger n, BigInteger d)
    {
        if (d == 0) throw new ToolException("Can't divide by zero.");
        if (d < 0) (n, d) = (-n, -d);
        var g = BigInteger.GreatestCommonDivisor(n, d);
        return g > 1 ? new(n / g, d / g) : new(n, d);
    }

    /// <summary>"3/4", "1 1/2", "-2", "0.75".</summary>
    public static Fraction Parse(string text)
    {
        var t = text.Trim();
        var parts = t.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        try
        {
            if (parts.Length == 2)
            {
                var whole = BigInteger.Parse(parts[0], CultureInfo.InvariantCulture);
                var f = Parse(parts[1]);
                return whole < 0 || parts[0].StartsWith('-') ? Of(whole * f.Den - f.Num, f.Den) : Of(whole * f.Den + f.Num, f.Den);
            }
            if (t.Contains('/'))
            {
                var p = t.Split('/');
                return Of(BigInteger.Parse(p[0].Trim(), CultureInfo.InvariantCulture), BigInteger.Parse(p[1].Trim(), CultureInfo.InvariantCulture));
            }
            if (t.Contains('.'))
            {
                var decimals = t.Length - t.IndexOf('.') - 1;
                return Of(BigInteger.Parse(t.Replace(".", ""), CultureInfo.InvariantCulture), BigInteger.Pow(10, decimals));
            }
            return Of(BigInteger.Parse(t, CultureInfo.InvariantCulture), 1);
        }
        catch (FormatException) { throw new ToolException($"\"{text}\" is not a fraction. Write it like 3/4 or 1 1/2."); }
    }

    public static Fraction operator +(Fraction a, Fraction b) => Of(a.Num * b.Den + b.Num * a.Den, a.Den * b.Den);
    public static Fraction operator -(Fraction a, Fraction b) => Of(a.Num * b.Den - b.Num * a.Den, a.Den * b.Den);
    public static Fraction operator *(Fraction a, Fraction b) => Of(a.Num * b.Num, a.Den * b.Den);
    public static Fraction operator /(Fraction a, Fraction b) => Of(a.Num * b.Den, a.Den * b.Num);

    public override string ToString() => Den == 1 ? Num.ToString(CultureInfo.InvariantCulture) : $"{Num}/{Den}";

    public string Mixed()
    {
        var whole = BigInteger.DivRem(BigInteger.Abs(Num), Den, out var rest);
        var sign = Num < 0 ? "-" : "";
        return rest == 0 ? $"{sign}{whole}" : whole == 0 ? ToString() : $"{sign}{whole} {rest}/{Den}";
    }
}

public static class Bases
{
    private const string Digits = "0123456789abcdefghijklmnopqrstuvwxyz";

    public static BigInteger Parse(string text, int fromBase)
    {
        var t = text.Trim().Replace("_", "").Replace(" ", "").ToLowerInvariant();
        var negative = t.StartsWith('-');
        if (negative) t = t[1..];
        if (fromBase == 16 && t.StartsWith("0x")) t = t[2..];
        else if (fromBase == 2 && t.StartsWith("0b")) t = t[2..];
        else if (fromBase == 8 && t.StartsWith("0o")) t = t[2..];
        if (t.Length == 0) throw new ToolException("Type a number.");
        var n = BigInteger.Zero;
        foreach (var c in t)
        {
            var d = Digits.IndexOf(c);
            if (d < 0 || d >= fromBase) throw new ToolException($"'{c}' is not a digit in base {fromBase}.");
            n = n * fromBase + d;
        }
        return negative ? -n : n;
    }

    public static string Format(BigInteger n, int toBase)
    {
        if (n.IsZero) return "0";
        var negative = n < 0;
        n = BigInteger.Abs(n);
        var sb = new StringBuilder();
        while (n > 0) { sb.Insert(0, Digits[(int)(n % toBase)]); n /= toBase; }
        return (negative ? "-" : "") + (toBase == 16 ? sb.ToString().ToUpperInvariant() : sb.ToString());
    }
}

public static class Roman
{
    private static readonly (int Value, string Symbol)[] Table =
        [(1000, "M"), (900, "CM"), (500, "D"), (400, "CD"), (100, "C"), (90, "XC"), (50, "L"), (40, "XL"), (10, "X"), (9, "IX"), (5, "V"), (4, "IV"), (1, "I")];

    public static string To(int n)
    {
        if (n is < 1 or > 3999) throw new ToolException("Roman numerals go from 1 to 3999.");
        var sb = new StringBuilder();
        foreach (var (v, s) in Table)
            while (n >= v) { sb.Append(s); n -= v; }
        return sb.ToString();
    }

    public static int From(string text)
    {
        var t = text.Trim().ToUpperInvariant();
        var n = 0;
        var i = 0;
        foreach (var (v, s) in Table)
            while (t[i..].StartsWith(s, StringComparison.Ordinal)) { n += v; i += s.Length; }
        if (i != t.Length || n == 0 || To(n) != t) throw new ToolException($"\"{text}\" is not a Roman numeral (or a number).");
        return n;
    }
}

public static class Words
{
    private static readonly string[] Ones =
        ["zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen"];
    private static readonly string[] Tens = ["", "", "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety"];
    private static readonly string[] Scales = ["", "thousand", "million", "billion", "trillion", "quadrillion", "quintillion", "sextillion", "septillion", "octillion", "nonillion", "decillion"];

    private static string Below1000(int n)
    {
        var parts = new List<string>();
        if (n >= 100) { parts.Add($"{Ones[n / 100]} hundred"); n %= 100; }
        if (n >= 20) parts.Add(Tens[n / 10] + (n % 10 > 0 ? "-" + Ones[n % 10] : ""));
        else if (n > 0) parts.Add(Ones[n]);
        return string.Join(" ", parts);
    }

    public static string Whole(BigInteger n, bool southAsian = false)
    {
        if (n.IsZero) return "zero";
        if (n < 0) return "minus " + Whole(-n, southAsian);
        var parts = new List<string>();
        if (southAsian)
        {
            // crore (10^7) repeats: 1,23,45,67,890 = one crore twenty-three lakh ...
            var crores = n / 10_000_000;
            var rest = (int)(n % 10_000_000);
            if (crores > 0) parts.Add(Whole(crores, true) + " crore");
            if (rest / 100_000 > 0) parts.Add(Below1000(rest / 100_000) + " lakh");
            if (rest / 1000 % 100 > 0) parts.Add(Below1000(rest / 1000 % 100) + " thousand");
            if (rest % 1000 > 0) parts.Add(Below1000(rest % 1000));
            return string.Join(" ", parts);
        }
        var scale = 0;
        while (n > 0)
        {
            var chunk = (int)(n % 1000);
            if (chunk > 0)
            {
                if (scale >= Scales.Length) throw new ToolException("That number is too large.");
                parts.Insert(0, Below1000(chunk) + (scale > 0 ? " " + Scales[scale] : ""));
            }
            n /= 1000;
            scale++;
        }
        return string.Join(" ", parts);
    }

    private static (BigInteger Whole, string Fraction, bool Negative) Split(string text)
    {
        var t = text.Trim().Replace(",", "").Replace(" ", "");
        var negative = t.StartsWith('-');
        t = t.TrimStart('-', '+');
        var dot = t.IndexOf('.');
        var whole = dot < 0 ? t : t[..dot];
        var frac = dot < 0 ? "" : t[(dot + 1)..];
        if (whole.Length == 0) whole = "0";
        if (!whole.All(char.IsAsciiDigit) || !frac.All(char.IsAsciiDigit)) throw new ToolException($"\"{text}\" is not a number.");
        return (BigInteger.Parse(whole, CultureInfo.InvariantCulture), frac, negative);
    }

    public static string Number(string text, bool southAsian = false)
    {
        var (whole, frac, negative) = Split(text);
        var words = Whole(whole, southAsian);
        if (frac.Length > 0) words += " point " + string.Join(" ", frac.Select(c => Ones[c - '0']));
        return Capital((negative ? "minus " : "") + words);
    }

    public static string Amount(string text, string major, string minor, bool southAsian = false)
    {
        var (whole, frac, negative) = Split(text);
        var cents = frac.Length == 0 ? 0 : (int)Math.Round(double.Parse("0." + frac, CultureInfo.InvariantCulture) * 100);
        if (cents == 100) { whole += 1; cents = 0; }
        var words = $"{Whole(whole, southAsian)} {major}".Trim();
        if (cents > 0) words += $" and {Below1000(cents)} {minor}".TrimEnd();
        return Capital((negative ? "minus " : "") + words + " only");
    }

    private static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
}

/// <summary>A small, safe expression evaluator: + - * / ^ %, brackets, functions (sin, sqrt, log...), constants pi and e, and n!.</summary>
public sealed class Expression
{
    private readonly string _s;
    private readonly bool _degrees;
    private int _i;

    private Expression(string s, bool degrees) { _s = s; _degrees = degrees; }

    public static double Evaluate(string text, bool degrees = true)
    {
        var t = text.Replace("×", "*").Replace("÷", "/").Replace("−", "-").Replace("π", "pi").Replace("√", "sqrt").Trim();
        if (t.Length == 0) throw new ToolException("Type a calculation, e.g. 2 * (3 + 4).");
        var e = new Expression(t, degrees);
        var v = e.Sum();
        e.Skip();
        if (e._i < t.Length) throw new ToolException($"Didn't understand \"{t[e._i..]}\".");
        return v;
    }

    private void Skip() { while (_i < _s.Length && char.IsWhiteSpace(_s[_i])) _i++; }
    private bool Eat(char c) { Skip(); if (_i < _s.Length && _s[_i] == c) { _i++; return true; } return false; }

    private double Sum()
    {
        var v = Product();
        while (true)
        {
            if (Eat('+')) v += Product();
            else if (Eat('-')) v -= Product();
            else return v;
        }
    }

    private double Product()
    {
        var v = Unary();
        while (true)
        {
            if (Eat('*')) v *= Unary();
            else if (Eat('/')) { var d = Unary(); v = d == 0 ? throw new ToolException("Can't divide by zero.") : v / d; }
            else if (Eat('%')) { var d = Unary(); v = d == 0 ? throw new ToolException("Can't divide by zero.") : v % d; }
            else
            {
                Skip(); // implicit multiplication: 2pi, 3(4+1)
                if (_i < _s.Length && (_s[_i] == '(' || char.IsLetter(_s[_i]))) v *= Unary();
                else return v;
            }
        }
    }

    private double Unary() => Eat('-') ? -Unary() : Eat('+') ? Unary() : Power();

    private double Power()
    {
        var b = Postfix();
        return Eat('^') ? Math.Pow(b, Unary()) : b; // right associative
    }

    private double Postfix()
    {
        var v = Atom();
        while (Eat('!'))
        {
            if (v < 0 || v != Math.Floor(v) || v > 170) throw new ToolException("Factorial needs a whole number from 0 to 170.");
            double f = 1;
            for (var k = 2; k <= v; k++) f *= k;
            v = f;
        }
        return v;
    }

    private double Atom()
    {
        Skip();
        if (Eat('('))
        {
            var v = Sum();
            if (!Eat(')')) throw new ToolException("A bracket is not closed.");
            return v;
        }
        var start = _i;
        if (_i < _s.Length && (char.IsDigit(_s[_i]) || _s[_i] == '.'))
        {
            while (_i < _s.Length && (char.IsDigit(_s[_i]) || _s[_i] == '.')) _i++;
            if (_i < _s.Length && (_s[_i] == 'e' || _s[_i] == 'E') && _i + 1 < _s.Length && (char.IsDigit(_s[_i + 1]) || _s[_i + 1] is '-' or '+'))
            {
                _i += 2;
                while (_i < _s.Length && char.IsDigit(_s[_i])) _i++;
            }
            return double.TryParse(_s[start.._i], NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : throw new ToolException($"\"{_s[start.._i]}\" is not a number.");
        }
        while (_i < _s.Length && char.IsLetterOrDigit(_s[_i])) _i++;
        var name = _s[start.._i].ToLowerInvariant();
        if (name.Length == 0) throw new ToolException(_i < _s.Length ? $"Didn't expect \"{_s[_i]}\"." : "The calculation ends too early.");
        switch (name)
        {
            case "pi": return Math.PI;
            case "e": return Math.E;
            case "tau": return Math.Tau;
        }
        var arg = Atom();
        double Rad(double x) => _degrees ? x * Math.PI / 180 : x;
        double Deg(double x) => _degrees ? x * 180 / Math.PI : x;
        return name switch
        {
            "sin" => Clean(Math.Sin(Rad(arg))), "cos" => Clean(Math.Cos(Rad(arg))), "tan" => Clean(Math.Tan(Rad(arg))),
            "asin" => Deg(Math.Asin(arg)), "acos" => Deg(Math.Acos(arg)), "atan" => Deg(Math.Atan(arg)),
            "sinh" => Math.Sinh(arg), "cosh" => Math.Cosh(arg), "tanh" => Math.Tanh(arg),
            "sqrt" => arg < 0 ? throw new ToolException("Can't take the square root of a negative number.") : Math.Sqrt(arg),
            "cbrt" => Math.Cbrt(arg), "abs" => Math.Abs(arg), "exp" => Math.Exp(arg),
            "ln" => Log(arg, Math.Log), "log" => Log(arg, Math.Log10), "log2" => Log(arg, Math.Log2),
            "floor" => Math.Floor(arg), "ceil" => Math.Ceiling(arg), "round" => Math.Round(arg, MidpointRounding.AwayFromZero),
            _ => throw new ToolException($"Unknown function \"{name}\"."),
        };
    }

    private static double Log(double x, Func<double, double> f) => x <= 0 ? throw new ToolException("Logarithms need a number above 0.") : f(x);

    /// <summary>sin(180°) should be 0, not 1.2e-16.</summary>
    private static double Clean(double v) => Math.Abs(v) < 1e-12 ? 0 : v;
}
