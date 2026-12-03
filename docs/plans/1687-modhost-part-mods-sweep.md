# 1687: modhost part mods as a player uses them (one craft, every part window, every button once)

Branch `1687-modhost-part-mods-sweep` from `origin/experimental-native-modssupport` (ADR-020, experimental branch only), squashed onto it.
Task doc: `1687-modhost-part-mods-sweep-task.md`. Follows plan 1684's sweep, which had no craft with part-mod parts. Plan 1686 (the autopilot's
ascent) ran in parallel; nothing here touches autopilot code.

## Goal
One test craft carrying a part of each part mod (DMagic, Near Future Electrical and Solar, SystemHeat, Firespitter, B9PartSwitch, Kerbal Actuators,
SmokeScreen), launched; every part's window opened, every button pressed once, every slider set; per mod what works, what throws, what does nothing.
Part switching in the editor checked for mass, resources and model.

## Sources
The harness's part-window models and the provider's exception digest; DMagic's published source (`DMMagBoomModule.Update`) for the one throw. No
decompiled source.

## Design
`-harness editor-part-mods -mods-part-sweep 1` (`godot/Scripts/Harness/Editor/EditorCheck.ModParts.cs`): a stock probe core as the root and 13 test
parts surface-attached to it on a 5 m ring (`EditorAssemblyDraft.AttachAt`, `-mods-part-list a,b,c` to choose others). In the editor the first part with
a part switch has its subtypes chosen in its window (mass, resources, drawn meshes recorded). In flight each part's window is opened through the HUD,
and every enabled button (`ExecuteAction`) and every slider (to its middle) is used once, each in its own frame, 0.3 s apart; a press is recorded as
the window rows, info, readouts or fields it changed, "nothing visible", the session's refusal, or "THREW n" (the mod exception count rose).
`NativeModuleProvider.BodyStates()` lists the stand-in world's bodies (index, spin, orbital period) for diagnostics.

## Findings
- **The magnetometer's throw [C for the site, P for the cause].** 703 of 704 exceptions of the run: `OverflowException` in
  `DMMagBoomModule.Update` at `Convert.ToInt32`. DMagic's published source: `localDay = Convert.ToInt32(uDay)` with `uDay = UT / solarDay(body)`,
  where the body is the vessel's or, in some branches, `FlightGlobals.fetch.bodies[n]` by fixed index (0, 1, 5, 6, 8). The stand-in's body list
  (`BodyStates`) has the star at index 0 with spin period 0 (so a solar day of 0 and an infinite day count) and numbers the other bodies in the sim's
  order (Kerbin's counterpart at 4, not the original's 1), so a fixed index names another body. With DMagic alone the throw is only 3 (first frames,
  before the mirror sets the periods); with the ten part mods it is every frame. Not fixed: the star's spin and the original's body numbering are
  game data this repo has not recorded from the install (Not done).
- **Part switching in the editor [C].** B9PartSwitch's mesh switch on the Near Future reactor (`meshSwitch`, Compact/Inline) changes the drawn
  model (3 meshes / 4 meshes, the truss) and leaves mass and resources unchanged, as a mesh-only switch should. The DLL module logs
  `no subtype with name = '0.625m'` once when the editor builds the part's fields (its saved subtype name is not one of the patched subtypes [H]).
- **Everything else** is in the task doc's table: 47 presses, 1 throw (Kerbal Actuators' servo window: `DirectoryNotFoundException` for its
  sequence folder), 2 refusals (DMagic's own situation rules on the pad, correct).

## Outcome (2026-11-15)
`-mods-part-sweep` passed: 14-part craft built and launched (14 of 14 parts; 12 with DLL modules), 13 windows opened, 47 presses, the per-mod table in
the task doc. Part switch: model changes, mass and resources unchanged (mesh switch).

## Not done
- DMagic magnetometer overflow: the stand-in star's spin period and the original's body numbering (`flightGlobalsIndex`) for the stock system.
- Kerbal Actuators' rotate buttons do nothing visible (the servo's angle is not a part-window readout; no pose change was measured).
- No particles from SmokeScreen's engine: the engine was activated but the craft was not throttled up.
- Near Future Solar's blanket panel and the RTG show no DLL controls (their deploy is the port's; not pressed: no enabled button).
- B9PartSwitch's fuel-switch fuselage was not switched in the editor (the sweep takes the first switch part, the reactor).
