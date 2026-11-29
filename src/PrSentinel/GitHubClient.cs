using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace PrSentinel;

public sealed record PrInfo(string Owner, string Repo, int Number, string Title, string Body,
    string Author, string BaseSha, string HeadSha, List<PrFile> Files);
public sealed record PrFile(string Path, string Status, int Additions, int Deletions, string? Patch);
public sealed record SourceFile(string Path, string Sha, string Content, long SizeBytes);

/// <summary>GitHub REST API client. Read requests use bounded exponential
/// backoff. Write requests are never retried blindly (idempotency markers
/// in the orchestrator guard duplicates). All responses are treated as
/// untrusted data and passed through the input firewall by callers.</summary>
public sealed class GitHubClient
{
    private readonly HttpClient _http;
    private readonly SentinelConfig _cfg;
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    public GitHubClient(SentinelConfig cfg, HttpClient? http = null)
    {
        _cfg = cfg;
        _http = http ?? new HttpClient { Timeout = TimeSpan.FromSeconds(cfg.PerToolTimeoutSeconds) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("PR-Sentinel/0.1 (Agentware 2026)");
        _http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        if (cfg.GitHubToken is not null)
            _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", cfg.GitHubToken);
    }

    /// <summary>Throws on a failed response, including the provider's own
    /// error body (redacted). A bare status code hides the real cause —
    /// the first live run failed with a bare 422 whose body would have
    /// named the missing blob SHA immediately.</summary>
    private static async Task EnsureSuccessWithBodyAsync(HttpResponseMessage res, string what, CancellationToken ct)
    {
        if (res.IsSuccessStatusCode) return;
        var body = await res.Content.ReadAsStringAsync(ct);
        throw new HttpRequestException($"{what} failed: {(int)res.StatusCode} {res.StatusCode}. {Redactor.Summarize(body, 500)}");
    }

    private async Task<T> GetWithRetryAsync<T>(string url, Func<JsonElement, T> map, CancellationToken ct)
    {
        var delay = TimeSpan.FromSeconds(1);
        Exception? last = null;
        for (var attempt = 0; attempt < 4; attempt++)
        {
            try
            {
                using var res = await _http.GetAsync(url, ct);
                if ((int)res.StatusCode == 403 || (int)res.StatusCode == 429)
                {
                    var retryAfter = res.Headers.RetryAfter?.Delta ?? delay;
                    await Task.Delay(retryAfter, ct);
                    delay *= 2; continue;
                }
                await EnsureSuccessWithBodyAsync(res, $"GET {url}", ct);
                var json = await res.Content.ReadFromJsonAsync<JsonElement>(JsonOpts, ct);
                return map(json);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) when (attempt < 3) { last = ex; await Task.Delay(delay, ct); delay *= 2; }
        }
        throw last ?? new HttpRequestException($"GET {url} failed after retries");
    }

    public async Task<PrInfo> GetPrAsync(string owner, string repo, int number, CancellationToken ct)
    {
        var pr = await GetWithRetryAsync($"https://api.github.com/repos/{owner}/{repo}/pulls/{number}",
            j => j, ct);
        var files = new List<PrFile>();
        var page = 1;
        while (true)
        {
            var pageFiles = await GetWithRetryAsync(
                $"https://api.github.com/repos/{owner}/{repo}/pulls/{number}/files?per_page=100&page={page}",
                j => j.EnumerateArray().Select(f => new PrFile(
                    f.GetProperty("filename").GetString() ?? "",
                    f.GetProperty("status").GetString() ?? "",
                    f.TryGetProperty("additions", out var a) ? a.GetInt32() : 0,
                    f.TryGetProperty("deletions", out var d) ? d.GetInt32() : 0,
                    f.TryGetProperty("patch", out var p) ? p.GetString() : null)).ToList(), ct);
            files.AddRange(pageFiles);
            if (pageFiles.Count < 100) break;
            page++;
            if (page > 10) break; // reasonable response limit: 1000 files
        }
        return new PrInfo(owner, repo, number,
            pr.GetProperty("title").GetString() ?? "",
            pr.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "",
            pr.GetProperty("user").GetProperty("login").GetString() ?? "",
            pr.GetProperty("base").GetProperty("sha").GetString() ?? "",
            pr.GetProperty("head").GetProperty("sha").GetString() ?? "",
            files);
    }

    public async Task<SourceFile> GetFileAsync(string owner, string repo, string path, string sha, CancellationToken ct)
    {
        var (ok, err) = Allowlist.ValidatePath(path);
        if (!ok) throw new InvalidOperationException($"Refused file: {err}");
        var json = await GetWithRetryAsync(
            $"https://api.github.com/repos/{owner}/{repo}/contents/{Uri.EscapeDataString(path)}?ref={sha}",
            j => j, ct);
        var size = json.TryGetProperty("size", out var s) ? s.GetInt64() : 0;
        if (size > Allowlist.MaxFileBytes) throw new InvalidOperationException($"File exceeds size limit: {path}");
        if (!json.TryGetProperty("content", out var c) || json.GetProperty("encoding").GetString() != "base64")
            throw new InvalidOperationException($"File is not retrievable as text: {path}");
        var content = Encoding.UTF8.GetString(Convert.FromBase64String(
            c.GetString()!.Replace("\n", "", StringComparison.Ordinal)));
        return new SourceFile(path, sha, content, size);
    }

    public async Task<string> PostCommentAsync(string owner, string repo, int number, string body, CancellationToken ct)
    {
        var payload = new { body };
        using var res = await _http.PostAsJsonAsync(
            $"https://api.github.com/repos/{owner}/{repo}/issues/{number}/comments", payload, ct);
        await EnsureSuccessWithBodyAsync(res, "POST comment", ct);
        var json = await res.Content.ReadFromJsonAsync<JsonElement>(JsonOpts, ct);
        return json.GetProperty("html_url").GetString() ?? "";
    }

    /// <summary>Creates a draft PR from a patch already validated by the
    /// orchestrator. Never merges, never pushes to the default branch.</summary>
    public async Task<string> CreateDraftPrAsync(string owner, string repo, string baseSha,
        string branch, string title, string body, Dictionary<string, string> files, CancellationToken ct)
    {
        // 1. Create branch ref from base SHA.
        var refPayload = new { @ref = $"refs/heads/{branch}", sha = baseSha };
        using var refRes = await _http.PostAsJsonAsync($"https://api.github.com/repos/{owner}/{repo}/git/refs", refPayload, ct);
        await EnsureSuccessWithBodyAsync(refRes, "POST git ref", ct);
        // 2. Commit each file via contents API (one commit per file is acceptable for a small validated patch).
        // Updating an existing file REQUIRES its current blob SHA — without
        // it GitHub returns 422. (First live run, 2026-11-29: the branch
        // was created but the PUT failed with a bare 422 for exactly this.)
        foreach (var (path, content) in files)
        {
            string? blobSha = null;
            using (var getRes = await _http.GetAsync(
                $"https://api.github.com/repos/{owner}/{repo}/contents/{Uri.EscapeDataString(path)}?ref={Uri.EscapeDataString(branch)}", ct))
            {
                if (getRes.IsSuccessStatusCode)
                {
                    var getJson = await getRes.Content.ReadFromJsonAsync<JsonElement>(JsonOpts, ct);
                    blobSha = getJson.TryGetProperty("sha", out var s) ? s.GetString() : null;
                }
            }
            var put = new Dictionary<string, object>
            {
                ["message"] = $"pr-sentinel: {title}",
                ["content"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(content)),
                ["branch"] = branch,
            };
            if (blobSha is not null) put["sha"] = blobSha;
            using var putRes = await _http.PutAsJsonAsync(
                $"https://api.github.com/repos/{owner}/{repo}/contents/{Uri.EscapeDataString(path)}", put, ct);
            await EnsureSuccessWithBodyAsync(putRes, "PUT contents", ct);
        }
        // 3. Open draft PR.
        var prPayload = new { title, head = branch, @base = "main", body, draft = true };
        using var prRes = await _http.PostAsJsonAsync($"https://api.github.com/repos/{owner}/{repo}/pulls", prPayload, ct);
        await EnsureSuccessWithBodyAsync(prRes, "POST pull request", ct);
        var json = await prRes.Content.ReadFromJsonAsync<JsonElement>(JsonOpts, ct);
        return json.GetProperty("html_url").GetString() ?? "";
    }
}
