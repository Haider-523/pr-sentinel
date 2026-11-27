using System.Text.Json;

namespace PrSentinel;

/// <summary>Kill switch: three independent paths, all leading to the same
/// CancellationTokenSource. 1) Ctrl+C (Console.CancelKeyPress). 2) `stop`
/// command writing a stop file. 3) External stop-signal file dropped into
/// the runs dir. The orchestrator polls the file, propagates the token to
/// every tool (including Docker via process kill), blocks new tool calls
/// after activation, cleans up, and writes a final cancellation trace.
/// Response time is measured and recorded in the trace.</summary>
public sealed class KillSwitch
{
    private readonly CancellationTokenSource _cts = new();
    private readonly string _stopFile;
    private DateTimeOffset? _requestedAt;
    private readonly object _lock = new();

    public CancellationToken Token => _cts.Token;
    public bool IsRequested => _cts.IsCancellationRequested;
    public DateTimeOffset? RequestedAt => _requestedAt;
    public string? Reason { get; private set; }

    public KillSwitch(string runId, string runsDir)
    {
        Directory.CreateDirectory(runsDir);
        _stopFile = Path.Combine(runsDir, $"{runId}.stop");
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; RequestStop("Ctrl+C"); };
    }

    public void RequestStop(string reason)
    {
        lock (_lock)
        {
            if (_cts.IsCancellationRequested) return;
            _requestedAt = DateTimeOffset.UtcNow;
            Reason = reason;
            _cts.Cancel();
        }
    }

    /// <summary>External stop: another terminal runs `prsentinel stop --run-id X`.</summary>
    public void WriteStopFile(string reason)
    {
        File.WriteAllText(_stopFile, JsonSerializer.Serialize(new { reason, at = DateTimeOffset.UtcNow }));
    }

    /// <summary>Polled by the orchestrator between tool calls.</summary>
    public bool PollExternalStop()
    {
        if (!File.Exists(_stopFile)) return false;
        try
        {
            var json = JsonDocument.Parse(File.ReadAllText(_stopFile));
            RequestStop(json.RootElement.TryGetProperty("reason", out var r) ? r.GetString() ?? "external stop" : "external stop");
            return true;
        }
        catch { RequestStop("external stop (unparseable stop file)"); return true; }
    }

    public double? ResponseTimeMs(DateTimeOffset startedAt)
        => _requestedAt is null ? null : (_requestedAt.Value - startedAt).TotalMilliseconds;
}
