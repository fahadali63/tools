namespace Tools.Core.Tests;

internal static class Temp
{
    /// <summary>Deletes a test folder. On Windows a virus scanner can hold a new file for a moment, so it retries, then gives up quietly.</summary>
    public static void Delete(string dir)
    {
        for (var attempt = 0; attempt < 10; attempt++)
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); return; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Thread.Sleep(200); }
        }
    }
}
