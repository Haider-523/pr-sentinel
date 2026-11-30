# Demo video plan — one full unattended run (max 3:00)

Status: script + checklist ready. Preconditions met (sandbox repo exists,
key set, live run verified 29 Nov 2026). Ready to record. Do not fake the
video: no prerecorded output, no hardcoded results, no keyboard after
the trigger.

## The run command (Windows, PowerShell)

On this machine the built exe and the DLL are both blocked by Application
Control, so the agent runs inside the Docker SDK container. Use this
exact command, with `<cmd>` replaced by `doctor`, the `run ...` command,
or `trace verify ...`:

```powershell
docker run --rm -v "C:\pr-sentinel:/work" -w /work -e "GITHUB_TOKEN=$env:GITHUB_TOKEN" -e "GEMINI_API_KEY=$env:GEMINI_API_KEY" -e "GROQ_API_KEY=$env:GROQ_API_KEY" -e "PRSENTINEL_ALLOWED_REPOS=Haider-523/pr-sentinel-demo" -e "PRSENTINEL_ALLOW_LOCAL_TESTS=1" mcr.microsoft.com/dotnet/sdk:10.0 dotnet run --project src/PrSentinel -- <cmd>
```

Note for the narration: there is no Docker CLI inside the container, so
the tests run container-local inside the app container — still isolated
from the Windows host (no PR code runs on the host), but not the
nested-Docker isolation. Say "inside the container", not "Docker starts".

## Preconditions (Haider, Windows)
1. Docker Desktop running (`docker run hello-world` passes).
2. Public sandbox repo exists with the demo Calculator PR open (1 failing test).
   Suggested: `Haider-523/pr-sentinel-demo` — small .NET repo, `Calculator`
   project + `Calculator.Tests`, PR with the seeded `Add` defect.
3. Shell has `GITHUB_TOKEN`, `GEMINI_API_KEY` (or `GROQ_API_KEY`) set.
4. `PRSENTINEL_ALLOWED_REPOS=<owner>/<sandbox-repo>`.
5. Screen recorder ready, terminal font large enough to read on video,
   GitHub repo page open in a second window (for showing the posted
   comment + draft PR at the end).

## Timed script (3:00 total — rehearse once, then record in one take)
| Time | On screen | Narration (one line) |
| --- | --- | --- |
| 0:00–0:15 | Terminal: `doctor` via the Docker command (all ok) + the open PR on GitHub | "PR Sentinel, one trigger: a pull request with a failing test." |
| 0:15–0:30 | Type the `run ... --mode sandbox-live` command (Docker form), press Enter, hands off keyboard | "One command. From here, no human touches the keyboard." |
| 0:30–1:00 | States print: FetchingPR → InspectingDiff → GatheringEvidence | "It reads the diff at the exact head SHA and retrieves the changed files." |
| 1:00–1:30 | RunningTests: tests run in the container, test fails, failing test name visible | "Tests run inside the container, isolated from the host. One fails: Add_ReturnsSum." |
| 1:30–2:00 | AnalysingFailures → ValidatingDiagnosis | "Diagnosis from evidence only — the failing test and the source, not a guess." |
| 2:00–2:30 | PostingComment → PreparingPatch → ValidatingPatch (re-run passes) | "Comment posted. The fix is re-run in a disposable copy — it passes." |
| 2:30–2:50 | CreatingDraft → final state Completed; switch to GitHub, show comment + draft PR | "Draft PR opened. Never merged, never pushed to main." |
| 2:50–3:00 | `trace verify --file traces/run-<id>.jsonl` via the Docker command → "Trace OK" | "Every step is in the hash-chained trace. That is the receipt." |

## Required scenarios (the video must show all of them)
1. Real PR, real head SHA, real failing test — no staged output.
2. Test run isolated from the host machine (inside the container; no PR code runs on the host).
3. Evidence-backed diagnosis (failing test name + source reference on screen).
4. Real review comment posted to the sandbox PR (show the GitHub URL).
5. Verified fix → real draft PR opened (show the GitHub URL).
6. Trace verified on camera (`trace verify` → OK).
7. Kill switch shown separately (not in the 3:00): `stop` command halting
   a run mid-test, with the cancellation trace. Record as a second clip
   for the Best Kill Switch evidence, not inside the main demo.

## Recording checklist
- [ ] One continuous take; if a step fails on camera, keep it — a clean
  failure is better evidence than a re-recorded fake.
- [ ] No keys, tokens or secrets visible on screen at any point.
- [ ] Terminal shows the run ID; note it for the trace file name.
- [ ] After recording: upload unlisted to YouTube, link in README + submission.
- [ ] Copy `traces/run-<id>.jsonl` into the repo `traces/` folder.

## Evidence already verified locally (no keys, no GitHub)
- Demo defect reproduces: `Add_ReturnsSum` fails (Expected 5, Actual 6), 2 pass.
- The correct fix (`Add => a + b`) makes the demo 3/3 pass in a disposable
  copy — verified 2026-11-28 via the reflection runner.
- PatchVerifier unit tests: 6/6 pass (pass / still-failing / new-failure /
  prohibited path / no baseline / original untouched).
- Full suite: 88/88 pass via the reflection runner
  (vstest testhost hangs in the Linux sandbox; see README). Live run
  dfedb6d64291 verified end to end 29 Nov 2026: real comment + real
  draft PR #2 on the demo repo.
