using PrSentinel;

namespace PrSentinel.Tests;

/// <summary>Regression tests for the Claude independent review (29 Nov 2026):
/// the .env.example model fix, workspace discovery, Docker error guidance,
/// and hash recomputation in trace verification.</summary>
public class ReviewFixTests
{
    private static RunOptions Opts() => new("owner", "repo", 1, "dry-run", "test-run");

    [Fact]
    public async Task DockerUnavailable_ErrorNamesLocalModeFlag()
    {
        // Only testable where Docker is actually absent; on a machine with
        // Docker the runner would take the Docker path instead.
        if (TestRunner.DockerAvailable()) return;
        var dir = Path.Combine(Path.GetTempPath(), "prs-review-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        try
        {
            var runner = new TestRunner(new SentinelConfig());
            var result = await runner.RunAsync(dir, CancellationToken.None);
            Assert.False(result.Success);
            Assert.Contains("PRSENTINEL_ALLOW_LOCAL_TESTS=1", result.Error ?? "");
        }
        finally { try { Directory.Delete(dir, recursive: true); } catch { /* best effort */ } }
    }

    [Fact]
    public void FindWorkspace_FromSubdir_FindsDemo()
    {
        Environment.SetEnvironmentVariable("PRSENTINEL_WORKSPACE", null);
        var root = Path.Combine(Path.GetTempPath(), "prs-ws-" + Guid.NewGuid().ToString("N")[..8]);
        var deep = Path.Combine(root, "src", "deep");
        Directory.CreateDirectory(deep);
        Directory.CreateDirectory(Path.Combine(root, "demo"));
        try
        {
            Assert.Equal(Path.Combine(root, "demo"), Orchestrator.FindWorkspace(Opts(), deep));
        }
        finally { try { Directory.Delete(root, recursive: true); } catch { /* best effort */ } }
    }

    [Fact]
    public void FindWorkspace_FromSubdir_FindsSolution()
    {
        Environment.SetEnvironmentVariable("PRSENTINEL_WORKSPACE", null);
        var root = Path.Combine(Path.GetTempPath(), "prs-ws-" + Guid.NewGuid().ToString("N")[..8]);
        var checkout = Path.Combine(root, "checkout");
        var deep = Path.Combine(checkout, "src", "deep");
        Directory.CreateDirectory(deep);
        File.WriteAllText(Path.Combine(checkout, "Calculator.sln"), "");
        try
        {
            Assert.Equal(checkout, Orchestrator.FindWorkspace(Opts(), deep));
        }
        finally { try { Directory.Delete(root, recursive: true); } catch { /* best effort */ } }
    }

    [Fact]
    public void FindWorkspace_NothingFound_ReturnsNull()
    {
        Environment.SetEnvironmentVariable("PRSENTINEL_WORKSPACE", null);
        var root = Path.Combine(Path.GetTempPath(), "prs-ws-" + Guid.NewGuid().ToString("N")[..8]);
        var deep = Path.Combine(root, "src", "deep");
        Directory.CreateDirectory(deep);
        try
        {
            Assert.Null(Orchestrator.FindWorkspace(Opts(), deep));
        }
        finally { try { Directory.Delete(root, recursive: true); } catch { /* best effort */ } }
    }

    [Fact]
    public void CapEvidenceText_ShortText_Unchanged()
    {
        Assert.Equal("small evidence", Orchestrator.CapEvidenceText("small evidence"));
    }

    [Fact]
    public void CapEvidenceText_LongText_TruncatedWithMarker()
    {
        var longText = new string('x', 200_000);
        var capped = Orchestrator.CapEvidenceText(longText);
        Assert.True(capped.Length < longText.Length);
        Assert.StartsWith(new string('x', 100), capped);
        Assert.Contains("evidence truncated", capped);
        Assert.Equal(Orchestrator.MaxEvidenceChars, capped.IndexOf("\n[... evidence truncated", StringComparison.Ordinal));
    }

    [Fact]
    public void DotEnv_SetsMissingVars_AndNeverOverrides()
    {
        var dir = Path.Combine(Path.GetTempPath(), "prs-dotenv-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        var suffix = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var keyA = "PRSENTINEL_TEST_DOTENV_A_" + suffix;
        var keyB = "PRSENTINEL_TEST_DOTENV_B_" + suffix;
        var keyC = "PRSENTINEL_TEST_DOTENV_C_" + suffix;
        var path = Path.Combine(dir, ".env");
        try
        {
            Environment.SetEnvironmentVariable(keyC, "from-shell");
            File.WriteAllText(path, $"# a comment\n\n{keyA}=from-dotenv\n{keyB}=\"quoted value\"\n{keyC}=from-dotenv\nbadline-without-equals\n");
            DotEnv.Load(path);
            Assert.Equal("from-dotenv", Environment.GetEnvironmentVariable(keyA));
            Assert.Equal("quoted value", Environment.GetEnvironmentVariable(keyB));
            Assert.Equal("from-shell", Environment.GetEnvironmentVariable(keyC));
        }
        finally
        {
            Environment.SetEnvironmentVariable(keyA, null);
            Environment.SetEnvironmentVariable(keyB, null);
            Environment.SetEnvironmentVariable(keyC, null);
            try { Directory.Delete(dir, recursive: true); } catch { /* best effort */ }
        }
    }

    [Fact]
    public void DotEnv_MissingFile_DoesNothing()
    {
        // Must not throw when there is no .env file.
        DotEnv.Load(Path.Combine(Path.GetTempPath(), "prs-no-such-env-" + Guid.NewGuid().ToString("N")[..8], ".env"));
    }

    [Fact]
    public void AuditTrail_TamperedLine_FailsVerification()
    {
        var dir = Path.Combine(Path.GetTempPath(), "prs-trail-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        try
        {
            string path;
            using (var trail = new AuditTrail("tamper-test", dir))
            {
                path = trail.Path;
                trail.Append("StateA", "Tool", "first event summary", "ok", "check");
                trail.Append("StateB", "Tool", "second event summary", "ok", "check");
            }
            var (ok, events, _) = AuditTrail.Verify(path);
            Assert.True(ok, "untampered trace must verify");
            Assert.Equal(2, events);
            var lines = File.ReadAllLines(path);
            lines[1] = lines[1].Replace("second event summary", "tampered event summary", StringComparison.Ordinal);
            File.WriteAllLines(path, lines);
            var (okAfter, _, error) = AuditTrail.Verify(path);
            Assert.False(okAfter, "a tampered line must fail verification");
            Assert.Contains("Hash mismatch", error ?? "");
        }
        finally { try { Directory.Delete(dir, recursive: true); } catch { /* best effort */ } }
    }

    [Fact]
    public void AuditTrail_CommittedLiveTrace_StillVerifies()
    {
        // The live run trace committed to the repo must still verify after
        // hash recomputation was added to Verify (old traces stay valid).
        var trace = FindRepoFile("traces/run-dfedb6d64291.jsonl");
        Assert.True(File.Exists(trace), "committed live trace must exist in the repo");
        var (ok, events, error) = AuditTrail.Verify(trace);
        Assert.True(ok, error ?? "live trace must verify");
        Assert.Equal(15, events);
    }

    private static string FindRepoFile(string relative)
    {
        // Same walk-up as ModelProviderTests: the reflection runner loads
        // this assembly from outside the repo.
        var start = Path.GetDirectoryName(typeof(ReviewFixTests).Assembly.Location)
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
        return Path.Combine(AppContext.BaseDirectory, relative);
    }
}
