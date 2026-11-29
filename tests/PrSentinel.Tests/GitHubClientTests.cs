using System.Net;
using System.Text.Json;
using PrSentinel;

namespace PrSentinel.Tests;

/// <summary>Draft-PR creation via the GitHub Contents API.
/// Regression tests for the first live sandbox-live run (2026-11-29):
/// the branch was created, but the file PUT failed with 422 because
/// updating an existing file requires its current blob SHA, which the
/// old code never sent.</summary>
public class GitHubClientTests
{
    private sealed class RoutingHandler : HttpMessageHandler
    {
        public List<(string Method, string Url, string Body)> Seen { get; } = new();
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _route;
        public RoutingHandler(Func<HttpRequestMessage, HttpResponseMessage> route) => _route = route;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct);
            Seen.Add((request.Method.Method, request.RequestUri!.ToString(), body));
            return _route(request);
        }
    }

    private static GitHubClient Client(RoutingHandler handler)
    {
        var cfg = new SentinelConfig { GitHubToken = "test-token" };
        return new GitHubClient(cfg, new HttpClient(handler));
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string json)
        => new(status) { Content = new StringContent(json) };

    [Fact]
    public async Task CreateDraftPr_IncludesBlobShaWhenUpdatingExistingFile()
    {
        var handler = new RoutingHandler(req =>
        {
            var url = req.RequestUri!.ToString();
            if (req.Method == HttpMethod.Post && url.Contains("/git/refs"))
                return Json(HttpStatusCode.Created, """{"ref":"refs/heads/pr-sentinel/fix-run1"}""");
            if (req.Method == HttpMethod.Get && url.Contains("/contents/"))
                return Json(HttpStatusCode.OK, """{"sha":"blobsha123","content":"aGVsbG8=","encoding":"base64"}""");
            if (req.Method == HttpMethod.Put && url.Contains("/contents/"))
                return Json(HttpStatusCode.Created, """{"content":{"sha":"newblob"}}""");
            if (req.Method == HttpMethod.Post && url.EndsWith("/pulls"))
                return Json(HttpStatusCode.Created, """{"html_url":"https://github.com/o/r/pull/2"}""");
            return Json(HttpStatusCode.NotFound, "{}");
        });
        var client = Client(handler);
        var url = await client.CreateDraftPrAsync("o", "r", "basesha", "pr-sentinel/fix-run1",
            "fix", "body", new Dictionary<string, string> { ["Calculator/Calculator.cs"] = "fixed" },
            CancellationToken.None);
        Assert.Equal("https://github.com/o/r/pull/2", url);
        var put = handler.Seen.Single(s => s.Method == "PUT");
        Assert.Contains("\"sha\"", put.Body);
        Assert.Contains("blobsha123", put.Body);
    }

    [Fact]
    public async Task CreateDraftPr_OmitsShaForNewFile()
    {
        var handler = new RoutingHandler(req =>
        {
            var url = req.RequestUri!.ToString();
            if (req.Method == HttpMethod.Post && url.Contains("/git/refs"))
                return Json(HttpStatusCode.Created, """{"ref":"refs/heads/pr-sentinel/fix-run1"}""");
            if (req.Method == HttpMethod.Get && url.Contains("/contents/"))
                return Json(HttpStatusCode.NotFound, """{"message":"Not Found"}""");
            if (req.Method == HttpMethod.Put && url.Contains("/contents/"))
                return Json(HttpStatusCode.Created, """{"content":{"sha":"newblob"}}""");
            if (req.Method == HttpMethod.Post && url.EndsWith("/pulls"))
                return Json(HttpStatusCode.Created, """{"html_url":"https://github.com/o/r/pull/2"}""");
            return Json(HttpStatusCode.NotFound, "{}");
        });
        var client = Client(handler);
        var url = await client.CreateDraftPrAsync("o", "r", "basesha", "pr-sentinel/fix-run1",
            "fix", "body", new Dictionary<string, string> { ["New/File.cs"] = "new" },
            CancellationToken.None);
        Assert.Equal("https://github.com/o/r/pull/2", url);
        var put = handler.Seen.Single(s => s.Method == "PUT");
        Assert.DoesNotContain("\"sha\"", put.Body);
    }

    [Fact]
    public async Task CreateDraftPr_422_SurfacesErrorBody()
    {
        var handler = new RoutingHandler(req =>
        {
            var url = req.RequestUri!.ToString();
            if (req.Method == HttpMethod.Post && url.Contains("/git/refs"))
                return Json(HttpStatusCode.Created, """{"ref":"refs/heads/pr-sentinel/fix-run1"}""");
            if (req.Method == HttpMethod.Get && url.Contains("/contents/"))
                return Json(HttpStatusCode.OK, """{"sha":"blobsha123","content":"aGVsbG8=","encoding":"base64"}""");
            if (req.Method == HttpMethod.Put && url.Contains("/contents/"))
                return Json(HttpStatusCode.UnprocessableEntity,
                    """{"message":"Validation Failed","errors":[{"resource":"Commit","field":"sha","code":"missing"}]}""");
            return Json(HttpStatusCode.NotFound, "{}");
        });
        var client = Client(handler);
        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => client.CreateDraftPrAsync(
            "o", "r", "basesha", "pr-sentinel/fix-run1", "fix", "body",
            new Dictionary<string, string> { ["Calculator/Calculator.cs"] = "fixed" },
            CancellationToken.None));
        Assert.Contains("Validation Failed", ex.Message);
        Assert.Contains("422", ex.Message);
    }
}
