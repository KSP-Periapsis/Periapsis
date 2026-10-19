# Plan 384: transfer planner aim, inclined targets, encounter patches in the map, path menu

**Status:** DONE (2026-10-19). Shared `sim/` and the Godot head (Unity frozen). Branch `384-transfer-encounters`.

## Requests (owner)

1. The Transfer planner's node to the moon from a 100 km by 200 km orbit misses by about two thirds of the moon's orbit: the transfer height is right, the aim is wrong. Find the bug, fix it, and verify by propagating the planned node through the patched conics (circular and 100 by 200 km, the moon and the inclined moon).
2. The inclined moon is refused as "not coplanar": drop the refusal, plan in the plane, show "planes differ by X degrees, correct later".
3. The planner shows body names read from the install data, not keys or ids.
4. Map: when a planned or current path enters a moon's sphere of influence, draw that patch relative to the moon, with a Pe marker (closest approach, with altitude), an Ap marker if the orbit inside is closed, on that patch and on later patches, and Encounter and Escape markers at the crossings with times.
5. (added by the coordinator) A click on a point of an orbit path (current orbit, planned patches, encounter patches) opens a small popup: **Warp here** (time-warp to that point, stopping just before it, respecting the warp limits) and **Add manoeuvre node**, in the kit style.

## The bug (found)

`HohmannPlanner.TryPlanToBody` took each body's **true anomaly at the elements' epoch** (`TrueAnomalyTiming.TrueAnomalyAtEpoch`), not at the planning time, and compared the two anomalies as if both were measured from one axis. They are angles from each orbit's own periapsis: the position angle is `LAN + argument of periapsis + true anomaly`, so the lead angle was off by the difference of two arbitrary angles, and by the motion since the epoch. It also treated both orbits as circular at the semi-major axis: for an elliptical parking orbit the circular burn was applied wherever the craft happened to be, so even the transfer height came out wrong. The node was put at "now + wait", the wait coming from that wrong phase.

Measured on the old code (install bodies, home body parking orbit, equatorial, elements deliberately given at epoch 0 and the craft at the planning time; angle from the transfer's apoapsis direction to the moon at the arrival time, `OldPlannerProbe384`, not committed):

| orbit | planning UT | transfer apoapsis altitude (target 11,400 km) | angle apoapsis to moon at arrival |
|---|---|---|---|
| 100 x 100 km | 0 | 11,400 km | 57.3 deg (0.16 orbit) |
| 100 x 100 km | 123,456 | 11,400 km | 114.8 deg (0.32 orbit) |
| 100 x 100 km | 987,654 | 11,400 km | 158.3 deg (0.44 orbit) |
| 100 x 200 km | 0 | 9,281 km | 67.6 deg |
| 100 x 200 km | 123,456 | 7,694 km | 64.5 deg |
| 100 x 200 km | 987,654 | 7,673 km | 32.5 deg |

No encounter in any row; the miss changes with the planning time (it should not).

## The fix

`sim/Orbit/TransferAim.cs` works from the real states. For a candidate burn time `t` on the chaser's orbit it solves the along-velocity burn that puts the post-burn far apsis (apoapsis outward, periapsis inward) at the target orbit radius (bisection on the speed, any eccentricity), takes the time that apsis is reached from the post-burn elements, and measures the signed angle, about the chaser orbit normal, from the apsis direction to the target's position at that time projected into the chaser's plane. The burn time is the first zero of that angle (a scan over 1.25 periods, then bisection to 80 iterations). Nothing depends on an epoch, a circular assumption or an anomaly convention. `HohmannPlanner.TryPlanToBody` uses it for a target that orbits the craft's own body (the interplanetary branch is unchanged). Minimum lead 60 s.

**The closest approach.** Aimed at the centre the path flies into the moon (closest approach 1 to 2 km from the centre in every case), and slow arrivals are bent hard by the moon's gravity, so the closest approach is not simply the miss distance. After the aim, the planner walks the node through the patched conics (`HohmannPlanner.ClosestApproach`) and scans an aim offset (an angle along the target's orbit, -0.4 to 0.4 rad, refined by halving) for the trial whose closest approach is nearest 100 km above the surface, preferring paths that stay bound to the home body after the flyby (a pass ahead of the moon throws the craft out of the home sphere; one behind keeps it). `HohmannPlanToBodyResult.PredictedClosestApproachMetres` carries the number; the panel shows it.

## Inclined target

The refusal is gone. The transfer is planned in the craft's own plane. An in-plane transfer only meets a target within a part of its sphere of the plane at the arrival, so for a target whose plane differs the planner looks through the following windows (one per synodic period, up to one target period) for the first whose arrival finds the target within `TransferAim.OutOfPlaneSoiFraction` (0.35) of its sphere radius from the plane; the wait is longer (the inclined moon: about 22 to 55 hours). The panel shows "planes differ by 6.0 deg, correct later" (`TransferToolModel.PlaneWarning`, from `HohmannPlanToBodyResult.RelativeInclinationRadians`, kept on `DemoFreePlaySession.LastHohmannPlan`).

## Names

`TransferPanel` lists and reports bodies by `DemoFreePlaySession.DebugBodyName(body)` (the install's name, read at runtime like the map labels), no longer `BodyRoleNames.Of(id)`. No name is written into project text or code.

## Encounter patches in the map

- `ForwardOrbitPath.Result.Patches` (new): every patch after the current segment, up to `MaxPatches` (4), each with its body, points (the last point is the sphere exit, refined), conic, entry and exit times and whether it is captured. `Next` and `NextBodyId` are unchanged (the first patch's points, now ending at the exit crossing). A patch that leaves its sphere continues into the body that takes over (the moon, then the home body, then the star).
- `PatchGeometry` (new): periapsis and apoapsis (radius, time, position) of a patch conic; a periapsis only counts when it happens while the path is in the sphere.
- `OrbitLines`: `GhostPatchLater` and `PatchLater` lines for the patches after the first (owner id = path index * 8 + patch index), pick paths for them (a click on them works as on any path), and `OrbitLineSet.PatchMarkers`: **Encounter** ("Encounter in 8h 7m") at the entry, **Escape** at the exit, **Pe** (closest approach, label with altitude above the surface) and, for a closed orbit inside, **Ap**, for the vessel's own path (`NodeIndex` -1) and each planned orbit (`NodeIndex` = node). A return into the parent of the body just left is that body's Escape, not an Encounter.
- **Frame.** A patch is drawn about its body where the body is at the crossing (the first point on the end of the line before it, as plan 298 did), so the flyby distance reads against that position; with that body **focused in the map** it is drawn about the body where it is now (the view is centred on it and Pe is read around the moon). A patch back about the body the path started in is drawn about that body itself.
- `MapView` places the markers (`PlacePatchMarkers`, also for the tracking station's selected vessel); colours `UiTheme.MapEncounterMarker`, `MapEscapeMarker`.

Known limit: a later patch about a body other than the start body is anchored by continuity with the patch before it; the moon moves during the pass, so such a later orbit (the home-body orbit after a flyby, when it is drawn from a moon-anchored patch) can sit displaced by the moon's travel from where the home body's own orbit is. The patches about the start body (the usual case) are drawn about it.

## Path menu (Warp here, Add manoeuvre node)

- `PathContextMenu` (kit panel, on its own canvas layer above the HUD): opened by a left click on an orbit path (`ManoeuvreEditor.PathClicked`, any sampled path: the vessel's, planned orbits, patches); a click elsewhere or Escape closes it. **Add manoeuvre node** is the old placement (`ManoeuvreEditor.AddNodeAt`, the session's `TryAddManoeuvreNodeAtUt`); a click on a line no longer places a node on its own. **Warp here** is disabled for a point less than the stop lead ahead.
- Time warp to a time: `DemoFreePlaySession.SetWarpTarget` / `WarpTargetUt` / `CancelWarpTarget`. `ClampWarpRate` caps the rate at the time left (minus `WarpStopLeadSeconds` = 5 s) over `WarpApproachSeconds` (2 s), so the warp eases down and the clock never passes the point, and ends 5 s before it at 1x; the node stop and the space-boundary rule still apply to what is left (a refusal shows as a refused rate and drops the target). The warp slower and reset keys cancel it. `FlightInput.WarpToUt` starts it at the top of the ladder.

## Verification

- Propagation tests (`TransferEncounters384Tests`, install bodies, home body 5 and its moons 6 and 7; the plan is applied at the burn time with the bodies at that time and walked with `ForwardOrbitPath`): closest approach from the moon centre, 100 x 100 km and 100 x 200 km orbits, elements at epoch 0 and the craft at UT 123,456: **moon 6: 297 to 301 km from the centre in every run (100 km altitude); moon 7 (inclined 6.00 deg): 735 and 747 km**; bands asserted: under 1,000 km and above the surface. Plans at four planning times (0, 5,000, 987,654, 3.2e6) all encounter the moon within the band. Waits: moon 6 181 s to 2,172 s, dv 825 to 847 m/s, transfer 26,750 to 27,071 s; moon 7 79,630 s and 198,086 s of wait, dv 835 and 907 m/s, transfer 194,714 s. The relative inclination read is 6.00 deg against the moon's stored 6 deg.
- Map and warp tests (`EncounterPatches384Tests`, synthetic star, home body and moon): patch markers, positions on the patch (encounter at its first point, Pe at its radius from the patch centre), Pe against the planner's figure (10 %), escape after the closest approach, later patch drawn, no Encounter on the return, focused-moon anchoring, chained patch order and conics; warp-to eases and never passes the point (40,000 s target, peak at least 500x, stops 0 to 6 s before); target too near ignored; the tool text.
- Harness `map` (`-site orbit`, 1600x900, temp saves and settings), new phase (`MapCheck.Encounters.cs`): the planner (the session's own call) plans the moon transfer from 100 x 200 km (dv 803.3 m/s, wait 1,685 s, predicted closest approach 299,499 m from the centre); the drawn patch markers: "Encounter in 8h 7m", "Escape in 11h 19m", "Pe 99,498 m" (marker 299,497.7 m from the moon centre against the planner's 299,498.9, 0.001 %), the later orbit about the home body "Pe 3,470.0 km" and "Ap 16,438.0 km"; no label overlaps. The path menu opens on a click at the clicked point's time (error 0 s); **Warp here**: from UT 11,712.1 to 12,124.5 (point at 12,129.5, stops 4.98 s before, largest frame step 3.4 s so up to about 200x, back at 1x); **Add manoeuvre node** from the menu: one node at 13,591.3 (the point's time). Shots in the scratchpad `out384f/`: `encounter-planned.png`, `encounter-flyby.png` (the moon focused: the patch, the Pe and Escape markers about it), `path-menu.png`. Exit 0.
- Harness `manoeuvre` (`-site orbit`): the two placements by click now go through the menu (the menu is open with both buttons, no node is placed by the click alone, Add manoeuvre node places it); the scenario's later burn phase **fails identically on a clean origin/main (c104d250)**: the node marker never centres on the navball in the hold ("the burn did not finish within 400 s"), 405.6 s there and 406.0 s here, so it is not this plan's. Added to `known-bugs.md`.
- `dotnet test Periapsis.sln` with `PERIAPSIS_KSP_INSTALL`: see Outcome.

## Outcome

`dotnet test Periapsis.sln` with `PERIAPSIS_KSP_INSTALL` set: Data 1,268 passed, 0 failed; Sim 3,403 passed, **2 failed**: `TurnDirection278Tests.Translate_keys_push_the_craft_the_way_their_names_say` (`up` and `right`), which fail the same way on a clean `origin/main` (c104d250) and are not touched by this plan. New tests: `TransferEncounters384Tests` (9 cases, the propagation checks), `EncounterPatches384Tests` (6); `HohmannPlannerBodyTests` lost the over-inclined refusal test for one that plans and reports the inclination. `dotnet build` of `sim/` for `netstandard2.1` and `net8.0`, and of `godot/`, clean. Harness `map` exit 0 (above); `manoeuvre` fails in its burn phase on `origin/main` too (known-bugs).

**Not done / limits.** The interplanetary branch of the planner is unchanged (it still uses the circular lead angle). The inclined moon's closest approach (735 and 747 km from the centre, 675 to 687 km above its surface) is not tuned to a height: the offset search only runs when the first aim would come in under 100 km. The popup's Warp here stops 5 s before the point and eases down over about 2 s; it does not pass a manoeuvre node (the existing node stop ends the warp first). A later patch about a body other than the start body is anchored by continuity (see above).
