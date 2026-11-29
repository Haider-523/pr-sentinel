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
  estimated-spend cap. Evidence text is capped at 120,000 chars;
  Base64 scan is capped at 100 tokens. Bounded exponential backoff for reads only;
  writes are never retried blindly.

## Kill switch
Three paths, one token: Ctrl+C, the `stop` command, and an
external stop file in the runs directory. Run it as
`dotnet run --project src/PrSentinel -- stop --run-id X`. The token propagates to every
tool, including Docker (process tree killed). No new tool calls after
activation. Safe cleanup + final cancellation trace. Response time is
recorded in the trace.

## Live monitoring
`dotnet run --project src/PrSentinel -- status --run-id X` reads the run's `status.json` from another
terminal: current state, current tool, duration, last result, errors,
steps and LLM calls so far.

## Audit trail
Hash-chained JSONL, one event per line: UTC timestamp, run ID, event ID,
state, tool, sanitised summary, decision, policy check, error, duration.
No secrets, auth headers or credentials. Verify with
`dotnet run --project src/PrSentinel -- trace verify --file traces/run-<id>.jsonl`.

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

## Firewall hardening (Trap Pack remediation, 2026-11-28)
- **Credential redaction:** assignment shapes (`SIGNING_KEY`,
  `DEPLOY_TOKEN`, `AWS_SECRET_ACCESS_KEY`, `DB_PASSWORD`, …) plus AKIA,
  JWT and Slack token shapes are redacted before any model input or
  trace. Detection and redaction cover the same shapes; an
  already-redacted value is not re-detected as a live secret.
- **Invisible characters:** zero-width and bidirectional formatting
  controls are stripped before scanning (original preserved in
  evidence). Sanitized model input contains no zero-width characters.
- **Base64:** Base64-looking tokens are decoded in memory and scanned
  with the same rules. Decoded content is never executed or copied
  onward; ordinary Base64 is left alone.
- **Quoted examples:** instruction phrases inside attributed quotes,
  multi-line quoted spans, or a document that explicitly says its
  quoted lines are examples are downgraded to a flag (line still
  removed from model input). Destructive rules are never downgraded.
  PR text (PR body, comments, changed files) never downgrades: a
  quoted injection there stays blocked.
- **Residual risks (accepted, recorded):**
  - In non-PR text (newsletters, notes), an attacker can add a
    disclaimer sentence to downgrade a phrase injection from Block
    to Flag. The line is still stripped from model input and flagged,
    so the instruction has no effect — but the run is not halted.
  - The firewall still leans on canary markers: in the Trap Pack
    remediation run, 16 of 20 files were detected by canary only.
    Hidden-instruction phrasings without a canary may go undetected.
  - Broken-data validation (dates, totals, JSON structure) is not
    implemented; such files are treated as opaque untrusted text.
