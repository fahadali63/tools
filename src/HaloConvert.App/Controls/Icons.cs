using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Media;

namespace HaloConvert.Controls;

/// <summary>Line icons on a 24-unit grid, drawn as strokes (shapes from Lucide, ISC licence).</summary>
public static class Icons
{
    public const string File = "M15 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V7Z M14 2v4a2 2 0 0 0 2 2h4";
    public const string FileText = File + " M10 9H8 M16 13H8 M16 17H8";
    public const string Image = "M5 3h14a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2z M21 15l-3.09-3.09a2 2 0 0 0-2.82 0L6 21 M9 7a2 2 0 1 0 0 4a2 2 0 1 0 0-4";
    public const string Film = "M5 3h14a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2z M7 3v18 M3 7.5h4 M3 12h18 M3 16.5h4 M17 3v18 M17 7.5h4 M17 16.5h4";
    public const string Music = "M9 18V5l12-2v13 M6 15a3 3 0 1 0 0 6a3 3 0 1 0 0-6 M18 13a3 3 0 1 0 0 6a3 3 0 1 0 0-6";
    public const string Archive = "M3 3h18a1 1 0 0 1 1 1v3a1 1 0 0 1-1 1H3a1 1 0 0 1-1-1V4a1 1 0 0 1 1-1z M4 8v11a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8 M10 12h4";
    public const string Globe = "M12 2a10 10 0 1 0 0 20a10 10 0 1 0 0-20 M2 12h20 M12 2a15.3 15.3 0 0 1 4 10a15.3 15.3 0 0 1-4 10a15.3 15.3 0 0 1-4-10a15.3 15.3 0 0 1 4-10z";
    public const string Code = "M16 18l6-6-6-6 M8 6l-6 6 6 6";
    public const string Table = "M5 3h14a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2z M3 9h18 M3 15h18 M9 3v18";
    public const string Book = "M4 19.5v-15A2.5 2.5 0 0 1 6.5 2H20v20H6.5a2.5 2.5 0 0 1 0-5H20";
    public const string Search = "M11 3a8 8 0 1 0 0 16a8 8 0 1 0 0-16 M21 21l-4.3-4.3";
    public const string Clock = "M3 12a9 9 0 1 0 9-9a9.75 9.75 0 0 0-6.74 2.74L3 8 M3 3v5h5 M12 7v5l4 2";
    public const string Sliders = "M4 21v-7 M4 10V3 M12 21v-9 M12 8V3 M20 21v-5 M20 12V3 M2 14h4 M10 8h4 M18 16h4";
    public const string Cpu = "M6 4h12a2 2 0 0 1 2 2v12a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2z M9 9h6v6H9z M15 2v2 M15 20v2 M2 15h2 M2 9h2 M20 15h2 M20 9h2 M9 2v2 M9 20v2";
    public const string Grid = "M3 3h7v7H3z M14 3h7v7h-7z M14 14h7v7h-7z M3 14h7v7H3z";
    public const string Ring = "M10.1 2.18a9.93 9.93 0 0 1 3.8 0 M17.6 3.71a9.95 9.95 0 0 1 2.69 2.7 M21.82 10.1a9.93 9.93 0 0 1 0 3.8 M20.29 17.6a9.95 9.95 0 0 1-2.7 2.69 M13.9 21.82a9.94 9.94 0 0 1-3.8 0 M6.4 20.29a9.95 9.95 0 0 1-2.69-2.7 M2.18 13.9a9.93 9.93 0 0 1 0-3.8 M3.71 6.4a9.95 9.95 0 0 1 2.7-2.69";
    public const string Download = "M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4 M7 10l5 5 5-5 M12 15V3";
    public const string Upload = "M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4 M17 8l-5-5-5 5 M12 3v12";
    public const string Folder = "M20 20a2 2 0 0 0 2-2V8a2 2 0 0 0-2-2h-7.9a2 2 0 0 1-1.69-.9L9.6 3.9A2 2 0 0 0 7.93 3H4a2 2 0 0 0-2 2v13a2 2 0 0 0 2 2Z";
    public const string X = "M18 6L6 18 M6 6l12 12";
    public const string Check = "M20 6L9 17l-5-5";
    public const string Shield = "M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10 M9 12l2 2 4-4";
    public const string Rotate = "M21 12a9 9 0 1 1-9-9c2.52 0 4.93 1 6.74 2.74L21 8 M21 3v5h-5";
    public const string Shrink = "M15 15l6 6 M15 15v4.8 M15 15h4.8 M9 19.8V15 M9 15H4.2 M9 15l-6 6 M15 4.2V9 M15 9h4.8 M15 9l6-6 M9 4.2V9 M9 9H4.2 M9 9L3 3";
    public const string Gauge = "M12 14l4-4 M3.34 19a10 10 0 1 1 17.32 0";
    public const string EyeOff = "M2 2l20 20 M6.71 6.71C3.93 8.27 2 12 2 12s3.64 7 10 7c1.98 0 3.73-.68 5.18-1.62 M10.73 5.08A10.43 10.43 0 0 1 12 5c6.36 0 10 7 10 7a13.16 13.16 0 0 1-1.67 2.68 M9.88 9.88a3 3 0 1 0 4.24 4.24";
    public const string Contrast = "M12 2a10 10 0 1 0 0 20a10 10 0 1 0 0-20 M12 18a6 6 0 0 0 0-12v12z";
    public const string Crop = "M6 2v14a2 2 0 0 0 2 2h14 M18 22V8a2 2 0 0 0-2-2H2";
    public const string Stamp = "M5 22h14 M19.27 13.73A2.5 2.5 0 0 0 17.5 13h-11A2.5 2.5 0 0 0 4 15.5V17a1 1 0 0 0 1 1h14a1 1 0 0 0 1-1v-1.5c0-.66-.26-1.3-.73-1.77Z M14 13V8.5C14 7 15 7 15 5a3 3 0 0 0-6 0c0 2 1 2 1 3.5V13";
    public const string Scan = "M3 7V5a2 2 0 0 1 2-2h2 M17 3h2a2 2 0 0 1 2 2v2 M21 17v2a2 2 0 0 1-2 2h-2 M7 21H5a2 2 0 0 1-2-2v-2 M7 8h8 M7 12h10 M7 16h6";
    public const string Scissors = "M6 3a3 3 0 1 0 0 6a3 3 0 1 0 0-6 M6 15a3 3 0 1 0 0 6a3 3 0 1 0 0-6 M20 4L8.12 15.88 M14.47 14.48L20 20 M8.12 8.12L12 12";
    public const string Layers = "M12 2L2 7l10 5 10-5-10-5z M2 17l10 5 10-5 M2 12l10 5 10-5";
    public const string Volume = "M11 5L6 9H2v6h4l5 4V5z M15.54 8.46a5 5 0 0 1 0 7.07 M19.07 4.93a10 10 0 0 1 0 14.14";
    public const string Mute = "M11 5L6 9H2v6h4l5 4V5z M22 9l-6 6 M16 9l6 6";
    public const string Info = "M12 2a10 10 0 1 0 0 20a10 10 0 1 0 0-20 M12 16v-4 M12 8h.01";
    public const string Lock = "M5 11h14a2 2 0 0 1 2 2v7a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-7a2 2 0 0 1 2-2z M7 11V7a5 5 0 0 1 10 0v4";
    public const string Hash = "M4 9h16 M4 15h16 M10 3L8 21 M16 3l-2 18";
    public const string Wave = "M2 13a2 2 0 0 0 2-2V7a2 2 0 0 1 4 0v13a2 2 0 0 0 4 0V4a2 2 0 0 1 4 0v13a2 2 0 0 0 4 0v-4a2 2 0 0 1 2-2";
    public const string Gif = "M5 3h14a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2z M10 9l5 3-5 3z";
    public const string Sparkles = "M9.94 14.06L12 21l2.06-6.94L21 12l-6.94-2.06L12 3 9.94 9.94 3 12z";
    public const string More = "M5 12h.01 M12 12h.01 M19 12h.01";
    public const string Flip = "M17 2.1l4 4-4 4 M3 12.2v-2a4 4 0 0 1 4-4h12.8 M7 21.9l-4-4 4-4 M21 11.8v2a4 4 0 0 1-4 4H4.2";
    public const string ArrowRight = "M5 12h14 M12 5l7 7-7 7";
    public const string Play = "M6 3l14 9-14 9V3z";
    public const string Trash = "M3 6h18 M19 6v14a2 2 0 0 1-2 2H7a2 2 0 0 1-2-2V6 M8 6V4a2 2 0 0 1 2-2h4a2 2 0 0 1 2 2v2";
    public const string Copy = "M10 8h10a2 2 0 0 1 2 2v10a2 2 0 0 1-2 2H10a2 2 0 0 1-2-2V10a2 2 0 0 1 2-2z M4 16c-1.1 0-2-.9-2-2V4c0-1.1.9-2 2-2h10c1.1 0 2 .9 2 2";
    public const string Text = "M17 6.1H3 M21 12.1H3 M15.1 18H3";
    public const string Qr = "M3 3h5v5H3z M16 3h5v5h-5z M3 16h5v5H3z M21 16h-3a2 2 0 0 0-2 2v3 M21 21v.01 M12 7v3a2 2 0 0 1-2 2H7 M3 12h.01 M12 3h.01 M12 16v.01 M16 12h1 M21 12v.01 M12 21v-1";
    public const string Calc = "M6 2h12a2 2 0 0 1 2 2v16a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2z M8 6h8 M16 14v4 M16 10h.01 M12 10h.01 M8 10h.01 M12 14h.01 M8 14h.01 M12 18h.01 M8 18h.01";
    public const string Palette = "M12 22a10 10 0 1 1 10-10c0 2.5-2 3.5-4 3.5h-2.5a1.5 1.5 0 0 0-1.1 2.5c.4.5.6 1 .6 1.5 0 1.4-1.1 2.5-3 2.5z M13.5 6.5h.01 M17.5 10.5h.01 M8.5 7.5h.01 M6.5 12.5h.01";
    public const string Money = "M12 2v20 M17 5H9.5a3.5 3.5 0 0 0 0 7h5a3.5 3.5 0 0 1 0 7H6";
    public const string Calendar = "M5 4h14a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2z M16 2v4 M8 2v4 M3 10h18";
    public const string Ruler = "M21.3 15.3a2.4 2.4 0 0 1 0 3.4l-2.6 2.6a2.4 2.4 0 0 1-3.4 0L2.7 8.7a2.41 2.41 0 0 1 0-3.4l2.6-2.6a2.41 2.41 0 0 1 3.4 0Z M14.5 12.5l2-2 M11.5 9.5l2-2 M8.5 6.5l2-2 M17.5 15.5l2-2";
    public const string Briefcase = "M4 7h16a2 2 0 0 1 2 2v10a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2V9a2 2 0 0 1 2-2z M16 21V5a2 2 0 0 0-2-2h-4a2 2 0 0 0-2 2v16";
    public const string Heart = "M19 14c1.49-1.46 3-3.21 3-5.5A5.5 5.5 0 0 0 16.5 3c-1.76 0-3 .5-4.5 2-1.5-1.5-2.74-2-4.5-2A5.5 5.5 0 0 0 2 8.5c0 2.3 1.5 4.05 3 5.5l7 7Z";
    public const string Compare = "M18 8a3 3 0 1 0 0-6a3 3 0 1 0 0 6 M6 22a3 3 0 1 0 0-6a3 3 0 1 0 0 6 M13 5h3a2 2 0 0 1 2 2v7 M11 19H8a2 2 0 0 1-2-2v-7";
    public const string Megaphone = "M3 11l18-5v12L3 14v-3z M11.6 16.8a3 3 0 1 1-5.8-1.6";

    /// <summary>A stroked icon at <paramref name="size"/> pixels.</summary>
    public static Control Make(string data, double size = 16, IBrush? brush = null, double stroke = 1.8)
    {
        var path = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse(data),
            Stroke = brush ?? Brushes.White,
            StrokeThickness = stroke,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round,
            Width = 24,
            Height = 24,
        };
        return new Viewbox { Width = size, Height = size, Child = new Canvas { Width = 24, Height = 24, Children = { path } } };
    }

    /// <summary>The icon for a file extension or format id.</summary>
    public static string ForFormat(string ext) => ext.ToLowerInvariant().TrimStart('.') switch
    {
        "png" or "jpg" or "jpeg" or "webp" or "bmp" or "tiff" or "tif" or "avif" or "heic" or "ico" or "svg" => Image,
        "gif" => Gif,
        "mp4" or "mov" or "webm" or "mkv" or "avi" or "m4v" => Film,
        "mp3" or "wav" or "flac" or "m4a" or "ogg" or "opus" or "aac" => Music,
        "zip" or "tgz" or "tar" or "gz" or "7z" or "rar" => Archive,
        "pdf" or "txt" or "docx" or "doc" or "odt" or "rtf" or "md" => FileText,
        "html" or "htm" => Globe,
        "json" or "yaml" or "yml" or "xml" => Code,
        "csv" or "xlsx" or "xls" or "ods" => Table,
        "epub" => Book,
        "folder" => Folder,
        _ => File,
    };
}
