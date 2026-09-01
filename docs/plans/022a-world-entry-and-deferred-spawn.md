# 022a-world-entry-and-deferred-spawn.md — World Entry Intent and Deferred Vessel Spawn

**Status: implemented.** `WorldState`, consume-once `EditorLaunchHandoff` intent, deferred spawn,
hub mode (`HubMode` on `SolarSystemCamera`, `HubCameraOrbit`, KSC anchor).
**Created:** 2026-08-30
**Part of:** `docs/plans/022-scene-flow-and-interaction.md` (read it first — architecture and shared decisions live there)
**Depends on:** 011 (launch pad liftoff), 018c (editor launch)

## Goal

Make it possible for the world scene to come up **without a vessel**, and for whoever loads it to say
which mode it should come up in. Nothing about the game changes visibly in this part: it is the
foundation the other four stand on, and its whole job is to land without breaking flight.

## Problem

`DemoFreePlayHost.Start()` builds a session and spawns a vessel unconditionally. There is no state
anywhere describing which mode the player is in or which craft they have selected, and
`EditorLaunchHandoff` carries exactly one value — a craft path — in exactly one direction,
editor → flight. A space center has nowhere to plug into any of that.

## Solution

**`WorldState`** — static, process-lifetime, matching the existing handoff's lifetime model rather
than introducing a `MonoBehaviour` singleton or `DontDestroyOnLoad`. It holds the current mode
(`SpaceCenter` / `Flight`), the selected craft path, and the launch site (`Pad`, with `Runway`
reserved for a later plan).

**The handoff becomes an intent.** `EditorLaunchHandoff` keeps its name, its static shape and its
consume-once-and-clear semantics; the payload widens from a bare craft path to a target mode plus an
optional craft path. `RequestLaunch(path)` stays as the Flight case so the existing editor button is
untouched; a second request method covers SpaceCenter entry. The class's XML doc says
editor → flight, and stops being true here — update it.

**Deferred spawn.** `DemoFreePlayHost.Start()` consumes the intent where it consumes the craft path
today. On a Flight intent (and on no intent at all, which is still the default in this part) nothing
changes. On a SpaceCenter intent it builds the session, body catalogue, renderers and physics config
exactly as normal, and simply does not spawn a vessel — it must not spawn one and hide it, because a
hidden vessel still integrates, still has drag and still shows up in focus cycling.

The host also grows two entry points the later parts call: spawn a craft on the pad and enter Flight,
and tear the vessel down and return to the hub. Both reuse the existing spawn and teardown paths
rather than duplicating them; in this part they are written and left uncalled.

No boot path is switched over in this part. SpaceCenter entry is reachable for testing through an
inspector toggle or debug key on the host, which `022e` replaces with the real boot flow.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `unity/Assets/Periapsis/Scripts/WorldState.cs` | New | Mode, selected craft path, launch site |
| `unity/Assets/Periapsis/Scripts/EditorLaunchHandoff.cs` | Modify | Widen to a consume-once world-entry intent; update the doc comment |
| `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs` | Modify | Consume the intent; skip the spawn for SpaceCenter; add spawn/teardown entry points |

## Implementation Order

1. `WorldState`, standalone. Nothing references it yet.
2. Widen `EditorLaunchHandoff`. Verify the editor→launch path is unchanged before touching the host.
3. Consume the intent in `DemoFreePlayHost.Start()`; branch the spawn.
4. Add the spawn-on-pad and teardown entry points, unreferenced.

## Verification

**Functional**

| Step | Expected |
|------|----------|
| Enter the world scene with a Flight intent | Identical to today: craft on the pad, physics running |
| Enter with no intent at all | Identical to today |
| Enter with a SpaceCenter intent | Session, bodies, renderers and physics all live; **zero vessels**; no null-reference spam |
| Enter with SpaceCenter, then inspect focus cycling | No phantom vessel in the cycle |

**Regression (see umbrella, "unchanged-flight check")**

- Build in the editor → Launch → craft reaches the pad with correct mass, staging and attitude
  dynamics.
- Surface mode (G), time warp, staging and the debug overlay unaffected.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| `Start()` is long and load-bearing; the spawn branch is the highest-risk edit in plan 022 | High | This part changes nothing user-visible, so any regression is unambiguously caused here. Verify before `022b` starts |
| A vessel spawned-and-hidden would still integrate and drag | Medium | Skip the spawn outright; assert zero vessels in the SpaceCenter case |
| Widening the handoff silently changes editor launch | Medium | Keep `RequestLaunch(path)` behaviourally identical; test it before the host edit |
