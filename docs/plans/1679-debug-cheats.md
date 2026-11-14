# Plan 1679: debug cheats (unlimited electricity, unlimited propellant, no heating)

**Branch:** `1679-debug-cheats`. Task doc: `1679-debug-cheats-task.md`. Owner request, 2026-11-15.

## Goal

The debug window gets a Cheats page with three checkboxes, as the original's debug cheats: unlimited electricity, unlimited propellant, no heating.

## Design

- `sim/Presentation/CheatOptions`: three flags, `Refills(resource)`, `AnyResource`. The session holds one (`DemoFreePlaySession.Cheats`); the Godot head keeps one session for the run, so the flags last the run.
- **Not saved with the game.** The original keeps its debug cheats for the running game only and does not write them into the save ([P], owner and agent recollection; not checkable from the install's data files).
- **Resources:** `DemoFreePlaySession.Step` calls `ApplyResourceCheats` before and after `StepCore`; it returns at once with no resource cheat on (no cost when off). When on, every tank of every craft that `Refills` names is set to its maximum; mass stays the full-tank mass.
- **Which resources are propellant:** every resource except `ElectricCharge` (its own cheat), `Ore` (mined cargo), `Ablator` (heat shield) and `IntakeAir` (environmental). So liquid fuel, oxidizer, monopropellant, xenon, solid fuel and mod propellants are kept full. Whether the original exempts exactly these is [P]: the install's resource definitions carry no flag for it.
- **No heating:** temperatures still move; `ApplyOverheat` and the heat-loop overheat return without destroying, and a canopy is never burnt. Nothing is skipped in the thermal model itself.
- **UI:** `DebugWindow` page "Cheats" (label localised), three `CheckBox`es with tooltips; strings `#PERI_cheat_*` in the seven languages.

## Outcome

- `CheatOptionsTests` 7 of 7: each resource cheat on keeps its own tanks full and leaves the other (all four combinations), the propellant set, an overheat destroys with the cheat off and destroys nothing with it on.
- `-harness cheats` (Kerbal X on the pad, `--max-fps 30`, low quality, temp saves/settings): the boxes set the session flags, minimum propellant share over an 8 s full-throttle burn 1.0, climbed 284.8 m. Pictures `cheats-off.png`, `cheats-on.png`.
- Quick tier: Data 1346 passed, Sim 6105 passed (1 skipped). Build warnings 0 (solution and Godot head).
