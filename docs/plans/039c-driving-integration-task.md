# 039c-driving-integration — Task

Read `docs/plans/039-rover-driving.md` first in full — this milestone is where the "Control scheme"
section's design actually gets built, and where the plan's `Rover`/`FlightViewMode` decision and its
"camera mode and control gate are not the same switch" constraint both land. Also read
`docs/plans/039a-terrain-contact-and-wheel-data-task.md` and `039b-wheel-state-and-suspension-model-
task.md`'s outcomes — this milestone wires their outputs into the live flight loop. **This milestone
touches `sim/` only** (`DemoFreePlaySession`, `FlightControls`, `FlightViewMode`) — no `unity/Assets/`
file changes belong here; 039d/039e/039f are the Unity-side follow-ups. No code in this doc is
prescriptive — read the actual files. **Stop before committing.**

## Context to read first

- `sim/Presentation/DemoFreePlaySession.cs:3387` (`ApplySurfaceHold`), `:3488` (`TryContactRadius`),
  `:3521` (`PinToPad`), `:3547` (`PinToRadius`), `:3566` (`CarryAttitude`) — the existing landed/pad-hold
  machinery this milestone adds a branch beside, **not a replacement for**. Every non-wheeled vessel
  must take exactly this path, unchanged, after this milestone lands.
- `:406` (`IsLanded`), `:424` (`IsRestingOnPad`) — the existing boolean state this milestone's new
  grounded-and-wheeled classification sits alongside.
- `:118`–`:142` (the per-part-name dictionaries: `_gimbalsByPartName`, `_rcsByPartName`,
  `_reactionWheelsByPartName`, etc.) and `:3238`/`:3323` (`BuildGimbalMounts`/`BuildGimbalMountsForVessel`)
  — the exact pattern to follow for a `_wheelsByPartName` dictionary (built once from 039a's
  `WheelPartData`) and a per-vessel wheel list built each step by joining it against the vessel's parts.
  This is also where "is this vessel wheeled" comes from: it has at least one part in that joined list.
- `sim/Physics/FlightControls.cs:346` (`ControlTorque`, full overload), `:365` (`commandedRate` built
  from `PitchRate`/`YawRate`/`RollRate`), `:464` (the `stabilityAssist`/`holdAttitude` block), `:556`
  (the "uncommanded axis produces no torque" branch). This is the method that needs the new
  grounded-and-wheeled parameter and the exclusion logic.
- `sim/Presentation/DemoFreePlaySession.cs:1790` (`MaintainHoldAttitude`), `:2390`
  (`StabilityAssistEnabled`), `:2398` (`_holdAttitude`/`HoldAttitude`) — SAS's existing hold state,
  which must keep working (and keep helping a leaning rover) independently of the throttle/steer
  reinterpretation.
- `sim/Presentation/FlightViewMode.cs` in full (short file) — the enum this milestone adds `Rover` to.
- `sim/Presentation/DemoFreePlaySession.cs:512` (`EffectiveViewMode`) and `:521` (`CycleViewMode`) — the
  `Auto`-resolution and manual-cycle logic this milestone extends.
- `sim/Physics/PhysicsIntegrator.cs:214` (`StepWithAttitude`) and its remarks block `:135`–`:209` — the
  frame contract for feeding in extra force/torque; 039b's suspension model's summed output plugs in
  here the same way `PoweredPhysics` already does.

## Block 1 — Grounded-and-wheeled classification, computed once

Add a single per-step classification (a private helper or a cached field on `DemoFreePlaySession`) that
is true exactly when the active vessel is both grounded (by whatever existing signal `ApplySurfaceHold`
already uses to decide `IsLanded`) and wheeled (has at least one part in the joined wheel list from
Block 2 below). **This is the one fact three later blocks all read — do not let each of them
independently re-derive it**, per the plan's own risk table entry on this.

## Block 2 — Per-vessel wheel list and per-wheel state storage

Following `BuildGimbalMountsForVessel`'s pattern: a `_wheelsByPartName` dictionary built once from
039a's `WheelPartData`, and a per-vessel list built each step (or cached and invalidated on vessel
change) joining it against the active vessel's parts. Store the 039b `WheelState[]` array matched to
this list, persisted across frames the way `_holdAttitude` already is — reset when the active vessel
changes, not reset every step.

## Block 3 — The driving branch

Where Block 1's classification is true, call 039b's suspension model once per wheel per substep instead
of `PinToRadius`, sum the resulting forces/torques, and feed them into `PhysicsIntegrator`/
`AttitudeState.Integrate` the same way `PoweredPhysics` feeds thrust (see `StepWithAttitude`'s contract).
Where it is false, the existing `PinToRadius`/pad-hold path runs exactly as before — this is an `if`
added around existing code, not a rewrite of it.

## Block 4 — Control-torque exclusion

Add the grounded-and-wheeled boolean as a parameter to `ControlTorque`, and while it is true, exclude
`PitchRate`/`YawRate` from the commanded attitude rate entirely (they now mean throttle/steer, consumed
by Block 3's driving branch instead). `RollRate` and the existing `stabilityAssist`/`holdAttitude` block
keep working unmodified — a leaning rover can still be helped upright by SAS while the driver steers.

## Block 5 — `FlightViewMode.Rover` and its exhaustiveness

Add `Rover = 4` to the enum. **Grep the whole codebase for every `switch` over `FlightViewMode`** —
`sim/Presentation/NavReference.cs:77`, `unity/Assets/Periapsis/Scripts/DebugOverlay.cs` (`:233`, `:243`),
`unity/Assets/Periapsis/Scripts/FlightHud.cs` (`:232`, `:245`, `:258`), and any others a fresh grep
turns up — and give each one a `Rover` arm. **This is a hard compiler-correctness requirement, not
polish**: a C# switch *expression* with no default arm fails to compile the moment a new enum member
exists without a matching case, and a switch *statement* with a silent default can compile fine while
quietly doing nothing sensible for the new value. Both are unacceptable here; check each site by hand.
Extend `EffectiveViewMode`'s `Auto` resolution (`:512`) to check Block 1's classification ahead of the
existing `Surface`/`Orbit` split, and change `CycleViewMode`'s modulus (`:521`) from `% 4` to `% 5`.

**Do not let `EffectiveViewMode` become the control gate.** `ControlTorque`'s new parameter (Block 4)
reads the raw grounded-and-wheeled boolean directly — never `EffectiveViewMode == Rover` — so that a
player who manually locks the view mode to `Docking` while driving still drives normally, and a player
who manually locks `Rover` while flying does not get attitude control disabled by a camera preference.

## Block 6 — Tests

- Straight-line acceleration: constant throttle reaches a steady-state speed matching the rolling-
  resistance model's prediction (from 039b), not just "greater than zero."
- Slope-hold: a stationary vehicle on a slope below the corpus's declared friction coefficient stays
  put; above it, it slides. Assert against the coefficient the corpus declares, not a value recomputed
  from the same code path under test.
- Control-split: with the classification forced true, `PitchRate`/`YawRate` produce zero attitude
  torque and `RollRate` still produces roll torque; `EffectiveViewMode` reads `Rover`.
- Gate/readout independence: with the classification forced false but `ViewMode` manually locked to
  `Rover`, attitude control from `PitchRate`/`YawRate` still works normally.
- Regression: an existing landed/pad-hold test (non-wheeled vessel) still passes unchanged.

## Done when

- [ ] All six Blocks above are implemented and every switch over `FlightViewMode` compiles with a
  `Rover` arm.
- [ ] Block 6's five tests all pass, including the regression test.
- [ ] `dotnet test` is green across the solution.
- [ ] `docs/plans/039-rover-driving.md` has 039c ticked.

Then **stop and report.** Do not commit.
