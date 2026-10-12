# 188 task

Read `docs/plans/188-cross-platform-support.md`, `AGENTS.md`, `docs/07-architecture-decisions.md` (format of ADRs; ADR-011..014
are taken by Open items, so use ADR-015), `unity/Assets/Periapsis/Scripts/FolderPicker.cs`, `PathPickerUI.cs`,
`SettingsPaneUI.cs` (OnBrowse callers).

- [x] ADR-015 in `07` (accepted section, before "## Open"), and one hard-rule bullet in `AGENTS.md` citing it
- [x] `FolderPicker`: `#elif UNITY_STANDALONE_OSX` (osascript) and `#elif UNITY_STANDALONE_LINUX` (zenity, then kdialog)
  branches via `System.Diagnostics.Process` with a timeout (~5 min, the user is choosing); cancel/failure → null;
  missing tools → one warning, null. Escape the prompt/default path for AppleScript. Update the class doc
- [x] Audit list of Windows-only code added to known-bugs (new entry "Windows-only code paths (ADR-015)") with
  file:line and one line each; do not fix them
- [x] Offline compile check per `AGENTS.md`, three times with `UNITY_STANDALONE_WIN`, `UNITY_STANDALONE_OSX`,
  `UNITY_STANDALONE_LINUX` (without `UNITY_EDITOR`), all LangVersion 9; report results

Never read or write outside this repository. Do not commit.
