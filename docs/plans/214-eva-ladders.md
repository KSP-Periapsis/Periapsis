# 214-eva-ladders.md — A person outside can grab a ladder, climb it and let go

**Status:** DONE (2026-10-13). Grab, climb, transfer, ride along, board and release on 36 stock ladder objects; telescopic ladders extend from the part window. M1-M4 written and unit-tested; the live check is the owner's.
**Branch:** `214-eva-ladders`
**From backlog:** `crew-and-eva-part-two` (the "no ladders or grabbing" item; the stub's other items stay in the
backlog).

## Goal

A person outside near a vessel's ladder can grab it (key F), climb up and down it (W/S), move on to the next ladder
when two touch, ride along while the vessel moves, board from it, and let go (F again, or jump) with the vessel's
velocity. Telescoping ladders work only when extended.

## Problem

Plan 071 left people outside unable to hold on to anything: they can stand on terrain and the pad, fly with the pack and
board within 2 m, but cannot climb a lander's ladder or stay with a moving vessel.

## M1 — census (decides the rules)

Corpus-gated test `LadderCensus214Tests`: every object tagged `Ladder` in part models, its part, collider chunk and transform; which
parts carry `RetractableLadder`; how many ladder parts each stock craft has. Spec: `docs/28-ladders.md` (the number 27 was already taken by
`27-compiled-shaders.md` in the working tree) and a correction to `docs/02` §5.1.

**Result (2026-10-13), full numbers in `docs/28-ladders.md` §1-§6.** 36 `Ladder` objects in 24 of 702 models (the `docs/02` table said 57; an
independent byte scan agrees with 36). Every one carries exactly one small primitive collider chunk (tags 26 sphere x1, 27 capsule x21, 28 box
x14), no mesh or render geometry, layer 21. 26 of 516 parts, 2 with `RetractableLadder`, 42 of 59 stock craft have a ladder part. The census does
not contradict the plan's design; it changes four default rules (below).

## Rules (as the census leaves them)

- **Ladder geometry.** Each `Ladder` object's collider chunk becomes an oriented box in the part body frame: box as is; capsule its bounding box;
  sphere a cube of its radius (one grab point). There are no mesh colliders. **The climb axis is the object's local Y** (capsule direction Y on 21 of
  21; box Y longest on 12 of 14, tied on 1; a longest-side rule would turn 2 of 36 wrong), not the longest side. The node's scale is applied.
- **Mirror.** The box is placed in the vessel's *drawn* body frame (X mirrored, `docs/23` §1.2; `CraftAssembly.AssemblyOffsetToDrawnBody`), so the
  person stands where the ladder is drawn.
- **Grab.** Allowed when the person's centre is within 1.0 m of a usable ladder box of any craft and the speed relative to the held point (vessel
  velocity plus spin times lever arm) is under the boarding limit (2.5 m/s) [H]. The person takes the nearest axis point and the side they are on.
- **Held.** Not a simulated body: each step the person's pose is the host's pose at the end of the step times the held point, out from the held side
  by half the box width plus the person's radius plus 0.05 m [H]. Up is the axis direction that points away from the ground, facing is into the
  ladder. The vessel's mass is not changed [H]. The host is found by name and part id every step, never by index.
- **Climb.** W/S move along the axis at 0.6 m/s [H], W toward the end that is up, clamped to the box ends; at an end, if another usable ladder end of
  that vessel lies within **0.33 m** [H] (the corpus has joined pairs at 0.133 and 0.303 and no other pair under 0.357), the hold moves to it.
- **Release.** F or any step with the jetpack-up input: free EVA with the velocity of the held point. Jump: there is no jump impulse in the EVA
  rules, so the jetpack-up input while holding releases with 1.0 m/s away from the ladder [H]. Control switching releases too.
- **Board.** The existing boarding rule applies from the held position, unchanged.
- **Telescoping.** A part with `RetractableLadder` carries a `DeployState` like drills and bays: Extend / Retract ladder in the part window, 5 s
  transition [H], launches from the craft's saved `StateName` (else retracted), clip `Retract` played backwards (clip time 0 is extended `[P]`). Its
  box (the module's `ladderColliderName` object) is grabbable only when fully extended; retracting under a held person lets them go.
- **Save.** Held state (host vessel name, part id, ladder index, axis position, side) is one `PERIAPSIS_EVA_HOLD` value on the person's vessel.

## Implementation (one commit per milestone)

1. M1 census + spec.
2. Data: the model reader keeps tag 24's string and the collider chunks; `LadderData` turns them into boxes per part; the telescopic clip spec.
3. Sim: `EvaLadder` (pure rules), the held state on the world record and its save, `DemoFreePlaySession.Ladder.cs` (grab, climb, transfer,
   release, step), launch and part actions for telescopic ladders.
4. Unity: key `crew.grab_ladder` (F), W/S and jetpack-up while held, part window action; harness `ExtendLadders`, `EvaNearLadder`, `EvaGrab`,
   `EvaClimb`, `EvaRelease`, `EvaReport`.

## Verification

- Unit: grab distance and speed limits, climb clamp and transfer, release velocity equals the vessel's point velocity
  (independent: vessel velocity plus omega x r), retracted ladder refuses, save round trip.
- Live: a stock lander with a ladder on the ground; go EVA, walk to the ladder, grab, climb to the top, board; and a
  second run: grab, then lift the vessel slightly (or let it slide) and confirm the person rides along; release.
- Regression: two `Passed!` lines.

## Outcome

- Census (`docs/28`): 36 `Ladder` objects in 24 models (not 57; `docs/02` corrected in place), each with one primitive
  collider (capsule 21, box 14, sphere 1); 26 of 516 parts, 2 with `RetractableLadder`; 42 of 59 stock craft.
- Suite: Data 789, Sim 2285 (32 `EvaLadder214Tests`).
- Live, `Crater Crawler` on the runway: `ExtendLadders` extended all 4 telescopic ladders; EVA, `EvaNearLadder`,
  `EvaGrab` held the cabin ladder at -0.25; climbing up clamped at the end (+0.65, radial height +0.90 m) and down to
  -0.65; velocity relative to the held point 0.000 m/s while the host moves at 174.6 m/s (body spin). Release and
  board from a hold both returned ok. Not checked by eye: the person's drawn pose on the ladder, the F/W/S keys.
- Decided: climb axis is the object's local Y (capsule direction Y 21/21); transfer gap 0.33 m; no jump exists, so the
  up input releases with 1 m/s away from the ladder; switching control releases; telescopic transition 5 s [H].
- Not done: editor launch setting for ladders; A/B drag following ladder state.
- Process note: the delegate listed the parent folder once by mistake (nothing read); the `docs/27` number was taken
  by the researcher's uncommitted shader spec, so ladders are `docs/28`.
