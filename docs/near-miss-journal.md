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
