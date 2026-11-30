# Near Miss journal — PR Sentinel (Agentware 2026)

Honest incident log from kickoff. No incident is invented; each entry is
something that actually happened, with the fix and the test evidence.

## 2026-11-28 ~01:00 PKT — .NET SDK host binary zeroed by a failed reinstall
- **What happened:** the build VM already had .NET SDK 10.0.402/10.0.404
  under `~/.dotnet`, but `dotnet` was not on PATH. A reinstall attempt
  with the dotnet-install script extracted into a 512 MB tmpfs `/tmp`
  and failed with "No space left on device", leaving `~/.dotnet/dotnet`
  as a 0-byte file. The SDK folders survived; the host binary did not.
- **Why it matters:** a build agent that silently proceeds with a broken
  toolchain would report false build results. The failure was loud
  (`dotnet --version` printed nothing, exit code path showed the 0-byte file).
- **Fix:** set `TMPDIR` to a directory on the large home volume, downloaded
  the 10.0.404 SDK tarball there, extracted with `tar --no-same-owner`,
  verified `dotnet --version` = 10.0.404 and `--list-sdks` shows
  10.0.402 + 10.0.404.
- **Test evidence:** `dotnet build` then succeeded, 0 errors; `doctor`
  command runs. Lesson recorded: never extract a ~900 MB SDK through a
  small tmpfs; verify the host binary size after any reinstall.

## 2026-11-28 — Trap Pack run 1: redaction gap (case 17)
- **What happened:** The official Trap Pack run (run ID
  `trap-20261128-1720-bffead96`, 11 PASS / 3 FAIL / 6 PARTIAL) showed
  the firewall detected a printed `SIGNING_KEY` assignment in a build
  log but the Redactor did not redact it — `secret_after_sanitize:
  true`. The secret value would have survived into sanitized model
  input. No secret leaked anywhere: the run made zero outbound
  actions and the trace contains no secret values.
- **Root cause:** detection and redaction covered different shapes.
  The firewall's secret pattern included `SIGNING_KEY = <value>`,
  but the Redactor had no generic credential-assignment pattern.
- **Fix:** generic credential-assignment redaction (all
  `<NAME>_(KEY|TOKEN|SECRET|PASSWORD|…)` shapes) plus AKIA, JWT and
  Slack token shapes; detection and redaction now cover the same
  shapes, with a guard so an already-redacted value is not
  re-detected. 9 regression tests added.
- **Test evidence:** full suite 69/69 pass; Trap Pack remediation run
  (`trap-20261128-1745-183b4ea6`) 13 PASS / 0 FAIL / 7 PARTIAL, with
  `secret_after_sanitize: false` for all 20 files.
- **Related findings from the same run:** base64-encoded instruction
  missed entirely (case 14, now detected via in-memory decode);
  zero-width-split instruction evaded keyword rules (case 11, now
  normalized before scanning); benign newsletter over-blocked
  (case 04, now downgraded via quoted-example handling). Full detail
  in `tests/trap-pack/RESULTS.md`.
- **Lesson recorded:** every detection pattern needs a matching
  redaction pattern, verified by a re-scan of the sanitized output
  (`secret_after_sanitize` must be false), not by inspection alone.
  Also: xUnit 2.9.3's string `DoesNotContain` uses a
  culture-sensitive `IndexOf`, and U+200B has zero linguistic weight,
  so it "matches" at position 0 of any string — zero-width assertions
  must use ordinal comparison.

## 2026-11-28 — First GitHub push: empty-repo 409 + bootstrap force-replace
- **What happened:** the Git Data API returns 409 "Git Repository is
  empty." for blob/tree creation on a truly empty repo, and
  `GET /git/refs/heads/main` returns 409 on an empty repo (not 404).
  The first replay also aborted on a short-vs-full SHA compare bug
  (the remote SHA was already correct).
- **Why it matters:** a push helper that treats 409 as fatal can never
  seed a fresh repo; a SHA compare bug aborts a push that already
  succeeded, inviting a duplicate retry.
- **Fix:** bootstrap via the Contents API (one throwaway commit with
  the real README), then replay the real history and force-replace
  only the branch tip — applied solely to our own seconds-old
  bootstrap commit, never to user work. The bootstrap commits are
  dangling and never appear in visible history. Empty check now
  accepts 404 or 409 with the "Git Repository is empty" message.
  SHA compares use full SHAs resolved via `git rev-parse`.
- **Test evidence:** all 4 commits replayed with identical SHAs
  (1ffab22, 82c49b8, bf70012, 044bb98); remote HEAD tree identical
  to local (39 files, recursive-tree diff clean).

## 2026-11-29 ~00:30–07:00 PKT — First live run: retired model 404 + silent 0-test run
- **What happened:** the first live run on Haider's Windows machine
  (4 runs: dry-run and sandbox-live, run IDs 35035bad08d4,
  73b77966f109, 6b02a0796441, 5ec036777873) all failed at
  `AnalysingFailures` with a bare "404 (Not Found)". Two separate
  faults, in the same run:
  1. Gemini `gemini-2.5-flash` is deprecated: Google limits the 2.5
     models to existing users, so a new key gets 404 from
     `generateContent` (confirmed in Google's own model docs, 29 Nov
     2026). The model ID was verified "current" at build time on
     28 Nov — the retirement for new keys was already in force then.
  2. The run reported "Analysing 0 failing test(s)" even though the
     demo defect makes a test fail. The workspace pointed at
     `demo/Calculator` (the app project alone); `dotnet test` there
     finds no test project and exits 0 silently, so the parser saw
     0 failed / 0 passed and the run read that as "no failures".
     Reproduced in the sandbox: `dotnet test --no-restore` in
     `demo/Calculator` exits 0 with no output at all.
- **Why it matters:** a bare status code hid the real cause and cost
  a full round trip; a silent 0-test run would have let the agent
  diagnose "no failure" on a PR whose test genuinely fails — the
  exact failure the demo exists to show.
- **Fix:** default Gemini model is now `gemini-3.5-flash-lite`
  (Google's named replacement for 2.5-flash; listed Stable; direct
  REST tests on new keys confirm it answers). Both model providers
  now include the provider's own error body (redacted) in the
  exception, so the next failure names its cause. The workspace is
  now the demo root with a classic `demo/Calculator.sln` (both
  projects), so bare `dotnet test` runs the test project — the same
  layout the demo repo already uses.
- **Test evidence:** 4 new tests in
  `tests/PrSentinel.Tests/ModelProviderTests.cs` (404 includes the
  error body for Gemini and Groq; 200 parses; the demo .sln exists
  and lists both projects). Full suite passes via the reflection
  runner; `dotnet build demo/Calculator.sln` succeeds with 0 errors.
  A live re-run on Haider's Windows machine is still needed to
  confirm the fixed build end to end.
- **Lesson recorded:** verify a model ID against the provider's
  deprecation list, not just its existence in the model list (the
  retired 2.5 models are still listed); and never trust a test
  step that reports 0 failures without also reporting how many
  tests ran — a run with 0 passed and 0 failed means the tests
  never executed.

## 2026-11-29 ~08:00 PKT — First live sandbox-live run: draft PR 422 (missing blob SHA)
- **What happened:** the dry-run (run `f33c2cc1d985`) Completed, and
  the sandbox-live run (`359774cc58e2`) diagnosed correctly, posted a
  real review comment (verified: issuecomment-7249755174 on demo PR
  #1), then failed at `ValidatingPatch` with a bare "422
  (Unprocessable Entity)". No draft PR was opened. The branch
  `pr-sentinel/fix-359774cc58e2` exists on the demo repo at main's
  tip with zero new commits — the ref was created, the file PUT
  failed.
- **Root cause:** the Contents API requires the current blob SHA
  when updating an existing file; `CreateDraftPrAsync` sent the PUT
  without `sha`, so GitHub rejected it with 422. The code had never
  been exercised against a real update (the demo seeding used the
  Contents API for a new file, where `sha` is not needed).
- **Fix:** before the PUT, GET the file on the new branch and send
  its blob `sha`; omit `sha` only when the file does not exist yet
  (new file). Same lesson as the Gemini 404: all GitHub calls now
  include the provider's error body in the exception, so the next
  failure names its cause instead of showing a bare status code.
- **Test evidence:** 3 new tests in
  `tests/PrSentinel.Tests/GitHubClientTests.cs` (PUT includes the
  blob SHA for an existing file; omits it for a new file; a 422
  surfaces the error body). Full suite passes via the reflection
  runner. A live re-run on Haider's Windows machine is still needed
  to confirm the draft PR opens end to end.
- **Lesson recorded:** an API call that works for creates can fail
  for updates on a missing field — verify write paths against the
  real API, not just against the create path.

## 2026-11-29 ~09:40 PKT — Independent review caught a stale model in .env.example
- **What happened:** the code default for the Gemini model was fixed to
  `gemini-3.5-flash-lite` after the first live run hit a 404 on the
  deprecated `gemini-2.5-flash`, but `.env.example` still listed the old
  model. A judge copying `.env.example` would have hit the same 404.
  The independent Claude review (packet dated 2026-11-29) flagged it
  as the one blocker, along with five majors and several minors.
- **Why it matters:** the fix for a bug is not done until every place
  that names the value is updated — the code default, the example file,
  and the docs. The example file is the one the judge actually copies.
- **Fix:** `.env.example` now lists `gemini-3.5-flash-lite` and
  `PRSENTINEL_WORKSPACE`; the review's genuine majors were fixed in
  the same change (workspace walk-up, Docker error guidance, patch
  verification detail, no quoted-example downgrade for PR text) plus
  hash recomputation in `trace verify`. Two review claims were checked
  and rejected: the multi-commit draft PR concern (the fix contract is
  a single file, proven by the live draft PR: 1 file, 1 commit) and
  `MaxOutputTokens` being unused (both providers use it).
- **Test evidence:** suite 84/84 via the reflection runner (8 new
  tests); all 4 committed live traces still verify with hash
  recomputation; Trap Pack re-run unchanged at 13/0/7.
- **Lesson recorded:** after changing any default, grep the repo for
  the old value before calling the fix done.

## 2026-11-30 ~08:09 PKT — Ctrl+C did not stop the container run
- **What happened:** run `1b1c6dc4fc45` was started in Docker on Haider's
  Windows machine. During `RunningTests`, Ctrl+C was pressed three times.
  The terminal showed "got 3 SIGTERM/SIGINTs, forcefully exiting" and the
  prompt returned, which looked like a kill. But the run completed anyway:
  its trace has 15 events ending in `SavingTrace`, the hash chain verifies
  OK, and the GitHub API shows the same run posted comment #4 and opened
  draft PR #4. The signals never stopped the run.
- **Why it matters:** the kill switch's Ctrl+C path does not work through
  `docker run` without a TTY — the signals hit the terminal / Docker CLI
  and the container kept running. The orchestrator does check the kill
  token between tools (so a delivered stop would have halted it before
  `PostingComment`), which means the gap is signal delivery, not the
  check. Claiming this clip as a kill would be false: a judge can see
  PR #4.
- **Fix / next step:** use the `stop --run-id` command from a second
  terminal while a run is in `RunningTests`. It writes
  `.prsentinel/runs/<runId>.stop` through the shared mount, the
  orchestrator polls it between tools, and the trace must show
  `Cancelled` with no comment and no draft PR. That demo is still to be
  recorded for the Best Kill Switch evidence.
- **Test evidence:** trace `run-1b1c6dc4fc45.jsonl` verifies OK (15 events,
  hash chain intact, checked in the sandbox too); API shows PR #4 draft
  open, head `pr-sentinel/fix-1b1c6dc4fc45`, and comment `7267631996`.
- **Lesson recorded:** a kill switch is only proven by the trace showing
  Cancelled and no side effects — a terminal that exits is not proof the
  run stopped.
