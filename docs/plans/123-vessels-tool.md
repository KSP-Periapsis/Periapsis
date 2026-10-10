# 123-vessels-tool.md — A vessel list on the flight tool rail

**Status:** DONE (2026-10-10). A "ves" tool on the flight rail lists every vessel with switch and target buttons.
**Branch:** `123-vessels-tool`
**Follows:** plan 122 (control can move to any vessel, at any range).

## Goal

From flight, the player opens a "Vessels" tool on the tool rail. It shows every vessel of the flight with:
- its name and kind;
- the body it is at, and whether it is landed, in flight or in orbit;
- its distance.

It can switch control to any vessel, or set one as the target, with one click. Flags and released clamps are listed
but cannot be switched to.

## Problem

Plan 122 made switching work at any range. The only way to pick a far vessel is to focus it with the camera in map
view and press the take-control key, which is not discoverable. The tool rail (plan 077: Resources, Manoeuvre,
Transfer, Docking, Crew) has no vessel list.

## Solution

1. **Sim.**
   - A read-only list on the session, `VesselList`. Per vessel: index, name, kind, dominant body id and name, a
     situation (Landed / Splashed if known / Flying / SubOrbital / Orbiting / Escaping) and the distance from the
     primary.
   - Whether it can be switched to, with the reason if not, from the same rules `SwitchControlTo` applies.
   - Whether it is the target.

   The situation comes from the vessel record: landed when held or when the primary is landed. Otherwise use the
   orbit: periapsis above the atmosphere (or above the surface when there is none) is Orbiting, eccentricity ≥ 1 is
   Escaping, and anything else is Flying or SubOrbital by altitude [H].
2. **Tool.**
   - `Tools/VesselsTool.cs`, built in the UI kit like `CrewTool` (memory: style lives in `Ui/UiKit` + `UiTheme`;
     scroll step `UiTheme.ScrollStep`).
   - One row per vessel: name (bold for the controlled one), a kind/body/situation line and the distance. Buttons:
     "Switch" (disabled with the reason as tooltip or text when not allowed) and "Target" / "Untarget".
   - Sorted with the controlled vessel first, then by distance.
   - Refreshes at the rail's normal tool refresh rate.
   - Registered after `CrewTool`, with the icon and label conventions of the other tools.
3. **Switch through the host,** the same way the take-control key does it (`Session.SwitchControlTo`, then
   `RetargetCameraOnSwitch`, with a message on failure), so the camera follows. Target through the session's existing
   target setter, as the Docking tool does.

## Verification

- Sim tests for `VesselList`:
  - a landed primary, an orbiting second vessel and a flag: situations, switchability, distance, and target marking.
- Live (harness `DescribeDockedTool` / `ClickDockedButton`):
  - open the tool with a pad rocket and a probe in orbit (`SpawnVesselInOrbit`); the rows show both;
  - click Switch on the probe: control moves, the camera follows and the list re-sorts;
  - click Target; switch back.
  - Capture the tool for a visual check against the other tools' look.

## Outcome

- Sim (`DemoFreePlaySession.VesselList.cs`):
  - `VesselList()` returns `VesselListEntry` rows: index, name, kind, body id and name, situation, distance (null at
    another body), controlled, target, switch allowed with its reason, can target.
  - `SwitchRefusal`, shared with `SwitchControlTo`.
  - `SetTarget(int)`.
  - Situations: Landed / Escaping / Orbiting (periapsis above the atmosphere) / Flying / SubOrbital [H]. Splashed is
    not distinguished.
- **Found live and fixed.** Targeting a vessel and then switching to it left the new primary targeting itself.
  `RemapVesselIndices` now clears a target that becomes the primary (test added).
- Tool (`Tools/VesselsTool.cs`, id `vessels`, rail label "ves"):
  - rows show name, info (wrapping) and reason, with Switch/Target buttons on their own row; controlled vessel first,
    then by distance;
  - the Switch button goes through `DemoFreePlayHost.SwitchControlFromTool`, the same path as the take-control key.
  - **Found live and fixed:** the first layout put the buttons beside the texts, truncating names to "Ke…".
- `dotnet test`: Data 711, Sim 1957.
- **Live** (Kerbal X on the pad, a probe in a 200 km orbit, a probe around body 6):
  - the tool lists "landed controlled", "orbiting 1386.0 km" and "orbiting other body";
  - Target on the probe sets it; Switch on it moves control, re-sorts the list and leaves no target;
  - capture `unity/Temp/captures/capture-123-tool3.png`.
