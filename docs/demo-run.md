# Demo run script — one full unattended run (max 3 min video)

Status: script ready; recording is BLOCKED until the sandbox repo exists
and a Gemini or Groq key is available. Do not fake the video.

## Preconditions (Haider, Windows)
1. Docker Desktop running (`docker run hello-world` passes).
2. Public sandbox repo with the demo Calculator PR open (1 failing test).
3. `GITHUB_TOKEN`, `GEMINI_API_KEY` (or `GROQ_API_KEY`) set in the shell.
4. `PRSENTINEL_ALLOWED_REPOS=<owner>/<sandbox-repo>`

## The run (no keyboard after the trigger)
```powershell
dotnet build
prsentinel doctor
prsentinel run --repo <owner>/<sandbox-repo> --pr <N> --mode sandbox-live
# watch: states print as they happen; do not touch the keyboard
prsentinel status --run-id <id>   # from a second terminal, while it runs
prsentinel trace verify --file traces/run-<id>.jsonl
```

## What the video must show
Trigger → PR inspected (head SHA on screen) → tests run in Docker and fail
→ diagnosis with evidence → review comment posted (show the GitHub URL) →
patch re-run passes → draft PR opened (show the GitHub URL) → trace file.

## Evidence already verified locally (no keys, no GitHub)
- Demo defect reproduces: `Add_ReturnsSum` fails (Expected 5, Actual 6), 2 pass.
- The correct fix (`Add => a + b`) makes the demo 3/3 pass in a disposable
  copy — verified 2026-11-28 via the reflection runner.
- PatchVerifier unit tests: 6/6 pass (pass / still-failing / new-failure /
  prohibited path / no baseline / original untouched).
- Full suite: 30/30 pass via the reflection runner (vstest testhost hangs
  in the Linux sandbox; see README).
