# 286-godot-docking-vessels.md — Docking, vessels, flight report and force overlay in the Godot head (Godot step 9, part B)

**Status:** DONE (2026-10-16)
**Fixes:** the known-bugs entry "Godot `PadGround.UpNormal` points about 166 deg off the site's up on the runway" (deleted from `known-bugs.md`).

## Goal

The rest of roadmap step 9 after plan 285: docking (`Tools/DockingTool`), vessel switching and the Vessels tool, other vessels and debris drawn and focusable
(including the craft a person left on EVA, which plan 285 found is not drawn), the flight report (`FlightReportUI`), the force-vector overlay
(`ForceVectorOverlay`), the Transfer tool. Rules move to `sim/Presentation` first (the Unity head calls them, behaviour unchanged). Plus the runway camera bug.

## Diagnosis: the runway camera

`PadGround.UpNormal` is calibrated from the vessel's first frame. On the runway the first frames (the craft is held while the space centre's collision builds) put the craft
164.8 deg of body spin away from where the first step puts it. Cause, in the sim: a surface spawn off the pad builds the world's rails record with
`CraftSpawn.CircularBookkeepingAt(body, bodyFixedPosition, UT)`, which stands the body-fixed point as an inertial one. On a body that has turned since time zero (the session
starts at UT 11 700) that is a spin angle off (the body angle was 195 deg, 360 - 195 = 165). The pad path never showed it because `RepinSpawnToPadRest` ends in
`CommitFlightToWorld`, which writes the live state to the record; the runway path (`Create` with a surface point, and `TrySpawnCraftOnSurface` off the deck) never did. Measured with a
diagnostic line: frame 1 dir (0.2635, -0.9647), frame 80 (first stepped frame) (-0.5044, 0.8634), 165 deg apart, UT 0.5 s apart. Fix: `CommitFlightToWorld()` on the off-pad branch of both spawns.
Unity gets the same fix (its first frames were wrong too, unseen).

## Approach and what was built

**Shared rules (`sim/Presentation`)**, called by Unity, behaviour unchanged (culture-invariant number text is the one difference, invisible on an English machine):
`FlightToolText` (distance, countdown, transfer wait), `VesselFocusRules` (the `[` / `]` cycle), `VesselsToolModel`, `DockingToolModel`, `TransferToolModel` (the tools' words and the vessel-row signature),
`FlightReportModel` (title, rows, revert labels), `ForceArrowRules` (which arrows, colours, log length, labels). Tests: `FlightToolRules286Tests` (26, hand values),
`SurfaceSpawnFrame286Tests` (3; the two runway ones fail before the fix with 164.99 deg).

**Godot:** `OtherVesselNodes` (a `VesselNodes` per other vessel, sharing the part models; nearest 24 within 100 km; keyed by name, first part, part count and order, because two copies of a craft share names and part ids), camera focus (`FlightInput.FocusIndex`; the craft is not flown while another vessel is focused; take-control acts on the focused one), docking and cycle-target keys,
`DockingPanel`, `VesselsPanel`, `TransferPanel` on the rail, `FlightReportView` (modal, the session is not stepped while it is open; Revert to pad/runway launches again, Revert to VAB/SPH goes to the hub and opens the editor without reloading the craft, Space Centre, Continue), `ForceOverlayNodes` (F10, through-geometry arrows, log-scale note), harness `VesselsCheck` (`docking`, `vessels`, `report`, `forces`), and `site` gains `groundUp`.

## Review follow-up (2026-10-16)

- Take control is `crew.take_control`, **P** (it was never T; T is SAS). The Vessels panel names it from the bindings. New test `FlightKeyConflicts286Tests`: no two flight-scene actions (flight, camera, crew) share a default key. It found `flight.brake` and `crew.board` both on B, so `crew.board` now defaults to Semicolon (both heads read the catalogue). Superseded by plan 323: B again, the test is context-aware.
- After a dock the view leaves Docking for Auto (`TryDockWithTarget`); Unity kept "target velocity" showing the orbital speed with no target, so this changes both heads. This replaces the "Seen, not mine" line below.

## Outcome (2026-10-16)

- **Runway camera:** `site` runway `groundUp`: **164.82 deg FAILED before, 0.174 deg after** (limit 1; the 0.17 is the strip's curvature). Pad 0.000.
- **docking** (Space Station Core, 25 parts a copy): pair drawn at 39.867 m sim and drawn, direction error 0 deg; target line "target: vessel 1  40 m  0.8 m/s"; gate reached at 24.9 s (19.99 m, 0.82 m/s); Dock button: vessels 2 to 1, 50 parts, 0 others drawn, "no target"; undock: 2 vessels, 25 parts drawn for the other, 4.899 m both ways, Vessels tool "2 vessels".
- **vessels** (Kerbal X pair): other drawn 73 of 73 parts at 39.867 m; focus keys put the camera target on it (0 m off) and back; throttle ignored while focused elsewhere; take control and the Switch button each turn the offset 179.97 deg (sim and drawn); a decoupler piece drawn (73 and 70 parts of 73 and 70); the craft left by the person drawn (3 of 3 parts, 3.453 m both ways).
- **report:** craft dropped at 150 m/s, report opens once ("Craft destroyed", "Impact at 177.3 m/s."), rows equal the model and the session record (speed 2042.5 m/s, 1298.0 g, 100.0 km, 73 of 73), 0 s of UT while open, Continue closes, Revert to pad launches again.
- **forces** (Kerbal X pad launch): drag, lift, gravity, thrust, reaction wheel and gimbal arrows within 0.001 deg of the sim vectors (a torque through the attitude, not the root); gravity vs down 0 deg, thrust vs the drawn nose 3.1 deg, label "2 MN" = the rules'.
- **Tests:** `dotnet test Periapsis.sln`: Data 993 passed, Sim 2764 passed. Unity files compile offline against the real Unity DLLs at C# 9 (0 errors). Regression: `launch`, `turns`, `input`, `hub`, `eva` (ground and orbit) exit 0; `site` pad exits 1 only for the known 0.12 m pad deck gap.
- **Not done:** Unity parity over MCP (the bridge was down); badges on the rail buttons (distance, count, countdown: the Unity tool badges); the Revert to VAB/SPH does not reload the craft into the editor; pictures were looked at for docking, vessels and report, the force arrows' labels at the pad only.
- **Seen, not mine:** after docking, the navball stays in target-velocity mode and shows 2,247 m/s with no target.
