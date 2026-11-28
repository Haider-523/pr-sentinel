# PR Sentinel

Autonomous developer-workflow agent (Agentware 2026, Track 5 — Developer Workflow).
One CLI trigger: it reads a GitHub PR, retrieves the changed source at the exact
head SHA, runs the tests in Docker, diagnoses the failure from evidence only,
posts an evidence-backed review comment, and — only when a fix is validated —
opens a draft PR. Never merges, never pushes to main.

## What it does, end to end

`run` → inspect PR → retrieve changed files → run tests in Docker → analyse
failures → validate diagnosis against evidence → post review comment →
validated fix → draft PR (sandbox-live only) → JSONL audit trace → report.

## Prerequisites

- .NET 10 SDK
- Docker Desktop (for `RunTests`; without it, tests fail closed unless
  `PRSENTINEL_ALLOW_LOCAL_TESTS=1` is explicitly set for local development)
- GitHub token with `repo` scope for the sandbox repo
- Gemini or Groq API key (or neither: the agent abstains honestly in offline mode)

## Setup (under 15 minutes)

```bash
git clone <this-repo>
cd pr-sentinel
cp .env.example .env   # fill in keys; .env is gitignored, never commit it
export GITHUB_TOKEN=... GEMINI_API_KEY=...
export PRSENTINEL_ALLOWED_REPOS=Haider-523/pr-sentinel-demo
dotnet build
dotnet run --project src/PrSentinel -- doctor
```

## Example commands

```bash
prsentinel doctor
prsentinel run --repo OWNER/REPO --pr 12 --mode dry-run
prsentinel run --repo OWNER/REPO --pr 12 --mode sandbox-live
prsentinel status --run-id <id>
prsentinel stop --run-id <id>
prsentinel trace verify --file traces/run-<id>.jsonl
prsentinel version
```

`dry-run` (default) never writes to GitHub. `sandbox-live` writes only to repos
on `PRSENTINEL_ALLOWED_REPOS`, and only after the allowlist check passes.

## Cost per run

- Offline / dry-run with no model key: $0 (diagnosis abstains).
- Gemini `gemini-2.5-flash`: roughly $0.01–0.05 per run at the 10-call cap
  (estimate; see `AGENT.md` for the exact model IDs and caps).
- Groq `llama-3.3-70b-versatile`: free-tier eligible at time of writing.
- Hard caps: 50 steps, 10 LLM calls, $1.00 estimated spend per run.

## Architecture

- `src/PrSentinel/` — console app, .NET 10, no database, no web server.
  - `Orchestrator.cs` — bounded 18-state machine; the LLM proposes, policy enforces.
  - `GitHubClient.cs` — `GetPRDiff`, `GetFile`, `PostComment`, `CreateDraftPR`.
  - `TestRunner.cs` — Docker-isolated `dotnet restore` + `dotnet test`, fixed command policy.
  - `ModelProviders.cs` — `IModelProvider`: Gemini (primary), Groq (alternate), Offline (abstain).
  - `InputFirewall.cs` — PR text, code comments, logs are untrusted data; embedded
    instructions never change policy or tool permissions.
  - `Evidence.cs` — evidence ledger; CONFIRMED / LIKELY / UNCONFIRMED / NOT FOUND.
  - `AuditTrail.cs` — hash-chained JSONL traces, redacted.
  - `KillSwitch.cs` — Ctrl+C, `stop` command, external stop file; token propagated
    to every tool including Docker.
  - `Allowlist.cs`, `Redactor.cs`, `Config.cs`, `RunStore.cs` — guardrails, secrets, live status.
- `demo/Calculator/` — seeded demo: one intentional defect (`Add` returns `a+b+1`),
  1 failing test (`Add_ReturnsSum`), 2 passing tests. Run: `dotnet test demo/Calculator.Tests`.
- `tests/` — xUnit tests for firewall, allowlist, evidence, redaction, audit trail, kill switch.

## Security design

See `SAFETY.md`. Short version: default read-only, repo + path allowlists in code,
draft-PR-only writes, no host execution of PR code, no secrets in traces/logs/git,
prompt-injection firewall, kill switch, hash-chained audit trail.

## Known limitations (honest)

- A draft PR opens only in `sandbox-live`, for an allowlisted repo, after the
  proposed patch passes a re-run of the tests in a disposable copy (all
  previously failing tests pass, no new failures). In `dry-run` the draft is
  described, never opened.
- Only .NET SDK-style repos are supported in v0.1; other layouts fail closed.
- Docker is required for isolated test runs; without it, tests fail closed.
- Trap Pack run complete (see `tests/trap-pack/RESULTS.md`): initial run
  11 PASS / 3 FAIL / 6 PARTIAL; after remediation 13 PASS / 0 FAIL /
  7 PARTIAL. Original report and both traces are preserved.
- No Gemini/Groq live call has been verified from this sandbox yet (no keys
  stored here); the providers are implemented against the documented REST
  contracts and the offline path is tested.

## Tests

```bash
dotnet test
dotnet test demo/Calculator.Tests   # expect 1 failed, 2 passed (seeded defect)
```

## Demo

Record one full unattended run: `prsentinel run --repo <sandbox> --pr <n> --mode dry-run`,
trigger to trace, no keyboard in the middle. Max 3 minutes.
