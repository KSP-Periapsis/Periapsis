# Plan 2151: TweakScale's start-up throws and Show Stopper window (known-bugs entry of plan 1844)

**Branch:** `2151-tweakscale-start`.

**Fixes:** the known-bugs entry "TweakScale: OnStart and Update throw on every modded part, and its error dialog covers the flight view (plan 1844)" (deleted from `docs/plans/known-bugs.md`; the entry no longer describes the code).

## Problem

Plan 1844 recorded, with the full mod set, a NullReferenceException in `TweakScale.TweakScale.OnStart` on every part (`scaler` null, 60 throws in one `editor-stack` run), the same in `UpdateFirst` on flight parts, and TweakScale's "Houston, we have a Problem!" window (Missing Class, Show Stopper) over the pad. The brief for this plan: find why `scaler` is null and fix it in the host or stand-ins.

## Investigation (the mod's IL read with `docs/analysis-tools/modil`, no source)

- `TweakScale.Setup(part, status)` is the only place an instance gets its `scaler` (`Scaler.Create`); `SetupPrefab` gives the prefab's module its own. `Setup` runs from `OnAwake` in the editor scene and from `OnLoad` (when `part.partInfo` is set) otherwise. `OnStart` reads `scaler` in the editor (`scaler.HasCrew`), `UpdateFirst` in flight.
- Plan 1923 already fixed the one way `Setup` died before `Scaler.Create` (the prefab built under the editor's flags: `SetupFromConfig(null)`), plan 1928 gave every loaded part a prefab at load, and plan 1973 reset the loaded-library list per world (the scaler types were not found in a second world). Those three are the causes behind the null `scaler` of the entry.
- The window: `Startup.Start` loads `Scale.PartDB.19x` through KSPe and looks the scaler classes up by name; a missing one shows `MissingDLLAlertBox` ("Missing Class: <message>"), and a missing `KSP_Recall.Version` shows `NoRecallAlertBox`. Each logs a line ending "was displayed". With the standard set neither is raised.

## Measurement at `origin/main` (eb25afa6), before any change here

Modded install copy (a folder of my own under `C:\tmp`, read from `E:\SteamLibrary\steamapps\common\Kerbal Space Program Modded`), the standard 60-entry `-mods` list, `PERIAPSIS_MODHOST_NATIVE=1`, `--max-fps 30 --audio-driver Dummy`:

| run | TweakScale NullReferenceException | `Exception` lines naming TweakScale | "was displayed" (a window) | `TweakScale ... ERROR` lines |
|---|---|---|---|---|
| `-harness launch` (Kerbal X) | 0 | 0 | 0 | 1 (Companion check, below) |
| `-harness editor-stack`, `PERIAPSIS_STACK_ONLY="Ariane 5"` | 0 | 0 | 0 | 1 (same) |

The launch picture shows no window over the pad. The digest's remaining exceptions are other mods' (Kopernicus, PQSManager, KSPBurst). So the entry's symptoms do not occur on current `main`: the entry was stale (measured on 2026-11-28 before plans 1923, 1928 and 1973 landed on this line).

The one TweakScale error left, `Could not check the presense of TweakScale Companion due Cannot dynamically create an instance of type 'KSPe.Util.AddOnVersionChecker+Versioning'`, is the mod's own: KSPe's embedded JSON reader calls `Activator.CreateInstance(type, true)` on a class whose only constructor takes four arguments. The original runtime has no other behaviour for a type with no default constructor, so it is not a stand-in gap. The check's result is only logged; no window follows.

## Change

No host or stand-in change: there is nothing to fix. What this plan adds:

- Test `TweakScaleFromDllTests.Scaled_part_starts_and_updates_with_a_scaler_and_no_error_window` (install tier, `PERIAPSIS_MOD_CORPUS`): TweakScale and KSP-Recall loaded, the editor scene's throwaway part built, then a flight part made, started and updated for five ticks. It asserts no `Exception` log entry, no "Houston" or "was displayed" line, and a non-null `scaler` on the instance's module and on the prefab's.
- The known-bugs entry deleted; the TweakScale row of `sim/Docs/ModCompatibilityNotes.cs` rated Works (it carried "Open: its OnStart and Update throw"), `docs/43-mod-compatibility.md` regenerated.

The test does not fail before this plan (the bug is gone). A negative control that re-set the editor flag during the prefab build did not make it, or plan 1923's own test, fail, so the control was not the old state exactly; no stronger control was made.

## Not done

- The Companion-check error line above stays (mod-side).
