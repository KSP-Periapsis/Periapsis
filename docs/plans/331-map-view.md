# Plan 331: Map view: node apsides, frame cost, right-drag camera, sunlight

**Status:** DONE (2026-10-17, Godot head; the shared `sim/Presentation` change is additive, Unity frozen).

Owner requests, map view of the Godot head (plans 269 and 270).

## 1. Ap/Pe markers on the planned orbit

The vessel's own orbit has an Ap and a Pe marker; the planned orbit after a manoeuvre node (the ghost line) had none.

`OrbitLines` now also returns `OrbitLineSet.PlannedMarkers`: for every node the periapsis and (for a bound orbit) the apoapsis of the orbit *after* it, from that node's post-burn elements
about the body it is then in, labelled as the vessel's own (`OrbitLines.MarkerLabel`). `OrbitMarker` gained `NodeIndex` (-1 for the vessel's own). `ManoeuvrePlan.GetChainedStates`
exposes the chain the plan already folded; the two other consumers (`GetChainedSegments`, `GetAllNodeBasesAtEpoch`) have overloads that take it, so one rebuild folds the chain once instead
of three times. A node that changes nothing (no delta-v) would put its markers on those of the orbit before it, so a marker within 1 m of one of the orbit before it is not added.
`MapView` places them as "pe0" / "ap0" (node index) with the same dot and pill as the vessel's. Unity is frozen and does not read the new list.

## 2. Frame cost

Measured first. The `map` scenario got a frame-cost phase (`PERIAPSIS_MAP_PERF=1`, after the existing checks): six views (the flight scene; the map on the vessel; the map with two nodes; on the home body;
at system scale; a transfer with a patch) of 45 settle + 150 measured frames each, vsync off: frame wall time, `RenderingServer` GPU and CPU time per frame, the main viewport's objects and draw calls (shadow
ones separately), allocation per frame, and where `MapView.Update` spends its milliseconds (sampler, bodies, line meshes with the maths and the submission to the engine apart, overlay). `PERIAPSIS_MAP_PERF=pad` with `-site pad`
measures the views with the craft left on the pad (a real flight scene behind the map).

What the numbers said (Debug build, shared machine, so the wall times carry about 2 ms of noise; the map's own CPU is the clean figure):

- **Not the scene behind the map.** The map camera sees layer 2 only: on the pad the main viewport draws 186 objects in flight and 8 to 15 under the map; with the sun's shadows on, the 83 shadow draw calls of the flight are 0 under the map
  (the sun light is on layer 1 and the map camera culls lights too). The flight scene is still *posed* behind the map (about 1.3 ms on the pad); that was left alone (the part animations and the focus keep it consistent).
- **Line meshes: 2.5 to 6.8 ms.** Every orbit line is a 2,048-point ribbon rebuilt each frame (a Godot line has no width). The per-point maths went through the engine's `Vector3` operators three times a point and cost 0.4 microseconds a point in a debug build (16,000 points = 6.7 ms).
  Now: plain `double` loops over positions computed once (about 45 ns a point); the ribbon of a line keeps every n-th point (`OrbitLineNodes.StrideFor`: a segment is about 3 px at most, never fewer than 48 points, never more than a stride of 8, so the exact apsis
  vertices stay within the 0.1 % the checks hold); material colour and visibility are set when they change, not each frame.
- **Overlay: 1.1 to 2.0 ms.** Each marker set its text, colour override, size, position and stylebox colour every frame (each a round trip into the engine and a relayout), the declutter allocated a candidate list per label, the caption was laid out each frame, the burn-arrow canvas item was redrawn each frame, and
  the manoeuvre editor's "where would a click put a node" search ran every frame over every sampled point of every path (2,048 for a coasting vessel). Now: `MapMarkers` remembers what each control holds and touches it on a change, the declutter does not allocate, the caption and the arrows redraw on a change,
  the preview search runs when the pointer moves and otherwise every 6 frames.
- **Planned orbit rebuild: 1.5 ms a frame on average with a node.** The planned-orbit chain was rebuilt every 0.25 s whatever happened (30 ms a time, 0.8 to 1.5 MB allocated). It is Keplerian from the vessel's elements, and the lines are anchored to the bodies' present places when drawn, so the cache now also holds while the plan and the vessel's
  elements are unchanged (`ElementsNearlyEqual`); a burn or an edit rebuilds as before (200 ms throttle).

## 3. Right drag

`MapView` turned the camera on the left button; the other scenes use the right. The camera now turns on a right drag and the left button belongs to the manoeuvre editor (dot select/retime, click on a line to place) and the double click focus. A right click that does not
move (the editor's click slop) still selects a node and opens its menu; a right press while retiming still cancels it.

## 4. Sunlight

The map has its own `DirectionalLight3D` ("MapSun", visible to layer 2 only, aimed from the star to the focus every frame by `UpdateBodies`) and it lit nothing. **A light is itself culled by the camera's cull mask** and it sat on the default layer 1 while the map camera sees layer 2 only:
changing its energy to 8 changed no pixel. It is now on layer 2 (`Layers = MapLayerMask`). Day and night sides are visible on every body (ambient is the flight scene's world environment; the night side stays dim, not black).

## Outcome

Harness `map` (`-site orbit`, 1600x900, temp saves / content settings / game settings), exit code 0.

**Sunlight** (luminance of a rendered pixel on the sun side and on the night side of the home body and the moon, camera at right angles to the sun; the check also reads the light's direction against the star's):
home body day 0.222, night 0.017 (ratio 13.4); moon day 0.528, night 0.113 (ratio 4.7); full-day view centre 0.214, full-night view 0.013. Before the fix the same pixels read the same on both sides.

**Frame cost**, before (`b`) and after (`a`), the mean of two runs each, same machine state, same views. Map update = what `MapView.Update` costs on the main thread:

| view | map update before (ms) | after (ms) | frame wall, map minus flight, before | after |
|---|---|---|---|---|
| vessel (4,000 km) | 4.93 | 1.43 | +0.6 | +0.9 |
| vessel, two nodes | 6.61 | 1.61 | +4.2 | +1.0 |
| home body (20,000 km) | 8.88 | 2.79 | +3.6 | +1.0 |
| system (2e11 m) | 8.95 | 1.96 | +4.2 | +2.3 |
| transfer with a patch | 8.63 | 2.99 | +5.2 | +0.9 |

The map's frame is now within about 1 to 2 ms of the flight scene's own frame (13 ms in this harness, whose HUD and effects run in both); the GPU time under the map is lower than in flight (pad: 4.3 and 0.8 ms against 12.3 ms in flight).
Pad, flight scene behind the map: 186 objects drawn in flight, 8 and 15 under the map, shadow draw calls 83 and 0 with shadows on.

**Apsides after a node** (`manoeuvre` scenario, Kerbal X, +500 m/s prograde at 100 km): the planned Ap marker "Ap 1,471.0 km" sits at the far end of the planned orbit (`manoeuvre-ghost.png`), its radius against the sim's own post-burn elements within 0.1 % and its text against the text
written by hand; the Pe marker is at the node. Hand-value tests: `MapPlannedApsides331Tests` (vis-viva a' = 770,097.1 m, apoapsis radius 840,194.3 m, periapsis at the node; no markers for a node without delta-v).

**Right drag**: left drag over empty space leaves yaw and pitch alone; right drag of 40 px across and 10 px down changes yaw by -0.2 rad and pitch by +0.05 rad (the theme's 0.005 rad per pixel), and a motion after the release does nothing.

**Tests and regression.** `dotnet test Periapsis.sln` with `PERIAPSIS_KSP_INSTALL` set: Data 1,077 passed, Sim 2,921 passed, 0 failed (new `MapPlannedApsides331Tests`: 3; `ManoeuvreEditing270Tests` ghost-cache test rewritten for the longer-lived cache).
Harness: `map` (exit 0, with and without the perf phase), `manoeuvre` (Kerbal X, `-site orbit`, pass: planned Ap marker radius 2,070,965.334 m against the sim's, 0 relative error; text "Ap 1,471.0 km" and "Pe 100.0 km" against the hand text).
Not run: other scenarios, the Unity head (frozen).

**Known limits.** The wall times in this harness are a Debug build on a shared machine and swing by about 2 ms; the map-update CPU figures are the clean ones. The flight scene is still posed behind the map. The night side shows the flight scene's ambient colour (the map has no environment of its own).
