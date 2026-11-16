# 1738-rover-forward-from-control-part.md — a rover drives (W) and steers ahead/behind along its controlling part's facing

**Status:** implemented in branch `1738-rover-forward-from-control-part` (2026-11-16); see the task doc for the checks and the open decision.
**Branch:** `1738-rover-forward-from-control-part`
**Fixes:** nothing in known-bugs. Follows plan 1734 item 2 (the open question "which horizontal direction should W drive for this craft") and plan 1732's ahead axis.

## Owner decision (2026-11-16)

On a rover, W drives in the direction the part that is "control from here" faces: a crew cabin's window side (Mk1 lander can, `landerCabinSmall`),
a docking port's face, a probe core's front. The control part the player chose is the one that counts, also after switching it in flight. A/D
steering uses the same frame. Where that facing is (near) vertical there is no horizontal direction to drive along, and the old rule stays.
Plan 341's traction cut is unchanged.

## Problem

- `DemoFreePlaySession.BuildContactElements` set every wheel's rolling direction (`ContactElement.ForwardVesselFrame`) to body +Z projected off
  the suspension axis, falling back to body -Y. It did not read the control part.
- `WheelSteering.SteerAxis` (plan 1732) chose the ahead/behind axis from the control nose (`ControlFrame · Z`), which for a rover with an upright pod is
  vertical, so the wheelbase axis fell to -Y. Drive and steer were two rules that could disagree.

## Where the control facing is declared (install data, read only)

No decompiled source was used. The facts below come from the stock configs and models in `GameData/`.

| Part | Declared in | What it says | Facing used |
|---|---|---|---|
| Command parts (`landerCabinSmall`, `probeCoreCube`, `probeCoreHex_v2`, `mk1pod_v2`, `Mk1-3Pod`, ...) | `MODULE { name = ModuleCommand }` with `defaultControlPointDisplayName` and `CONTROLPOINT` blocks | Every stock command part's default point ("Up" or "Default") has **no orientation**, so the default reference frame is the part's own. Other points: `forward` = `90,0,0`, `reverse` = `0,0,180` | the part's own **+Z** (the window side of a Mk1 lander can: its lower window looks along part +Z, see below) |
| Docking ports (`mk2DockingPort`, `dockingPortInline`) | `MODULE { name = ModuleDockingNode }` with `referenceAttachNode` (or the model's `controlNode` transform) | the docking axis of the referenced stack node | the port's **face** (`DockingNodeData.FromConfig` axis; else the part's +Y) |
| Anything else | | no control facing | the old rule |

The sim never read `CONTROLPOINT` before this plan (the flight's control frame is the fixed +Y "nose" convention of plan 089, which is unchanged).
Only the default point is used: the save does not keep a control-point choice, and no control-point switch exists in the flight.

Lander can window measurement (`docs/analysis-tools/muprobe` `xforms`, internal model `Squad/Spaces/landerCabinSmallInternal/model.mu`, room to part by
`(x,y,z) -> (-x,-z,-y)`, `docs/32` section 4, [P]): the **upper** window camera looks along part -Z, the **lower** one along part +Z with a downward
tilt (part -Y 0.72, +Z 0.70). The owner's "the window faces down" note (plan 1734) matches the lower window. Its horizontal part is part +Z, so the
lander's facing is +Z, which is the rule above.

On the stock Crater Crawler and on the owner's `testrover.craft` the lander is at identity: the facing is body -Y (part +Z through the body map `B·M`),
which is also what the old rule gave, because the wheels' suspension runs along body Z there.

## Solution

1. `sim/Craft/DriveFacing.cs` (new): `PartFacingAxis` (command part: +Z; docking port: its face; else none), `BodyFacing` (through
   `CraftAssembly.PartAxisToBody`), `HorizontalAlong` (projection off an axis; null when the result is shorter than 0.1, i.e. near vertical).
2. `DemoFreePlaySession.ControlDriveFacing`: the controlling part's body-frame facing, cached per part list and chosen part.
   `BuildContactElements` takes it: a horizontal facing sets the wheel's rolling direction; otherwise the old rule (unchanged).
   The primary vessel's rebuild and its side build pass it; a left-behind craft passes null (it is not under control).
3. `WheelSteering.AheadAxis`: the controlled vessel's ahead axis is the facing when the wheels spread along it, else the old `SteerAxis` (control nose,
   then -Y). `WheelSteerAxis` uses it for the primary vessel only.
4. `DemoFreePlaySession.PrimaryContactElements`: read-only access to the built wheel elements (tests and harness).

Plan 341's traction cut (`GroundContactDynamics.TractionLimit`) is not touched.

## Acceptance

- `ControlFacing1738Tests` (7 tests: 3 pure, in the quick tier; 4 install-backed):
  - the facing projection and its near-vertical cut (pure);
  - a command part faces +Z, a part with no control declares none (pure);
  - the old rule kept when the facing is vertical (pure);
  - a docking port of every stock install faces out as a unit direction (install);
  - the Crater Crawler controlled from its `dockingPort2`: each wheel rolls along the port's horizontal face, or by the old rule where the face is
    (near) vertical to that wheel (install);
  - the stock Crater Crawler: every wheel rolls along the facing, the ahead axis equals it (install);
  - the stock Crater Crawler with its lander turned 90 degrees about the craft's Y: every wheel rolls along the facing, and the old rule gives a
    direction at most 0.5 off it (install). **Fails with the old rule** (negative control run: `BuildContactElements` given null; the wheels roll
    along -Y, `-1, 0, 0` expected). Passes with the change.
- Owner's `testrover.craft`: `-harness wheels` (see the task doc) on the copy in temp saves.
- Quick tier and the install-backed wheel/steer tests: see the task doc.

## Not done here

- No control-point choice exists in the flight, so the non-default points (`forward`, `reverse`) are not read.
- A rover whose wheels spread across its facing (the facing perpendicular to the wheelbase) keeps the old ahead axis: the ahead/behind split is
  not defined along that direction. Not seen on any stock craft in the probe.
- Which window the owner means for the lander can: the lower window's horizontal side is +Z (the rule above). The upper window looks along -Z, on
  the other side. The owner should confirm on the harness picture (task doc).
