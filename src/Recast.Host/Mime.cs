namespace Recast.Host;

/// <summary>Content types for the interface's own files and for the files it reads.</summary>
public static class Mime
{
    public static string Of(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".html" or ".htm" => "text/html; charset=utf-8", ".js" or ".mjs" => "text/javascript", ".css" => "text/css", ".wasm" => "application/wasm",
        ".json" or ".webmanifest" => "application/json", ".svg" => "image/svg+xml", ".png" => "image/png", ".jpg" or ".jpeg" => "image/jpeg",
        ".webp" => "image/webp", ".gif" => "image/gif", ".woff2" => "font/woff2", ".pdf" => "application/pdf", ".txt" => "text/plain; charset=utf-8",
        _ => "application/octet-stream",
    };
}
