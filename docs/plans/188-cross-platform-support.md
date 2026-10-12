# 188-cross-platform-support.md — Windows, macOS and Linux are all supported

**Status:** DONE (2026-10-12). ADR-015 and the AGENTS rule added; Browse works on macOS (osascript) and Linux (zenity/kdialog); remaining Windows-only code listed in known-bugs.
**Branch:** `188-cross-platform-support`
**Fixes:** the `FolderPicker.cs` row of known-bugs "Smaller code-level wrongness".

## Goal

Make the owner's decision explicit in the docs (2026-10-12): full macOS and Linux support is intended, alongside
Windows. The first concrete gap is closed: the install-path Browse button works on all three.

## Problem

`unity/Assets/Periapsis/Scripts/FolderPicker.cs` opens a native dialog only in the Editor and on Windows
(`SHBrowseForFolder`). Elsewhere it logs "not implemented" and returns null. Its doc calls this a "documented gap",
and nothing in `AGENTS.md` or `07` says other platforms matter. Players there can still type the path into the
picker's text field (`PathPickerUI`, `SettingsPaneUI`), so this is a usability gap, not a blocker.

## Solution

1. **Docs.** New `docs/07-architecture-decisions.md` **ADR-015 — Windows, macOS and Linux are first-class targets**
   (accepted, 2026-10-12, owner decision). Context: player installs exist on all three. Decision: game code,
   tooling and docs must work on all three. Platform-specific code is allowed only behind a working implementation
   for each platform, never a silent gap. Consequences: P/Invoke and Windows-only APIs need counterparts; paths go
   through `Path.Combine`; scripts come in `.ps1` + `.sh` pairs (as `sync-plugins` already does). Add a short hard
   rule to `AGENTS.md` citing ADR-015.
2. **Folder picker.** macOS: run `osascript` with AppleScript `choose folder` (with prompt and default location) and
   read the POSIX path from stdout. Linux: try `zenity --file-selection --directory`, then
   `kdialog --getexistingdirectory`. If neither is installed, log once that the text field is the way in and return
   null. Cancel returns null on every platform. The calls run as child processes with a timeout so the game cannot
   hang. Windows and Editor are unchanged.
3. **Audit.** List the other Windows-only code in `unity/`, `sim/`, `data/`, `tools/` (P/Invoke, `\` in paths, registry,
   `.ps1`-only scripts, `%LOCALAPPDATA%` assumptions) and add each as a row in known-bugs. Fix none of them here.

## Verification

- Windows player/Editor browse unchanged (Editor live check).
- macOS/Linux: compile checks for the `UNITY_STANDALONE_OSX` and `UNITY_STANDALONE_LINUX` branches (define them in the
  offline compile csproj). Live checks on those OSes are the owner's; they are noted as unverified.

## Outcome

- Compile: the full script tree compiled offline for `UNITY_STANDALONE_WIN`, `_OSX` and `_LINUX` against net8.0. That
  check cannot see Unity's narrower API. The delegated code used `ProcessStartInfo.ArgumentList`, which
  .NET Standard 2.1 lacks, so a real macOS/Linux build would have failed. It was replaced by a quoted `Arguments`
  string, and `FolderPicker.cs` was compiled again against **netstandard2.1** with each define: 0 errors, 0 warnings.
  Lesson for later platform work: compile platform branches against netstandard2.1, not net8.0.
- Editor recompiles clean (the Editor branch is unchanged).
- Not run: the dialogs themselves on macOS or Linux (owner's machines).
