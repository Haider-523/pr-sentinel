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

## (Trap Pack incidents go here after the confirmed Trap Pack run)
