using SkiaSharp;
using Tools.Core.Conversion;
using Tools.Core.Presets;
using Tools.Engines;
using Xunit;

namespace Tools.Core.Tests;

public class JobQueueTests
{
    private static string MakePng(string dir, string name)
    {
        var path = Path.Combine(dir, name);
        using var bmp = new SKBitmap(4, 4);
        bmp.Erase(SKColors.Blue);
        using var data = SKImage.FromBitmap(bmp).Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(path, data.ToArray());
        return path;
    }

    [Fact]
    public async Task Job_converts_every_file_and_reports_progress()
    {
        var dir = Directory.CreateTempSubdirectory("tools-queue").FullName;
        try
        {
            await using var queue = new JobQueue(new ConversionService(new RoutePlanner(EngineRegistry.CreateAll())));
            var job = queue.Enqueue([MakePng(dir, "a.png"), MakePng(dir, "b.png")], BuiltInData.CreatePresets().First(p => p.Id == "to-jpg"));
            await job.Completion.WaitAsync(TimeSpan.FromSeconds(30));

            Assert.Equal(JobState.Completed, job.State);
            Assert.Equal(1.0, job.Progress);
            Assert.All(job.Results, r => Assert.True(r.Succeeded, r.Error));
            Assert.True(File.Exists(Path.Combine(dir, "a.jpg")));
            Assert.True(File.Exists(Path.Combine(dir, "b.jpg")));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task A_failing_file_marks_the_job_failed_but_others_still_run()
    {
        var dir = Directory.CreateTempSubdirectory("tools-queue").FullName;
        try
        {
            await using var queue = new JobQueue(new ConversionService(new RoutePlanner(EngineRegistry.CreateAll())));
            var job = queue.Enqueue([Path.Combine(dir, "missing.png"), MakePng(dir, "ok.png")], BuiltInData.CreatePresets().First(p => p.Id == "to-jpg"));
            await job.Completion.WaitAsync(TimeSpan.FromSeconds(30));

            Assert.Equal(JobState.Failed, job.State);
            Assert.Equal(2, job.Results.Count);
            Assert.True(File.Exists(Path.Combine(dir, "ok.jpg")));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public async Task Cancelling_before_the_job_runs_ends_it_as_cancelled()
    {
        var dir = Directory.CreateTempSubdirectory("tools-queue").FullName;
        try
        {
            await using var queue = new JobQueue(new ConversionService(new RoutePlanner(EngineRegistry.CreateAll())), parallelJobs: 1);
            var preset = BuiltInData.CreatePresets().First(p => p.Id == "to-jpg");
            var job = queue.Enqueue([MakePng(dir, "x.png")], preset);
            job.Cancel();
            await job.Completion.WaitAsync(TimeSpan.FromSeconds(30));
            Assert.Equal(JobState.Cancelled, job.State);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Presets_are_unavailable_when_there_is_no_route()
    {
        var planner = new RoutePlanner(EngineRegistry.CreateAll());
        var jpg = BuiltInData.CreatePresets().First(p => p.Id == "to-jpg");
        Assert.True(PresetAvailability.Check(planner, jpg, ["a.png"]).CanRun);
        Assert.False(PresetAvailability.Check(planner, jpg, ["a.docx"]).CanRun);
        Assert.False(PresetAvailability.Check(planner, new Preset { TargetFormat = "gif" }, ["a.png"]).CanRun);
    }
}
