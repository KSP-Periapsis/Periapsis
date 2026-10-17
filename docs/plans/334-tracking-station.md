# Plan 334: Tracking station in the Godot head

**Status:** IMPLEMENTED (2026-10-17), uncommitted review branch `334-tracking-station`. Godot head only; Unity is frozen (ADR-017). New shared rules go in `sim/Presentation`, additive; Unity does not read them. The owner's answers to the open questions are in "Decisions" below; the results are in "Outcome".

## Goal

Clicking the tracking station in the space-centre hub opens a scene of its own: the map view with no active flight, and a HUD of its own. A list of every vessel, piece of debris and person on EVA, filterable by type, each row
with its situation and body. Selecting a row focuses the camera on it and shows its orbit, Ap/Pe and an info panel. Fly (take control of that vessel and go to the flight scene), Terminate and Recover (each behind a confirm),
focus on bodies, time warp, and back to the space centre. Today the click only resumes the flight and toggles the map over the active vessel (`Boot.Hub.cs` `OnHubClick`, `EnterTrackingStation`), and with no vessel in the world it shows a notice
(`HubFacilityRules.TrackingStationEmptyNotice`). The parity audit (`docs/plans/godot/parity-audit.md`, row 9) lists the station as a notice in Godot.

## What exists (read first)

- **Map view (plans 269, 270, 331):** `godot/Scripts/Map/MapView.cs` (scene on layer 2, its own camera `MapCamera`, `MapMarkers` pills, `OrbitLineNodes`, focus by body or vessel, `FocusAt` pick, `CycleFocus`, zoom rules from `sim/Presentation/MapCameraRules`),
  orbit lines and Ap/Pe markers from `sim/Presentation/OrbitLines` (`OrbitLineSet`, `OrbitMarker`). It is built for a flight: `Enter()` focuses the primary vessel (`PrimaryVesselIndex` 0) and returns if there is none; the manoeuvre editor,
  node menu and burn arrows are part of it; `M` toggles it.
- **Hub (plans 273, 327):** `Hub/HubController.cs`, `HubView.cs`, `FacilityPicker.cs`, `Boot.Hub.cs`. The session is `Frozen`; `StepHubClock` runs it on rails at the hub's warp rate (`RequestHubWarp`, `TimeWarpBar`, `ClampWarpRate`) and `RunHubFrame` poses the site.
  `HubFacilityRules.Resolve` maps a click to `HubClick` (shared rule); the tracking-station branch exists but only for `vesselInWorld`.
- **Vessel list (plans 123, 286):** `DemoFreePlaySession.VesselList()` returns `VesselListEntry` (index, name, kind, body, situation, distance from the controlled vessel, biome, can-switch); `SwitchControlTo(index)` takes any vessel on any body
  (plan 122); `VesselsToolModel` has the row words (kind, situation, info line); `OtherVesselNodes` draws other vessels in flight.
- **Debris and removal:** a decoupled piece is a vessel whose name ends `-debris` (`DemoFreePlaySession.DebrisSuffix`, private). `RemoveDebrisVessel` (private, `.Debris.cs`) removes a vessel and shifts every per-index reference; it refuses index 0. `World.LoseAllCrew`, `CrewRoster.SetStatus`, `CrewStatus` (Available, Assigned, Eva, Lost, Missing).
  **There is no terminate or recover in the sim, and no funds or science, so Recover has no payout.**
- **UI kit (plan 266):** `Ui/UiKit.cs` (Panel, Pill, Text, Row, Readout, ActionButton, Segmented, Scroll, Section) and `UiTheme.cs` (colours, `ScrollStep` 300 minimum on every scroll container). `TimeWarpBar`, `FlightReportView` and `CraftPicker` are the modal patterns.

## Design

### Scene and flow

The station is a third state beside flight and hub, entered from the hub the way the craft picker is, not a mode of the flight. `Boot` gets `EnterTrackingStation` / `LeaveTrackingStation` and a `RunTrackingFrame` next to `RunHubFrame`:
the session stays `Frozen`, the clock steps exactly as the hub's does (shared `StepHubClock`, warp bar included; the hub's label is the pad's solar time, the station's is the universal time as a date), the frame is captured about the map origin, `MapView.Update` runs, the station HUD ticks.
The hub site and its camera are hidden while the station is up; the flight HUD stays hidden as in the hub. Back (button; Escape once a confirm is closed) returns through the existing `EnterHub` path.

**The click now always opens the station**, also with no vessel (an empty list reading "No vessels in flight"; the notice is dropped). `HubFacilityRules.Resolve` returns `EnterTrackingStation` unconditionally; `TrackingStationEmptyNotice` is removed and its test rewritten.

### Reuse `MapView`, with a station mode

Do not fork the map. Add a station mode to `MapView` (`MapMode { Flight, Station }`, default Flight so every existing check is unchanged):

- `Enter` in station mode needs no primary vessel: it starts with the focus on the first row, else the home body, and sets the entry distance from `MapCameraRules`.
- Station mode turns off what belongs to a flight: the manoeuvre editor, node menu, burn arrows, the `M` toggle and the planned-orbit ghost. The original station has no nodes.
- Every vessel in the world gets an orbit line and marker, not only the primary, the focused one emphasised. The map already draws other vessels' paths through `OrbitLines`; verify that landed vessels (no orbit) get a ground marker and no line, and that a vessel inside the physics bubble is drawn from its committed record (see risks).
- A marker click selects the row (existing `FocusAt`), a double click focuses (existing), the wheel zooms, a right drag turns (plan 331). `MapView` raises a `Selected(int index)` event so the HUD and the camera agree whichever one was clicked.

### Station HUD (new, `godot/Scripts/Tracking/`)

Built only from `UiKit`/`UiTheme` (no ad hoc colours, fonts or scroll step):

- **Left panel, vessel list.** A `Segmented` filter row (All, Craft, Debris, Crew, Flags) with counts; below it a `UiKit.Scroll` of rows: name, class pill, "body, situation" line, the controlled one marked, the selected one styled active. Order from the shared model (body, then name). Rebuilt only when the row signature changes (the `VesselsToolModel.Signature` pattern), never per frame.
- **Right panel, info for the selected vessel.** Name, class, body, situation, biome, crew aboard; Ap, Pe, period, eccentricity, inclination, speed (altitude when landed). Ap and Pe come from the same `OrbitLines` markers the map draws, so the panel and the pills cannot disagree. Buttons: **Fly**, **Recover** (when allowed), **Terminate**. A disabled button carries the shared refusal text as its tooltip.
- **Bodies strip.** One button per body, parent first with moons under their planet, calling `MapView.FocusBody`; `[` and `]` cycle bodies and vessels as in the map.
- **Top bar.** "Tracking Station" pill, the universal time, **Space Centre** (back).
- **Bottom: `TimeWarpBar`.** Same widget, rates and refusal text as the hub.
- **Confirm dialog.** A modal on the `UiKit` panel pattern of the flight report: "Terminate <name>? <n> crew aboard will be lost." (Cancel is the default) and "Recover <name>? Crew return to the roster." Escape or a click outside is Cancel. Nothing is removed before the confirm.

### Shared rules (`sim/Presentation`, tested, no engine types)

1. **`TrackingStationModel`** (new): a vessel's **class** (`Craft`, `Debris`, `Crew`, `Flag`; `GroundFixture` clamps are excluded) from `VesselKind` plus the debris-name rule, which is a private constant in the session today; expose one public `IsDebris(name)` there so model and session cannot differ.
   Also the filter predicate and counts, the row order, the row texts (reuse `VesselsToolModel.SituationText` and `FlightToolText.Distance`; add only what the existing model lacks), the empty-list text and the info panel's rows, so the harness can compare screen to model as plans 286 and 331 do.
2. **`TrackingStationRules`** (new): which actions a row offers, and why not. Fly = the existing `SwitchRefusal`, except that Fly on the controlled vessel is allowed here and just resumes the flight. Recover = landed (or splashed) craft or person, not debris, not a flag, on the home body [H: the original recovers from other bodies too; with no funds or science the choice matters only for crew, so the cautious reading is the home body, to be confirmed]. Terminate = craft, debris, person, flag [H]. Each returns null or a refusal sentence.
3. **Session removal** (`DemoFreePlaySession.Remove.cs`, new): `RemoveVessel(index, VesselRemoval.Terminate | Recover)`. It generalises `RemoveDebrisVessel` (the same per-index shifting stays the one implementation; the debris path calls the new one) and differs only in crew: Terminate marks crew `Lost` (`World.LoseAllCrew`, reported through `RecordCrewLoss` so the message feed works), Recover returns crew to `Available` (a recovered EVA person too). It also accepts the primary (index 0): see risks.

### Fly

`SwitchControlTo(index)` (plan 122), then `Boot` leaves the station, unfreezes the session and enters the flight as `ResumeFlightFromHub` does, with the flight scene rebuilt for the new primary. The Vessels panel's Switch already does that rebuild in flight (`Boot.Vessels.cs`, and the `switches` check in `VesselsCheck`); reuse it. The camera starts at the flight framing.

### Saving

Terminate and Recover change the game, so they autosave the `persistent` save through the `_quick.Autosave("tracking station")` path the Space Centre button uses. Selection and filter are not saved.

## Decisions (owner, 2026-10-17, "follow the original game")

The answers to the questions at the end of this plan; they replace the [H] marks in "Shared rules" above.

- **(a) Recover** only for a vessel (craft or person) landed or splashed on the **home body**. Orbiting, flying, debris, flags and anything on another body are refused, each with its own sentence (the button's tooltip). The sim has no separate splashed situation: a vessel resting on the surface, in the sea included, is `Landed`, so one rule covers both.
- **(b) Flags can be terminated.**
- **(c) The last-flown (controlled) vessel can be terminated** like any other. Control then moves to the first other vessel that can be controlled (the one terminated is the one removed, through the ordinary `SwitchControlTo`, so every per-index reference and the flight state stay consistent); with none left the session is left with no controlled vessel, as a new game has none, and the hub's Resume button hides. A session in that state steps, lists, saves and loads (tests).
- **(d) Crew of a terminated vessel go missing and return**, not lost for good: `CrewMember.RespawnAtUt` and `CrewRoster.SetMissing` / `ReleaseRespawned`, released from `DemoFreePlaySession.Step` once the universal time reaches the return time. The delay is `CrewRoster.RespawnDelaySeconds` = **two home days of six hours (43,200 s) [H]**: the original's default-difficulty respawn delay is not known to this project, so the value is our choice and one constant. A missing member's return time is saved as `inactiveTimeEnd` (a member without one stays missing, as a save read from the stock game does). A vessel destroyed by the ground still loses its crew for good (plan 071a, unchanged). Recover returns crew to `Available` at once.

## Out of scope

Manoeuvre nodes in the station; renaming or retyping vessels; a search box; vessel thumbnails; funds, reputation or science on recover; asteroids; contracts. The flight map is unchanged.

## File changes summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Presentation/TrackingStationModel.cs` | New | classes, filters, counts, order, row and info texts |
| `sim/Presentation/TrackingStationRules.cs` | New | Fly, Recover, Terminate availability and refusals |
| `sim/Presentation/DemoFreePlaySession.Remove.cs` | New | `RemoveVessel` with crew outcome |
| `sim/Presentation/DemoFreePlaySession.Debris.cs`, `DemoFreePlaySession.cs` | Modify | debris removal calls the generalised remover; the name rule made public |
| `sim/Presentation/HubFacilityRules.cs` | Modify | station click always opens it; notice removed |
| `godot/Scripts/Map/MapView.cs`, `MapMarkers.cs` | Modify | `MapMode.Station`, `Selected` event, ground markers, all vessels' lines, no editor |
| `godot/Scripts/Tracking/TrackingStationView.cs` | New | HUD: list, filter, info, bodies, top bar, confirm |
| `godot/Scripts/Tracking/TrackingStationController.cs` | New | glue: selection, actions, warp, back |
| `godot/Scripts/Tracking/TrackingCheck.cs` | New | harness scenario `tracking` |
| `godot/Scripts/Hub/Boot.Hub.cs`, `godot/Scripts/Boot.cs` | Modify | enter/leave the station, `RunTrackingFrame`, shared hub clock, Fly path |
| `godot/Scripts/Harness.cs`, `godot/README.md` | Modify | register and document `tracking` |
| `tests/Periapsis.Sim.Tests/TrackingStation334Tests.cs`, the hub-click test | New / Modify | hand-value tests |
| `docs/plans/godot/parity-audit.md`, `docs/plans/godot/README.md` | Modify | row 9 and the hub note |

## Implementation order

1. Shared rules and tests: `IsDebris`, `TrackingStationModel`, `TrackingStationRules`, `RemoveVessel`; run the Sim tests; rewrite the hub-click test.
2. `MapView` station mode and `Selected` event; `map` and `manoeuvre` scenarios must pass unchanged.
3. Station HUD and controller; the frame loop and clock in `Boot`; the hub click opens it; Back returns.
4. Fly, Terminate and Recover with the confirm and autosave (after the owner has answered the open questions).
5. Harness scenario `tracking`; pictures; run, fix, rerun.
6. Docs. Full `dotnet test` once, regression scenarios once.

## Verification

Harness scenario `tracking` (`-install -saves -content-settings` temp roots like the other hub scenarios; `-site orbit`). The scenario builds its fixtures: the controlled Kerbal X in orbit around the home body, a stage decoupled into debris, a person on EVA, a landed craft on the home body, one on the moon, a flag. Each check writes numbers into the JSON and a PNG.

- **Open:** the hub click opens the station, the hub camera and picker are disabled; a new game (no vessel) opens it with the empty text, not a notice.
- **List:** row count equals `VesselList()` minus clamps; every row's text equals the model's; for each of the five filters the filtered list and counts equal the model (report the denominators); the selection survives a refresh.
- **Select and focus:** selecting a row sets the map focus index, the camera target is on the vessel (distance reported, limit 1 km at map scale), its orbit line is emphasised; clicking its marker selects the same row.
- **Info and Ap/Pe:** the panel's Ap, Pe and period equal the sim's elements and the map pills (relative error limit 0.1 %, as plan 331); a landed vessel shows altitude and biome and no orbit.
- **Bodies:** each body button focuses it, the camera is never inside it; `[` and `]` cycle in the shared order.
- **Warp:** at 100x and at a rail rate UT advances by rate times wall time within a frame; a vessel's elements are unchanged by warp; a refused rate shows the refusal and keeps the old one; the hub's warp is clean on return.
- **Fly:** `ControlSwitchCount` +1, the primary is the chosen vessel, the flight scene is shown with the others drawn by `OtherVesselNodes`, the session is no longer frozen and stepping it moves that vessel.
- **Terminate:** Cancel changes nothing (counts equal); Confirm removes exactly that vessel, its crew are `Lost`, the list, the map line and the focus update, the autosave holds no such vessel.
- **Recover:** offered only for the landed craft on the home body; the orbiting and the moon ones show the refusal text; Confirm returns crew to `Available`, removes the vessel, saves.
- **Back:** the hub is active, its camera and picker work, the flight still resumes from the pad.
- **Look:** screenshots of the list with each filter, a selected orbit, the confirm, at 1600x900 and 1280x720 (no clipped or overlapping panels; lists scroll at the 300 step).
- **Frame cost:** the `map` perf phase's method on a station with 30 vessels: map update under 3 ms, the list rebuilt only on a change.
- **Tests and regression:** `dotnet test Periapsis.sln` (both `Passed!` lines; `PERIAPSIS_KSP_INSTALL` set in a worktree); harness `hub`, `map`, `manoeuvre`, `vessels`, `camera`, `docking` exit 0.

## Risks and open questions

1. **Primary removal.** Terminating or recovering the controlled vessel (index 0) leaves a session with no primary (a state the hub already tolerates for a new game) or needs another vessel promoted with its state restored as `SwitchControlTo` does. The first is easier and enough, since the next Fly picks one up. It needs a careful read of `ApplyLoadedVesselState`, `_flight`, `_unpacked` and the saved flight record, and a test that such a session saves and loads.
2. **Vessels inside the physics bubble** live in `_unpacked`, ahead of their world record. Entering the station should commit them (`CommitFlightToWorld`, as `SwitchControlTo` does); check the map sampler reads records only.
3. **Warp rules.** `ClampWarpRate` is about the controlled vessel (the hub says a craft in flight cannot be warped). A controlled vessel flying in the atmosphere cannot be rails-warped, so the rate stays refused in the station too; the cheapest choice, kept unless the owner objects.
4. **Rails vessels reaching the ground during warp** go through the existing debris destruction (`DestroyRailsDebrisBelowSurface`): rows can vanish during a frame; the list must tolerate it and the selection fall back.
5. **Indices shift** on every removal and on `SwitchControlTo` (`MoveToFront`); the HUD holds the selection by a stable key (name plus index signature, as `OtherVesselNodes` does), not a raw index.
6. **Map assumptions about a primary** (`MapView.Enter`, the sampler origin, `UpdateOverlay`, the focus name) may read `PrimaryVesselIndex` in more places; audit them. `map` and `manoeuvre` guard the flight mode.
7. **Input.** Escape in the hub opens settings; the station must claim it first (close the confirm, then back). `M` and the part picker stay disabled as in the hub (`EnterHub`).
8. **Hub clock state.** `_hubSkipTargetUt` and the refused-rate label must be cleared on entering and leaving the station.
9. **Original behaviour not fully known**, decisions marked [H] above.

Questions for the owner, before step 4 (answered 2026-10-17, see "Decisions"): (a) Recover on any body, or the home body only? (b) May flags be terminated? (c) Terminate on the controlled vessel allowed (assumed yes)? (d) A terminated vessel's crew `Lost` for good, or `Missing` with a return delay as in the original?

## Outcome (2026-10-17)

**What works.** A click on the building in the hub (a real mouse click in the harness) opens the tracking station, also with nothing in flight (the empty list reads "No vessels in flight"; the old notice and `HubFacilityRules.TrackingStationEmptyNotice` are gone). The scene is the map in station mode with the session frozen and the hub's own clock: the same warp bar, rates and refusals, the universal time as a date ("Year 1, Day 1, 03:15:05"). Left, the vessel list with the All / Craft / Debris / Crew / Flags filter and counts; right, the selected vessel's numbers and Fly, Recover, Terminate (a refused button is disabled and says why, in its tooltip and in a line under the buttons); bottom, a button per body (a planet, then its moons) and the warp bar; Back is the Space Centre button or Escape. Terminate and Recover ask first (`ConfirmDialog`, Escape cancels), remove through `DemoFreePlaySession.RemoveVessel`, say what happened, and autosave. Fly switches control and goes to the flight scene, redrawn for the new primary.

**Shared rules** (`sim/Presentation`, 30 tests in `TrackingStation334Tests`): `TrackingStationModel` (classes, filters, counts, order, row and info texts, keys, signature, the date, the confirm texts), `TrackingStationRules` (Fly, Recover, Terminate), `DemoFreePlaySession.Remove.cs` (`RemoveVessel`, `TrackingInfoFor`, `TryVesselInertialPosition`, `IsVesselOnGround`; the debris remover now calls the same `RemoveVesselCore`, and `IsDebrisName` is public so model and session cannot differ), `OrbitLines` (`AllVessels`, `LandedVessels`, `DetailVessel`, `OtherVesselSamples`; markers carry their vessel index), the crew clock above. `dotnet test Periapsis.sln`: Data 1,078 passed, Sim 3,018 passed (install-backed tests ran: `PERIAPSIS_KSP_INSTALL` set).

**Godot** (`Scripts/Tracking/`, `Scripts/Map/MapView.Station.cs`): `TrackingStationView` (UiKit/UiTheme only), `TrackingStationController` (selection by stable key, never an index; list rebuilt only when the signature or filter changes; info read at 4 Hz), `Boot.Tracking.cs` (enter, leave, Fly, `RunTrackingFrame`, sharing `StepHubClock`), `TrackingCheck` (the `tracking` scenario). `MapView` gets `StationMode` and a `Selected` event; flight mode is the default, so every other flight check sees the map as before.

**Harness `tracking`** (boot-flow scenario, temp saves/content/game settings, 1600x900 and 1280x720, both `passed: true`, `harness-tracking.json` and the pictures `tracking-*-<size>.png`): the fixtures are the controlled Orbiter on an eccentric inclined path (Ap 390.0 km, Pe 210.0 km, 47m 34s), the pad craft, debris, a person on EVA, a craft landed on the moon, a flag, a low flyer and a neighbour of the debris.
- Open: a mouse click opens it, the hub overlay, picker and camera are off, the session stays frozen, the first row is selected; with no vessel the empty text and no notice. Back: the hub's overlay, picker and camera work, warp is 1x, the map is hidden; a pad click then resumes the flight.
- List: 8 rows drawn = 8 in `VesselList()` (no clamp); every row's title, subtitle, class pill and controlled pill equal the model, in the model's order; filters All 8 / Craft 5 / Debris 1 / Crew 1 / Flags 1 each drawn equal to the model (denominator 8); the selection survives a forced refresh.
- Select and focus: a row press sets the map's focus index to that vessel (camera target 0.0 m from it, limit 1 km); its line is the emphasised one and another vessel's is 0.60 of its width; a real click on another vessel's dot (167 px from the nearest other dot) selects the same row.
- Info: Ap, Pe and period equal the sim's elements (relative error 3e-16, 0, 0; limit 0.1 %) and the map sampler's pill labels ("Ap 390.0 km", "Pe 210.0 km"; the on-screen pill is checked when its point is in view); a landed vessel shows altitude, no orbit line, a dot and no Ap/Pe pills; no manoeuvre markers. Every row's three buttons are enabled exactly as the shared rules say; Recover is offered only for the pad craft.
- Bodies: 17 buttons, each focuses its body and the camera is never inside it; `]` / `[` walk the bodies then the rows in the shared order (8 steps, 0 off; from the last body `]` reaches the first row and `[` comes back).
- Warp: 100x for 60 frames advanced UT by 98.5429 s against 98.5429 s expected (3e-13), 1000x 983.4447 against 983.4447; the Orbiter's elements are unchanged; a refused rate (the low flyer in the air, 10x) shows "10x refused" and the rate falls to 1x, as the hub's own bar does.
- Terminate: Cancel changes nothing (counts equal, crew still outside); Confirm removes exactly the person, the crew member is `Missing` with the return time UT + 43,200 s, the list, focus and map update, `persistent.sfs` is rewritten without the vessel and with `inactiveTimeEnd`; a flag and the controlled Orbiter are terminated (control moves to the next vessel, one switch); the message says what happened.
- Recover: the pad craft is removed, its three crew are `Available` again, the autosave is written.
- Fly: one control switch, the primary is the chosen vessel, the flight scene is shown, the session is unfrozen and the nearby vessel is drawn by `OtherVesselNodes`.
- Escape with a confirm open closes it and stays; the next Escape goes back.
- Frame cost with 30 vessels: map update mean 0.85 ms (max 1.39 ms; 0.93 / 1.55 ms at 1280x720), list rebuilds in the 121-frame window: 0. One wheel notch scrolls the list 300 px. No panel is clipped or overlaps another at either size (`layout` in the JSON).

**Decisions made while building.** (1) The controlled vessel's termination hands control on rather than leaving no primary when another vessel can be controlled (risk 1 resolved by reusing `SwitchControlTo`). (2) The first measurement of the map update with 30 vessels was 8.8 ms (5 ms in the ribbons, 3 ms in the sampler: 30 lines of 2,048 points rebuilt every frame). Two changes brought it to 0.85 ms: vessels other than the selected one are sampled at 256 points (`MapView.StationOtherVesselSamples` [H]; the selected one keeps 2,048), and `OrbitLineNodes` does not rebuild a ribbon whose camera, size, width and first, middle and last points are bit-identical to the last build (a still camera and vessels on rails). The flight map takes the second change too and stays correct (its lines move every frame while the focus moves). (3) The hub switches the map's input off for its own use; the station switches it on again, which the first run of the scenario found (a click on a dot did nothing). (4) A refused warp rate falls to 1x (the hub's rule), not "keeps the old one" as the plan said. (5) The station takes Escape before the hub's pause menu does (plan 332): a confirm first, then back.

**Not done / limits.** No funds, science or reputation payout on Recover (none exist). Rails vessels that reach the ground during warp are removed by the existing debris rule, and the list drops their rows within 0.25 s and moves the selection to the first row (not exercised by the scenario). The respawn delay is our choice [H]. Vessels inside the physics bubble are read from their world records (the session writes them every step), so nothing needs committing on entry.

**Regression scenarios** (after rebasing on main with plans 332 and 333, `--resolution 1600x900`): `hub`, `map`, `manoeuvre`, `docking`, `camera` exit 0 (`hub` JSON `passed: true`). `vessels` exits 1 on one check, `vesselsTool`: it requires the key hint to contain " P " and the hint now reads "[ and ] focus a vessel, Home takes control of the focused one"; every other value of that step (header, rows, info lines, switch buttons) is as the check expects. The station does not touch the Vessels panel or its hint, so this looks like a stale expectation from main (not verified on a clean main).
