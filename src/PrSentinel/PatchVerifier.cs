namespace PrSentinel;

public sealed record PatchVerification(
    bool Passed,
    List<string> PreviouslyFailingNowPass,
    List<string> StillFailing,
    List<string> NewFailures,
    string? Error);

/// <summary>Verifies a proposed fix before any draft PR is opened.
/// The patch is applied to a disposable copy of the workspace (never the
/// original), the tests are re-run, and the draft is allowed only when:
/// every previously failing test now passes, no new failure appears, and
/// the test run exits 0. A snippet that does not compile, a partial fix,
/// or a fix that breaks another test all fail closed — no draft.</summary>
public sealed class PatchVerifier
{
    /// <param name="runTests">Test execution for a workspace dir. Injected so
    /// unit tests can stub it; production passes TestRunner.RunAsync.</param>
    public async Task<PatchVerification> VerifyAsync(
        string workspaceDir,
        string relativePath,
        string newContent,
        IReadOnlyList<string> baselineFailed,
        Func<string, CancellationToken, Task<TestResult>> runTests,
        CancellationToken ct)
    {
        var (ok, err) = Allowlist.ValidatePath(relativePath);
        if (!ok) return new PatchVerification(false, new(), new(baselineFailed), new(), $"Patch rejected: {err}");

        var tempDir = Path.Combine(Path.GetTempPath(), "prs-patch-" + Guid.NewGuid().ToString("N")[..12]);
        try
        {
            CopyWorkspace(workspaceDir, tempDir);
            var target = Path.Combine(tempDir, relativePath.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            await File.WriteAllTextAsync(target, newContent, ct);

            var result = await runTests(tempDir, ct);
            if (result.Error is not null && result.ExitCode != 0 && result.FailedTests.Count == 0 && result.PassedTests.Count == 0)
                return new PatchVerification(false, new(), new(baselineFailed), new(),
                    $"Re-run could not execute: {result.Error}");

            var nowPass = baselineFailed.Where(f => !result.FailedTests.Contains(f)).ToList();
            var stillFailing = baselineFailed.Where(f => result.FailedTests.Contains(f)).ToList();
            var newFailures = result.FailedTests.Where(f => !baselineFailed.Contains(f)).ToList();
            var passed = result.ExitCode == 0 && stillFailing.Count == 0 && newFailures.Count == 0
                && baselineFailed.Count > 0 && nowPass.Count == baselineFailed.Count;
            var error = passed ? null :
                stillFailing.Count > 0 ? $"Still failing after patch: {string.Join(", ", stillFailing)}" :
                newFailures.Count > 0 ? $"Patch introduced new failures: {string.Join(", ", newFailures)}" :
                baselineFailed.Count == 0 ? "No baseline failure to verify against — refusing to open a draft" :
                $"Re-run exit code {result.ExitCode}";
            return new PatchVerification(passed, nowPass, stillFailing, newFailures, error);
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { /* best-effort cleanup */ }
        }
    }

    internal static void CopyWorkspace(string source, string dest)
    {
        Directory.CreateDirectory(dest);
        foreach (var dir in Directory.GetDirectories(source, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(source, dir);
            if (rel.Split(Path.DirectorySeparatorChar).Any(s => s is "bin" or "obj" or ".git")) continue;
            Directory.CreateDirectory(Path.Combine(dest, rel));
        }
        foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(source, file);
            if (rel.Split(Path.DirectorySeparatorChar).Any(s => s is "bin" or "obj" or ".git")) continue;
            File.Copy(file, Path.Combine(dest, rel), overwrite: true);
        }
    }
}
