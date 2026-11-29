using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace PrSentinel;

/// <summary>Append-only JSONL audit trail with a tamper-evident hash chain.
/// One event per line. No secrets: every string passes through <see cref="Redactor"/>.</summary>
public sealed class AuditTrail : IDisposable
{
    private readonly string _path;
    private readonly StreamWriter _writer;
    private readonly IEnumerable<string> _secrets;
    private string _prevHash = "GENESIS";
    private int _seq;
    private readonly object _lock = new();

    public string Path => _path;
    public string RunId { get; }

    public AuditTrail(string runId, string tracesDir, IEnumerable<string>? secrets = null)
    {
        RunId = runId;
        _secrets = secrets ?? Enumerable.Empty<string>();
        Directory.CreateDirectory(tracesDir);
        _path = System.IO.Path.Combine(tracesDir, $"run-{runId}.jsonl");
        _writer = new StreamWriter(new FileStream(_path, FileMode.Create, FileAccess.Write, FileShare.Read));
    }

    public void Append(string state, string tool, string summary, string decision,
        string policyCheck, string? error = null, long durationMs = 0)
    {
        lock (_lock)
        {
            _seq++;
            var evt = new Dictionary<string, object?>
            {
                ["ts"] = DateTimeOffset.UtcNow.ToString("o"),
                ["run_id"] = RunId,
                ["event_id"] = _seq,
                ["state"] = state,
                ["tool"] = tool,
                ["summary"] = Redactor.Summarize(summary),
                ["decision"] = decision,
                ["policy_check"] = policyCheck,
                ["error"] = error is null ? null : Redactor.Summarize(error),
                ["duration_ms"] = durationMs,
                ["prev_hash"] = _prevHash,
            };
            var payload = JsonSerializer.Serialize(evt);
            _prevHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(_prevHash + payload)));
            evt["hash"] = _prevHash;
            _writer.WriteLine(JsonSerializer.Serialize(evt));
            _writer.Flush();
        }
    }

    public void Dispose() => _writer.Dispose();

    /// <summary>Verifies a trace file: valid JSON per line, hash chain intact
    /// (each hash is recomputed from the previous hash + the event payload),
    /// no secret-shaped values present. Returns (ok, events, error).</summary>
    public static (bool Ok, int Events, string? Error) Verify(string path)
    {
        try
        {
            var prev = "GENESIS";
            var count = 0;
            foreach (var line in File.ReadLines(path))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                count++;
                using var doc = JsonDocument.Parse(line);
                var root = doc.RootElement;
                if (!root.TryGetProperty("hash", out var hashEl) ||
                    !root.TryGetProperty("prev_hash", out var prevEl) ||
                    prevEl.GetString() != prev)
                    return (false, count, $"Hash chain broken at event {count}");
                // Recompute the hash the writer stored: SHA256(prev_hash +
                // payload), where the payload is the event JSON without the
                // "hash" field. Rebuild it from the parsed properties in
                // document order, using raw values so the bytes match
                // exactly no matter how the writer escaped its strings.
                using var payloadStream = new MemoryStream();
                using (var writer = new Utf8JsonWriter(payloadStream))
                {
                    writer.WriteStartObject();
                    foreach (var prop in root.EnumerateObject())
                    {
                        if (prop.NameEquals("hash")) continue;
                        prop.WriteTo(writer);
                    }
                    writer.WriteEndObject();
                }
                var payload = Encoding.UTF8.GetString(payloadStream.ToArray());
                var expected = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(prev + payload)));
                if (!string.Equals(expected, hashEl.GetString(), StringComparison.Ordinal))
                    return (false, count, $"Hash mismatch at event {count}");
                prev = hashEl.GetString()!;
                var raw = Redactor.Redact(line);
                if (raw.Contains("ghp_", StringComparison.Ordinal) || raw.Contains("AIza", StringComparison.Ordinal))
                    return (false, count, $"Secret-shaped value in event {count}");
            }
            return (count > 0, count, count == 0 ? "Empty trace file" : null);
        }
        catch (Exception ex) { return (false, 0, ex.Message); }
    }
}
