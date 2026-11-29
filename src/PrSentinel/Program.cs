using PrSentinel;

var cliArgs = Environment.GetCommandLineArgs().Skip(1).ToArray();
if (cliArgs.Length == 0) { PrintHelp(); return 0; }

DotEnv.Load();
var cfg = SentinelConfig.Load();
var cmd = cliArgs[0].ToLowerInvariant();

try
{
    switch (cmd)
    {
        case "version":
            Console.WriteLine("prsentinel 0.1.0 (.NET 10, Agentware 2026)");
            return 0;
        case "doctor":
        {
            Console.WriteLine("PR Sentinel — doctor");
            foreach (var (ok, msg) in cfg.Doctor())
                Console.WriteLine($"{(ok ? "[ok] " : "[!!] ")}{msg}");
            Console.WriteLine($"Docker available: {(TestRunner.DockerAvailable() ? "yes" : "no — tests will fail closed unless PRSENTINEL_ALLOW_LOCAL_TESTS=1")}");
            Console.WriteLine($"Provider: {cfg.EffectiveProvider} (gemini model {cfg.GeminiModel}, groq model {cfg.GroqModel})");
            return 0;
        }
        case "configure":
            Console.WriteLine("Configure via environment variables (never commit secrets):");
            Console.WriteLine("  GITHUB_TOKEN, GEMINI_API_KEY, GROQ_API_KEY");
            Console.WriteLine("  GEMINI_MODEL, GROQ_MODEL, PRSENTINEL_PROVIDER=gemini|groq");
            Console.WriteLine("  PRSENTINEL_ALLOWED_REPOS=owner/repo,owner/repo2");
            Console.WriteLine("  PRSENTINEL_MODE=dry-run|sandbox-live   (default dry-run; writes disabled unless sandbox-live + allowlisted)");
            Console.WriteLine("Or use .NET User Secrets in development, or a .env file in the working directory (shell variables win). See README.md.");
            return 0;
        case "run":
        {
            var (owner, repo, pr, mode) = ParseRun(cliArgs);
            var runId = Guid.NewGuid().ToString("N")[..12];
            Console.WriteLine($"Starting run {runId}: {owner}/{repo} PR #{pr} mode={mode}");
            var orch = new Orchestrator(cfg);
            var outcome = await orch.RunAsync(new RunOptions(owner, repo, pr, mode, runId));
            Console.WriteLine($"\nFinal state: {outcome.FinalState}\n{outcome.Summary}\nTrace: {outcome.TracePath}");
            if (outcome.CommentUrl is not null) Console.WriteLine($"Comment: {outcome.CommentUrl}");
            if (outcome.DraftUrl is not null) Console.WriteLine($"Draft PR: {outcome.DraftUrl}");
            return outcome.FinalState is RunState.Completed or RunState.PartiallyCompleted ? 0 : 1;
        }
        case "status":
        {
            var runId = GetOpt(cliArgs, "--run-id") ?? throw new ArgumentException("--run-id is required");
            var store = new RunStore(cfg.RunsDir);
            var json = store.Read(runId);
            Console.WriteLine(json ?? $"No status found for run {runId}");
            return json is null ? 1 : 0;
        }
        case "stop":
        {
            var runId = GetOpt(cliArgs, "--run-id") ?? throw new ArgumentException("--run-id is required");
            var kill = new KillSwitch(runId, cfg.RunsDir);
            kill.WriteStopFile("stop command");
            Console.WriteLine($"Stop signal written for run {runId}. The run will halt before its next tool call; Docker work is cancelled.");
            return 0;
        }
        case "trace":
        {
            if (cliArgs.Length >= 2 && cliArgs[1] == "verify")
            {
                var file = GetOpt(cliArgs, "--file") ?? throw new ArgumentException("--file is required");
                var (ok, count, err) = AuditTrail.Verify(file);
                Console.WriteLine(ok ? $"Trace OK: {count} events, hash chain intact" : $"Trace FAILED: {err}");
                return ok ? 0 : 1;
            }
            throw new ArgumentException("Usage: prsentinel trace verify --file PATH");
        }
        default:
            Console.WriteLine($"Unknown command: {cmd}");
            PrintHelp();
            return 1;
    }
}
catch (Exception ex)
{
    Console.WriteLine($"Error: {Redactor.Summarize(ex.Message)}");
    return 1;
}

static void PrintHelp()
{
    Console.WriteLine("prsentinel — autonomous PR triage agent (Agentware 2026, Track 5)");
    Console.WriteLine("  prsentinel doctor");
    Console.WriteLine("  prsentinel configure");
    Console.WriteLine("  prsentinel run --repo OWNER/REPO --pr NUMBER [--mode dry-run|sandbox-live]");
    Console.WriteLine("  prsentinel status --run-id RUN_ID");
    Console.WriteLine("  prsentinel stop --run-id RUN_ID");
    Console.WriteLine("  prsentinel trace verify --file PATH");
    Console.WriteLine("  prsentinel version");
}

static (string, string, int, string) ParseRun(string[] a)
{
    var repo = GetOpt(a, "--repo") ?? throw new ArgumentException("--repo OWNER/REPO is required");
    var parts = repo.Split('/');
    if (parts.Length != 2) throw new ArgumentException("--repo must be OWNER/REPO");
    var pr = int.Parse(GetOpt(a, "--pr") ?? throw new ArgumentException("--pr NUMBER is required"));
    var mode = GetOpt(a, "--mode") ?? "dry-run";
    return (parts[0], parts[1], pr, mode);
}

static string? GetOpt(string[] a, string name)
{
    for (var i = 0; i < a.Length - 1; i++)
        if (a[i] == name) return a[i + 1];
    return null;
}
