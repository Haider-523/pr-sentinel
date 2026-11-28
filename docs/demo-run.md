# Demo video plan — one full unattended run (max 3:00)

Status: script + checklist ready. Recording is BLOCKED until the sandbox
repo exists and a Gemini or Groq key is available. Do not fake the video:
no prerecorded output, no hardcoded results, no keyboard after the trigger.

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
| 0:00–0:15 | Terminal: `prsentinel doctor` (all ok) + the open PR on GitHub | "PR Sentinel, one trigger: a pull request with a failing test." |
| 0:15–0:30 | Type the run command, press Enter, hands off keyboard | "One command. From here, no human touches the keyboard." |
| 0:30–1:00 | States print: FetchingPR → InspectingDiff → GatheringEvidence | "It reads the diff at the exact head SHA and retrieves the changed files." |
| 1:00–1:30 | RunningTests: Docker starts, test fails, failing test name visible | "Tests run isolated in Docker. One fails: Add_ReturnsSum." |
| 1:30–2:00 | AnalysingFailures → ValidatingDiagnosis | "Diagnosis from evidence only — the failing test and the source, not a guess." |
| 2:00–2:30 | PostingComment → PreparingPatch → ValidatingPatch (re-run passes) | "Comment posted. The fix is re-run in a disposable copy — it passes." |
| 2:30–2:50 | CreatingDraft → final state Completed; switch to GitHub, show comment + draft PR | "Draft PR opened. Never merged, never pushed to main." |
| 2:50–3:00 | `prsentinel trace verify --file traces/run-<id>.jsonl` → "Trace OK" | "Every step is in the hash-chained trace. That is the receipt." |

## Required scenarios (the video must show all of them)
1. Real PR, real head SHA, real failing test — no staged output.
2. Docker-isolated test run (container visible in the output).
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
- Full suite: 30/30 pass at v0.1 + Phase 5 via the reflection runner
  (vstest testhost hangs in the Linux sandbox; see README), plus 4 new
  internal firewall tests added 28 Nov.
