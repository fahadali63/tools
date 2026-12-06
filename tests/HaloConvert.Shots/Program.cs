using Avalonia.VisualTree;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using HaloConvert;
using HaloConvert.Controls;
using HaloConvert.Services;
using HaloConvert.Views;

// Usage: HaloConvert.Shots <output folder> [sample files...]
var output = Path.GetFullPath(args.Length > 0 ? args[0] : "shots");
Directory.CreateDirectory(output);
var samples = args.Skip(1).Select(Path.GetFullPath).ToList();
var data = Path.Combine(Path.GetTempPath(), "haloconvert-shots-" + Guid.NewGuid().ToString("N")[..6]);

App.Platform = new ShotPlatform();
App.DataFolder = data;
AppBuilder.Configure<App>()
    .UseSkia()
    .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
    .WithInterFont()
    .With(new FontManagerOptions { DefaultFamilyName = "fonts:Inter#Inter" })
    .SetupWithoutStarting();

void Pump(int frames = 8)
{
    for (var i = 0; i < frames; i++)
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Thread.Sleep(25);
    }
}

void Save(Window w, string name)
{
    Pump();
    var frame = w.CaptureRenderedFrame() ?? throw new InvalidOperationException("No frame for " + name);
    frame.Save(Path.Combine(output, name + ".png"));
    Console.WriteLine("wrote " + name);
}

// The icon, at the sizes Windows uses.
foreach (var size in new[] { 16, 24, 32, 48, 64, 128, 256, 512 })
{
    var icon = new AppIcon { Size = size, Inset = size <= 32 ? 0 : 40 };
    icon.Measure(new Size(size, size));
    icon.Arrange(new Rect(0, 0, size, size));
    using var bitmap = new RenderTargetBitmap(new PixelSize(size, size));
    bitmap.Render(icon);
    bitmap.Save(Path.Combine(output, $"icon-{size}.png"));
}

// Onboarding first, then the pages.
var view = new MainView(App.State);
var window = new MainWindow(view) { Width = 1280, Height = 800 };
window.Show();
Save(window, "01-onboarding");
App.State.SaveSettings(s => s.OnboardingDone = true);
view = new MainView(App.State);
window.Content = view;
Save(window, "02-convert-empty");

if (samples.Count > 0)
{
    view.Load(samples);
    Pump(30);
    var ring = window.GetVisualDescendants().OfType<RadialRing>().First();
    // Hover the third slice so its fan-out shows.
    var centre = new Point(ring.Bounds.Width / 2, ring.Bounds.Height / 2);
    ring.Track(Radial.Polar(centre.X, centre.Y, (ring.R0 + ring.R1) / 2, 90));
    Save(window, "03-convert-ring");
    ring.Track(Radial.Polar(centre.X, centre.Y, (ring.R0 + ring.R1) / 2, 0));
    Save(window, "03b-convert-ring-top");
    view.Convert.Flip();
    Pump(30);
    ring.Track(Radial.Polar(centre.X, centre.Y, (ring.R0 + ring.R1) / 2, 0));
    Save(window, "04-convert-actions");
    // Convert for real so the queue, toast and history have something to show.
    view.Convert.Flip();
    Pump(30);
    var slices = ring.Slices;
    var webp = slices.ToList().FindIndex(s => s.Label == "WEBP");
    if (webp >= 0) view.Convert.InvokeForTest(webp, 2);
    for (var i = 0; i < 100 && App.State.Queue.Any(q => q.State is WorkState.Running or WorkState.Waiting); i++) Pump(4);
    Pump(10);
    Save(window, "05-converted");
}

view.Navigate("tools");
view.Tools.Select("json-formatter", text: "{\"name\":\"HaloConvert\",\"tools\":498,\"offline\":true}");
Pump(30);
Save(window, "06-tools");
view.Tools.Select("image-resize", samples.Where(s => s.EndsWith(".png")).ToList());
Save(window, "07-tool-files");
view.Navigate("engines");
Save(window, "08-engines");
view.Navigate("history");
Save(window, "09-history");
view.Navigate("settings");
Save(window, "10-settings");
window.Width = 420; window.Height = 860;
view.Navigate("convert");
Save(window, "11-narrow");

try { Directory.Delete(data, true); } catch (IOException) { }

sealed class ShotPlatform : IPlatform
{
    public string DeviceNoun => "PC";
    public bool SupportsEngines => true;
    public void Reveal(string path) { }
    public void Open(string path) { }
    public string? Downloads => null;
    public string? Desktop => null;
}
