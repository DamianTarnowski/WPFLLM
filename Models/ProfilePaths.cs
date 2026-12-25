namespace WPFLLM.Models;

/// <summary>The demo has a separate, process-owned profile. It never opens the normal library.</summary>
public static class ProfilePaths
{
    private static string? _demo;
    public static bool IsDemo => _demo is not null;
    public static string Root => _demo ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WPFLLM");

    public static void StartDemo()
    {
        if (IsDemo) return;
        _demo = Directory.CreateTempSubdirectory("WPFLLM-preview-").FullName;
    }

    public static void FinishDemo()
    {
        if (_demo is not { } path) return;
        var directory = new DirectoryInfo(path);
        if (!directory.Exists || directory.LinkTarget is not null ||
            !directory.Name.StartsWith("WPFLLM-preview-", StringComparison.Ordinal) ||
            !string.Equals(Path.TrimEndingDirectorySeparator(Path.GetTempPath()), directory.Parent?.FullName,
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)) return;
        try { directory.Delete(recursive: true); }
        catch (IOException) { /* A locked demo file belongs in the temporary directory. */ }
        catch (UnauthorizedAccessException) { }
    }
}
