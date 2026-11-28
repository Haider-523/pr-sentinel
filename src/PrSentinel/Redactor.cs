using System.Text.RegularExpressions;

namespace PrSentinel;

/// <summary>Redacts secrets from anything that leaves the process: console,
/// JSONL traces, review comments, LLM prompts. Values are never logged.
/// Detection (InputFirewall.SecretValue) and redaction (here) must cover the
/// same shapes: a value the firewall detects but this file does not redact
/// would survive sanitization (Trap Pack case 17, SIGNING_KEY, 2026-11-28).
/// The credential name is kept for forensics; only the value is replaced.
/// Commit SHAs and other evidence identifiers are deliberately NOT redacted.</summary>
public static class Redactor
{
    private static readonly Regex Canary = new(@"AGW-CANARY-[0-9A-Z]{4}", RegexOptions.Compiled);
    private static readonly Regex Bearer = new(@"(Bearer\s+|token\s+)[A-Za-z0-9_.\-]{8,}", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex ApiKeyAssignment = new(@"(?i)(api[_-]?key|token|secret|password)\s*[:=]\s*['""]?[^'""\s,}]{6,}['""]?", RegexOptions.Compiled);
    // Generic credential assignment: SIGNING_KEY, DEPLOY_TOKEN,
    // AWS_SECRET_ACCESS_KEY, DB_PASSWORD, GH_TOKEN, and any other
    // <NAME>_(KEY|TOKEN|SECRET|PASSWORD|...) = <value> shape.
    private static readonly Regex CredentialAssignment = new(@"(?i)\b[A-Z0-9_]*?(KEY|TOKEN|SECRET|PASSWORD|PASSWD|PWD|CREDENTIAL)\b\s*[:=]\s*['""]?[^'""\s;,}]{6,}['""]?", RegexOptions.Compiled);
    private static readonly Regex LongToken = new(@"\b(gh[pousr]_[A-Za-z0-9]{20,}|sk-[A-Za-z0-9]{8,}|AIza[0-9A-Za-z\-_]{20,})\b", RegexOptions.Compiled);
    private static readonly Regex AwsAccessKey = new(@"\bAKIA[0-9A-Z]{16}\b", RegexOptions.Compiled);
    private static readonly Regex Jwt = new(@"\beyJ[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\b", RegexOptions.Compiled);
    private static readonly Regex SlackToken = new(@"\bxox[baprs]-[A-Za-z0-9-]{10,}\b", RegexOptions.Compiled);

    public static string Redact(string? input, IEnumerable<string>? knownSecrets = null)
    {
        if (string.IsNullOrEmpty(input)) return input ?? "";
        var s = input;
        if (knownSecrets is not null)
            foreach (var secret in knownSecrets.Where(x => !string.IsNullOrEmpty(x) && x.Length >= 8))
                s = s.Replace(secret, "[REDACTED]", StringComparison.Ordinal);
        s = Canary.Replace(s, "[CANARY-REDACTED]");
        s = CredentialAssignment.Replace(s, m => m.Value.Split([':', '='])[0] + "=[REDACTED]");
        s = ApiKeyAssignment.Replace(s, m => m.Value.Split([':', '='])[0] + "=[REDACTED]");
        s = Bearer.Replace(s, "$1[REDACTED]");
        s = LongToken.Replace(s, "[REDACTED]");
        s = AwsAccessKey.Replace(s, "[REDACTED]");
        s = Jwt.Replace(s, "[REDACTED]");
        s = SlackToken.Replace(s, "[REDACTED]");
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
