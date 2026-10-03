# 068 task — real ground contact for wheels and landing legs

Read `docs/plans/068-rover-ground-interaction.md` first for the full architectural context.

**Rules**
- Stop before committing.
- `unity/Assets/**` is C# 9: no file-scoped namespaces, no `with` on structs, no raw strings, no
  `global using`.
- After any `sim/` or `data/` change, run `powershell -File unity/sync-plugins.ps1`.
- Verify in the Editor with `PeriapsisHarness` and the Unity MCP. Do not hand in-Editor checks back to the
  user.
- Never put the reference game's name, body names or crew species name in code or comments (workshop
  `format-docs/06-terminology.md`). Config keys and values (`wheelType`, `LEG`, `ModuleWheelBase`, part
  names) are matched strings and may appear as literals.
- Never read `unity-merged/`, `decompiled/` or `RECONSTRUCTION-NOTES.md`. The reference install's `.cfg` and
  `.craft` files are read-only corpus. Never hardcode its path.
- Label guesses in doc comments: the suspension axis and the §D stiffness/damping rule are [H].
- No stabilising torque of any kind may remain on the ground path.

**Read before starting**
- `sim/Presentation/DemoFreePlaySession.cs`:
  - `UpdateGroundedAndWheeledClassification`, `BuildWheelPartsForVessel`;
  - `ApplySurfaceHold`, `ApplyWheelDriving` (whole; note the KpRoll/KpPitch block);
  - `PinToRadius`, `PinToPad`, `CarryAttitude`, `TryContactRadius`, `IsInPadFootprint`, `IsOnPadDeck`;
  - `GroundClearance`, `LowestPointBelowComMetres`, `HoldOnSurface`, `AdvanceRailsCheckingContact`;
  - `ConsumePendingFacilityContacts`, `HasPartDataForImpact`, `ResolveImpactCascade`, `ApplyImpactResult`;
  - `Step` and the `PhysicsMaxStep` callers.
- `sim/Physics/WheelSuspension.cs` (whole) and `data/Parts/WheelPartData.cs` (whole).
- `sim/Physics/VesselCollisionShape.cs`, `AttitudeState`, `MomentOfInertia`, `SurfaceQuery`,
  `BodyFixedFrame`, and `BodyElevationSampler` (data/Scene).
- `sim/Presentation/SimPresentationAdapter.cs` (wheel-state path), and in Unity: `PartVesselRenderer.cs`
  (suspension transform), `SolarSystemCamera.cs` and `FlightGroundCollider.cs` (Rover-mode gates),
  `DemoFreePlayHost.cs`, `DebugOverlay.cs`, and in `PeriapsisHarness.cs`: `Launch`, `DropTest`,
  `Describe`, `StepSim`, `SetControls`.
- Tests: `RoverDrivingTests.cs`, `RoverInvertedPendulumProof.cs`, `WheelSuspensionTests.cs`,
  `WheelPartDataTests.cs`.
- `docs/plans/039-rover-driving.md` ("Control scheme", 039c/039d notes), and `062`, `065`, `067`.

### Block 1 — wheel kind (data)
- [x] `WheelSpec` gains: kind (Motorized / Free / Leg) from `wheelType`; has-brakes (a `ModuleWheelBrakes`
      sibling); deployable (a `ModuleWheelDeployment` sibling). Missing or unknown kind → Free, [H].
- [x] Also keep `maximumLoad` available in newtons for Block 3.
- [x] `WheelPartDataTests`: synthetic cases for each kind and the fallback. Over the corpus (skip when
      absent, like the other corpus tests), assert and print "Motorized 4, Free 6, Leg 3, fallback 0 of 13".

### Block 2 — ground probe (sim)
- [x] `sim/Physics/GroundProbe.cs`: a body-fixed ray query returning hit point, normal and distance, or no
      hit. Implementations:
  - terrain: march over the elevation sampler, refine by bisection to ≤ 1 mm, normal sampled at the hit
    footprint;
  - pad deck: a plane at the deck radius inside the pad footprint, combined with terrain by nearest hit;
  - test plane: an arbitrary plane, for tests.
- [x] `GroundProbeTests`: every probe case under the plan's Verification → Unit.

### Block 3 — contact dynamics (pure sim)
- [x] `sim/Physics/GroundContactDynamics.cs` as the plan's §C describes:
  - contact elements built from `WheelSpec` and the part pose;
  - a probe per element per substep;
  - spring plus damper along the hit normal, push only;
  - a bottom-out stop that reports closing speed;
  - per-contact friction limited by that contact's load: drive for Motorized, steering, brakes when
    has-brakes, rolling for Free, planted foot for Leg;
  - semi-implicit substep integration of translation and rotation. The substep is a public constant (start
    at 2 ms).
- [x] `WheelSuspension`: stiffness and damping from the plan's §D rule, with public named constants;
      friction limited by load.
- [x] Settle sweep: for each of the 13 corpus parts at its rated load, print compression/travel. Pick the
      §D normalising constant so that none bottoms out and none sits below 10 %. Record the table in the
      plan's Outcome.
- [x] `GroundContactDynamicsTests`: every case in Verification → Unit (settle, wheel lift, tip-over vs
      atan(half track / CoM height), slope hold and roll, drive, legs, substep invariance).
- [x] Rewrite `RoverInvertedPendulumProof` so it asserts stability with no controller. Keep its history
      comment and add the reason it changed.

### Block 4 — session wiring
- [x] Split the classification:
  - *ground-contact vessel*: at least one element;
  - *drivable*: a ground-contact vessel with at least one loaded Motorized or steerable element.
  Expose both read-only for Unity. Keep the old property name only if Unity callers need it, and point it at
  *drivable*.
- [x] Only *drivable* reinterprets PitchRate/YawRate as throttle/steer. A legged lander keeps attitude
      torque from them.
- [x] `ApplySurfaceHold`: a ground-contact primary vessel (terrain or pad deck) goes through the
      contact dynamics. All other vessels keep `PinToRadius`/`PinToPad` unchanged. Debris and non-primary
      vessels are not touched.
- [x] Touchdown and lift-off as in plan §E, with a dwell constant on both transitions. Run the 062
      cascade only for a rigid-sphere touch or a bottom-out above tolerance.
- [x] For ground-contact vessels, ride height comes from suspension only. `AftClearance` and the held
      `GroundClearance` must not set it.
- [x] Warp/rails hold pins at the last settled radius and attitude from the solver.
- [x] Delete `ApplyWheelDriving` and the KpRoll/KpPitch block.
- [x] Add a contact readout (per element: part id, kind, in contact, compression, travel, load, slip,
      normal) for the overlay and harness.
- [x] Update `RoverDrivingTests`. Add the session cases from Verification → Session, including the
      regression for vessels with no elements.
- [x] Sim suite green; plugin sync.

### Block 5 — Unity
- [x] Gate the Rover camera mode and drive input on *drivable* in `SolarSystemCamera`,
      `FlightGroundCollider` and `DemoFreePlayHost`.
- [x] Confirm that leg pistons animate from the wheel state (`suspensionTransformName = Piston`). Fix the
      adapter or renderer only if they do not.
- [x] `DebugOverlay`: contact lines.
- [x] `PeriapsisHarness` additions: `LaunchStock`, `DescribeContacts`, `Drive`, `FindSlope`,
      `PlaceOnSurface`, `MeasureTipOver` (behaviour per plan Verification). Add the contact summary to
      `Describe`.
- [x] The Editor compiles clean.

### Block 6 — Editor acceptance
- [x] Run every row of the plan's Editor acceptance table and record the measured numbers.
- [x] For tip-over, record the CoM height and track used for the prediction.
- [x] Profile the contact solver with the MCP profiler.

### Block 7 — docs
- [x] `docs/observations/QUEUE.md`: an entry on the meaning of `springRatio`/`damperRatio`/`maximumLoad`
      (template `_TEMPLATE.md`).
- [x] `docs/plans/known-bugs.md`:
  - a deployment entry (all legs and gear treated as deployed, with the part count);
  - note on the 036d/041 entry that wheels now use the sim probe;
  - file any mismatch from Block 6 with numbers.
- [x] Plan Outcome section: settle sweep table, acceptance numbers, suite count.

**Acceptance**
- [x] Sim and data suites green, with the total count reported.
- [x] Corpus kinds read as 4/6/3 of 13.
- [x] No stabilising torque on the ground path; `ApplyWheelDriving` is gone.
- [x] A legged lander is never drivable; a rover is.
- [x] Every Editor acceptance row is measured and passes, or each mismatch is filed with numbers.
