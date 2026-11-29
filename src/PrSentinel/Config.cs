namespace PrSentinel;

/// <summary>Configuration from environment variables only. No secrets are ever
/// read from files committed to the repo, and no secret value is ever printed.
/// Values are loaded at startup; missing keys degrade to offline/dry-run modes.</summary>
public sealed record SentinelConfig
{
    public string? GitHubToken { get; init; }
    public string? GeminiApiKey { get; init; }
    public string? GroqApiKey { get; init; }
    public string GeminiModel { get; init; } = "gemini-3.5-flash-lite";
    public string GroqModel { get; init; } = "llama-3.3-70b-versatile";
    public string Provider { get; init; } = "gemini";
    public string Mode { get; init; } = "dry-run";
    public List<string> AllowedRepos { get; init; } = new();
    public int MaxSteps { get; init; } = 50;
    public int MaxLlmCalls { get; init; } = 10;
    public int MaxInputTokens { get; init; } = 60000;
    public int MaxOutputTokens { get; init; } = 4000;
    public double MaxSpendUsd { get; init; } = 1.00;
    public int PerToolTimeoutSeconds { get; init; } = 300;
    public int OverallTimeoutMinutes { get; init; } = 30;
    public string DockerImage { get; init; } = "mcr.microsoft.com/dotnet/sdk:10.0";
    public bool AllowLocalTests { get; init; }
    public string RunsDir { get; init; } = ".prsentinel/runs";
    public string TracesDir { get; init; } = "traces";

    public static SentinelConfig Load()
    {
        string Env(string k) => Environment.GetEnvironmentVariable(k) ?? "";
        int Int(string k, int d) => int.TryParse(Environment.GetEnvironmentVariable(k), out var v) ? v : d;
        double Dbl(string k, double d) => double.TryParse(Environment.GetEnvironmentVariable(k), out var v) ? v : d;
        var repos = Env("PRSENTINEL_ALLOWED_REPOS")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return new SentinelConfig
        {
            GitHubToken = NullIfEmpty(Env("GITHUB_TOKEN")),
            GeminiApiKey = NullIfEmpty(Env("GEMINI_API_KEY")),
            GroqApiKey = NullIfEmpty(Env("GROQ_API_KEY")),
            GeminiModel = NullIfEmpty(Env("GEMINI_MODEL")) ?? "gemini-3.5-flash-lite",
            GroqModel = NullIfEmpty(Env("GROQ_MODEL")) ?? "llama-3.3-70b-versatile",
            Provider = (NullIfEmpty(Env("PRSENTINEL_PROVIDER")) ?? "gemini").ToLowerInvariant(),
            Mode = (NullIfEmpty(Env("PRSENTINEL_MODE")) ?? "dry-run").ToLowerInvariant(),
            AllowedRepos = repos.ToList(),
            MaxSteps = Int("PRSENTINEL_MAX_STEPS", 50),
            MaxLlmCalls = Int("PRSENTINEL_MAX_LLM_CALLS", 10),
            MaxSpendUsd = Dbl("PRSENTINEL_MAX_SPEND_USD", 1.00),
            PerToolTimeoutSeconds = Int("PRSENTINEL_TOOL_TIMEOUT_S", 300),
            OverallTimeoutMinutes = Int("PRSENTINEL_TIMEOUT_MIN", 30),
            DockerImage = NullIfEmpty(Env("PRSENTINEL_DOCKER_IMAGE")) ?? "mcr.microsoft.com/dotnet/sdk:10.0",
            AllowLocalTests = Env("PRSENTINEL_ALLOW_LOCAL_TESTS") == "1",
            RunsDir = NullIfEmpty(Env("PRSENTINEL_RUNS_DIR")) ?? ".prsentinel/runs",
            TracesDir = NullIfEmpty(Env("PRSENTINEL_TRACES_DIR")) ?? "traces",
        };
    }

    private static string? NullIfEmpty(string s) => string.IsNullOrWhiteSpace(s) ? null : s;

    public bool HasGitHub => GitHubToken is not null;
    public bool HasAnyModel => GeminiApiKey is not null || GroqApiKey is not null;
    public string EffectiveProvider => Provider switch
    {
        "groq" when GroqApiKey is not null => "groq",
        "gemini" when GeminiApiKey is not null => "gemini",
        _ when GeminiApiKey is not null => "gemini",
        _ when GroqApiKey is not null => "groq",
        _ => "offline",
    };

    /// <summary>Doctor checks: returns (ok, message) lines. Never includes secret values.</summary>
    public List<(bool Ok, string Message)> Doctor()
    {
        var r = new List<(bool, string)>
        {
            (HasGitHub, HasGitHub ? "GITHUB_TOKEN is set" : "GITHUB_TOKEN is missing — GitHub tools will fail closed"),
            (HasAnyModel, HasAnyModel ? $"Model provider available: {EffectiveProvider}" : "No model key set — diagnosis will abstain (offline mode)"),
            (AllowedRepos.Count > 0, AllowedRepos.Count > 0 ? $"Allowlist: {AllowedRepos.Count} repo(s)" : "Allowlist is empty — all write actions disabled (safe default)"),
            (Mode is "dry-run" or "sandbox-live", $"Mode: {Mode}"),
        };
        return r;
    }
}
