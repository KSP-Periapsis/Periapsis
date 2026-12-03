# Plan 2161: no toolbar-button fallback in the main menu (Kopernicus ToolbarButton.OnDestroy)

Branch `2161-kopernicus-toolbar-destroy` (on `2154-kopernicus-window`). Not pushed.

**Fixes:** the known-bugs entry "Kopernicus: its settings-window button throws once in OnDestroy while the menu's addons end (found by plan 2154)" (deleted).

## Problem

`Kopernicus.UI.ToolbarButton.OnDestroy` threw a NullReferenceException once a boot, at `ApplicationLauncher.get_Instance`, when the menu's addons ended
(plan 2154). The main menu has no toolbar [P: the original's menu has none; `ApplicationLauncher.Instance` is null there, plan 1627]. The addon never
adds a button in the menu, so its `button` field is null and its `OnDestroy` skips the removal call. Plan 2024's `GiveLauncherFallback` gave every null
`ApplicationLauncherButton` field of a disabled mod behaviour the host's unlisted button, in every scene, so the field was set and `OnDestroy` read
`Instance` (null) to remove it.

## Investigation

- What the original does: no toolbar object exists in the menu, so a mod that removes a button through `Instance` must test its own field first; a
  null field is the normal menu state. The stand-in `RemoveModApplication` already ignores a button it never held (`List.Remove`), so the fault is
  only the null `Instance`, which is correct.
- Kerbal Changelog (plan 2024): its `OnDisable` reads its `launcher` field without a null test. Plan 2024's cases were the scenes that have a toolbar
  (space centre, editor, flight): its addon was destroyed without ever adding a button while the toolbar existed. The main menu addon's `OnDisable` there
  is the settings save, which does not read the field.

## Change

`NativeModuleProvider.GiveLauncherFallback` (made `internal` for the test) returns at once when `ApplicationLauncher.Instance` is null (the menu). In a
scene with a toolbar nothing changes, so plan 2024's cases stand.

## Tests

`modhost/Tests/LauncherFallbackTests.cs` (no install): a null button field stays null in the main menu (failed before the change), and gets the unlisted
host button in the space centre (plan 2024's behaviour; the button is on no toolbar list). Both restore `HighLogic.LoadedScene`.

## Outcome

Harness `pad-idle`, modded install, standard `-mods` list, `PERIAPSIS_MODHOST_NATIVE=1`, quality 0:

| | before (2154's commit) | after |
|---|---|---|
| `Kopernicus.UI.ToolbarButton.OnDestroy` NullReferenceException in the log | 1 | 0 |
| `modExceptions.total` | 2 | 1 (KSPBurst coroutine, known-bugs) |
| `hub`: `ToolbarButton` lines in the log | not run | 0 |

The `ConfigNode.Save` "path" ArgumentException from `KerbalChangelog.ChangelogSettings.Save` in the menu addon's `OnDisable` is in both runs (not from this
change, not in known-bugs before this plan; left as it is).
