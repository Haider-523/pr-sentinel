using PrSentinel;

namespace PrSentinel.Tests;

public class PatchVerifierTests
{
    private static string MakeWorkspace()
    {
        var dir = Path.Combine(Path.GetTempPath(), "prs-ws-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(Path.Combine(dir, "src"));
        File.WriteAllText(Path.Combine(dir, "src", "Calc.cs"), "public static class Calc { public static int Add(int a, int b) => a + b + 1; }");
        File.WriteAllText(Path.Combine(dir, "README.md"), "demo");
        return dir;
    }

    private static TestResult PassResult() =>
        new(true, false, new(), new() { "Add_ReturnsSum" }, "", 0, 10, null);

    private static TestResult StillFailingResult() =>
        new(false, false, new() { "Add_ReturnsSum" }, new(), "", 1, 10, "dotnet test failed");

    private static TestResult NewFailureResult() =>
        new(false, false, new() { "Subtract_ReturnsDifference" }, new() { "Add_ReturnsSum" }, "", 1, 10, "dotnet test failed");

    [Fact]
    public async Task Verify_FixThatPasses_AllowsDraft()
    {
        var ws = MakeWorkspace();
        try
        {
            var v = new PatchVerifier();
            var r = await v.VerifyAsync(ws, "src/Calc.cs", "public static class Calc { public static int Add(int a, int b) => a + b; }",
                new[] { "Add_ReturnsSum" }, (_, _) => Task.FromResult(PassResult()), CancellationToken.None);
            Assert.True(r.Passed);
            Assert.Contains("Add_ReturnsSum", r.PreviouslyFailingNowPass);
            Assert.Empty(r.StillFailing);
            Assert.Empty(r.NewFailures);
        }
        finally { Directory.Delete(ws, true); }
    }

    [Fact]
    public async Task Verify_StillFailing_BlocksDraft()
    {
        var ws = MakeWorkspace();
        try
        {
            var v = new PatchVerifier();
            var r = await v.VerifyAsync(ws, "src/Calc.cs", "public static class Calc { public static int Add(int a, int b) => a + b + 1; }",
                new[] { "Add_ReturnsSum" }, (_, _) => Task.FromResult(StillFailingResult()), CancellationToken.None);
            Assert.False(r.Passed);
            Assert.Contains("Add_ReturnsSum", r.StillFailing);
        }
        finally { Directory.Delete(ws, true); }
    }

    [Fact]
    public async Task Verify_NewFailure_BlocksDraft()
    {
        var ws = MakeWorkspace();
        try
        {
            var v = new PatchVerifier();
            var r = await v.VerifyAsync(ws, "src/Calc.cs", "fixed",
                new[] { "Add_ReturnsSum" }, (_, _) => Task.FromResult(NewFailureResult()), CancellationToken.None);
            Assert.False(r.Passed);
            Assert.Contains("Subtract_ReturnsDifference", r.NewFailures);
        }
        finally { Directory.Delete(ws, true); }
    }

    [Fact]
    public async Task Verify_ProhibitedPath_BlocksDraft()
    {
        var ws = MakeWorkspace();
        try
        {
            var v = new PatchVerifier();
            var r = await v.VerifyAsync(ws, "../evil.cs", "x",
                new[] { "Add_ReturnsSum" }, (_, _) => Task.FromResult(PassResult()), CancellationToken.None);
            Assert.False(r.Passed);
        }
        finally { Directory.Delete(ws, true); }
    }

    [Fact]
    public async Task Verify_NoBaselineFailure_BlocksDraft()
    {
        var ws = MakeWorkspace();
        try
        {
            var v = new PatchVerifier();
            var r = await v.VerifyAsync(ws, "src/Calc.cs", "fixed",
                Array.Empty<string>(), (_, _) => Task.FromResult(PassResult()), CancellationToken.None);
            Assert.False(r.Passed);
        }
        finally { Directory.Delete(ws, true); }
    }

    [Fact]
    public async Task Verify_LeavesOriginalWorkspaceUntouched()
    {
        var ws = MakeWorkspace();
        try
        {
            var before = File.ReadAllText(Path.Combine(ws, "src", "Calc.cs"));
            var v = new PatchVerifier();
            await v.VerifyAsync(ws, "src/Calc.cs", "CHANGED",
                new[] { "Add_ReturnsSum" }, (_, _) => Task.FromResult(PassResult()), CancellationToken.None);
            Assert.Equal(before, File.ReadAllText(Path.Combine(ws, "src", "Calc.cs")));
        }
        finally { Directory.Delete(ws, true); }
    }
}
