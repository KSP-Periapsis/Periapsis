# Plan 1722: map view frame cost (flight bodies posed behind the map)

**Status:** implemented on branch `1722-map-view-flight-bodies` (Godot head only).
**Source:** known-bugs entry "About 40 fps in the map view on a suborbital flight with the mods installed" (branch `experimental-native-modssupport`, owner report 2026-11-14).

## Problem

The owner saw about 40 fps in the map view on a 100 km suborbital flight with the mod set installed. Measured with
`-harness physics-rate -rate-script launch -rate-map 1` (Kerbal X, full throttle, map open from the start, uncapped,
vsync off, `PERIAPSIS_FRAME_PROF=1`), the mod set is not the cause: the stock install and the mod set give the same
scope costs within the noise of a loaded machine. The costs are ours and run on `main` too.

The largest per-frame CPU costs in the map view (process time per frame, ms, from the runs in the task doc):

- `pose-nodes` (60 to 80 % of the frame's process time): `pn.map` (the map's own update, `map.sample` the largest part),
  `pn.bodies` (the flight scene's bodies, posed every frame while the map covers them), `vessel-update` (already
  throttled to 5 Hz behind the map by plan 1487).
- `pn.bodies` alone was 1.0 to 1.2 ms a frame on `main` (about 18 % of the process time).

## Fix

The flight scene's bodies are not drawn while the map is open (they are on layer 1; the map draws on layer 2 with its
own camera), so `BodyNodes.Update` runs at the same five-a-second cadence as the vessel's parts while the map is
open (`Boot.UpdateFlightBodies`, `MapVesselPoseIntervalMsec`), and every frame from the close. The map still reads
its materials and asks for relief through the body nodes, so those are served at that cadence too.

Measured: `pn.bodies` fell from 1.0 to 1.2 ms to 0.06 ms a frame; `pose-nodes` from 4.4 to 4.7 ms to 2.0 ms (the same
run conditions are noisy; see the task doc).

## Not done here (remaining cost, measured)

`map.sample` (the map's orbit sampling, `OrbitLines.Sample`) is 0.85 to 2.0 ms a frame, the largest remaining
map-view scope. A cache already serves a coasting path; the per-frame cost comes from the path bookkeeping that is
not cached. Left open; the known-bugs entry is rewritten with the numbers.

## Acceptance

- `dotnet build godot/Periapsis.Godot.csproj`: 0 warnings.
- Quick tier of `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: see the hand-back.
- `-harness map -site orbit` (the map's own checks, including the flight camera after the close): exit 0, no failures.
- `-harness physics-rate -rate-script launch -rate-map 1`: passed.
