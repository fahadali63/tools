using System.Text.Json;
using SkiaSharp;
using Tools.Core.Conversion;
using Tools.Engines;
using Xunit;

namespace Tools.Core.Tests;

public class EngineTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("tools-engines").FullName;
    private readonly ConversionService _service = new(new RoutePlanner(EngineRegistry.CreateAll()));

    public void Dispose() => Directory.Delete(_dir, true);

    private string Write(string name, string text)
    {
        var path = Path.Combine(_dir, name);
        File.WriteAllText(path, text);
        return path;
    }

    private async Task<string> Convert(string source, string target)
    {
        var result = await _service.ConvertAsync(source, target);
        Assert.True(result.Succeeded, result.Error);
        return result.Output!;
    }

    [Fact]
    public async Task Json_to_yaml_and_back_keeps_types()
    {
        var json = Write("a.json", """{"name":"x","count":3,"ok":true,"tags":["a","b"],"nested":{"n":1.5}}""");
        var yaml = await Convert(json, "yaml");
        var back = await Convert(yaml, "json");
        using var doc = JsonDocument.Parse(File.ReadAllText(back));
        Assert.Equal("x", doc.RootElement.GetProperty("name").GetString());
        Assert.Equal(3, doc.RootElement.GetProperty("count").GetInt64());
        Assert.True(doc.RootElement.GetProperty("ok").GetBoolean());
        Assert.Equal("b", doc.RootElement.GetProperty("tags")[1].GetString());
        Assert.Equal(1.5, doc.RootElement.GetProperty("nested").GetProperty("n").GetDouble());
    }

    [Fact]
    public async Task Csv_with_quotes_and_commas_round_trips_through_json()
    {
        var csv = Write("t.csv", "name,note\r\nAda,\"likes, commas\"\r\nBob,\"said \"\"hi\"\"\"\r\n");
        var json = await Convert(csv, "json");
        using var doc = JsonDocument.Parse(File.ReadAllText(json));
        Assert.Equal("likes, commas", doc.RootElement[0].GetProperty("note").GetString());
        Assert.Equal("said \"hi\"", doc.RootElement[1].GetProperty("note").GetString());

        var back = await Convert(json, "csv");
        Assert.Equal(DataConverter.ParseCsv(File.ReadAllText(csv)), DataConverter.ParseCsv(File.ReadAllText(back)));
    }

    [Fact]
    public async Task Yaml_reaches_csv_by_chaining_through_json()
    {
        var yaml = Write("rows.yaml", "- name: Ada\n  age: 36\n- name: Bob\n  age: 41\n");
        var csv = await Convert(yaml, "csv");
        Assert.Equal([["name", "age"], ["Ada", "36"], ["Bob", "41"]], DataConverter.ParseCsv(File.ReadAllText(csv)));
    }

    [Fact]
    public async Task Markdown_becomes_html_and_text()
    {
        var md = Write("n.md", "# Title\n\nSome *words* here.\n");
        Assert.Contains("<h1", File.ReadAllText(await Convert(md, "html")));
        Assert.Contains("Some words here.", File.ReadAllText(await Convert(md, "txt")));
    }

    [Fact]
    public async Task Picture_becomes_a_pdf_and_that_pdf_becomes_a_picture_again()
    {
        var png = Path.Combine(_dir, "p.png");
        using (var bmp = new SKBitmap(40, 30))
        {
            bmp.Erase(SKColors.Green);
            using var data = SKImage.FromBitmap(bmp).Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(png, data.ToArray());
        }

        var pdf = await Convert(png, "pdf");
        Assert.StartsWith("%PDF", File.ReadAllText(pdf)[..4] + "", StringComparison.Ordinal);

        var jpg = await Convert(pdf, "jpg");
        using var decoded = SKBitmap.Decode(jpg);
        Assert.NotNull(decoded);
        Assert.True(decoded.Width > 0);
    }

    [Fact]
    public async Task Text_drawn_into_a_pdf_can_be_read_back()
    {
        var pdf = Path.Combine(_dir, "t.pdf");
        using (var stream = File.Create(pdf))
        using (var document = SKDocument.CreatePdf(stream))
        {
            using var canvas = document.BeginPage(300, 100);
            using var font = new SKFont(SKTypeface.Default, 24);
            using var paint = new SKPaint { Color = SKColors.Black };
            canvas.DrawText("Hello PDF", 10, 50, font, paint);
            document.EndPage();
            document.Close();
        }
        var txt = await Convert(pdf, "txt");
        Assert.Contains("Hello", File.ReadAllText(txt));
    }
}
