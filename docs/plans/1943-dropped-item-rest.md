# 1943: a dropped KIS item rests on the pad deck, measured for 10 s

**Status:** done for the sim and the harness measurement; the close-up picture does not show the wrench (see Findings). Branch `1943-dropped-item-rest` (from `origin/experimental-native-modssupport`), committed, not pushed.

## Problem

Plan 1942 spawned the dropped item as a free one-part vessel at KIS's offset, but where it ended up was not measured. This plan measures its height and place for 10 s after the drop and fixes what the measurement shows.

## What was wrong (measured, run 1)

| finding | evidence |
|---|---|
| The item started from the craft's *World record*, not the craft's state. A pad craft's rails record is stale; the item started at 2,426 m/s and left the scene. | Unit test (first form), and the `World.AddDroppedPart` source state. |
| A radial state (zero angular momentum) or a near-radial bound state cannot be stored as orbital elements. | `ElementsFromState` throws `Angular momentum is zero` / `Bound state with e ≥ 1−ε`. |
| The rest radius at spawn used the drawn ground only, not the pad deck that debris rests on. | The pad deck sits 5.85 m above the drawn ground at the pad (run 2). |
| The item's rotation was not transferred (the item started with the craft's attitude). | Plan 1942's Findings; this plan adds the turn. |

## Fix

- `World.AddDroppedPart(..., rotationInSourcePart, restRadiusAt, sourceState)`: the item's turn is the stand-in's rotation relative to the container, composed with the anchor part's pose and taken into the body frame by the assembly basis (a conjugation). The source state is the caller's (the live physics state of a primary), not the stale rails record. An item is never made below its rest radius. A state that cannot be stored as elements keeps the source's orbit on rails; the item's live state is held in `LastDroppedItemState`.
- `DemoFreePlaySession.SpawnDroppedPart(..., rotationInSourcePart)`: the rest radius is `SurfaceRadiusUnder` (the pad deck in its footprint, else the drawn ground) plus the item's own clearance, the same rest a debris piece comes to. The bubble is seeded with the item's state (`_unpacked`), so it falls from where it was made.
- `DemoFreePlaySession.VesselAboveGround(index)`: height above the drawn ground, speed, lat/lon, whether the bubble holds it. Used by the harness and the tests; reads only.
- `DemoFreePlaySession.PadDeckAboveGroundMetres()`: harness readout.
- `KisFlightDroppedRotation(partId)` (modhost): the dropped part's rotation relative to its container, as a quaternion.

## Measurement (harness, run 2, the final run)

Scenario: `editor-part-mods -mods-part-sweep 1 -mods-part-list KIS_Container2 -mods-kis-items KIS_wrench,KIS_electricScrewdriver,KIS_guide -mods-kis-drop 0 -sun-elevation 70`; `-mods` and `PERIAPSIS_MODHOST_NATIVE_MODS` both the 1891 list plus `KIS` (55 names + KIS); `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_HARNESS_STALL_S=600`, `--max-fps 30 --audio-driver Dummy`, install `KSP-modtest` (read only), fresh `-saves` and `-content-settings` per run.

| t after spawn | above drawn ground | speed | state |
|---|---|---|---|
| 0.0 s | 6.681 m | 175.0 m/s (the pad's turn with the ground) | unpacked |
| 0.5 s | 5.867 m | 0 | landed |
| 0.5–10.0 s | 5.867 m (unchanged) | 0 | landed |

Pad deck above the drawn ground: 5.850 m. So the item came to rest 17 mm above the pad deck (its own clearance), on the deck, not under it. It fell 0.8 m in 0.5 s and then stayed.

Run 1 (before the fix, same scenario): the item spawned at 6.913 m and was also landed at 5.867 m, but the rest used the drawn ground and the stale-state path; its first read was at a state the fix changed. Run 1's final JSON is in `C:\tmp\p1943-runs\run1`, deleted before the hand-back.

Turn: the stand-in rotation relative to the container is `(0, 0.707, 0, 0.707)`, a 90-degree turn about Y, handed to the sim as the item's turn.

## Findings

- **Rests on the pad deck, not under it** (measured): 5.867 m above the drawn ground against a deck at 5.850 m.
- **The close-up does not show the wrench.** `p1943-wrench.png` (run 2, sun at 70 degrees, HUD hidden) is dark and shows the pad's grate from below. The camera framed the item at (1.48, 0.05, 0.91) but the wrench is not identifiable in the picture. This was not fixed: the camera framing needs a second look (a closer, lower target and a lit view) and was not done in this plan.
- **Digest count.** The harness's digest total after the drop read 3 in run 2 (0 in run 1). The KIS drop and pick-back both report 0 exceptions; the digest lines are other mods' warnings (ReStock install location, the `Scale_Redist` stand-in). Not chased.
- **Test catalogue parts are large.** The test craft's `demo.probeCore` has no extents, so its clearance is a sphere of several metres; the rest test allows up to 7 m for that reason.
- **Rotation is not verified by eye.** The turn is composed by reasoning about the frames (stand-in Unity quaternion to assembly to body), not checked against a picture.

## Checks

- Unit tests `tests/Periapsis.Sim.Tests/DroppedItemTests.cs` (4): the item starts at the given point with the source velocity (30 m apart from a point item, speed equal to the craft's); it falls under gravity (0.5 s fall within 20 % of free fall, held in the bubble); it comes to rest on the flat ground and is landed; an item that starts inside the ground is lifted to its rest radius. All 4 pass.
- `dotnet build godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors. `modhost/Periapsis.ModHost.csproj`: 0 warnings.
- Quick tier: see the hand-back.
