using Tools.Core.Toolkit;
using Tools.Engines;
using Tools.Engines.Toolkit;
using Xunit;

namespace Tools.Core.Tests;

public class CalcToolsTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("tools-calc").FullName;
    private readonly ToolCatalog _catalog = EngineRegistry.CreateTools();
    public void Dispose() => Directory.Delete(_dir, true);

    private async Task<string> Text(string id, string? text = null, params (string Key, string Value)[] values) =>
        (await _catalog.Get(id).RunAsync(new ToolRequest(text, null, values.ToDictionary(v => v.Key, v => v.Value), _dir))).Text!;

    [Theory]
    [InlineData("2 + 3 * 4", 14)]
    [InlineData("(2 + 3) * 4", 20)]
    [InlineData("2^3^2", 512)]
    [InlineData("-2^2", -4)]
    [InlineData("sqrt(16) + 5!", 124)]
    [InlineData("sin(90) + cos(180)", 0)]
    [InlineData("2pi", 6.283185307179586)]
    [InlineData("10 % 4", 2)]
    [InlineData("1.5e3 / 3", 500)]
    public void Expressions(string text, double expected) => Assert.Equal(expected, Expression.Evaluate(text), 9);

    [Fact]
    public void Bad_expressions_explain_themselves()
    {
        Assert.Throws<ToolException>(() => Expression.Evaluate("2 +"));
        Assert.Throws<ToolException>(() => Expression.Evaluate("(1"));
        Assert.Throws<ToolException>(() => Expression.Evaluate("1/0"));
        Assert.Throws<ToolException>(() => Expression.Evaluate("foo(2)"));
    }

    [Fact]
    public void Numbers_words_and_bases()
    {
        Assert.Equal("MCMXCIV", Roman.To(1994));
        Assert.Equal(1994, Roman.From("mcmxciv"));
        Assert.Throws<ToolException>(() => Roman.From("IIII"));
        Assert.Equal("One thousand two hundred thirty-four point five six", Words.Number("1234.56"));
        Assert.Equal("One crore twenty-three lakh forty-five thousand six hundred seventy-eight", Words.Number("12345678", southAsian: true));
        Assert.Equal("One thousand two hundred fifty dollars and fifty cents only", Words.Amount("1250.50", "dollars", "cents"));
        Assert.Equal("FF", Bases.Format(Bases.Parse("11111111", 2), 16));
        Assert.Equal(255, (int)Bases.Parse("0xff", 16));
        Assert.Equal("5/6", (Fraction.Parse("1/2") + Fraction.Parse("1/3")).ToString());
        Assert.Equal("1 1/2", Fraction.Parse("3/2").Mixed());
        Assert.Equal("-3/2", Fraction.Parse("-1 1/2").ToString());
        Assert.True(MathTools.IsPrime(1_000_000_007));
        Assert.False(MathTools.IsPrime(1_000_000_007UL * 3));
        Assert.Equal([2UL, 2UL, 3UL, 5UL], MathTools.Factor(60));
    }

    [Fact]
    public void Statistics()
    {
        var s = Stats.Of([2, 4, 4, 4, 5, 5, 7, 9]);
        Assert.Equal(5, s.Mean);
        Assert.Equal(4.5, s.Median);
        Assert.Equal(2, s.PopulationSd, 9);
        Assert.Equal("4", s.Mode);
        Assert.Equal(4, Stats.Percentile([1, 2, 3, 4, 5], 75));
    }

    [Fact]
    public async Task Money_calculators()
    {
        Assert.Equal(1887.12, MoneyTools.Payment(100000, 5, 60), 2);
        Assert.Equal(1000, MoneyTools.Payment(12000, 0, 12), 6);
        Assert.Contains("Monthly payment: 1,887.12", await Text("loan-calculator", null, ("amount", "100000"), ("rate", "5"), ("months", "60")));
        Assert.Contains("Final balance: 11,000.00", await Text("compound-interest", null, ("principal", "10000"), ("rate", "10"), ("years", "1"), ("compounding", "1")));
        Assert.Contains("Each person pays: 57.50", await Text("tip-calculator", null, ("bill", "100"), ("tip", "15"), ("people", "2")));
        Assert.Contains("Tax: 20.00", await Text("vat-calculator", null, ("amount", "120"), ("rate", "20"), ("mode", "remove")));
        Assert.Contains("BMI: 22.9", await Text("bmi-calculator", null, ("weight", "70"), ("height", "175")));
        Assert.Contains("Pace per km: 5:30", await Text("pace-calculator", null, ("distance", "10"), ("time", "55:00")));
        Assert.Contains("CAGR: 14.87%", await Text("cagr-calculator", null, ("start", "10000"), ("end", "20000"), ("years", "5")));
        Assert.Equal("CTR: 2.5%", await Text("ctr-calculator", null, ("clicks", "250"), ("impressions", "10000")));
        Assert.Contains("x1: 2", await Text("quadratic-solver"));
        Assert.Contains("GCD: 6", await Text("gcd-lcm", "12 18 24"));
        Assert.Contains("Mean: 2", await Text("average-calculator", "1, 2, 3"));
        Assert.Equal("7", await Text("scientific-calculator", "1 + 2 * 3"));
    }

    [Fact]
    public async Task Every_calculator_runs_with_its_defaults()
    {
        foreach (var tool in _catalog.All.Where(t => t.Category is MathTools.Category or MoneyTools.Category or MoneyTools.Marketing or MoneyTools.Health && t.Input == ToolInput.None))
        {
            var result = await tool.RunAsync(new ToolRequest(null, null, null, _dir));
            Assert.False(string.IsNullOrWhiteSpace(result.Text), tool.Id);
            Assert.DoesNotContain("NaN", result.Text);
        }
    }

    [Fact]
    public async Task Qr_codes_and_barcodes_round_trip()
    {
        var qr = (await _catalog.Get("qr-generator").RunAsync(new ToolRequest("https://example.com/ünïcode", null, null, _dir))).Files[0];
        Assert.Contains("[QR-CODE] https://example.com/ünïcode", (await _catalog.Get("qr-scanner").RunAsync(new ToolRequest(null, [qr]))).Text);

        var wifi = (await _catalog.Get("wifi-qr").RunAsync(new ToolRequest(null, null, new Dictionary<string, string> { ["ssid"] = "Home;Net", ["password"] = "p:ss" }, _dir))).Files[0];
        Assert.Contains(@"WIFI:T:WPA;S:Home\;Net;P:p\:ss;;", (await _catalog.Get("qr-scanner").RunAsync(new ToolRequest(null, [wifi]))).Text);

        var ean = (await _catalog.Get("ean-barcode").RunAsync(new ToolRequest("400638133393", null, null, _dir))).Files[0];
        Assert.Contains("4006381333931", (await _catalog.Get("qr-scanner").RunAsync(new ToolRequest(null, [ean]))).Text);
        Assert.Equal("4006381333931", QrTools.Gtin("400638133393", 13));
        Assert.Throws<ToolException>(() => QrTools.Gtin("4006381333932", 13));

        var code128 = (await _catalog.Get("barcode-generator").RunAsync(new ToolRequest("ABC-123", null, null, _dir))).Files[0];
        Assert.Contains("ABC-123", (await _catalog.Get("qr-scanner").RunAsync(new ToolRequest(null, [code128]))).Text);

        var svg = (await _catalog.Get("qr-generator").RunAsync(new ToolRequest("hi", null, new Dictionary<string, string> { ["format"] = "svg" }, _dir))).Files[0];
        Assert.StartsWith("<svg", File.ReadAllText(svg));
        Assert.Contains("BEGIN:VCARD", QrTools.VCard(new ToolArgs([new ToolParam("name", "Name")], new Dictionary<string, string> { ["name"] = "Ada Lovelace" })));
    }
}
