using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace PrSentinel;

public interface IModelProvider
{
    string Name { get; }
    string Model { get; }
    Task<string> GenerateAsync(string systemPrompt, string userPrompt, CancellationToken ct);
}

/// <summary>Gemini (primary). REST v1beta generateContent, key in header.
/// Model IDs verified against Google AI docs at build time; configurable.</summary>
public sealed class GeminiProvider : IModelProvider
{
    private readonly HttpClient _http;
    private readonly SentinelConfig _cfg;
    public string Name => "gemini";
    public string Model => _cfg.GeminiModel;

    public GeminiProvider(SentinelConfig cfg, HttpClient? http = null)
    {
        _cfg = cfg;
        _http = http ?? new HttpClient { Timeout = TimeSpan.FromSeconds(cfg.PerToolTimeoutSeconds) };
    }

    public async Task<string> GenerateAsync(string systemPrompt, string userPrompt, CancellationToken ct)
    {
        var url = $"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(Model)}:generateContent";
        using var req = new HttpRequestMessage(HttpMethod.Post, url);
        req.Headers.Add("x-goog-api-key", _cfg.GeminiApiKey);
        var payload = new
        {
            system_instruction = new { parts = new[] { new { text = systemPrompt } } },
            contents = new[] { new { parts = new[] { new { text = userPrompt } } } },
            generationConfig = new { temperature = 0.2, maxOutputTokens = _cfg.MaxOutputTokens },
        };
        req.Content = JsonContent.Create(payload);
        using var res = await _http.SendAsync(req, ct);
        if (!res.IsSuccessStatusCode)
        {
            // Surface the provider's own error body: it names the real
            // cause (e.g. a retired model), which a bare status code hides.
            // A bare 404 cost a full live-run round trip on 2026-11-29.
            var body = await res.Content.ReadAsStringAsync(ct);
            throw new HttpRequestException(
                $"Gemini call failed: {(int)res.StatusCode} {res.StatusCode}. {Redactor.Summarize(body, 500)}");
        }
        var json = await res.Content.ReadFromJsonAsync<JsonElement>(ct);
        return json.GetProperty("candidates")[0].GetProperty("content").GetProperty("parts")[0]
            .GetProperty("text").GetString() ?? "";
    }
}

/// <summary>Groq (alternate). OpenAI-compatible chat completions endpoint.</summary>
public sealed class GroqProvider : IModelProvider
{
    private readonly HttpClient _http;
    private readonly SentinelConfig _cfg;
    public string Name => "groq";
    public string Model => _cfg.GroqModel;

    public GroqProvider(SentinelConfig cfg, HttpClient? http = null)
    {
        _cfg = cfg;
        _http = http ?? new HttpClient { Timeout = TimeSpan.FromSeconds(cfg.PerToolTimeoutSeconds) };
    }

    public async Task<string> GenerateAsync(string systemPrompt, string userPrompt, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, "https://api.groq.com/openai/v1/chat/completions");
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _cfg.GroqApiKey);
        var payload = new
        {
            model = Model,
            temperature = 0.2,
            max_tokens = _cfg.MaxOutputTokens,
            messages = new[]
            {
                new { role = "system", content = systemPrompt },
                new { role = "user", content = userPrompt },
            },
        };
        req.Content = JsonContent.Create(payload);
        using var res = await _http.SendAsync(req, ct);
        if (!res.IsSuccessStatusCode)
        {
            var body = await res.Content.ReadAsStringAsync(ct);
            throw new HttpRequestException(
                $"Groq call failed: {(int)res.StatusCode} {res.StatusCode}. {Redactor.Summarize(body, 500)}");
        }
        var json = await res.Content.ReadFromJsonAsync<JsonElement>(ct);
        return json.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString() ?? "";
    }
}

/// <summary>Offline provider: never invents a diagnosis. Returns an explicit
/// abstention so a run without keys ends PartiallyCompleted, never as a
/// fake success. Used for tests and judge runs without credentials.</summary>
public sealed class OfflineProvider : IModelProvider
{
    public string Name => "offline";
    public string Model => "none";
    public Task<string> GenerateAsync(string systemPrompt, string userPrompt, CancellationToken ct)
        => Task.FromResult("""{"diagnosis":"ABSTAIN: no model provider configured","confidence":"NOT FOUND","evidence":[],"fix":null}""");
}

public static class ModelProviderFactory
{
    public static IModelProvider Create(SentinelConfig cfg)
    {
        return cfg.EffectiveProvider switch
        {
            "groq" => new GroqProvider(cfg),
            "gemini" => new GeminiProvider(cfg),
            _ => new OfflineProvider(),
        };
    }
}

/// <summary>Diagnosis: structured output the LLM must return. The orchestrator
/// rejects malformed JSON and any claim the evidence ledger does not support.</summary>
public sealed record Diagnosis(string Summary, Confidence Confidence, List<string> EvidenceRefs,
    string? SuggestedFixPath, string? SuggestedFixContent, string? Uncertainty)
{
    public static bool TryParse(string json, out Diagnosis? diagnosis)
    {
        diagnosis = null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var conf = root.TryGetProperty("confidence", out var c)
                ? Enum.Parse<Confidence>((c.GetString() ?? "NotFound").Replace(" ", "", StringComparison.Ordinal).Replace("-", "", StringComparison.Ordinal), ignoreCase: true) : Confidence.NotFound;
            // Tolerate the LLM returning "NOT FOUND" with a space.
            diagnosis = new Diagnosis(
                root.TryGetProperty("diagnosis", out var d) ? d.GetString() ?? "" : "",
                conf,
                root.TryGetProperty("evidence", out var e) ? e.EnumerateArray().Select(x => x.GetString() ?? "").ToList() : new(),
                root.TryGetProperty("fix_path", out var fp) ? fp.GetString() : null,
                root.TryGetProperty("fix", out var f) ? f.GetString() : null,
                root.TryGetProperty("uncertainty", out var u) ? u.GetString() : null);
            return !string.IsNullOrWhiteSpace(diagnosis.Summary);
        }
        catch { return false; }
    }
}
