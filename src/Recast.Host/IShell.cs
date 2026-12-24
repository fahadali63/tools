namespace Recast.Host;

/// <summary>What the platform around the host does: pickers, folders and system switches.</summary>
public interface IShell
{
    /// <summary>"windows" or "android".</summary>
    string Platform { get; }
    string Version { get; }
    string? UserName { get; }

    /// <summary>Where results go when they can't sit next to the original.</summary>
    string DefaultOutput { get; }

    /// <summary>False where an original has no folder to save into, as on a phone.</summary>
    bool CanSaveBeside { get; }

    /// <summary>Folders worth looking through for suggestions.</summary>
    IReadOnlyList<string> UsualFolders { get; }

    /// <summary>Lets the person choose files. Empty <paramref name="extensions"/> means any file.</summary>
    Task<IReadOnlyList<string>> PickFiles(IReadOnlyList<string> extensions);
    Task<string?> PickFolder();
    Task<string?> PickSave(string name);

    void Reveal(string path);
    void Open(string path);
    void Share(IReadOnlyList<string> paths);

    /// <summary>Called when new files were written, so the system can list them.</summary>
    void Written(IReadOnlyList<string> paths);

    /// <summary>"minimize", "maximize" or "close".</summary>
    void Window(string action);
    void Theme(string look, string mode);

    /// <summary>The system switches: startup, edgeTray, hotkey, contextMenu.</summary>
    bool GetSwitch(string key);
    void SetSwitch(string key, bool on);
}
