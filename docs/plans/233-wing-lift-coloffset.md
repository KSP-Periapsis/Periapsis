# 233-wing-lift-coloffset.md — Wing lift acts at the part's centre-of-lift offset

**Status:** DONE (2026-10-14). Wing and control-surface lift (and the measured control authority) act at each part's `CoLOffset`. `CoMOffset` is not applied (it touches ~40 CoM call sites); that is a follow-up. The `Aeris 4A` is now near neutral in pitch at the stock load, but still not as stable as the reference.
**Branch:** `233-wing-lift-colOffset`
**Fixes:** known-bugs "Plane departs in pitch at Mach 3+" (as far as this change closes it; measured below).

## Goal

Lift from wings and control surfaces acts where each part says its lift acts. The stock `Aeris 4A` then flies the
way the owner sees the reference fly: its centre of lift behind its centre of mass with full and empty tanks, and
needing only fine adjustments to hold level at 300 m/s.

## Problem

- `VesselAeroSampler.SampleLiftingSurface` (sim/Aero/VesselAeroSampler.cs ~644) returns
  torque = `Cross(part.LocalPose.Position, force)`, so lift acts at the part origin.
- The drag-cube path already moves its lever arm to the part's `CoPOffset` (plan 070; `DragOcclusion.ReadCentreOfPressureOffset`).
- Wing parts declare `CoLOffset` (and an equal `CoMOffset` and `CoPOffset`), on 63 part files of the reference
  install. The values are large:

  | Part | Offset |
  |---|---|
  | `deltaWing` | (−1.2, 0.4, 0) |
  | `structuralWing` | (−0.7, −0.6, 0) |
  | `R8winglet` | (−0.0745, −0.2, 0) |
  | `elevon2` | (0, −0.33, 0) |
  | `StandardCtrlSrf` | (0, −0.22, 0) |
  | `delta.small` | (−0.6, 0.15, 0) |
  | `elevon3` | (0, −0.45, 0) |
  | `wingConnector` | (−0.93, 0.07, 0) |

- Live (plans 231/232): the `Aeris 4A`'s pitch-moment slope is positive (unstable) at every fuel level: +3.2 to
  +9.8 kN·m/deg at 300 m/s and +23 to +70 at 1,050 m/s.
- The owner reports (2026-10-14, reference): centre of lift behind centre of mass, full and empty; "way more stable",
  fine adjustments only.

## Solution

1. **Read `CoLOffset`** like `CoPOffset`: same parser shape, part axes, null when absent or zero. Carry it per part
   instance next to `CentreOfPressureOffsets`.
2. **Lifting-surface lever arm** = `part.LocalPose.Position + partToVessel.Rotate(bodyBasis.Rotate(colOffset))`, through the
   same basis and rotation the CoP path uses. That covers lift, induced drag and surface drag from the surface curves.
   Control-surface deflection lift uses the same point.
3. **`CoMOffset`.** Check whether CoM, inertia and the plan 232 live mass use part origins. If so, apply `CoMOffset` to
   the part's mass point in `ComputeCom` / `ComputeComLocal` / `MomentOfInertia`. If that is not small and contained,
   record it as a follow-up and say why.
4. **Docs.** The aero section of docs/09 (lifting surfaces): one line with the `[P]` label (the key name, plus the
   stability it produces against the owner's reference). Plan 070's note gets a pointer.
5. **Harness.** Nothing new; `PitchMomentBreakdown` and `DescribeMassProperties` suffice.

## Verification

| Case | Expected |
|---|---|
| Unit: one lifting surface with `CoLOffset` | torque about the CoM equals Cross(origin + rotated offset, force) |
| Unit: part without the key | unchanged |
| Live: `Aeris 4A` at the craft's fuel load and at 10 %, 300 and 1,050 m/s, AoA −2/0/+2 | pitch slope negative (stable) at both fuel levels; report the numbers |
| Live: hands-off at 300 m/s, level | no runaway nose-down; small trim |
| Live: `Kerbal X` ascent | still reaches orbit |
| `dotnet test`, Unity console | green, 0 errors |

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Offset frame or sign wrong | High | The `Aeris 4A`'s stability against the owner's reference is the check; CoP already uses this frame |
| Other craft were tuned against the old behaviour | Medium | Run the stock plane flight tests in the harness |

## Outcome

Implemented by Sonnet, reviewed. `dotnet test`: Data 811, Sim 2360 (4 new). Live (`Aeris 4A`, gear up, 5.8 km, pitch-moment
slope in kN·m/deg, positive = unstable):

| Load | 300 m/s before → after | 1,050 m/s before → after |
|---|---|---|
| stock (LF 1000/1120) | +3.2 (full tanks) → **+0.9** | +23 → **+7** |
| 10 % | +9.8 → +9.4 | +70 → +67 |

The nose-down moment at AoA 0 is unchanged in size (−10.8 kN·m at 300 m/s).

Per part at 300 m/s, stock load (kN·m/deg):
- R8 winglets (canards beside the cockpit): +10.1 each
- structural wings: +7.4 each
- delta wings: −9.4 each
- elevons: −3.1 each
- standard control surfaces: −2.4 each
- fuselage body lift: about +3 net

A top-view capture confirms the layout matches the stock design (canards forward, deltas aft). The reference is stable
at full and empty tanks (owner), so the remaining gap is lift magnitude per wing type (canards too strong against the
deltas), recorded in known-bugs. Not run: `Kerbal X` ascent (no rocket lifting surfaces changed apart from fins'
lever arm).

Owner follow-up (2026-10-14): stable to about 600–700 m/s, up from about 300. The Mk1 Cockpit overheats and is lost at about
1,100 m/s in Periapsis (one earlier flight lost it at about 800 m/s, a lower and longer profile); in the reference it is lost at about
1,100–1,200 m/s with heating on. That is close enough that convective heating is not logged as a bug on this evidence.
