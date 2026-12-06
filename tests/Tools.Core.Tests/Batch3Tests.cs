using System.Formats.Tar;
using System.IO.Compression;
using SkiaSharp;
using Tools.Core.Conversion;
using Tools.Core.Formats;
using Tools.Core.Presets;
using Tools.Engines;
using Xunit;

namespace Tools.Core.Tests;

public class Batch3Tests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("tools-b3").FullName;
    private readonly ConversionService _service = new(new RoutePlanner(EngineRegistry.CreateAll()));
    public void Dispose() => Directory.Delete(_dir, true);

    private string Png(string name, int w = 40, int h = 30)
    {
        var path = Path.Combine(_dir, name);
        using var bmp = new SKBitmap(w, h);
        bmp.Erase(SKColors.Orange);
        using var data = SKImage.FromBitmap(bmp).Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(path, data.ToArray());
        return path;
    }

    private string Pdf(string name, int pages)
    {
        var path = Path.Combine(_dir, name);
        using var stream = File.Create(path);
        using var document = SKDocument.CreatePdf(stream);
        for (var i = 0; i < pages; i++)
        {
            using var canvas = document.BeginPage(200, 100);
            canvas.Clear(SKColors.White);
            document.EndPage();
        }
        document.Close();
        return path;
    }

    private Preset P(string id) => BuiltInData.CreatePresets().First(p => p.Id == id);

    private static async Task<ConversionJob> Run(Preset preset, params string[] files)
    {
        await using var queue = new JobQueue(new ConversionService(new RoutePlanner(EngineRegistry.CreateAll())), 1, EngineRegistry.CreateJobTools());
        var job = queue.Enqueue(files, preset);
        await job.Completion.WaitAsync(TimeSpan.FromSeconds(60));
        return job;
    }

    [Fact]
    public async Task Every_pdf_page_becomes_a_numbered_picture()
    {
        var result = await _service.ConvertAsync(Pdf("doc.pdf", 3), "png");
        Assert.True(result.Succeeded, result.Error);
        Assert.Equal(["doc-1.png", "doc-2.png", "doc-3.png"], result.Outputs.Select(Path.GetFileName));
    }

    [Fact]
    public async Task Chosen_pages_only()
    {
        var result = await _service.ConvertAsync(Pdf("doc.pdf", 4), "jpg", options: new ConversionOptions { Pages = "2" });
        Assert.True(result.Succeeded, result.Error);
        Assert.Equal(["doc.jpg"], result.Outputs.Select(Path.GetFileName));
    }

    [Fact]
    public async Task Pictures_shrink_to_fit_and_keep_proportions()
    {
        var result = await _service.ConvertAsync(Png("big.png", 400, 200), "jpg", options: new ConversionOptions { MaxWidth = 100 });
        Assert.True(result.Succeeded, result.Error);
        using var bmp = SKBitmap.Decode(result.Output!);
        Assert.Equal(100, bmp.Width);
        Assert.Equal(50, bmp.Height);
    }

    [Fact]
    public void Tar_gz_is_recognised_by_its_double_extension()
    {
        Assert.Equal("tgz", FormatRegistry.FindByPath("backup.TAR.GZ")?.Id);
        Assert.Equal("backup", FormatRegistry.NameWithoutExtension("backup.tar.gz"));
    }

    [Theory]
    [InlineData("zip")]
    [InlineData("tar")]
    [InlineData("tgz")]
    public void Pack_and_unpack_round_trip_files_and_folders(string format)
    {
        var folder = Directory.CreateDirectory(Path.Combine(_dir, "stuff", "inner")).Parent!.FullName;
        File.WriteAllText(Path.Combine(folder, "inner", "a.txt"), "hello");
        var loose = Path.Combine(_dir, "loose.txt");
        File.WriteAllText(loose, "world");

        var archive = Path.Combine(_dir, "out." + (format == "tgz" ? "tar.gz" : format));
        ArchiveTools.Pack([folder, loose], archive, format);
        var target = Path.Combine(_dir, "unpacked");
        ArchiveTools.Extract(archive, target);

        Assert.Equal("hello", File.ReadAllText(Path.Combine(target, "stuff", "inner", "a.txt")));
        Assert.Equal("world", File.ReadAllText(Path.Combine(target, "loose.txt")));
    }

    [Fact]
    public void A_tar_entry_that_escapes_the_folder_is_refused()
    {
        var archive = Path.Combine(_dir, "evil.tar");
        using (var file = File.Create(archive))
        using (var tar = new TarWriter(file))
        {
            var entry = new PaxTarEntry(TarEntryType.RegularFile, "../escaped.txt") { DataStream = new MemoryStream([1, 2, 3]) };
            tar.WriteEntry(entry);
        }
        Assert.Throws<InvalidDataException>(() => ArchiveTools.Extract(archive, Path.Combine(_dir, "x")));
        Assert.False(File.Exists(Path.Combine(_dir, "escaped.txt")));
    }

    [Fact]
    public async Task Zip_repacks_to_tar_gz()
    {
        var zip = Path.Combine(_dir, "a.zip");
        using (var z = ZipFile.Open(zip, ZipArchiveMode.Create))
        using (var w = new StreamWriter(z.CreateEntry("note.txt").Open()))
            w.Write("hi");
        var result = await _service.ConvertAsync(zip, "tgz");
        Assert.True(result.Succeeded, result.Error);
        Assert.Equal("a.tar.gz", Path.GetFileName(result.Output));
        ArchiveTools.Extract(result.Output!, Path.Combine(_dir, "check"));
        Assert.Equal("hi", File.ReadAllText(Path.Combine(_dir, "check", "note.txt")));
    }

    [Fact]
    public async Task Merge_pdf_job_converts_pictures_and_joins_in_order()
    {
        var job = await Run(P("merge-pdf"), Pdf("first.pdf", 2), Png("photo.png"), Pdf("last.pdf", 1));
        Assert.Equal(JobState.Completed, job.State);
        var output = Assert.Single(job.Results).Output!;
        Assert.Equal("first_merged.pdf", Path.GetFileName(output));
        Assert.Equal(4, PdfTools.PageCount(output));
    }

    [Fact]
    public async Task Compress_job_packs_everything_into_one_zip_and_unpack_job_gets_it_back()
    {
        var a = Png("a.png");
        var b = Path.Combine(_dir, "b.txt");
        File.WriteAllText(b, "text");

        var packed = await Run(P("zip-all"), a, b);
        Assert.Equal(JobState.Completed, packed.State);
        var zip = Assert.Single(packed.Results).Output!;
        Assert.Equal("Archive.zip", Path.GetFileName(zip));

        var unpacked = await Run(P("unpack"), zip);
        Assert.Equal(JobState.Completed, unpacked.State);
        var folder = Assert.Single(unpacked.Results).Output!;
        Assert.Equal("text", File.ReadAllText(Path.Combine(folder, "b.txt")));
    }

    [Fact]
    public void Availability_knows_about_folders_and_packing()
    {
        var planner = new RoutePlanner(EngineRegistry.CreateAll());
        Assert.True(PresetAvailability.Check(planner, P("unpack"), ["a.zip", "b.tar.gz"]).CanRun);
        Assert.False(PresetAvailability.Check(planner, P("unpack"), ["a.png"]).CanRun);
        Assert.True(PresetAvailability.Check(planner, P("zip-all"), ["a.png", "b.unknownext"]).CanRun);
        Assert.False(PresetAvailability.Check(planner, P("to-mp4"), ["a.mkv"]).CanRun); // FFmpeg not installed
    }
}
