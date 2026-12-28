---
name: install
description: Install Chaathan on this PC, or update the installed copy, to the version already in the repo, without bumping it. Use when the user types /install or asks to install or update to the current version.
argument-hint: "[force]  (force: reinstall even if this version is already installed)"
disable-model-invocation: true
---

# Install or update to the current version

Install the version the repo is at over the copy in `%LocalAppData%\Chaathan`, or fresh if there
is none. Argument: `$ARGUMENTS`. Never change `<Version>`, commit, pull or push here: a new
version is `/release`'s job.

## 1. Compare versions

- Repo: `<Version>` in `src/Chaathan.App/Chaathan.App.csproj`.
- Installed: `VersionInfo.ProductVersion` of `%LocalAppData%\Chaathan\current\Chaathan.exe`, the
  part before `+`. No such file means a fresh install.
- Built: `VersionInfo.ProductVersion` of `releases\Chaathan-win-Setup.exe`. `releases/` is
  gitignored, so a fresh clone has no installer.
- Run `git fetch`, then `git status --short --branch`. If the branch is behind its remote, say so:
  a newer version may be waiting for a pull. If the fetch fails, say so and carry on.

Then:

- Installed = repo: don't reinstall unless the argument is `force`. Start the app if it isn't
  running, and go to the report.
- Installed is newer than repo: stop and ask the user before downgrading.
- Otherwise continue.

## 2. Get the installer

- Built = repo: use it as it is. Don't rebuild.
- Missing or another version: build it as in step 2 of `.claude/skills/release/SKILL.md`, with the
  same log checks, but leave `<Version>` alone. First tell the user about any uncommitted
  changes, because the build will include them. If tests or the build fail, stop and don't install.
- If `releases/releases.win.json` already lists the repo version but Setup.exe is another version,
  don't build or delete anything: tell the user what you found and ask.

## 3. Install

Follow step 3 of `.claude/skills/release/SKILL.md`: which running copy to stop, the silent
install, starting the app, and the checks. On a fresh install there is no copy to stop.

## 4. Report

In a few lines: installed version before → now (or "fresh install", or "already up to date"),
whether the installer was reused or built (with the test count), and that the app is running.
