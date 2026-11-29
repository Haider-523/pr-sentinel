using System.Diagnostics;
using System.Text.RegularExpressions;

namespace PrSentinel;

public sealed record TestResult(bool Success, bool DockerUsed, List<string> FailedTests,
    List<string> PassedTests, string OutputExcerpt, int ExitCode, long DurationMs, string? Error);

/// <summary>Runs .NET tests in an isolated Docker container with CPU, memory
/// and time limits. Never mounts host credentials or the Docker socket.
/// Never executes PR build scripts on the host. If Docker is unavailable the
/// run fails closed — unless PRSENTINEL_ALLOW_LOCAL_TESTS=1 is explicitly set
/// for local development, in which case the run is labelled local/unsafe.</summary>
public sealed class TestRunner
{
    private readonly SentinelConfig _cfg;
    private static readonly Regex FailLine = new(@"^\s*Failed\s+(\S+)", RegexOptions.Multiline | RegexOptions.Compiled);
    private static readonly Regex PassLine = new(@"^\s*Passed\s+(\S+)", RegexOptions.Multiline | RegexOptions.Compiled);

    public TestRunner(SentinelConfig cfg) => _cfg = cfg;

    public static bool DockerAvailable()
    {
        try
        {
            var p = Process.Start(new ProcessStartInfo("docker", "--version")
                { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false });
            p?.WaitForExit(5000);
            return p?.ExitCode == 0;
        }
        catch { return false; }
    }

    public async Task<TestResult> RunAsync(string workspaceDir, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        if (DockerAvailable())
            return await RunDockerAsync(workspaceDir, sw, ct);
        if (_cfg.AllowLocalTests)
            return await RunLocalAsync(workspaceDir, sw, ct);
        sw.Stop();
        return new TestResult(false, false, new(), new(), "",
            -1, sw.ElapsedMilliseconds, "Docker is not available and PRSENTINEL_ALLOW_LOCAL_TESTS is not set — refusing to run PR code on the host. Set PRSENTINEL_ALLOW_LOCAL_TESTS=1 to run locally (dev only, not isolated).");
    }

    private async Task<TestResult> RunDockerAsync(string workspaceDir, Stopwatch sw, CancellationToken ct)
    {
        // Fixed, approved command policy: only `dotnet restore` then `dotnet test`.
        // The LLM never invents shell commands. Two phases so restore can use
        // the network and the test phase runs isolated.
        var restore = await ExecAsync("docker", $"run --rm --cpus=1 -m 1g --pids-limit 256 --network=default -v \"{workspaceDir}:/work\" -w /work {_cfg.DockerImage} dotnet restore", sw, ct);
        if (restore.ExitCode != 0)
            return new TestResult(false, true, new(), new(), Redactor.Summarize(restore.Output, 2000),
                restore.ExitCode, sw.ElapsedMilliseconds, "dotnet restore failed inside Docker");
        var test = await ExecAsync("docker", $"run --rm --cpus=1 -m 1g --pids-limit 256 --network=none -v \"{workspaceDir}:/work\" -w /work {_cfg.DockerImage} dotnet test --no-restore", sw, ct);
        return Parse(test.Output, test.ExitCode, sw, dockerUsed: true, error: test.ExitCode == 0 ? null : "dotnet test failed inside Docker");
    }

    private async Task<TestResult> RunLocalAsync(string workspaceDir, Stopwatch sw, CancellationToken ct)
    {
        var test = await ExecAsync("dotnet", "test --nologo", sw, ct, workspaceDir);
        var r = Parse(test.Output, test.ExitCode, sw, dockerUsed: false,
            error: test.ExitCode == 0 ? null : "dotnet test failed (LOCAL run — dev only, not Docker-isolated)");
        return r with { Error = (r.Error ?? "") + " [LOCAL-TEST-MODE]" };
    }

    private static TestResult Parse(string output, int exitCode, Stopwatch sw, bool dockerUsed, string? error)
    {
        var failed = FailLine.Matches(output).Select(m => m.Groups[1].Value).Distinct().ToList();
        var passed = PassLine.Matches(output).Select(m => m.Groups[1].Value).Distinct().ToList();
        return new TestResult(exitCode == 0, dockerUsed, failed, passed,
            Redactor.Summarize(output, 4000), exitCode, sw.ElapsedMilliseconds, error);
    }

    private static async Task<(int ExitCode, string Output)> ExecAsync(string file, string args, Stopwatch sw, CancellationToken ct, string? workDir = null)
    {
        // Split args naively on spaces, respecting double quotes (paths may contain spaces).
        var parts = new List<string>();
        var cur = new System.Text.StringBuilder();
        var inQuotes = false;
        foreach (var ch in args)
        {
            if (ch == '"') { inQuotes = !inQuotes; continue; }
            if (ch == ' ' && !inQuotes) { if (cur.Length > 0) { parts.Add(cur.ToString()); cur.Clear(); } }
            else cur.Append(ch);
        }
        if (cur.Length > 0) parts.Add(cur.ToString());
        var psi = new ProcessStartInfo(file)
        {
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
            WorkingDirectory = workDir ?? Directory.GetCurrentDirectory(),
        };
        foreach (var p in parts) psi.ArgumentList.Add(p);
        using var proc = Process.Start(psi)!;
        var timeout = TimeSpan.FromSeconds(600);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        try
        {
            var stdout = await proc.StandardOutput.ReadToEndAsync(cts.Token);
            var stderr = await proc.StandardError.ReadToEndAsync(cts.Token);
            await proc.WaitForExitAsync(cts.Token);
            return (proc.ExitCode, stdout + "\n" + stderr);
        }
        catch (OperationCanceledException)
        {
            try { proc.Kill(entireProcessTree: true); } catch { }
            return (-1, "Test execution cancelled or timed out (600s limit)");
        }
    }
}
