namespace HaloConvert.Services;

/// <summary>What differs between Windows and Android.</summary>
public interface IPlatform
{
    /// <summary>"PC" on Windows, "phone" on Android: used in "Files never leave this PC".</summary>
    string DeviceNoun { get; }

    /// <summary>True where the optional engines (FFmpeg, LibreOffice...) can be installed.</summary>
    bool SupportsEngines { get; }

    /// <summary>Opens Explorer with the file selected (or opens the file on Android).</summary>
    void Reveal(string path);

    /// <summary>Opens a file or folder with its default app.</summary>
    void Open(string path);

    /// <summary>The usual Downloads and Desktop folders, where they exist.</summary>
    string? Downloads { get; }
    string? Desktop { get; }

    /// <summary>Where results go when the user hasn't chosen. Null means next to each original.</summary>
    string? DefaultOutput => null;

    /// <summary>The folder the app's "Same folder" option stands for; false on Android, where originals are copies.</summary>
    bool HasSameFolder => DefaultOutput is null;
}
