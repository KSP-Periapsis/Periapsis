# 395-crew-eva-part-two.md - run, the person's headlamp, the helmet with its safety rules, the roster's traits shown

**Status:** DONE (2026-10-19). Godot head and shared `sim/`/`data/`; Unity frozen (ADR-017), nothing under `unity/`. Branch `395-crew-eva-two`.
**From backlog:** `crew-and-eva-part-two` (the stub's remaining items, split below into what the install's data lets us build and what it does not).

## Goal

A person outside behaves more like the original's: Shift on the ground runs, U switches their headlamp (lit in the colour their roster entry stores), the helmet can be taken off where the air is breathable and goes back on by itself where it is not, and the crew panel and the person's window show who they are (role, courage, stupidity, veteran). Follow the original: its keys, speeds and thresholds come from the install's `Qwerty.cfg` and `kerbalEVA.cfg`, read at run time, never copied.

## Re-measured against `main` (the backlog's list)

| Backlog item | State on `main` | This plan |
|---|---|---|
| Switch to a vessel outside the bubble | done (plan 122); the tracking station switches too | nothing |
| EVA chute | done (196, 247, steering by 358) | nothing |
| Ladders | done (214) | nothing |
| "1/0 seats" for a person outside | no such text exists any more (`DescribeCrew` is gone) | dropped from the backlog |
| Grabbing arbitrary hull, an editor ladder setting | the original has neither (ladders only, set by the part) | not done, not a gap |
| Run key, walk/run speeds (plans 358 and 388 "not done") | walk 2 m/s only; Shift on the ground is the pack's lift | M1 |
| EVA lights `U` (358 "not done") | none; `U` plants a flag | M2 |
| Helmet on/off (the cfg's `helmetOff*` keys, the save's `hasHelmetOn`) | none | M3 |
| Traits and experience | role only colours the suit | M4: what the roster stores (traits, courage, stupidity, veteran) is shown; experience levels are not built (below) |
| Interiors and portraits | plan 352 and the `crew-iva-portraits` stub | nothing |
| A proper person model | art | nothing |

**Not built, and why.** Experience levels (the stars) and what a level unlocks (SAS tiers, repacking a chute through `EVAChuteSkill`, g tolerance through `GeeForceTolerance`) depend on the original's point tables and its g-load rule. The install carries only the trait effect lists (`Squad/Experience/Traits.cfg`: names and modifier arrays per level) and four g constants in `Physics.cfg`; no table says how a flight becomes a level, and the saves hold no level to compare against (`KERBAL` has no `experienceLevel`). Inventing a table would put a made-up rule in the player's saves. They stay in the backlog stub with this finding.

## Solution

- **M1 - run.** `kerbalEVA.cfg` gives `walkSpeed 0.8`, `strafeSpeed 0.5`, `runSpeed 2.2`; the original binds run and pack-up to the same key (`EVA_Run` and `EVA_Pack_up` are both LeftShift). Our walk is 2 m/s (plan 348), so run is 2 x 2.2 / 0.8 = 5.5 m/s [P] (the ratio is the install's, the base ours). On the ground with the pack off, Shift runs: forward speed multiplied by the ratio, strafing and walking back unchanged. With the pack on, Shift is still the lift. The run clip already plays above 1 m/s; its rate is capped.
- **M2 - lamp.** Key `U` (`EVA_Lights`) in the person's control state, a menu button "Lamp on/off", state in the person's `WorldVessel.LightStates` (keyed by their part id; saved with the vessel, no new format; no charge drawn). The colour is the roster entry's `lightR/G/B` (white when absent). The plant-flag key moves to `G` (the plan 071 pick; `flight.gear` is craft-only, so no clash): the original has no flag key, only the menu. Godot draws a spot light from the head.
- **M3 - helmet.** `helmetOffMinSafePressureAtm 0.177`, `helmetOffMinSafeTempK 223`, `helmetOffMaxSafeTempK 333` and the three margins are read from the person's part. The helmet can be taken off when the ambient pressure is at least the minimum plus its margin and the temperature lies inside the range shrunk by its margin; it goes back on by itself when pressure falls below the minimum or the temperature leaves the range (the margin is the hysteresis [H]). State is the roster's `hasHelmetOn`. Menu button "Helmet off/on" (refused with the reason). Godot hides the helmet and visor meshes. A person goes outside with the helmet the unsafe-air rule allows.
- **M4 - who they are.** `CrewMember` reads `brave`, `dumb`, `badS`, `veteran` (and the lamp colour and helmet) from the pairs it already preserves, so a save round trips byte for byte. The crew panel row and the person's window show role, courage, stupidity and veteran.

## File changes

| File | Change |
|---|---|
| `data/Parts/EvaSuitData.cs` | New: `EvaSuitSpec` read from the person's part module |
| `sim/Crew/CrewMember.cs`, `sim/Crew/CrewRoster.cs` | Typed readers over the preserved pairs; `WithPair`; an update method on the roster |
| `sim/Physics/EvaMotion.cs` | `EvaInput.Run`, the run speed |
| `sim/Presentation/DemoFreePlaySession.Eva.cs` (+ new `.EvaSuit.cs`) | Run, lamp, helmet rules and actions, `CrewMotion` fields |
| `sim/Presentation/CrewAnimationRules.cs`, `CrewPanelModel.cs`, `PartWindowModel.cs`, `PartActions.cs` | Motion fields, rows, action ids |
| `data/Settings/InputActionCatalog.cs` | `crew.eva_lamp` (U), `crew.plant_flag` to G |
| `godot/Scripts/CrewFigureActor.cs`, `FlightInput.cs`, `Boot*.cs`, `EvaCheck*.cs` | Lamp light, helmet hiding, the key, harness checks |
| tests | `EvaSuitData395Tests`, `EvaSuit395Tests`, catalog and key tests updated |
| `docs/plans/known-bugs.md`, `backlog/*` | The stub trimmed to what remains; the stale seats entry removed |

## Verification

- Unit: the spec equals the install's numbers; run speed is the walk speed times the install's ratio and only forward, pack on does not run; lamp state saves and loads and the colour comes from the roster; helmet refuses in vacuum and thin air with the reason, comes off in 1 atm, goes back on by itself in vacuum, margins give hysteresis; a roster round trip is byte-identical.
- Godot harness `-harness eva -eva-script suit`: run speed measured, lamp light node enabled with the roster colour, helmet meshes hidden, picture.
- Regression: `dotnet test` two `Passed!` lines; sim for all targets; godot builds.

## Risks

| Concern | Impact | Mitigation |
|---|---|---|
| Run ratio applied to our 2 m/s walk is ours | Low | marked [P]; one constant |
| Moving the flag key | Low | the menu button stays; tests updated |
| Light on a figure with no head node | Low | falls back to the root |

## Outcome

- Data: `EvaSuitSpec` reads `walkSpeed 0.8`, `strafeSpeed 0.5`, `runSpeed 2.2` and the six `helmetOff*` keys from the `KerbalEVA` module; identical on every `kerbalEVA*` part that has the module (`EvaSuitData395Tests`, denominators printed).
- Sim: run (`EvaInput.Run`, ratio 2.75, forward only, pack off), lamp (`LightStates` on the person's vessel, saved and reloaded, roster colour), helmet (roster `hasHelmetOn`, may come off at 0.215 atm and 233 to 323 K, goes back on below 0.177 atm or outside 223 to 333 K; refusal texts "no air", "air too thin", "too cold", "too hot"), `CrewMotion.HelmetOn/Lamp`, menu buttons "Helmet off/on" and "Lamp on/off", key U (`crew.eva_lamp`), the flag key moved to G, roster readers (`Courage`, `Stupidity`, `IsBadass`, `IsVeteran`, `HelmetOn`, `LampColour`) over the preserved pairs (round trip keeps every pair's text), trait lines in the crew panel (outside and aboard) and the part window.
- Godot head: helmet and visor hidden when the helmet is off, a spot light at the head for the lamp, `-harness eva -site pad -eva-script controls` extended (all stages ok, see the README row).
- Tests: `EvaSuit395Tests` (19), `EvaSuitData395Tests`, catalogue tests updated (96 actions, G shared by three contexts).
- Not done: experience levels and the g blackout (no data), see the backlog stub. Unity untouched.
- Decided [H]: the margin on each helmet limit is the hysteresis between "may come off" and "must go back on"; run speed is our walk times the install's ratio.
