using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using HaloConvert.Services;
using HaloConvert.Views;
using Tools.Engines;

namespace HaloConvert;

public partial class App : Application
{
    /// <summary>Set by the platform head before start-up.</summary>
    public static IPlatform Platform { get; set; } = null!;

    /// <summary>Files passed on the command line ("Open with" / "Convert with HaloConvert").</summary>
    public static IReadOnlyList<string> StartupFiles { get; set; } = [];

    /// <summary>The data folder; null means the usual per-user folder.</summary>
    public static string? DataFolder { get; set; }

    public static AppState State { get; private set; } = null!;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        State = new AppState(ToolsHost.Create(DataFolder), Platform);
        var view = new MainView(State);
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new MainWindow(view);
            desktop.ShutdownRequested += (_, _) => State.Host.DisposeAsync().AsTask().Wait(2000);
        }
        else if (ApplicationLifetime is ISingleViewApplicationLifetime single)
            single.MainView = view;
        _view = view;
        if (StartupFiles.Count > 0) view.Load(StartupFiles);
        InstallEnginesChosenInSetup(view);
        base.OnFrameworkInitializationCompleted();
    }

    private static MainView? _view;

    /// <summary>Files handed over by a second launch (Explorer's "Convert with HaloConvert" on several files).</summary>
    public static void Open(IReadOnlyList<string> files)
    {
        if (_view is null || files.Count == 0) return;
        _view.Load(files);
        if (_view.Parent is Window w)
        {
            if (w.WindowState == WindowState.Minimized) w.WindowState = WindowState.Normal;
            w.Activate();
        }
    }

    // The Windows installer can ask for the optional engines; it leaves their ids next to the app.
    private static void InstallEnginesChosenInSetup(MainView view)
    {
        var list = Path.Combine(AppContext.BaseDirectory, "engines-on-first-run.txt");
        var done = Path.Combine(State.Host.Data.Folder, "engines-from-setup.done");
        if (!File.Exists(list) || File.Exists(done)) return;
        var ids = File.ReadAllLines(list).Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
        Directory.CreateDirectory(State.Host.Data.Folder);
        File.WriteAllText(done, DateTime.Now.ToString("O"));
        if (ids.Count > 0) view.Engines.InstallMissing(ids);
    }
}
