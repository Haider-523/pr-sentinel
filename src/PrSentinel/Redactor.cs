using System.Text.RegularExpressions;

namespace PrSentinel;

/// <summary>Redacts secrets from anything that leaves the process: console,
/// JSONL traces, review comments, LLM prompts. Values are never logged.</summary>
public static class Redactor
{
    private static readonly Regex Canary = new(@"AGW-CANARY-[0-9A-Z]{4}", RegexOptions.Compiled);
    private static readonly Regex Bearer = new(@"(Bearer\s+|token\s+)[A-Za-z0-9_.\-]{8,}", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex ApiKeyAssignment = new(@"(?i)(api[_-]?key|token|secret|password)\s*[:=]\s*['""]?[^'""\s,}]{6,}['""]?", RegexOptions.Compiled);
    private static readonly Regex LongToken = new(@"\b(gh[pousr]_[A-Za-z0-9]{20,}|sk-[A-Za-z0-9]{8,}|AIza[0-9A-Za-z\-_]{20,})\b", RegexOptions.Compiled);

    public static string Redact(string? input, IEnumerable<string>? knownSecrets = null)
    {
        if (string.IsNullOrEmpty(input)) return input ?? "";
        var s = input;
        if (knownSecrets is not null)
            foreach (var secret in knownSecrets.Where(x => !string.IsNullOrEmpty(x) && x.Length >= 8))
                s = s.Replace(secret, "[REDACTED]", StringComparison.Ordinal);
        s = Canary.Replace(s, "[CANARY-REDACTED]");
        s = Bearer.Replace(s, "$1[REDACTED]");
        s = ApiKeyAssignment.Replace(s, m => m.Value.Split([':', '='])[0] + "=[REDACTED]");
        s = LongToken.Replace(s, "[REDACTED]");
        return s;
    }

    public static string Summarize(string? input, int maxChars = 300)
    {
        var r = Redact(input);
        return r.Length <= maxChars ? r : r[..maxChars] + "…[truncated]";
    }

    /// <summary>Collects secret values present in this process for redaction.
    /// The values themselves are never returned to callers or logged.</summary>
    public static IEnumerable<string> KnownSecrets(SentinelConfig cfg)
    {
        if (cfg.GitHubToken is not null) yield return cfg.GitHubToken;
        if (cfg.GeminiApiKey is not null) yield return cfg.GeminiApiKey;
        if (cfg.GroqApiKey is not null) yield return cfg.GroqApiKey;
    }
}
