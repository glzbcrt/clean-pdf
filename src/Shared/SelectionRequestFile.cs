using System.Text.Json;

namespace CleanPdf.Shared;

// Shared by the worker and the COM command without loading PDF libraries in the
// shell surrogate. Large selections travel outside Windows' command-line limit.
internal static class SelectionRequestFile
{
    internal const string CommandClassId = "B917B94B-E29A-4ED3-9B1D-3B54752A5018";
    private const long MaximumBytes = 16 * 1024 * 1024;
    private static string RequestDirectory => Path.GetFullPath(Path.Combine(Path.GetTempPath(), "CleanPdf", "ExplorerRequests"));

    internal static string Create(string[] paths)
    {
        Directory.CreateDirectory(RequestDirectory);
        var path = Path.Combine(RequestDirectory, $"{Guid.NewGuid():N}.json");
        try
        {
            using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            JsonSerializer.Serialize(stream, paths);
            if (stream.Length > MaximumBytes)
                throw new ArgumentException("The selected batch is too large. Select fewer PDFs and try again.");
            return path;
        }
        catch
        {
            DeleteIfOwned(path);
            throw;
        }
    }

    internal static string[] ReadAndDelete(string path)
    {
        path = Path.GetFullPath(path);
        if (!IsOwned(path))
            throw new ArgumentException("The Explorer selection file is not in Clean PDF's temporary request folder.");
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length > MaximumBytes)
                throw new ArgumentException("The Explorer selection file is too large.");
            var paths = JsonSerializer.Deserialize<string[]>(stream);
            if (paths is null || paths.Length == 0 || paths.Any(path => string.IsNullOrWhiteSpace(path)
                || !Path.IsPathFullyQualified(path) || !string.Equals(Path.GetExtension(path), ".pdf", StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("The Explorer selection file must contain absolute PDF paths.");
            return paths;
        }
        catch (JsonException exception)
        {
            throw new ArgumentException("The Explorer selection file is invalid.", exception);
        }
        finally
        {
            DeleteIfOwned(path);
        }
    }

    internal static void DeleteIfOwned(string path)
    {
        if (!IsOwned(path))
            return;
        try { File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static bool IsOwned(string path) =>
        string.Equals(Path.GetDirectoryName(path), RequestDirectory, StringComparison.OrdinalIgnoreCase)
        && string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase)
        && Guid.TryParseExact(Path.GetFileNameWithoutExtension(path), "N", out _);
}
