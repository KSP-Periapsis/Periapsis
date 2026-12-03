# 1949: the close-up camera's up is the local vertical, and the wrench is pictured from the side away from the craft

**Status:** done. Branch `1949-closeup-camera-axes` (from `origin/experimental-native-modssupport`), committed, not pushed. Follows plan 1947 (`docs/plans/1947-kis-drop-closeup.md`).

## Problem

Plan 1947's close-up (`ShotCloseUp.Pose`) placed the camera at 40 degrees above Godot's fixed up (world +Y). At the pad the local vertical is not Godot's +Y: the body's centre lies in the horizontal plane of Godot's world (a 600 km sphere far out along X and Z), so Godot's +Y is a tangent direction there. The camera therefore stood under the deck and looked up through the grate, and the picture was dark with sky through the slats.

## Change

- `godot/Scripts/Harness/Common/ShotCloseUp.cs`:
  - `Vertical(target, bodyCentre)`: the local vertical is the unit direction from the dominant body's centre to the target (both in Godot world metres), Godot up when the centre is unknown.
  - `Pose(target, up, distance, awayFrom)`: up is the local vertical; the camera stands `distance` metres from the target at `ElevationDegrees` (40) above the local horizon. The horizontal side is the direction away from `awayFrom` (the nearest other vessel) with its vertical part removed, else the +X/+Z diagonal projected onto the horizon.
  - `FindVessel` also accepts a vessel index (a number), so the craft can be framed as `-shot-vessel 0`.
- `godot/Scripts/Harness/Editor/EditorCheck.ModParts.cs` (the `-mods-kis-drop` close-up): the vertical is taken at the framed vessel from its dominant body (`session.World.Vessels[i].Vessel.DominantBodyId`, the body's `CameraLocal` place in `frame.Bodies`). The log gives the vertical, the body centre, its distance from the target (about the body radius, 600 km, confirms it), the nearest other vessel and the vessel names.

## Runs

Harness: `editor-part-mods -mods-part-sweep 1 -mods-part-list KIS_Container2 -mods-kis-items KIS_wrench,KIS_electricScrewdriver,KIS_guide -mods-kis-drop 0 -sun-elevation 70` with `-shot-vessel`, `-shot-distance`; `-mods` and `PERIAPSIS_MODHOST_NATIVE_MODS` both the 55 names of plan 1891 plus `KIS`; `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_HARNESS_STALL_S=600`, `PERIAPSIS_FAULT_SITES=1`, `--max-fps 30 --audio-driver Dummy`, install `<install>` (read only), fresh `-saves` and `-content-settings` per run.

| run | change | picture |
|---|---|---|
| 1 | local vertical, camera 3 m (the wrench) | the container fills the frame; the wrench is hidden behind the container's base |
| 2 | camera on the side away from the nearest vessel, 3 m (the wrench) | a small white outline at the container's base; the container behind |
| 3 | as run 2, 1 m (the wrench) | the wrench is recognisable: an open-ended spanner on the deck, in front of the container's base |
| 4 | as run 2, `-shot-vessel 0` (the craft), 3 m | the container from 40 degrees above; its lid and side fill the frame, the deck shows only at the edges |

Pictures: `<scratchpad>\p1949-wrench.png` (run 3) and `<scratchpad>\p1949-craft.png` (run 4). The vertical was checked against the sim's geometry: at the pad it is (-0.58, 0, -0.81) in Godot, 600 070 m from the body's centre in every run.

## Findings

- **The fault was the vertical, not the sign of the frame conversion.** The camera stood under the deck because "up" was Godot's +Y. With the local vertical the picture is the deck from above.
- **The wrench is recognisable at 1 m, not at 3 m.** At 3 m it is a few pixels and sits behind the container's base from the first camera side; the picture taken from the side away from the craft shows it, but small.
- **The wrench's mesh is drawn**: the 1 m picture shows its full shape on the deck (run 3). The drawn root (1.48, 0.00, 0.92) agrees with the sim's rest. The wrench was not hidden. No mesh fix was needed.
- **The craft picture is a close view of the container, not of the deck.** Framed at 3 m, the container fills the frame; a longer distance (about 6 m) would show more deck. Not run in this plan.
- **Sim altitude above the drawn ground still reads 5.9 to 7.5 m** (`VesselAboveGround`: 5.95 m for the wrench in run 1, 7.48 m for the craft in run 4), while the drawn roots of both vessels are at Godot y 0. This plan does not change it and does not explain it. Left for a separate look.

## Checks

- `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
- Quick tier with `PERIAPSIS_KSP_INSTALL` set (see the Checks result line in the hand-back).
- `modhost` and `sim` are not changed by this plan.
- Licence headers: `ShotCloseUp.cs` already carries the header; no new source file.
