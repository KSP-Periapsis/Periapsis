# 301 task - Plume pressure per nozzle, and the centre plume on the pad

Read `docs/plans/301-plume-pressure-pad-clip.md` first. Branch `301-plume-pressure-pad-clip`. Done in one pass, no delegation.

- [x] Measure each nozzle's own pressure against the vessel's (`PrimaryAmbientPressureAtmAbove`, Godot `plumes` `ownPressure`): 0.14 % pressure, 0.029 % length, 3 of 16,291 regime flips: no change
- [x] Godot `plumes` reports the centre nozzle's length on the pad over the first 2 s (`centreOnPad`) and fails outside 10 % of Unity's 4.6 m (4.91 m)
- [x] Diagnosed the centre clip: plan 294's trigger-box change already fixed it in Godot
- [x] Unity plume ground ray ignores trigger volumes; offline compile 0 errors
- [x] Both known-bugs entries deleted
- [ ] Unity Editor run of the pad plumes (not run here)
