# Plan 1562: manoeuvre nodes on later patches, and a plan on a star orbit that costs nothing

**Branch:** `1562-nodes-on-later-patches`. Task doc: `1562-nodes-on-later-patches-task.md`.
**Fixes:** the known-bugs entries "No node and no periapsis alarm on a planned path after an escape to the star's orbit" and "A manoeuvre node placed on the path inside another sphere of influence lands in the current one, off the path" (both deleted from `known-bugs.md`; a new entry for the one cost that is left).

## Problem (measured)

Owner reports 2026-11-07: (a) a node on a star orbit drops the game to 1 to 2 fps; (b) a node on the path after an escape to the star is refused, and a periapsis alarm for the star orbit says "no periapsis ahead"; (c) a node on the encounter segment inside the minor moon's sphere (map focused on the moon, vessel still orbiting the home body) lands in the current sphere, off the path.

One cause under all three: the chain of a plan (`ManoeuvrePlan.ComputeChainedStates` through `RailsPropagator.ApplyManoeuvreCore`) carried the vessel to a node with `RailsPropagator.Propagate`, which steps 60 s at a time with the body places **frozen at the present** (the fixed map).

- **Cost (a).** A quarter of a 1.6e10 m star orbit is half a million steps: `GetChainedStates` 300 ms, and the first rebuild of the map's planned path 1620 ms (the same fold ran again for the burn frames and the segments). Every caller asks again: `ManoeuvreNodeOrbitPeriod` (the node panel, **every frame**: 54 to 270 ms a call), `LandingAids` (a recompute every 0.4 s: 441 ms), the target approach search, the burn start. The map's own ghost path is cached, so "the planned path was cached" holds, but these were not.
- **Frame (c, b).** A node at a time after a sphere change was carried through the change in the present's frozen frame: the moon is not where the path meets it (it moves 1.2e7 m in the time), so the walk never entered the moon's sphere, the state stayed about the home body, and the node's dot and planned orbit were drawn on the home conic at that time, a moon's travel off the encounter line. An escape to the star was carried through with the home body's present place and speed, so the star orbit after it was another orbit than the sampled patch.
- **Refusal (b).** `TryAddManoeuvreNodeAtUt` on a vessel already on a hyperbola refused a time after the path leaves its sphere ("Node UT is after the path leaves this sphere of influence").
- **Alarm.** `PredictedApsisUt` looked at the vessel's own conic only: an open orbit past its periapsis, or a path that leaves the sphere before the apsis, gave "no periapsis ahead".

## Change

- `sim/Vessel/PatchedPropagation.cs` (new): `Propagate` walks a vessel along its patched conics from one sphere change to the next, the bodies where their ephemerides put them at the change, re-elementised about the new body there. The next change is found by a sphere trace (the craft can close on a sphere's edge at no more than its periapsis speed plus 1.5 times the sphere's own speed: the next look is that far on, 1 s minimum), then bisected to 1 ms. `RailsPropagator.ApplyManoeuvreCore` (preview and execute) uses it and applies the burn with the bodies' places at the node's time.
- `ManoeuvrePlan`: the node's burn basis is taken about the body the node is in (`BasisAtBurn`, through the changes after the preceding node's state), with the bodies' places passed by `OrbitLines`.
- `DemoFreePlaySession.TryAddManoeuvreNodeAtUt`: a time after the sphere's edge on a hyperbola is accepted (the walk takes it to the next patch).
- `OrbitLines`: a node on a later patch (a pick path now records its body and whether it is a patch after the first segment) draws its planned orbit, markers and apsides about that body **where the path got to it, the anchor the patch is drawn about** (the moon where it is now when the moon is focused), so the dot is on the line.
- `DemoFreePlaySession.PredictedApsisUt`: the vessel's own apsis when the path stays in the sphere until it (a sphere trace, no path sample); else the first apsis on a later patch (periapsis of an encounter patch, of the star orbit after an escape).

## Tests

`NodesOnLaterPatchesTests`: a node on the moon's encounter patch (phase searched until the path meets the sphere) has its state in the moon's sphere at the patch's place, its dot and planned orbit on the drawn patch with the map focused on the moon and on the home body; a node after an escape is on the star conic the sampled patch gives (1e-4); the walk keeps the conic with no change and a quarter of a star orbit takes under 100 ms (20 node-panel asks under 200 ms); the periapsis alarm follows an open orbit past its periapsis to the star patch and is the orbit's own on a star orbit. `Plan435Tests` expected the refusal after the sphere's edge; it now expects the node.

## Outcome

Measured with the Sim test fixture (six bodies, vessel on a 1.6e10 m orbit, node a quarter orbit ahead), sim built optimised:

| call | before | after |
|---|---|---|
| `ManoeuvrePlan.GetChainedStates` | 300 ms | 0.1 ms |
| first map planned-path rebuild (`OrbitLines.Sample`) | 1620 ms | 41 ms |
| `ManoeuvreNodeOrbitPeriod` (every frame) | 54 to 270 ms | 0.2 to 0.8 ms |
| `LandingAids` recompute (every 0.4 s) | 441 ms | 22 to 28 ms |

Left (known-bugs): the landing aids' own path samples, about 25 ms every 0.4 s on a star orbit.
Not verified: a play session on the owner's save; the harness check below ran on the tour's fixture.
