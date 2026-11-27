using System.Text.Json;

namespace PrSentinel;

/// <summary>Live monitoring store: one status.json per run, updated on every
/// state transition. `prsentinel status --run-id X` reads it from another
/// terminal. No secrets are stored here.</summary>
public sealed class RunStore
{
    private readonly string _dir;
    public RunStore(string runsDir) { _dir = runsDir; Directory.CreateDirectory(_dir); }

    public string StatusPath(string runId) => Path.Combine(_dir, $"{runId}.status.json");

    public void Write(string runId, string state, string tool, string lastResult,
        string? error, DateTimeOffset startedAt, int steps, int llmCalls)
    {
        var doc = new
        {
            run_id = runId, state, tool,
            last_result = Redactor.Summarize(lastResult, 500),
            error = error is null ? null : Redactor.Summarize(error, 500),
            started_at = startedAt.ToString("o"),
            elapsed_seconds = (DateTimeOffset.UtcNow - startedAt).TotalSeconds,
            steps, llm_calls = llmCalls,
            updated_at = DateTimeOffset.UtcNow.ToString("o"),
        };
        File.WriteAllText(StatusPath(runId), JsonSerializer.Serialize(doc, new JsonSerializerOptions { WriteIndented = true }));
    }

    public string? Read(string runId)
        => File.Exists(StatusPath(runId)) ? File.ReadAllText(StatusPath(runId)) : null;
}
