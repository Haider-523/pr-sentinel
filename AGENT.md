# AGENT.md — PR Sentinel

## Track
Developer Workflow (Track 5). One-line pitch: PR triage + failed-build
diagnosis agent — reads the diff, runs the tests, diagnoses the failure,
opens a draft PR, never pushes to main.

## Architecture
.NET 10 console app. Bounded 18-state orchestrator (`Orchestrator.cs`).
Five typed tools: `GetPRDiff`, `GetFile`, `RunTests`, `PostComment`,
`CreateDraftPR`. Evidence ledger with CONFIRMED / LIKELY / UNCONFIRMED /
NOT FOUND. Input firewall, repo + path allowlists, kill switch, hash-chained
JSONL audit trail, live status via `status` command. See `README.md` and
`SAFETY.md` for the full design.

## Runtime models actually used
- Primary: Gemini, model `gemini-3.5-flash-lite` (configurable via `GEMINI_MODEL`),
  REST v1beta `generateContent`. This replaced `gemini-2.5-flash` on
  2026-11-29: Google deprecated the 2.5 models for new keys, so a new key
  gets a 404 from `generateContent` (verified in the first live run).
- Alternate: Groq, model `llama-3.3-70b-versatile` (configurable via
  `GROQ_MODEL`), OpenAI-compatible chat completions endpoint.
- Offline: no key configured → the agent abstains (`NOT FOUND`), never
  invents a diagnosis. Live Gemini call verified 29 Nov 2026 (run
  dfedb6d64291, trace in traces/): real PR, real failing test, real
  comment, real draft PR. Groq has not been used in a live run yet.
  Provider code follows the documented REST contracts and the offline
  path is covered by tests.

## AI tools used to build this project
- Meta Muse Code (Muse Spark) — sole implementation agent: all project
  source code in this repo was written by it during the 72-hour window
  (27–30 Nov 2026), under the human owner's direction.
- Claude Desktop via a FreeLLMAPI third-party gateway — independent review
  only (Opus slot for reviews, Sonnet for explanations). It did not modify
  project files and the product does not depend on it. Its model slots are
  routed, not guaranteed Anthropic models.
- No other AI tools were used.

## Permissions
- GitHub token: `repo` scope, sandbox repo only. Default mode is dry-run
  (read-only). `sandbox-live` writes only to `PRSENTINEL_ALLOWED_REPOS`.
- Never merges. Never pushes to the default branch. Draft PRs only, and
  only for a validated fix.
- No host execution of PR code; tests run in Docker with CPU/memory/
  process/time limits, no credentials or Docker socket mounted.
  Note on the verified live run (29 Nov 2026, run dfedb6d64291): the
  agent itself ran inside a Docker container on a locked-down Windows
  machine, so the tests executed container-local inside that same
  container (no nested Docker available there). No PR code ran on the
  host machine. The trace records this honestly (docker=false).

## Cost
Hard caps per run: 50 steps, 10 LLM calls, $1.00 estimated spend.
See `README.md` for per-run cost estimates.
