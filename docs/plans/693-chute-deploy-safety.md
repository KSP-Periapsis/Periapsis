# 693-chute-deploy-safety.md - parachute deploy safety, Deploy Mode and failure (owner preferences, every rule [H])

**Status:** DONE (2026-10-27). Branch `693-chute-deploy-safety`. Godot head only (Unity frozen, ADR-017).
**Source:** `docs/09-simulation-core.md` section 1.4.4c (the data names three safety states, three modes and the failure message; it stores no safe speed and no failure rule).

## Decision (owner)

The original's behaviour where the data says it; otherwise fun over realism. Every rule the data does not settle lives in `sim/Craft/ParachuteSafety.cs`, each labelled `[H]`, to be replaced by the `Q-chute` readings.

## What changed

- **Safety (`ChuteSafety` Safe / Risky / Unsafe).** Per chute, every step, from the air it is in: the load ratio is the larger of the dynamic pressure over `34.5 Pa/K x chuteMaxTemp` (Mk16 22.4 kPa, Mk12-R 37.9 kPa, Mk25 55.2 kPa) and the flow's recovery temperature over `chuteMaxTemp`. Under 0.75 Safe, 0.75 to 1 Risky, 1 and over Unsafe. Kept on the chute's state (`ParachuteState.Safety`, not saved: the first step recomputes it).
- **Deploy Mode (`ChuteDeployMode` When Safe / When Risky / Immediate).** `ParachuteState.Mode`, saved as `automateSafeDeploy` (0 = When Safe `[P]`; 1 and 2 follow the install's text order `[H]`; a save without the key reads 0). A staged chute arms and waits until its mode allows the safety (`ParachuteSafety.Allows`). A hand deploy (`Forced`) still opens at once, which is the player's risk. This replaces plan 119's fixed 0.9 recovery-temperature gate (`CanopyThermalModel.IsSafeToOpen` stays for its own tests).
- **Failure.** A canopy that is out (semi-deploying, semi-deployed, deploying or deployed) while the dynamic pressure is at or over its limit is destroyed: state `Cut`, the part stays attached (the data cannot say whether it is removed `[H]`), the message is the install's "Chute destroyed by aero forces and heat" (`LastOverheat`, so the flight messages show it). Heat alone does not destroy it at once: an Unsafe heat reading blocks a staged opening, and a canopy that opens anyway is burned by plan 119's own canopy temperature model ("canopy burned"). `ModuleDragModifier` is not applied again (the cubes already contain it, section 1.4.4c).
- **UI.** Part window: a "Safe to deploy?: Safe (When Safe)" line and a "Deploy mode: When Safe" button that cycles on a click (`ActionChuteMode`; value 1 to 3 sets a mode). Staging icon: a chute not yet out is tinted green, yellow or red by its safety (`ChuteIconState` Stowed or Armed; `StageIconGroup.Safety`); an open chute keeps its green. Editor part window: "Max Safe Deploy Speed at Home: Approx 166 m/s" (the speed at which sea-level home air gives load ratio 0.75): Mk16, Mk16-XL and Mk2-R 166, Mk12-R 216, Mk25 260.

## Plan 680 bench

`CPU Test 600` with a stage every 2 s: 2551.726 m, 112.5203 m/s, stage 1, 35 parts, identical to the reference before this plan. The craft has 95 chutes in stages 0 and 4 to 13, so staged chutes do arm and open during the run, but on dropped stages at under about 120 m/s, where the load ratio is under 0.3: they open at once as before, and a debris chute never touches the primary. Nothing waits and nothing is destroyed there.

## Tests

`ChuteSafety693Tests`: the limits and bands by number, the mode matrix, the safe speed at home, the cycle, an armed chute waiting and keeping its mode, the save round trip and an old save, the session (safe air opens, unsafe air waits in When Safe and When Risky, a Risky speed found by probing opens only in When Risky, Immediate in unsafe air is destroyed with the install's message and the part stays), the window line, button and stage icon safety. `CanopyHeatTests` two hand-deploy tests at 1,800 m/s now expect the destruction message (the air load destroys the canopy before its own heating burns it). Harness `-harness partwindow` checks the window and takes `partwindow-chute.png`.
