# Plan 1546: language support, strings slice 3 (action labels, hub, map menus, updater) and the CJK fallback font

**Branch:** `1546-language-strings-3`. Task doc: `1546-language-strings-3-task.md`. Stub: `backlog/language-support.md`.

## Problem

After plan 1539 the wheel-steering, servo, rotor, KAL, science and grapple action labels, `ActionGroups.Label`, and the hard-coded English of the hub controller, the tracking station controller, the map menus and overlay entries, the contracts window, the craft picker, the crew windows, the Transfer and Vessels panels, `UpdateService` and the boot flow's messages were still English. The font item of the stub (does Chinese and Russian text draw on a machine without system fonts for those scripts) was not answered.

## Change

- `data/Strings`: 981 to 1183 keys, each in all seven languages (`act_*` servo, rotor, KAL, grapple, science and misc labels, `servo_*`, `rotor_*`, `kal_*` status lines, `ag_*` group names, `hubc_*`, `tsc_*`, `cw_*`, `cp_*`, `ctw_*`, `ecw_*`, `tp_*`, `vp_*`, `upd_*`, `boot_*`, `map_*`, `me_*`). Counts folded into count-neutral wording (`tracks: 4`, `Active contracts: 3`).
- `sim/Presentation`: `DemoFreePlaySession.Servos/Rotors/Kal/Grapple/ScienceRun/Breakage/Contracts/CrewExperience/Transfer` action menus and the servo, rotor and KAL part-window lines; `sim/Craft/ActionGroupFlags.cs` `Label` and `Labels` (`Format`, the original's text form, stays English).
- `godot/Scripts`: `HubController`, `TrackingStationController`, `ContractsWindow`, `CraftPicker`, `CrewTransferWindow`, `EditorCrewWindow`, `TransferPanel`, `VesselsPanel`, `UpdateService`, the facility-level toast and resume messages in `Boot`, the editor loading text, the `Map` overlay entries, target, node and path menus, and the manoeuvre editor's refusals. Node names a harness looks up (`OwnTab`, `Cancel`...) keep their English.
- Fixed two doc comments in `Boot.cs` that an earlier conversion had turned into `<see cref=Txt.Get(...)/>`.
- Fonts: Godot's default font (Open Sans) holds Latin, Greek and Cyrillic, so Russian needs nothing; Chinese is not in it and only a system fallback draws it. `godot/Data/Fonts/DroidSansFallback.woff2` (Apache-2.0, taken unmodified from the engine's own font set, licence beside it and in `NOTICE`) is embedded and added by `UiFonts.Install` (called first in `BootFlow._Ready`) as a fallback of `ThemeDB.FallbackFont`; system fallback stays on for scripts it does not hold.
- Checks: `MissingKeyScan.MissingGlyphs` lists characters on screen that the control's own font (bundled fallbacks, not system fonts) has no glyph for. `HarnessJson.Serialize`, the one sink of every scenario's report, now scans the scene once and writes `missingKeysOnScreen` and `missingGlyphsOnScreen` when either finds something, so every harness scenario reports them (no new failing check: a sweep greps for the members). `PERIAPSIS_NO_FALLBACK_FONT=1` skips the bundled font (negative control).
- Tests: `OwnTextTests` (the plan's keys are translated in zh-cn and ru, not copied from English; the font and its notice are in the repository), the existing key, marker and dead-key checks cover the rest.

## Not done (stays in the stub)

`DemoFreePlaySession.ScienceRun` refusal texts returned by `*Refusal` methods and the science dialog texts (they are also compared by tests), the `Execute*` error returns, `Eva*` action labels and SAS and navball texts (plan 1545), `Boot.Vessels` debug seam messages and `BuildingName`, `MapView.Station` fallback names, `TargetMenu`, `DebugWindow`, `sim/Updates` result messages and the rest of the sim texts after 1468.

## Outcome

See the task doc.
