# 049 task — lifting-surface frame

Plan: `049-lifting-surface-frame.md`. Branch: `049-lifting-surface-frame`.
Stop before committing. C# 9 in `unity/Assets/**`. No float `==`. Report numbers with denominators.

## Block 1 — failing tests first
- [x] Sampler tests of Verification "Sampler (unit)" using `basicFin`'s real cube/area/curve set and
      a body-frame pose made with `CraftAssembly.AssemblyToBodyPose`.
- [x] Run against current code; record here which fail and the values they produce.

**Before (5 failures):**
| Test | Failure |
|---|---|
| `Flow_in_surface_plane_produces_zero_lift` | Lift 0.635 N instead of 0 (flow in plane treated as 90° AoA) |
| `Small_AoA_produces_lift_opposing_normal_component` | Lift parallel to flow (dot = −1), not perpendicular |
| `Flipped_AoA_produces_opposite_lift` | Sum = (0, 0, 303.4) instead of ~0 |
| `Spanwise_flow_produces_zero_lift` | Lift 0.635 N instead of 0 |
| `Rotated_fin_produces_rotated_lift` | Lift direction doesn't rotate with the fin |

## Block 2 — fix
- [x] Normal = `partToVessel * AssemblyToBodyBasis` applied to part +Z; `sin α = v̂ · n̂`.
- [x] Lift opposes the flow's normal component (check `LiftingSurfaceSampler.Force` sign; fix at call site).
- [x] Remove `ComputeAngleOfAttack`'s chord.
- [x] Full `dotnet test`; for each changed fixture, one line: what it assumed and why that was wrong.

**Fix:** Normal = `partToVessel.Rotate(B.Rotate(UnitZ))`, `sin α = v̂ · n̂`, angle negated so lift
opposes normal component. `ComputeAngleOfAttack` removed.

**Updated fixtures:**
- `Wing_off_CoM_produces_lift_and_torque`: assumed normal = +Y (old code); velocity was in the
  surface plane → zero AoA. Changed velocity to have a Y component so it actually tests lift.
- `Different_flow_directions_yield_different_forces`: comments referenced "chord" axis; updated
  to reference surface plane and normal. Logic unchanged (still passes).

**Full sim suite: 1199/1199 pass.**

**Review (after Block 2):** the code change is correct (sign checked through
`LiftingSurfaceSampler.Force`: flow leaning toward +n gives force toward −n; zero velocity safe).
Test gaps fixed:
- The new tests used the fixture's `Default` curves and a made-up 0.5 m² area, not `basicFin`'s
  real data as Block 1 says. Added `Real_basicFin_ring_gives_restoring_torque`: four real
  `basicFin` with the editor's `launch.craft` rotations, aft of CoM, real `Physics.cfg` curves;
  5° flow off the nose → lift torque turns the nose back, side force against the cross-flow.
- `Rotated_fin_produces_rotated_lift` only asserted "> 60° apart"; now asserts the rotated fin's
  lift equals the first fin's lift under the same rotation, component by component.
- Sim suite 1200/1200.

## Block 3 — finned rocket
- [x] Craft: `launch.craft` + 4 × `basicFin` at the tank bottom, 4× symmetry (editor-built).
- [x] Headless: straight up, pitch input for ~1 s at ~10 s, then release. Fins vs no fins.
- [x] Flameout speed/altitude.

Headless reproduction of the Editor session (stock bodies/atmosphere, same `Create` inputs),
stability assist off, full pitch input 10–11 s. B = fins present, lift table removed (fin drag only).

| Run | Peak AoA | 11 s | 12 s | 13 s | 14 s | 16 s | 20 s | Flameout |
|---|---|---|---|---|---|---|---|---|
| A fins, lift on | 34.0° | 26.8° | 31.5° | 19.5° | 9.7° | 1.0° | 0.8° | 1805 m/s, 35.2 km |
| B fins, lift off | 34.0° | 26.8° | 31.4° | 19.3° | 9.5° | 0.9° | 0.7° | 1806 m/s, 35.3 km |
| C no fins | 37.8° | 27.4° | 37.7° | 33.0° | 26.0° | 12.0° | 1.1° | 1834 m/s, 30.4 km |

(Flameout altitudes are lower than 048's 40.4 km because the manoeuvre bends the trajectory; compare
the rows with each other only.)

**Findings:**
- The fins stabilise: AoA 1.0° at 16 s with fins, 12.0° without. Plan target met (AoA at +5 s after
  release < half its peak and below no-fins).
- **But A ≈ B: the damping is fin *drag*, not lift.** At 12 s (q = 18.0 kPa, AoA ≈ 31°) the whole
  vessel's lift is 105 N against 34.4 kN drag. `basicFin` resolves (area 0.12, `Default` curves).
  The formula follows `Physics.cfg`'s own comment (Cl × liftMach × q × area × `liftMultiplier`
  0.036), so 105 N is what the data gives under the current reading. See `known-bugs.md`,
  "Lifting-surface lift magnitude".
- "Before the fix" was not run separately: with lift this small, old vs new frame cannot move these
  numbers; the frame is covered by the sampler tests.

### Block 3b — lift scale and module keys (added after the user supplied a public description of
### the game's lift: area ≈ 3.51 m² per lift-rating unit, formula ½ρV²·A·Cl with no multiplier)

Changes: area = 3.51 × `deflectionLiftCoeff` (`[P]`: matches the part-file comments); no
`liftMultiplier` on lift (`[H]`). First re-run made things **worse**: with lift on, AoA was still
24° at 16 s and flameout fell to 16.6 km. Per-part sampling at t = 12 s showed each fin's lift
torque restoring (−2038 N·m each) but a further ~3.8 kN of lift from the **pod**, ahead of the CoM,
destabilising. The pod's module declares `liftingSurfaceCurve = CapsuleBottom`, `transformDir = Y`,
`transformSign = -1`, `nodeEnabled = True`, `attachNodeName = bottom`; the reader ignored all of
them (and `LiftingSurfaceEntry`'s doc wrongly said no module names a curve set). Corpus: 9 capsule
bottoms carry all five keys, 8 EVA parts carry the axis, 6 rotor blades name `Custom`; no wing
declares an axis. The reader now honours curve set, axis/sign and required-free node; the pod's
bottom carries the tank, so its lift is off. Tests: `CapsuleBottomLift_OffWhileBottomNodeCarriesAPart`,
corpus assertions for `mk1pod_v2` and `basicFin`. Sim suite 1204/1204.

Headless after both changes (same manoeuvre):

| Run | Peak AoA | 12 s | 13 s | 14 s | 16 s | 20 s | Lift @12 s | Flameout |
|---|---|---|---|---|---|---|---|---|
| A fins, lift on | 29.8° | 23.0° | 6.3° | **0.9°** | 0.7° | 0.2° | 3.7 kN | 1826 m/s, 37.9 km |
| B fins, lift off | 34.0° | 31.4° | 19.3° | 9.5° | 0.9° | 0.7° | 0 | 1806 m/s, 35.3 km |
| C no fins | 37.8° | 37.7° | 33.0° | 26.0° | 12.0° | 1.1° | 0 | 1834 m/s, 30.4 km |

## Block 4 — Editor
- [x] `powershell -File unity/sync-plugins.ps1` (DLL checksums match the build).
- [x] Editor flight driven over MCP with `PeriapsisHarness` (Launch → SetFlightLog, SetStabilityAssist,
      SetControls, PressStage, SchedulePitchPulse(10 s, 1 s)); F6 CSV. New harness input overrides
      were needed: the host rebuilds FlightControls from the keyboard every frame, so a
      harness `SetControls` pitch/stage lasted one frame (first attempt sat on the pad).

Editor result (pulse at t+9.67 → t+10.67 after ignition):

| t after ignition | 11 s | 12 s | 13 s | 14 s | 16 s | 20 s | Flameout |
|---|---|---|---|---|---|---|---|
| AoA | 29.7° | 17.2° | 2.9° | 1.7° | 0.4° | 0.2° | 1831 m/s, 38.1 km (t+58.1 s) |

Lift and drag moments now have the same sign throughout (t+11: mLiftX 3073, mDragX 2611); in the
Editor run before the module-key fix they were opposite (mLiftX −4032 vs mDragX +5067 at t+12) and
the craft trimmed at 5–7° AoA after burnout. The Editor and headless runs agree (flameout
38.1 km / 1831 m/s vs 37.9 km / 1826 m/s).

## Block 5 — wrap up
- [x] `known-bugs.md`: close "Lifting-surface sampling may have the same frame error"; add body-lift
      parts' lift direction (8 of 66 have their broad face on Y); add air-spawn follow-up.
- [x] docs/09: surface axes `[P]` (Z normal 58/58 wings; X span 49/52 attach nodes).
- [x] `00-project-plan.md`. Stop — do not commit.
- [x] known-bugs: lift scale entry updated; new entries for body lift from drag cubes, stall angle
      observation, rotor blades (`Custom` curves). docs/09: module-key table and correction.
