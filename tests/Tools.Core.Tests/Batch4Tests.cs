using System.IO.Compression;
using Tools.Core.Conversion;
using Tools.Core.Engines;
using Tools.Engines;
using Tools.Engines.Infrastructure;
using Xunit;

namespace Tools.Core.Tests;

public class Batch4Tests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("tools-b4").FullName;
    private readonly ConversionService _service = new(new RoutePlanner(EngineRegistry.CreateAll()));
    public void Dispose() => Temp.Delete(_dir);

    private string Write(string name, string text)
    {
        var path = Path.Combine(_dir, name);
        File.WriteAllText(path, text);
        return path;
    }

    [Fact]
    public async Task Csv_becomes_xlsx_and_reads_back_the_same()
    {
        var csv = Write("t.csv", "name,score,note\r\nAda,42,\"a, b\"\r\nBob,007,<x&y>\r\n");
        var xlsx = await _service.ConvertAsync(csv, "xlsx");
        Assert.True(xlsx.Succeeded, xlsx.Error);
        using (var zip = ZipFile.OpenRead(xlsx.Output!))
            Assert.NotNull(zip.GetEntry("xl/worksheets/sheet1.xml"));

        File.Delete(csv);
        var back = await _service.ConvertAsync(xlsx.Output!, "csv");
        Assert.True(back.Succeeded, back.Error);
        Assert.Equal(
            [["name", "score", "note"], ["Ada", "42", "a, b"], ["Bob", "007", "<x&y>"]],
            DataConverter.ParseCsv(File.ReadAllText(back.Output!)));
    }

    [Fact]
    public async Task Json_reaches_xlsx_through_csv()
    {
        var json = Write("rows.json", """[{"a":1,"b":"x"},{"a":2,"b":"y"}]""");
        var result = await _service.ConvertAsync(json, "xlsx");
        Assert.True(result.Succeeded, result.Error);
    }

    [Fact]
    public async Task Csv_and_tsv_round_trip()
    {
        var csv = Write("t.csv", "a,b\r\n1,\"x y\"\r\n");
        var tsv = await _service.ConvertAsync(csv, "tsv");
        Assert.Equal("a\tb\r\n1\tx y\r\n", File.ReadAllText(tsv.Output!));
    }

    [Theory]
    [InlineData(0, "A")]
    [InlineData(25, "Z")]
    [InlineData(26, "AA")]
    [InlineData(701, "ZZ")]
    [InlineData(702, "AAA")]
    public void Column_names(int index, string name) => Assert.Equal(name, SpreadsheetConverter.Column(index));

    [Fact]
    public void Optional_engines_add_routes_only_when_installed()
    {
        var store = new EngineStore(Path.Combine(_dir, "engines"));
        var planner = new RoutePlanner(EngineRegistry.CreateAll(store));
        Assert.Null(planner.Plan("docx", "pdf"));
        Assert.Null(planner.Plan("md", "docx"));

        foreach (var id in new[] { "libreoffice", "pandoc", "tesseract" })
        {
            Directory.CreateDirectory(store.FolderOf(id));
            File.WriteAllText(Path.Combine(store.FolderOf(id), "tool.exe"), "fake");
            File.WriteAllText(Path.Combine(store.FolderOf(id), "installed.json"), """{"Version":"1","Executable":"tool.exe"}""");
        }
        planner = new RoutePlanner(EngineRegistry.CreateAll(store));
        Assert.NotNull(planner.Plan("docx", "pdf"));
        Assert.NotNull(planner.Plan("doc", "png")); // doc -> pdf -> png
        Assert.NotNull(planner.Plan("md", "docx"));
        Assert.Single(planner.Plan("png", "txt")!.Steps); // straight OCR, not via an empty PDF
    }

    [Fact]
    public void Shipped_manifest_parses_and_names_every_optional_engine()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "engines.json");
        var manifest = EngineManifest.Parse(File.ReadAllText(path));
        Assert.Equal(["ffmpeg", "libreoffice", "pandoc", "tesseract"], manifest.Engines.Select(e => e.Id));
        foreach (var (engine, d) in manifest.Engines.SelectMany(e => e.Downloads.Values.Select(d => (e, d))))
        {
            Assert.StartsWith("https://", d.Url);
            Assert.Contains(d.Kind, new[] { "zip", "msi", "exe" });
            Assert.EndsWith("." + d.Kind, d.Url); // the kind says how the app installs it
            Assert.Matches("^[0-9a-f]{64}$", d.Sha256);
            Assert.NotEqual("PIN", engine.Version);
            Assert.False(string.IsNullOrEmpty(d.Executable), engine.Id);
        }
    }

    [Fact]
    public async Task Process_runner_returns_exit_code_and_output()
    {
        var result = OperatingSystem.IsWindows()
            ? await ProcessRunner.RunAsync("cmd.exe", ["/c", "echo hello"])
            : await ProcessRunner.RunAsync("/bin/sh", ["-c", "echo hello"]);
        Assert.Equal(0, result.ExitCode);
        Assert.Contains("hello", result.Output);
    }
}
