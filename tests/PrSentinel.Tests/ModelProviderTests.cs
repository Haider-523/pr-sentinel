using System.Net;
using PrSentinel;

namespace PrSentinel.Tests;

/// <summary>Model-provider error surfacing + demo workspace guard.
/// Regression tests for the first live run (2026-11-29): Gemini returned a
/// bare 404 whose real cause (retired model) was hidden because the old
/// code used EnsureSuccessStatusCode and threw the status away; and the
/// Docker test run reported 0 failures because the workspace pointed at
/// the app project folder, where `dotnet test` finds no tests.</summary>
public class ModelProviderTests
{
    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _status;
        private readonly string _body;
        public FakeHandler(HttpStatusCode status, string body) { _status = status; _body = body; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            => Task.FromResult(new HttpResponseMessage(_status) { Content = new StringContent(_body) });
    }

    [Fact]
    public async Task GeminiProvider_404_IncludesErrorBody()
    {
        var cfg = new SentinelConfig { GeminiApiKey = "test-key", GeminiModel = "gemini-3.5-flash-lite" };
        var http = new HttpClient(new FakeHandler(HttpStatusCode.NotFound,
            """{"error":{"code":404,"message":"models/gemini-2.5-flash is no longer available to new users.","status":"NOT_FOUND"}}"""));
        var provider = new GeminiProvider(cfg, http);
        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => provider.GenerateAsync("sys", "hi", CancellationToken.None));
        Assert.Contains("no longer available", ex.Message);
        Assert.Contains("404", ex.Message);
    }

    [Fact]
    public async Task GroqProvider_404_IncludesErrorBody()
    {
        var cfg = new SentinelConfig { GroqApiKey = "test-key", GroqModel = "llama-3.3-70b-versatile" };
        var http = new HttpClient(new FakeHandler(HttpStatusCode.NotFound,
            """{"error":{"message":"The model `llama-3.3-70b-versatile` does not exist.","type":"invalid_request_error"}}"""));
        var provider = new GroqProvider(cfg, http);
        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => provider.GenerateAsync("sys", "hi", CancellationToken.None));
        Assert.Contains("does not exist", ex.Message);
    }

    [Fact]
    public async Task GeminiProvider_200_ReturnsText()
    {
        var cfg = new SentinelConfig { GeminiApiKey = "test-key", GeminiModel = "gemini-3.5-flash-lite" };
        var http = new HttpClient(new FakeHandler(HttpStatusCode.OK,
            """{"candidates":[{"content":{"parts":[{"text":"hello"}]}}]}"""));
        var provider = new GeminiProvider(cfg, http);
        var text = await provider.GenerateAsync("sys", "hi", CancellationToken.None);
        Assert.Equal("hello", text);
    }

    [Fact]
    public void DemoSolution_ExistsAndListsBothProjects()
    {
        var sln = FindRepoFile("demo/Calculator.sln");
        Assert.True(File.Exists(sln), "demo/Calculator.sln must exist: bare `dotnet test` at the demo root needs it");
        var text = File.ReadAllText(sln);
        Assert.Contains("Calculator\\Calculator.csproj", text);
        Assert.Contains("Calculator.Tests\\Calculator.Tests.csproj", text);
    }

    private static string FindRepoFile(string relative)
    {
        // Start from the test assembly's own location: the reflection
        // runner loads this assembly from outside the repo, so
        // AppContext.BaseDirectory is the runner's folder, not the repo.
        var start = Path.GetDirectoryName(typeof(ModelProviderTests).Assembly.Location)
            ?? AppContext.BaseDirectory;
        var dir = new DirectoryInfo(start);
        for (var i = 0; i < 8 && dir is not null; i++, dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, relative);
            if (File.Exists(candidate)) return candidate;
        }
        var cwd = new DirectoryInfo(Directory.GetCurrentDirectory());
        for (var i = 0; i < 8 && cwd is not null; i++, cwd = cwd.Parent)
        {
            var candidate = Path.Combine(cwd.FullName, relative);
            if (File.Exists(candidate)) return candidate;
        }
        return Path.Combine(start, relative);
    }
}
