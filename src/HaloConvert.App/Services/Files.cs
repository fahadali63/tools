using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;

namespace HaloConvert.Services;

/// <summary>Turns picked or dropped items into local paths. Items without one (Android content links) are copied in.</summary>
public static class Files
{
    public static string ImportFolder { get; set; } = Path.Combine(Path.GetTempPath(), "HaloConvert", "imported");

    public static async Task<IReadOnlyList<string>> PickAsync(Control anchor, bool multiple = true, string title = "Choose files")
    {
        var top = TopLevel.GetTopLevel(anchor);
        if (top is null) return [];
        var picked = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { AllowMultiple = multiple, Title = title });
        return await ToPathsAsync(picked);
    }

    public static async Task<string?> PickFolderAsync(Control anchor, string title = "Choose a folder")
    {
        var top = TopLevel.GetTopLevel(anchor);
        if (top is null) return null;
        var picked = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title });
        return picked.Count > 0 ? picked[0].TryGetLocalPath() : null;
    }

    /// <summary>The files in a drag, or an empty list when it carries none.</summary>
    public static IReadOnlyList<IStorageItem> InDrag(DragEventArgs e) =>
        e.DataTransfer.TryGetFiles() is { } items ? items.ToList() : [];

    public static async Task<IReadOnlyList<string>> ToPathsAsync(IEnumerable<IStorageItem> items)
    {
        var paths = new List<string>();
        foreach (var item in items)
        {
            if (item.TryGetLocalPath() is { } local) { paths.Add(local); continue; }
            if (item is not IStorageFile file) continue;
            Directory.CreateDirectory(ImportFolder);
            var target = Path.Combine(ImportFolder, Path.GetFileName(file.Name));
            await using var input = await file.OpenReadAsync();
            await using var output = File.Create(target);
            await input.CopyToAsync(output);
            paths.Add(target);
        }
        return paths;
    }
}
