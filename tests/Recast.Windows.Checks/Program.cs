using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Recast.Windows;

// trays <out folder>              draws every state of the drop tray, light and dark
// drag <file> <shots> [column]    drags the file from Explorer to the tray that must appear, and drops it on a format
// screen <png>                    a picture of the whole screen
internal static class Checks
{
    [STAThread]
    private static int Main(string[] args)
    {
        switch (args[0])
        {
            case "trays": Trays(args[1]); return 0;
            case "drag": return Drag(Path.GetFullPath(args[1]), args[2], args.Length > 3 ? int.Parse(args[3]) : 0);
            case "screen": Screen(args[1]); return 0;
            default: return 1;
        }
    }

    private static void Trays(string folder)
    {
        Directory.CreateDirectory(folder);
        _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var photo = Path.GetFullPath("tests/samples/IMG_2041.heic");
        foreach (var (look, mode) in new[] { ("prism", "light"), ("prism", "dark"), ("liquid", "light") })
        {
            var tray = new DropTray();
            tray.Use(look, mode);
            tray.Go(DropTray.Phase.Peek);
            Save(tray, $"{folder}/tray-{look}-{mode}-1-peek.png");
            tray.Asked += (id, _) => tray.ShowPlan(JsonNode.Parse($$"""
                {"id":{{id}},"kind":"image","formats":[
                {"id":"jpg","label":"JPG","hint":"Best match","category":"image"},{"id":"png","label":"PNG","hint":"No quality lost","category":"image"},
                {"id":"webp","label":"WEBP","hint":"Small, for the web","category":"image"},{"id":"pdf","label":"PDF","hint":"One page","category":"pdf"},
                {"id":"mp4","label":"MP4","blocked":"Needs FFmpeg","category":"video"},{"id":"gif","label":"GIF","category":"image"},{"id":"bmp","label":"BMP","category":"image"}],
                "actions":[{"id":"a","label":"Compress","icon":"Compress"},{"id":"b","label":"Resize","icon":"Resize"},{"id":"c","label":"Strip EXIF","icon":"Strip EXIF"},{"id":"d","label":"Read text","icon":"OCR"}]}
                """)!.AsObject());
            tray.Offer([photo]);
            Save(tray, $"{folder}/tray-{look}-{mode}-2-open.png");
            tray.ShowState(JsonNode.Parse("""{"state":"busy","title":"IMG_2041.heic","text":"Converting to JPG · High","p":0.62,"note":"About 2 seconds left","kind":"image"}""")!.AsObject());
            Save(tray, $"{folder}/tray-{look}-{mode}-3-busy.png");
            tray.ShowState(JsonNode.Parse("""{"state":"done","title":"Saved IMG_2041.jpg","text":"1.1 MB · 54% smaller","path":"x"}""")!.AsObject());
            Save(tray, $"{folder}/tray-{look}-{mode}-4-done.png");
            tray.Close();
        }
    }

    private static void Save(DropTray tray, string file)
    {
        Wait(700);
        var root = (FrameworkElement)tray.Content;
        var back = new DrawingVisual();
        using (var d = back.RenderOpen()) d.DrawRectangle(new SolidColorBrush(file.Contains("dark") ? Color.FromRgb(30, 26, 42) : Color.FromRgb(205, 200, 220)), null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
        var bitmap = new RenderTargetBitmap((int)(root.ActualWidth * 2), (int)(root.ActualHeight * 2), 192, 192, PixelFormats.Pbgra32);
        bitmap.Render(back);
        bitmap.Render(root);
        var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(bitmap) } };
        using var stream = File.Create(file);
        png.Save(stream);
    }

    private static void Wait(int ms)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    /* ---------- a real drag ---------- */

    [StructLayout(LayoutKind.Sequential)] private struct INPUT { public uint Type; public MOUSEINPUT Mouse; }
    [StructLayout(LayoutKind.Sequential)] private struct MOUSEINPUT { public int X, Y; public uint Data, Flags, Time; public nint Extra; }
    [DllImport("user32.dll")] private static extern uint SendInput(uint count, INPUT[] inputs, int size);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int i);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out Native.RECT r);
    [DllImport("user32.dll")] private static extern bool MoveWindow(nint hwnd, int x, int y, int w, int h, bool paint);

    private static void Mouse(uint flags) => SendInput(1, [new INPUT { Mouse = new MOUSEINPUT { Flags = flags } }], Marshal.SizeOf<INPUT>());
    private static void Glide(ref double x, ref double y, double toX, double toY, int steps)
    {
        double fromX = x, fromY = y;
        for (var i = 1; i <= steps; i++) { x = fromX + (toX - fromX) * i / steps; y = fromY + (toY - fromY) * i / steps; SetCursorPos((int)x, (int)y); Mouse(1); Thread.Sleep(20); }
    }

    private static int Drag(string file, string shots, int column)
    {
        Directory.CreateDirectory(shots);
        Process.Start("explorer.exe", $"\"{Path.GetDirectoryName(file)}\"");
        nint explorer = 0;
        for (var i = 0; i < 60 && explorer == 0; i++) { Thread.Sleep(250); explorer = Native.FindWindow("CabinetWClass", null); }
        if (explorer == 0) { Console.WriteLine("No Explorer window"); return 2; }
        MoveWindow(explorer, 20, 10, 900, 420, true);
        Thread.Sleep(2500);
        var name = Path.GetFileName(file);
        var item = AutomationElement.FromHandle(explorer).FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.ListItem))
            .Cast<AutomationElement>().FirstOrDefault(e => e.Current.Name == name || e.Current.Name == Path.GetFileNameWithoutExtension(name));
        if (item is null) { Console.WriteLine($"Explorer doesn't list {name}"); Screen($"{shots}/drag-0.png"); return 3; }
        var at = item.Current.BoundingRectangle;
        double x = at.X + Math.Min(40, at.Width / 2), y = at.Y + at.Height / 2;
        int w = GetSystemMetrics(0), h = GetSystemMetrics(1);
        SetCursorPos((int)x, (int)y);
        Thread.Sleep(200);
        Mouse(2);
        Thread.Sleep(150);
        Glide(ref x, ref y, x + 60, y + 30, 12);
        Glide(ref x, ref y, w / 2.0, h * 0.62, 25);
        nint tray = 0;
        for (var i = 0; i < 20 && tray == 0; i++) { Thread.Sleep(100); Mouse(1); var t = Native.FindWindow(null!, "Recast drop tray"); if (t != 0 && Native.IsWindowVisible(t)) tray = t; }
        Console.WriteLine(tray == 0 ? "The tray did not appear" : "The tray appeared during the drag");
        if (tray == 0) { Screen($"{shots}/drag-1.png"); Mouse(4); return 4; }
        Thread.Sleep(600);
        Screen($"{shots}/drag-1-peek.png");
        GetWindowRect(tray, out var r);
        var scale = (r.Right - r.Left) / 436.0;
        Console.WriteLine($"Waiting tray is {(r.Right - r.Left) / scale:0} x {(r.Bottom - r.Top) / scale:0}");
        // Onto the pill, which opens the tray, then up to a format.
        Glide(ref x, ref y, (r.Left + r.Right) / 2.0, r.Bottom - 60 * scale, 20);
        for (var i = 0; i < 12; i++) { Thread.Sleep(100); Mouse(1); }
        GetWindowRect(tray, out r);
        if ((r.Right - r.Left) / scale < 800) { Console.WriteLine("The tray did not open"); Screen($"{shots}/drag-2-over.png"); Mouse(4); return 5; }
        Glide(ref x, ref y, r.Left + (60 + 24 + 56 + column * 122) * scale, r.Bottom - (28 + 20 + 22 + 18 + 36 + 18 + 14 + 18 + 70) * scale, 20);
        Thread.Sleep(300);
        Mouse(1);
        Thread.Sleep(300);
        Screen($"{shots}/drag-2-over.png");
        Mouse(4);
        Thread.Sleep(500);
        Screen($"{shots}/drag-3-dropped.png");
        Thread.Sleep(4000);
        Screen($"{shots}/drag-4-done.png");
        return 0;
    }

    private static void Screen(string file)
    {
        using var bitmap = new System.Drawing.Bitmap(GetSystemMetrics(0), GetSystemMetrics(1));
        using (var g = System.Drawing.Graphics.FromImage(bitmap)) g.CopyFromScreen(0, 0, 0, 0, bitmap.Size);
        bitmap.Save(file, System.Drawing.Imaging.ImageFormat.Png);
    }
}
