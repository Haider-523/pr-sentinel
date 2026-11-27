namespace PrSentinel;

/// <summary>Allowlist enforcement, in code, not in prompts. Default: all write
/// actions disabled. Sandbox-live only for explicitly configured repos.</summary>
public static class Allowlist
{
    public const int MaxFileBytes = 200 * 1024;

    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".cs", ".csproj", ".sln", ".slnx", ".props", ".targets", ".json", ".md", ".txt", ".xml", ".config" };

    private static readonly HashSet<string> ProhibitedPaths = new(StringComparer.OrdinalIgnoreCase)
        { ".github/workflows", ".git", "node_modules", "bin", "obj" };

    public static bool IsRepoAllowed(SentinelConfig cfg, string ownerRepo)
        => cfg.AllowedRepos.Any(r => string.Equals(r, ownerRepo, StringComparison.OrdinalIgnoreCase));

    public static bool IsWriteAllowed(SentinelConfig cfg, string ownerRepo, string mode)
        => mode == "sandbox-live" && IsRepoAllowed(cfg, ownerRepo);

    /// <summary>Validates a repo-relative path. Rejects traversal, absolute
    /// paths, prohibited directories, binaries, oversized files.</summary>
    public static (bool Ok, string? Error) ValidatePath(string path, long sizeBytes = 0)
    {
        if (string.IsNullOrWhiteSpace(path)) return (false, "Empty path");
        var p = path.Replace('\\', '/');
        if (p.StartsWith('/')) return (false, "Absolute paths are not allowed");
        if (p.Split('/').Any(s => s is ".." or ".")) return (false, "Path traversal is not allowed");
        if (ProhibitedPaths.Any(d => p.StartsWith(d + "/", StringComparison.OrdinalIgnoreCase) || string.Equals(p, d, StringComparison.OrdinalIgnoreCase)))
            return (false, $"Prohibited path: {p}");
        var ext = System.IO.Path.GetExtension(p);
        if (!AllowedExtensions.Contains(ext)) return (false, $"File type not allowed: {ext}");
        if (sizeBytes > MaxFileBytes) return (false, $"File exceeds {MaxFileBytes} bytes");
        return (true, null);
    }

    /// <summary>Validates a proposed patch: only allowed paths, only allowed
    /// extensions, no default-branch or workflow changes.</summary>
    public static (bool Ok, List<string> Errors) ValidatePatch(IEnumerable<string> changedPaths)
    {
        var errors = new List<string>();
        foreach (var p in changedPaths)
        {
            var (ok, err) = ValidatePath(p);
            if (!ok) errors.Add(err!);
        }
        return (errors.Count == 0, errors);
    }
}
