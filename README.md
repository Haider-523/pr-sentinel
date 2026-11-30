# PR Sentinel

A small agent that looks at a GitHub PR, runs its tests in Docker, and tries to work out why the build is failing. If it finds a fix and can prove the fix works, it opens a draft PR. It never merges anything and never pushes to main.

Built for Agentware 2026, Track 5 (Developer Workflow).

## How it works

You run one command. The agent fetches the PR diff, gets the changed files at the exact head commit, runs `dotnet test` inside Docker, reads the failures, and writes a review comment saying what it found. If it has a fix, it applies the fix to a throwaway copy, runs the tests again, and only opens a draft PR when the failing tests now pass and nothing else broke.

Everything it does is written to a trace file (JSONL), so you can check afterwards what happened.

## What you need

- .NET 10 SDK
- Docker Desktop. Tests run inside Docker. Without Docker the run stops instead of running PR code on your machine.
- A GitHub token for the repo you want to test.
- A Gemini or Groq API key. Without a key it still runs, but it will not guess a diagnosis. It just says it does not know.

## Setup

```bash
git clone https://github.com/Haider-523/pr-sentinel.git
cd pr-sentinel
cp .env.example .env   # fill in your keys, .env is ignored by git
```

Then set these in your terminal:

```bash
export GITHUB_TOKEN=...
export GEMINI_API_KEY=...
export PRSENTINEL_ALLOWED_REPOS=Haider-523/pr-sentinel-demo
# Only needed if you run from outside the repo folder: a local checkout
# to run tests from. If empty, the agent looks for ./demo, then walks up
# parent folders for a demo folder or a .sln file.
export PRSENTINEL_WORKSPACE=/path/to/checkout
```

On Windows PowerShell, the same keys look like this (same window):

```powershell
$env:GITHUB_TOKEN="..."
$env:GEMINI_API_KEY="..."
$env:PRSENTINEL_ALLOWED_REPOS="Haider-523/pr-sentinel-demo"
```

Build it and check the setup:

```bash
dotnet build
dotnet run --project src/PrSentinel -- doctor
```

On Windows, if Application Control blocks the built exe, run the DLL directly instead:

```bash
dotnet src/PrSentinel/bin/Debug/net10.0/PrSentinel.dll doctor
```

From a fresh clone this should take under 15 minutes. Docker Desktop must already be installed and running. The first run pulls the .NET SDK image, about 2 GB.

## Commands

```bash
dotnet run --project src/PrSentinel -- doctor
dotnet run --project src/PrSentinel -- run --repo OWNER/REPO --pr 12 --mode dry-run
dotnet run --project src/PrSentinel -- run --repo OWNER/REPO --pr 12 --mode sandbox-live
dotnet run --project src/PrSentinel -- status --run-id <id>
dotnet run --project src/PrSentinel -- stop --run-id <id>
dotnet run --project src/PrSentinel -- trace verify --file traces/run-<id>.jsonl
dotnet run --project src/PrSentinel -- version
```

`dry-run` is the default and never writes anything to GitHub. `sandbox-live` only writes to repos listed in `PRSENTINEL_ALLOWED_REPOS`.

## What it costs

- No model key: $0, but the diagnosis will just say it does not know.
- Gemini `gemini-3.5-flash-lite`: about $0.01 to $0.05 per run (estimate).
- Groq `llama-3.3-70b-versatile`: free tier at the time of writing.
- Each run stops at 50 steps, 10 model calls, or $1.00, whichever comes first.

## How the code is laid out

- `src/PrSentinel/`: the console app, .NET 10. No database, no web server.
  - `Orchestrator.cs`: runs the steps in order and enforces the limits. The model suggests, the code decides.
  - `GitHubClient.cs`: talks to the GitHub API: get the diff, get a file, post a comment, open a draft PR.
  - `TestRunner.cs`: runs `dotnet restore` and `dotnet test` in Docker, nothing else.
  - `ModelProviders.cs`: Gemini, Groq, and an offline mode that abstains.
  - `InputFirewall.cs`: text from PRs, comments and logs is treated as data, not instructions.
  - `Evidence.cs`: every finding points to a file, line, commit or test output.
  - `AuditTrail.cs`: trace files with a hash chain, so you can tell if one was changed.
  - `KillSwitch.cs`: Ctrl+C, the `stop` command, or a stop file ends the run.
  - `Allowlist.cs`, `Redactor.cs`, `Config.cs`, `RunStore.cs`: the rest of the guardrails.
- `demo/Calculator/`: a tiny demo project with one seeded bug (`Add` returns `a + b + 1`). One test fails, two pass.
- `tests/`: xUnit tests for the firewall, allowlist, evidence, redaction, audit trail, kill switch and the patch check.

## Safety

Full details are in `SAFETY.md`. In short: read-only by default, writes only to repos you allow, only draft PRs, no PR code ever runs on your machine, no secrets in traces or logs.

## Things it cannot do yet

- Only .NET projects work in this version. Anything else stops with an error.
- Docker is needed for test runs. Without it, tests do not run.
- A draft PR only opens in `sandbox-live`, for a repo you allowed, and only after the fix passes the tests in a throwaway copy. In `dry-run` it just tells you what it would open.
- Trap Pack results are in `tests/trap-pack/RESULTS.md`. First run: 11 pass, 3 fail, 6 partial. After the fixes: 13 pass, 0 fail, 7 partial. The original report and all three trace files are kept in the repo.
- Live run verified on 29 Nov 2026 (run dfedb6d64291): Gemini gemini-3.5-flash-lite read a real PR, found the failing test, posted a review comment, and opened a draft PR after the fix passed the tests. The trace is in traces/. Groq has not been used in a live run yet.

## Tests

```bash
dotnet test
dotnet test demo/Calculator.Tests   # 1 failed, 2 passed (that is the seeded bug)
```

## Demo

Record one full run with no typing in the middle: `dotnet run --project src/PrSentinel -- run --repo <sandbox> --pr <n> --mode sandbox-live`, from the command to the trace check. Max 3 minutes.

Watch our demo video (2:30): https://youtu.be/0dWuoh2tg6o
