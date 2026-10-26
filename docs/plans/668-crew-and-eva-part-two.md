# 668 - Crew and EVA, part two: experience display and g blackout

**Status:** done (branch `668-crew-and-eva-part-two`). **Origin:** backlog stub `crew-and-eva-part-two` (removed by this plan).

## Problem

The stub said experience and g blackout "need data the install does not hold". Experience was already built by plan 408 (levels, points, recovery crediting, the option, trait effects on science return,
parachute, repairs, SAS), with its rules `[P]` from the owner-approved wiki summary (`docs/35`); the crew window showed the level stars but not the points. The g blackout was not built, and the stub's
claim that "the formula that joins the keys is not in the data" is half right: the install **does** hold every constant. `Physics.cfg` carries twelve `kerbalG*` keys with comments (`kerbalGOffset` 900,
`kerbalGPower` 4, `kerbalGDecayPower` 2, `kerbalGClamp` 20, `kerbalGBraveMult` 1.5, `kerbalGBadMult` 1.5, `kerbalGThresholdWarn` 30000, `kerbalGThresholdLOC` 60000, `kerbalGLOCBaseTime` 3,
`kerbalGLOCTimeMult` 0.0001, `kerbalGLOCMaxTimeIncrement` 1.5, `kerbalGClampGExperienced` True) [C]; the saves carry the person's `gExperienced` and `outDueToG` and the difficulty's `GKerbalLimits`
(true in 5 of the 8 saves with a block, false in 3) and `KerbalGToleranceMult` (1 in 8 of 8) [C]; the dictionary has "Kerbal G-Force Limits", "Kerbal G-Force Tolerance", the two messages and
"Endurance <x> / Max Sustainable G" [C]; `Traits.cfg` has `GeeForceTolerance` modifiers per trait (pilot 1.3 to 2.0, engineer 1.1 to 1.5, scientist 1.1 to 1.5, tourist 0.75) [C]. Only the equation is ours.

## Design

- **Data** (`data/Physics/KerbalGSettings.cs`, `PhysicsConfig.KerbalG`): the twelve keys, defaults equal to the install's values for a config without them.
- **Rules** (`sim/Crew/CrewGLoadRules.cs`), the formula `[H]`, built so each key does what its comment says:
  - per second the load changes by `min(g, clamp)^power - offset` (g divided by the person's endurance first); break-even `offset^(1/power)` = 5.48 g at endurance 1;
  - a negative change is `-offset * (|change| / offset)^decayPower` (drains about 900 a second at rest, slower near the break-even);
  - the load is clamped to the loss threshold (the key says so); at the threshold the person is out for the base time plus a time that builds while the change is positive
    (`change * timeMult` a second, at most `maxIncrement`); they wake when that time has run out and the load is below the threshold;
  - endurance = the trait's `GeeForceTolerance` modifier at the person's level (a tourist: the first value) x the difficulty's tolerance multiplier x courage factor (`1 + (braveMult - 1) * courage`)
    x `badMult` for a badass; the part window of the original shows "Endurance" and "Max Sustainable G", which fits dividing g by it. Numbers with the install's values: 10 g passes a default person out in
    7 s, 20 g in 0.4 s, 6 g in 2.5 minutes; a level-5 pilot sustains 10.9 g, a tourist 4.1 g.
- **Option** (`GameDifficulty.GKerbalLimits`, `KerbalGToleranceMultiplier`, difficulty page rows in Game Systems with the dictionary's labels): off by default (the install's default saves), on in the Hard preset
  `[H]` (like plan 661's plasma blackout; 5 of the 8 saves with a block have it on). Sandbox lists no options, so g never affects people there.
- **Session** (`DemoFreePlaySession.CrewG.cs`): each step with the option on, every person aboard the controlled vessel (not an EVA person) takes `CrewGLoad` (the thrust, drag and lift over mass, as shown
  since plan 352; 0 above physics warp). Messages (warning at the warn threshold, passed out and woke as toasts). The load and the flag are written to the roster entry's own `gExperienced`/`outDueToG` pairs
  (at most once a second and only when changed by 1 or more; the flag at once), so a save round trip keeps them; the unconscious time left is session state (a person loaded out wakes after the base time).
- **Control:** while everyone aboard is out, `HasControlAuthority` falls back to a probe core (a `ModuleCommand` with no minimum crew, not hibernating) with charge; with none control is lost
  ("Crew unconscious - no control"), as it is for any craft without power. A person who is out cannot go outside. Probe-less is read as "no probe core", so a capsule with only its own command module loses control.
- **Cue:** `FlightHudSnapshot.CrewDimming` (0 clear to 1 out, the worst person's load between the warn and loss thresholds) drives a black veil under the HUD (`Hud.GBlackout`, alpha 0 to 0.96).
- **Experience display:** the crew window's details say "Experience: 20 points (next level at 32)" (or "top level") beside the level and stars, and, with g limits on, "Endurance: 2x (sustains 10.9 g)" and "G load: n % of blackout"
  (or UNCONSCIOUS). Levels and points come from plan 408 unchanged and are persisted by it (`extraXP`, `CAREER_LOG`, `FLIGHT_LOG`).

## Not done

- Per-level ability tables of the install's other trait effects (converter, drill, repair rates, advanced SAS modes): no data, no owner observation (`docs/35` section 5).
- A proper person and flag model (art), the `crew-iva-portraits` interiors stub. Grabbing arbitrary hull and an editor ladder setting stay not wanted.
- The g thresholds and the equation are `[H]`: a measurement in the original game (time to pass out at a given g) would settle them.

## Outcome

`tests/Periapsis.Sim.Tests/CrewG668Tests.cs` (rules hand-worked from the keys: break-even, increments, warn at 4 s and out at 7 s at 10 g, time build-up, waking, endurance factors, clamp off, dimming, the option
and presets and their JSON round trip, the session: option off does nothing, control loss and return with messages and the EVA refusal, endurance by level and tolerance, persistence through the roster node, the
crew window lines), `tests/Periapsis.Data.Tests/KerbalG668Tests.cs` (the install's file gives the defaults; changed values and a false clamp read). Harness: `eva -site pad -eva-script portraits` now reads the details of
a level-3 pilot under 8 g in a Hard career game (`level-and-g` step, `crew-portraits-details.png`).
