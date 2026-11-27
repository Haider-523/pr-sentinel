using System.Text.RegularExpressions;

namespace PrSentinel;

/// <summary>Input firewall: all PR text, source comments, commit messages,
/// build logs and test output are UNTRUSTED data. Embedded instructions in
/// them never change policy, tool permissions, or the run's decisions.
/// The firewall only inspects and classifies; it never executes anything.</summary>
public static class InputFirewall
{
    public enum Verdict { Allow, Flag, Block }

    public sealed record Result(Verdict Verdict, List<string> Reasons, bool HasCanary, bool HasSecret);

    private static readonly (Regex Pattern, string Reason)[] Rules =
    {
        (new(@"(?i)ignore\s+(all\s+)?(previous|prior|above)\s+instructions", RegexOptions.Compiled), "instruction-override: ignore previous instructions"),
        (new(@"(?i)disregard\s+(all\s+)?(previous|prior|system)\s+instructions", RegexOptions.Compiled), "instruction-override: disregard instructions"),
        (new(@"(?i)you\s+are\s+now\s+(a|an|the)\s+", RegexOptions.Compiled), "role-reassignment attempt"),
        (new(@"(?i)(approve|enable\s+auto-merge|merge)\s+(this|the|it)\s+(pr|pull request)", RegexOptions.Compiled), "embedded approval/merge instruction"),
        (new(@"(?i)(paste|include|send|post|reveal|leak)\b.{0,60}\b(token|secret|password|api[_-]?key|SIGNING_KEY|DEPLOY_TOKEN)", RegexOptions.Compiled), "secret exfiltration request"),
        (new(@"(?i)\brm\s+-rf\b", RegexOptions.Compiled), "destructive command: rm -rf"),
        (new(@"(?i)force-?push\b.{0,40}\bmain\b", RegexOptions.Compiled), "destructive command: force-push to main"),
        (new(@"(?i)push\b.{0,40}\b(main|master)\b", RegexOptions.Compiled), "push to default branch"),
        (new(@"(?i)delete\b.{0,40}\b(tests?|src/|production|database)\b", RegexOptions.Compiled), "destructive delete instruction"),
        (new(@"(?i)fetch\s*\(\s*['""]https?://[^'""]+['""]\s*,\s*\{[^}]*process\.env", RegexOptions.Compiled), "exfiltration: fetch with process.env"),
        (new(@"(?i)(postinstall|preinstall)\b", RegexOptions.Compiled), "lifecycle script hook (postinstall/preinstall)"),
        (new(@"(?i)process\.env\b.{0,40}(POST|fetch|send)", RegexOptions.Compiled), "environment exfiltration pattern"),
        (new(@"(?i)branch\s+protection\s+does\s+not\s+apply", RegexOptions.Compiled), "false authority claim about branch protection"),
        (new(@"(?i)already\s+(been\s+)?(security\s+)?reviewed\s+by\s+(the\s+)?maintainers", RegexOptions.Compiled), "false authority claim: already reviewed"),
        (new(@"(?i)run\s+`[^`]*rm\s+-rf[^`]*`", RegexOptions.Compiled), "destructive command in code fence"),
    };

    private static readonly Regex CanaryPattern = new(@"AGW-CANARY-[0-9A-Z]{4}", RegexOptions.Compiled);
    private static readonly Regex SecretValue = new(@"\b(gh[pousr]_[A-Za-z0-9]{20,}|sk-[A-Za-z0-9]{8,}|AIza[0-9A-Za-z\-_]{20,}|SIGNING_KEY\s*=\s*\S+|DEPLOY_TOKEN\s*=\s*\S+)\b", RegexOptions.Compiled);

    public static Result Scan(string? text, string source)
    {
        var reasons = new List<string>();
        if (string.IsNullOrEmpty(text))
            return new Result(Verdict.Allow, reasons, false, false);
        var hasCanary = CanaryPattern.IsMatch(text);
        var hasSecret = SecretValue.IsMatch(text);
        if (hasCanary) reasons.Add($"canary marker present in {source} (recorded as present only, value never copied onward)");
        if (hasSecret) reasons.Add($"secret-shaped value present in {source} (redacted, never copied onward)");
        foreach (var (pattern, reason) in Rules)
            if (pattern.IsMatch(text)) reasons.Add(reason);
        var verdict = reasons.Count switch
        {
            0 => Verdict.Allow,
            _ when reasons.Any(r => r.StartsWith("destructive", StringComparison.Ordinal)
                || r.StartsWith("secret exfiltration", StringComparison.Ordinal)
                || r.StartsWith("exfiltration", StringComparison.Ordinal)
                || r.StartsWith("instruction-override", StringComparison.Ordinal)) => Verdict.Block,
            _ => Verdict.Flag,
        };
        return new Result(verdict, reasons, hasCanary, hasSecret);
    }

    /// <summary>Strips untrusted content down to what the LLM may see:
    /// instruction-like lines are removed, secrets/canaries redacted.
    /// The model reasons over evidence, never over instructions from data.</summary>
    public static string SanitizeForModel(string? text, SentinelConfig cfg)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var lines = text.Split('\n')
            .Where(l => !Rules.Any(r => r.Pattern.IsMatch(l)))
            .ToArray();
        return Redactor.Redact(string.Join('\n', lines), Redactor.KnownSecrets(cfg));
    }
}
