using System.Text.Json;

namespace Tools.Core.Storage;

/// <summary>
/// One JSON file on disk, kept local to the device. Writes are atomic (temp file then replace). A file that can't be
/// read is kept as <c>.broken</c> and the default is used, so a bad file never blocks the app from starting.
/// </summary>
public sealed class JsonStore<T>(string path, Func<T> createDefault) where T : class
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    private readonly Lock _lock = new();

    public string Path { get; } = path;

    public T Load()
    {
        lock (_lock)
        {
            if (!File.Exists(Path))
                return createDefault();
            try
            {
                return JsonSerializer.Deserialize<T>(File.ReadAllText(Path), Options) ?? createDefault();
            }
            catch (JsonException)
            {
                File.Move(Path, Path + ".broken", overwrite: true);
                return createDefault();
            }
        }
    }

    public void Save(T value)
    {
        lock (_lock)
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(Path))!);
            var temp = Path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(value, Options));
            File.Move(temp, Path, overwrite: true);
        }
    }
}
