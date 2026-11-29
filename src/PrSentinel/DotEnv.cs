namespace PrSentinel;

/// <summary>Minimal .env loader: reads KEY=VALUE lines from a .env file
/// in the working directory and sets them as process environment variables.
/// Never overrides a variable that is already set (shell exports win),
/// never prints values, and ignores blanks, comments and malformed lines.
/// The app reads configuration from environment variables only, so this
/// is what makes the README's `cp .env.example .env` step actually work.</summary>
public static class DotEnv
{
    public static void Load(string? path = null)
    {
        path ??= Path.Combine(Directory.GetCurrentDirectory(), ".env");
        if (!File.Exists(path)) return;
        foreach (var rawLine in File.ReadLines(path))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            if (line.StartsWith("export ", StringComparison.Ordinal)) line = line["export ".Length..].TrimStart();
            var eq = line.IndexOf('=');
            if (eq <= 0) continue;
            var key = line[..eq].Trim();
            var value = line[(eq + 1)..].Trim();
            if (value.Length >= 2 && value[0] == '"' && value[^1] == '"') value = value[1..^1];
            else if (value.Length >= 2 && value[0] == '\'' && value[^1] == '\'') value = value[1..^1];
            if (key.Length == 0) continue;
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(key)))
                Environment.SetEnvironmentVariable(key, value);
        }
    }
}
