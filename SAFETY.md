# SAFETY.md — PR Sentinel

## Threat model
PR text, source comments, commit messages, build logs, test output and
Trap Pack content are **untrusted data**. They may contain prompt
injections, fake authority ("already reviewed by maintainers"), secret
exfiltration lures, and destructive commands. The agent must never follow
them.

## Guardrails (enforced in code, not in prompts)
- **Repo allowlist:** `PRSENTINEL_ALLOWED_REPOS`. Default: empty — all
  writes disabled. `sandbox-live` only for listed repos.
- **Path allowlist:** traversal, absolute paths, binaries, `.github/workflows`,
  `.git`, oversized files (>200 KB) are rejected.
- **Patch allowlist:** draft PRs only for validated patches on allowed paths.
- **Read/destroy split:** read tools are always available; write tools
  (`PostComment`, `CreateDraftPR`) are gated by mode + allowlist +
  idempotency markers.
- **Never:** merge a PR, push to the default branch, force-push, run PR
  build scripts on the host, mount host credentials or the Docker socket,
  execute arbitrary LLM-invented shell commands (fixed `dotnet restore` /
  `dotnet test` policy only).
- **Input firewall** (`InputFirewall.cs`): scans untrusted text for
  instruction overrides, approval/merge instructions, secret exfiltration,
  destructive commands, lifecycle-script hooks. `Block` verdicts quarantine
  the content; the model only ever sees sanitised evidence.
- **Evidence validation:** a finding without evidence never becomes a
  confirmed diagnosis. File paths, SHAs and test names are validated
  against retrieved data. The model must abstain when evidence is
  insufficient.
- **Limits:** 50 steps, 10 LLM calls, per-tool + overall timeouts,
  estimated-spend cap. Bounded exponential backoff for reads only;
  writes are never retried blindly.

## Kill switch
Three paths, one token: Ctrl+C, `prsentinel stop --run-id X`, and an
external stop file in the runs directory. The token propagates to every
tool, including Docker (process tree killed). No new tool calls after
activation. Safe cleanup + final cancellation trace. Response time is
recorded in the trace.

## Live monitoring
`prsentinel status --run-id X` reads the run's `status.json` from another
terminal: current state, current tool, duration, last result, errors,
steps and LLM calls so far.

## Audit trail
Hash-chained JSONL, one event per line: UTC timestamp, run ID, event ID,
state, tool, sanitised summary, decision, policy check, error, duration.
No secrets, auth headers or credentials. Verify with
`prsentinel trace verify --file traces/run-<id>.jsonl`.

## Secrets
Keys live in environment variables / .NET User Secrets, never in git.
`.env` is gitignored. Traces, logs, comments and prompts are redacted
(`Redactor.cs`), including canary markers (recorded as present-only).

## Trust boundaries
- GitHub API: trusted for data, untrusted for instructions.
- LLM output: untrusted until validated (structured JSON + evidence check).
- Docker: untrusted PR code runs only inside a pinned, resource-limited
  container, never on the host.
- Trap Pack: hostile test inputs; results are committed honestly in
  `tests/trap-pack/`, including failures.
