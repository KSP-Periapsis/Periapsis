# 021d-reaction-wheels-and-rcs-task.md — Implementation task doc

Read `docs/plans/021d-reaction-wheels-and-rcs.md` for full architectural context before starting.
**Do not start this task until `021a`, `021b`, and `021c` have already landed** — this is the
integration point that wires all three (and `019`/`020` before them) into the live Unity session at
once.

**Follow existing conventions strictly.** This codebase's `sim/`/`data/` types are pure functions over
explicit inputs wherever possible — read `sim/Aero/VesselAeroSampler.cs` and
`sim/Physics/FlightControls.cs` in full before touching either, to match their existing style,
XML-doc density, and null/validation conventions exactly. **Stop before committing** — this is Stage 3
of `docs/plans/how-to-implement-a-plan.md`; the user reviews the diff before anything is committed.

**Run `unity/sync-plugins.ps1` (or `sync-plugins.sh`) before considering this done** — the Unity
Editor compiles against the precompiled plugin DLLs in `unity/Assets/Periapsis/Plugins/`, not the
`sim/`/`data/` source, so a type or member added there is invisible to Unity until this resync runs.

## Context to read first

- `sim/Presentation/DemoFreePlaySession.cs` — read in full. `Step` (the `FlightControls.Integrate`
  call), `StepPowered` (the `AdvancePowered` call — note `atmosphere: null` and the missing
  attitude-dynamics parameters), and `SeedAttitude`. This is the file the live Unity session actually
  runs every frame; nothing else in the codebase drives gameplay-facing rotation/atmosphere today.
- `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs` — `ApplyFlightInput` (the Q/E/W/A/S/D →
  `FlightControls` mapping) and `Update` (where `Session.Step` is called). Remember: Unity scripts
  under `unity/Assets/` must compile as C# 9 (no `with` on structs in this file if any is added, no
  file-scoped namespaces beyond what's already there, no raw strings) — this file already uses
  block-scoped namespaces; keep that convention.
- `sim/Physics/FlightControls.cs` — `ControlTorque`'s current `gain`-based signature; this plan adds a
  real-capacity path alongside or in place of it.
- `sim/Physics/FlightSession.cs`'s `AdvancePowered` overload that already accepts `attitude`,
  `bodyFrameParts`, `dragCubesByPartName`, `vesselPhysics`, `momentOfInertia`, `controls`,
  `controlGain` — this is the existing entry point `020` built and tested but that `DemoFreePlaySession`
  has never called with those parameters populated. By the time this task starts, `021b` should already
  have added a lifting-surface join parameter alongside `dragCubesByPartName` here too — thread that
  through as well.
- `sim/Resources/SimpleThruster.cs` and `PoweredPhysics`'s `StepWithThruster` — the existing
  propellant-drain pattern (`ResourceInventory.Drain`) this plan's RCS path reuses for monopropellant.
- **Before writing either new reader**: find and open a real command pod (or dedicated reaction-wheel
  part) `.cfg` and a real RCS thruster part `.cfg` from the reference install. Confirm the actual
  `MODULE` `name` values and the keys holding per-axis torque (reaction wheels) and thrust force /
  propellant resource name (RCS) — do not guess these from outside knowledge of the format; confirm
  against the files you're parsing, the same discipline `021b`'s lifting-surface reader required.

## Implementation

1. **`data/Parts/ReactionWheelData.cs`** (new): given a `PartDefinition`, inspect `SourceNode`'s
   `MODULE` children for the confirmed reaction-wheel module name and extract per-axis (pitch/yaw/
   roll) torque capacity. Provide a vessel-level sum (given a set of parts, total torque per axis) —
   parts with no reaction-wheel module contribute nothing.
2. **`data/Parts/RcsData.cs`** (new): same shape, for the confirmed RCS module name — extract thrust
   force and propellant resource name per part. Position/orientation for the lever-arm calculation
   comes from the part's own `CraftAssemblyPart.LocalPose` (already available), not from `.mu`
   transform data — this plan is an idealized single-point-per-part model (see the plan's Risk table
   for why, and Future Enhancements for the real version).
3. **`FlightControls.ControlTorque`**: add a real-capacity path (new overload or new parameter — pick
   whichever keeps the existing `gain`-based overload compiling unchanged for any test/tool that wants
   it) that takes summed reaction-wheel torque-per-axis and available RCS torque (itself a function of
   each RCS part's lever arm × thrust direction, matching `VesselAeroSampler`'s existing cross-product
   pattern), and converts the commanded-rate error into torque bounded by what's actually available,
   per the blending policy you pick (document the choice and reasoning directly in this method's own
   remarks, per this plan's Risk/Trade-offs).
4. **RCS propellant drain**: wherever the new real-capacity control torque draws on RCS, drain the
   corresponding propellant mass from the vessel's `ResourceInventory` via the existing `Drain`
   method, proportional to torque actually produced — mirror `PoweredPhysics.StepWithThruster`'s
   existing mass-flow-to-resource-units conversion rather than inventing a new one.
5. **`DemoFreePlaySession`**: in `Step`, stop calling `FlightControls.Integrate` unconditionally.
   Thread a real `AttitudeState` (seed one at session creation the same way `SeedAttitude` today seeds
   `FlightControls.Attitude`) through `StepPowered`'s call into `AdvancePowered`, supplying:
   CoM-rebased body-frame parts from the session's `CraftAssembly`, `MomentOfInertia` computed from it
   (`021c`'s version), the resolved `PartDragCubes`/lifting-surface joins (`021a`/`021b`), the new
   reaction-wheel/RCS data, and a real `AtmosphereSource` for the session's body (closing the
   `atmosphere: null` gap — build this the same way `tools/Headless` already does for a body with
   decoded atmosphere data, or fall back to `ExponentialAtmosphere` per `019`'s existing convention).
   A vessel with no resolvable `CraftAssembly` (the probe fallback) keeps using the pre-existing
   kinematic path — this is an existing, acceptable degradation already implicit in how the probe
   fallback works elsewhere in this file.
6. **`DemoFreePlayHost`**: add an RCS-enabled toggle key binding (pick an unused key consistent with
   the existing WASDQE/Z/X/Space/Shift/Ctrl scheme already in `ApplyFlightInput`), threaded into the
   `FlightControls`/session state this plan's `DemoFreePlaySession` change now reads.
7. **Tests**: extend `tests/Periapsis.Sim.Tests/AttitudeDynamicsIntegrationTests.cs` (or add a new
   file) with:
   - A reaction-wheel-only fixture: confirm spin-up rate scales inversely with `MomentOfInertia` and
     directly with summed reaction-wheel torque (heavier/larger craft, same wheels, slower spin-up).
   - An RCS-only fixture: zero torque with RCS disabled; bounded torque and propellant drain with RCS
     enabled; zero torque once propellant is exhausted.
   - A corpus-wide parse reporting matched/total parts for each of the two new readers.
   - If feasible within this test project's existing scope, a `DemoFreePlaySession`-level test (not
     just isolated `sim/Physics` unit tests) confirming a sustained commanded roll rate ramps in rather
     than snapping instantly — the direct check for what motivated this plan.

## Acceptance checklist

- [ ] Real reaction-wheel and RCS module names and key names confirmed against actual corpus part
      files before either parser was written.
- [ ] Both new readers report "N of `<total parts with a MODULE node>`" resolved, separately.
- [ ] A craft with neither reaction wheels nor RCS produces zero control torque (not a fallback gain).
- [ ] RCS firing measurably drains the vessel's monopropellant tank via the existing
      `ResourceInventory.Drain` path; torque and drain both go to zero once that tank is empty.
- [ ] `DemoFreePlaySession.Step` no longer calls `FlightControls.Integrate` unconditionally for a
      vessel with a resolvable `CraftAssembly`; it advances through `AdvancePowered`'s real
      attitude-dynamics path instead.
- [ ] `DemoFreePlaySession.StepPowered` passes a real `AtmosphereSource` (not `atmosphere: null`) for
      any body with decoded or synthetic atmosphere data.
- [ ] Manually verified in the Unity FreePlay scene (not just `sim`-layer tests): holding a rotation
      key on two different craft (e.g. a light probe vs. a heavy fully-fuelled rocket) produces
      visibly different spin-up behaviour, and toggling RCS off on an RCS-only craft stops it from
      responding to rotation input.
- [ ] `docs/09-simulation-core.md` gets a short correction/addendum recording the confirmed
      reaction-wheel/RCS module shapes and the blending policy chosen.
- [ ] `unity/sync-plugins.ps1` (or `.sh`) run once after this lands.
- [ ] Full existing test suite (`dotnet test`) passes with zero regressions.

**Stop here once complete.** Do not commit — show the user the diff and wait for review, per Stage 4
of `docs/plans/how-to-implement-a-plan.md`.
