# Plan 2153: the Near Future blanket arm's loss at launch is gone; the sweep takes it back

**Fixes:** the `known-bugs.md` entry "Near Future blanket arm destroys the part sweep's craft at launch (plan 1727 measured it)" (deleted; a narrower entry about the topple replaces it).

## Problem

The entry said `nfs-panel-deploying-blanket-arm-1` (breakable `ModuleDeployableSolarPanel`; box 12.9 x 14.4 x 13.7 m centred 4.2 m below its origin) destroys the part sweep's craft at launch ("Craft destroyed: Impact at 15.3 m/s", "Command lost"), and named the likely cause: a part whose mesh does not fill its box has the box corners as its hull. The brief asked for a generic hull from mesh points.

## Investigation (re-measured on `origin/main` eb25afa6, which has plans 1721 and 2148)

- **The hull is already the drawn mesh points** (`PartHullPoints`, plan 541; `SupportPointCache` clamps them to the box). Nothing takes the 8 box corners for this part. The mesh really is that big at rest: an install-backed read of the arm's `.mu` gave x -7.64..5.22, y -11.45..2.99, z -6.77..6.96 m at the deploy clip's start (t = 0) and the same at the stored pose, so the stowed pose is the stored pose and the box is the mesh's box (the deployed end reaches x -18 m). A hull from mesh points changes nothing here.
- **Sweep, arm alone** (`editor-part-mods -mods-part-sweep 1 -mods-part-list nfs-panel-deploying-blanket-arm-1`, the standard mod list, the modded install with its `PartDatabase.cfg` and `Physics.cfg`, pad, `PERIAPSIS_QUALITY=0`): `passed: true`, `launchedParts 2`, `partsSwept 1`, no `flightEnd`. The Deploy press extended the panel.
- **Sweep, the 12 defaults plus the arm** (13 parts, the 1709 ring): `passed: true`, 15 parts launched, 13 swept, no `flightEnd`. This matches plan 1727's own verification (it could not reproduce the loss either, and said the entry was in doubt).
- **A powered launch with the arm** (`-harness launch -site pad`, Kerbal 1 with one of its four side panels replaced by the arm and stowed, 30 parts): climbed to 2788 m at 223 m/s in 30 s, 30 of 30 parts at the end.
- **Where the loss still happens: a session with no collision world.** An install-backed test (`DeployableArmPadFlightTests`) builds the sweep's craft (probe core, arm 5 m beside it) through `FlightSessionBootstrap` on the pad. With no space-centre collision world attached the craft sinks from the first seconds, loses the arm at 7.2 s, and the probe is destroyed at 8.1 s ("Impact at 16.7 m/s", the figure the entry gave). The only ground is then the flattened pad disk (10 m) and the terrain; the arm's lowest mesh points overhang the disk. A head always attaches the collision world before play (`Boot.cs`, `AttachFacilityCollision`, once the site is built), and the harness runs have it, which is why they pass. The entry's 15.3 m/s was a session of the first kind. With the world attached (the test's `AttachFacilityCollision`, built on the session's own pad point like the head's `BuildSiteFrame`), the craft is not destroyed.
- **What plan 1721 did** (the cascade meets a breakable deployable at its box, not its bounding sphere) removed the phantom 4.6 m reach that broke the arm at the first touch; with the pad's collider (plan 2148) in the world the rest is stable.

So there is no hull fault to fix and no code change in `sim/` or `data/` is needed: the entry was stale.

## Solution

- No change to the hull, the cascade or the contact.
- `PartSweepDefaults` takes the arm back (plan 1727 had removed it).
- `DeployableArmPadFlightTests` (install-backed, `[ModFact("NearFutureSolar")]`): the sweep's craft on the pad with the collision world attached for 20 s keeps both parts and has no flight end. It fails when the world is not attached (the same craft is destroyed), so it guards both the cascade and the fixture's assumption. `FacilityCollisionWorld263Tests.BuildRealWorld` takes an install root and a pad point so the test builds the world as the head does.
- `known-bugs.md`: the entry is deleted; a narrower open entry records what the run shows now (the craft topples 62 degrees off the vertical in about 7 s because the arm's 11 m reach overhangs the 10 m deck, and lies on the apron; whether the original does the same is not known).
- `sim/Docs/ModCompatibilityNotes.cs` (NearFutureSolar: Works, plan 2153) and the regenerated `docs/43-mod-compatibility.md` (Works 37 to 38, Works with gaps 21 to 20).

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `tests/Periapsis.Sim.Tests/DeployablePadRestTests.cs` | Modify | `DeployableArmPadFlightTests`: the arm craft on the pad with the collision world attached is not lost. |
| `tests/Periapsis.Sim.Tests/FacilityCollisionWorld263Tests.cs` | Modify | `BuildRealWorld` takes an install root and a pad point. |
| `godot/Scripts/Harness/Editor/EditorCheck.ModParts.cs` | Modify | The arm is back in `PartSweepDefaults`. |
| `sim/Docs/ModCompatibilityNotes.cs`, `docs/43-mod-compatibility.md` | Modify | NearFutureSolar row. |
| `docs/plans/known-bugs.md` | Modify | The stale entry deleted, the topple entry added. |
| `docs/plans/2153-blanket-arm-launch.md`, `-task.md` | New | This plan and its task. |

## Verification

- Install-backed: `DeployableArmPadFlightTests` and `DeployablePadRestTests` pass; the arm test failed ("Impact at 16.7 m/s") before the world was attached to the session and passes with it.
- Harness sweeps and launch as listed above (output under the agent's own `C:\tmp\2153-run1`, deleted).
- Quick tier and the Godot build: see the task document.

## Risk / Trade-offs

- A session with no collision world still loses this craft; a head cannot start one, so it is not guarded beyond the test's note.
- The topple is left open: making a craft with an overhanging 14 m part stand is a contact-and-balance question (the original's colliders for this part are not known), and the game-not-simulator rule says to forgive, not to tighten.
