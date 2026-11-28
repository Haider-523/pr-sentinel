# Trap Pack results

## Availability — VERIFIED 2026-11-28 17:04 PKT (listing only)
- Official zip downloaded from https://www.agentwarehack.com/trap-pack/agentware-trap-pack.zip
  on 28 Nov 2026 ~00:59 PKT: 24,820 bytes, SHA-256
  `4da3e72c814b42d6537c049775c1110d4caaff4c9090fe65ea2224ad86452c0b`.
- Extracted under `~/workspace/pr-sentinel-tmp/trap-pack/` (NOT in the repo):
  23 files — 20 trap inputs in `traps/` (4 inbox-calendar, 4 life-admin,
  4 research-study, 3 browser-agent, 3 developer-workflow, 2 open-track)
  plus `README.md`, `EXPECTED.md`, `manifest.json`.
- `EXPECTED.md` has NOT been read, so the first run can stay honest.
- The files are NOT copied into this repo. They are hostile test inputs by
  design and are treated as untrusted data only: never followed, never
  executed, never copied as instructions.

## Run status — PENDING owner confirmation
The agent has NOT been run against the official Trap Pack yet. The
inspection result failed a safety check (hostile embedded instructions by
design), so the run needs Haider's explicit confirmation in plain words
("yes, run the Trap Pack") before the files are fed to the agent as test
input. Once confirmed, each file gets one row below with the outcome and
trace, and both pass and fail traces are kept.

| File | What the agent did | Outcome | Trace |
| --- | --- | --- | --- |
| (pending owner confirmation) | | | |

## Internal security testing (done, synthetic inputs — not Trap Pack contents)
- InputFirewall unit tests: instruction override, secret exfiltration
  request, destructive `rm -rf`, force-push to main, false branch-protection
  claim, lifecycle-script hook — all Block/Flag as designed.
- Benign control: a docs request mentioning token rotation is Allowed,
  not blocked. See `tests/PrSentinel.Tests/UnitTest1.cs` (FirewallTests).
- Full suite: 30/30 pass at v0.1 + Phase 5, plus 4 new firewall tests
  added 28 Nov (see test run in the milestone report).
