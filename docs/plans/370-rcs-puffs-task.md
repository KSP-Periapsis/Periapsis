# 370 task - RCS puffs and attitude resource use

Read `docs/plans/370-rcs-puffs.md` first. Branch `370-rcs-puffs`. One agent, worktree. Godot head; Unity is frozen.

- [x] `RcsPuffRules`: whitish colour, `JetLengthMetres`, `JetOpacity`, `ThrustScale`
- [x] `EffectShaders.RcsJet`; `RcsPuffNodes` cone per thruster with `SetLight`; `Boot` calls it
- [x] Harness look mode (`PERIAPSIS_RCS_LOOK`, `PERIAPSIS_RCS_YAW`), pictures before and after
- [x] Wheel EC draw on rails (`_railsWheelTorque`, `WheelDemandFraction`, `StepElectricalOnRails`)
- [x] `AttitudeEc370Tests`
- [x] `docs/00-project-plan.md` item
- [x] `dotnet test Periapsis.sln` once at the end
