# 122-switch-to-distant-vessels.md — Take control of a vessel anywhere

**Status:** DONE (2026-10-10). Control moves to any craft or person outside, at any range and around any body; the
vessel left behind is held if landed, otherwise on rails beyond the pack range.
**Branch:** `122-switch-to-distant-vessels`
**Narrows:** backlog `crew-and-eva-part-two.md` ("control can only move to vessels inside the physics bubble").

## Goal

The player can take control of any of their vessels (a craft, or a person outside), wherever it is:
- in orbit on the far side of the planet;
- landed elsewhere;
- around another body.

The vessel left behind keeps going: landed, it stays where it stands; in flight beyond the bubble, it is on rails.

## Problem

`DemoFreePlaySession.SwitchControlTo` (plan 071 §13) refuses any vessel farther than `SwitchRangeMetres` (200 m, the
orbit unpack range): "too far: only vessels inside the physics bubble".

The rest of the method already handles an incoming vessel that is on rails (`TryPositionPhysics` from its record).
The outgoing vessel is always put into the bubble (`_unpacked`) when not landed, even if it will be hundreds of
kilometres away from the new primary.

The UI path exists: focus a vessel with the camera, then press the take-control key. The map view can focus any
vessel.

## Solution

1. **No range limit.** Remove the distance check. Flags and released clamps stay refused.
2. **Outgoing vessel.**
   - Landed: held where it stands (as now), including on another body.
   - In flight within the orbit pack range (`VesselActivationRanges.OrbitPackMetres`) of the new primary: stays in
     the bubble (as now).
   - Otherwise: written to rails from its physics state (`ToRails`), so it keeps its orbit.
3. **Incoming vessel.**
   - Unpacked: as now.
   - On rails: from its record (as now). Check its dominant body becomes the flight's body: atmosphere, gravity,
     elevation sampler and SOI handling must follow the new primary, not the old one's body. If anything is keyed to
     the launch body (`PadBodyId` and similar), say so and handle it: landed-on-another-body and orbit-of-another-body
     must both work.
   - Landed (held): released from the hold and placed on the ground of its body (as now).
4. **Camera and HUD.** The host already retargets the camera on a switch. A switch across bodies must move the camera
   and the terrain to the new body. If something in `unity/` assumes the launch body, fix it there.

## Verification

- Sim tests:
  - switch to a craft in orbit 500 km away: control moves; the old one is on rails with its orbit unchanged;
  - switch to a craft landed 50 km away: it is landed and held, then controlled;
  - switch to a craft orbiting another body: the flight's body is that body, gravity matches, and stepping keeps the
    orbit;
  - switch back and forth: both orbits are unchanged to within integration error;
  - a flag is still refused.
- Live: launch a craft, spawn a second vessel in orbit (harness), and switch with the take-control key from map
  focus. Then switch to a vessel around another body, if the harness can spawn one.

## Outcome

- `SwitchControlTo` has no range limit; flags and clamps are still refused.
  - Outgoing: landed is held. In flight it stays in the bubble only when on the same body and within 350 m;
    otherwise it goes on rails.
  - Incoming from rails is converted on its own dominant body. That was a bug: it used the old primary's body, so
    across bodies the craft kept the old body's gravity.
  - `MaintainNearbyPhysics` keeps vessels around another body on rails.
  - Camera retarget key: a switch between two copies of one craft did not retarget, because the key was kind plus
    first part id. It now includes `ControlSwitchCount`.
- **Found live and fixed.** A held vessel's attitude was stored inertially while its position stayed fixed on the
  turning body. Switching back after ~50 s, Kerbal X came back tilted 1.1°, and its 90° climb fell to 56.6° by 8 s
  (baseline 89.1°). Held attitudes are now kept body-fixed (`_heldAttitudeBodyFixed`) and re-expressed on switch-in.
  The map lives in memory only: a save while a vessel is held does not keep it. `SwitchBack122Tests` compares against
  a never-switched twin for 2 s and 60 s away (it failed without the fix: 1.0000° against 0.0000°).
- `dotnet test`: Data 711, Sim 1951.
- **Live** (harness `SpawnVesselInOrbit`, `SwitchTo`):
  - Kerbal X on the pad, then switch to a probe in a 200 km orbit 1,390 km away: the HUD shows the probe (Ap = Pe
    = 200 km), and Kerbal X stays held on the pad.
  - Switch to a probe in a 30 km orbit around body 6: contact radius = that body's surface (~202.7 km); the orbit
    radius was 230,000.000 m after 45 s.
  - Switch back to Kerbal X: landed, resting on the pad deck. Stage and `ClimbReport(8, 90)` after 60 s away: pitch
    90.0 / 90.0 / 89.9 / 89.8 / 89.1° at 0–8 s, identical to the no-switch baseline.
- **Not checked live:** the map-view focus and take-control key path by hand (the harness calls the same session
  method); terrain detail on the other body's surface (the craft was in orbit).
