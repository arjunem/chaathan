---
name: release
description: Bump Chaathan's app version, build the installer, and reinstall it on this PC. Use when the user types /release or asks to update the version and reinstall.
argument-hint: "[patch | minor | major | X.Y.Z]  (default: patch)"
disable-model-invocation: true
---

# Release and reinstall Chaathan

Bump the version, build `releases\Chaathan-win-Setup.exe`, and reinstall it over the copy in
`%LocalAppData%\Chaathan`. Argument: `$ARGUMENTS` (empty means `patch`).

## 1. Pick the version

- The version lives in one place: `<Version>` in `src/Chaathan.App/Chaathan.App.csproj`.
  `scripts/make-installer.ps1` reads it from there.
- `patch` → X.Y.Z+1, `minor` → X.Y+1.0, `major` → X+1.0.0, or use the exact `X.Y.Z` given.
- If `releases/releases.win.json` already lists the new version, a package with that number
  exists: go one higher, or ask the user if they gave the number themselves.
- Run `git status --short`, and say in one line what the release will contain beyond the
  last commit (the uncommitted changes).

## 2. Build the installer

- Change only the `<Version>` line.
- PowerShell 7 (`pwsh`) is not installed on this PC. Run the script with Windows PowerShell
  and write the log to the scratchpad:
  `powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts/make-installer.ps1 *> <scratchpad>\installer.log`
- In Windows PowerShell the script does **not** stop when a step fails, so a 0 exit code
  proves nothing. Read the log and check that:
  - the tests line says `Passed!` with `Failed: 0`;
  - the last line is `Installer: ...\releases\Chaathan-win-Setup.exe`;
  - `releases/Chaathan-<version>-full.nupkg` exists with today's time, and
    `releases/releases.win.json` lists `"Version":"<version>"`.
- If tests or the build fail, stop and report: set `<Version>` back and don't install.
- It takes 1 to 3 minutes; use a timeout of at least 600000 ms.

## 3. Reinstall

- Find the running copy: `Get-Process Chaathan | Select Id, Path`.
  - Stop only the copy whose path is `%LocalAppData%\Chaathan\current\Chaathan.exe`, by its id.
  - A copy running from `src\Chaathan.App\bin\...` is a debug run: don't stop it. Tell the user
    it holds the single-instance lock, so the installed copy can't start until it closes.
- Run `releases\Chaathan-win-Setup.exe --silent` and wait for it. It can take a minute;
  run it in the background if needed.
- A silent install does not restart the app. Start
  `%LocalAppData%\Chaathan\current\Chaathan.exe` yourself.
- Check: `(Get-Item "$env:LOCALAPPDATA\Chaathan\current\Chaathan.exe").VersionInfo.ProductVersion`
  starts with the new version, and `Get-Process Chaathan` shows it running from that path.

## 4. Commit the version change

Only after step 3's checks pass. Commit the `<Version>` line and nothing else, on the current
branch:

- Run `git diff HEAD -- src/Chaathan.App/Chaathan.App.csproj`. The `<Version>` line must be the
  only change. If the file has other changes, don't commit: tell the user and leave it to them.
- Commit by path, which leaves out all other changes, even staged ones. Never use `git add -A`
  or `git commit -a`:
  `git commit -m "chore: bump version to <version>" -- src/Chaathan.App/Chaathan.App.csproj`
  (add the session's usual attribution lines to the message, if any).
- Check that `git show --stat HEAD` lists only that file, with 1 insertion and 1 deletion.
- Don't push unless the user asks.

## 5. Report

In a few lines: old → new version, tests passed (count), installer path, installed version
running, and the version commit (hash and branch, not pushed). If other changes went into the
release, say that they are still uncommitted.
