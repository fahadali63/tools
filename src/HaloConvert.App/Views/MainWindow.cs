using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace HaloConvert.Views;

public sealed class MainWindow : Window
{
    public MainWindow(MainView view)
    {
        Title = "HaloConvert";
        Width = 1180;
        Height = 760;
        MinWidth = 880;
        MinHeight = 600;
        Background = new SolidColorBrush(Halo.Ink);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Content = view;
        try { Icon = new WindowIcon(AssetLoader("HaloConvert.ico")); } catch { /* the icon is optional */ }
    }

    private static Stream AssetLoader(string name) =>
        Avalonia.Platform.AssetLoader.Open(new Uri($"avares://HaloConvert.App/Assets/{name}"));
}
