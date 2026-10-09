# 094-docking-pair-and-undock-names.md — The docking pair spawns two targeted craft, and undocking restores names

**Status:** DONE (2026-10-09). "Orbit pair" spawns two port-facing craft with the second targeted; undocking restores
each piece's name; docking no longer gives the host the target's tanks. Deferred: stock craft names are `#autoLOC` keys.
**Branch:** `094-docking-pair-and-undock-names`
**Fixes:** known-bugs "'Orbit pair' spawns one craft and sets no target" and "An undocked piece is named '-debris'".

## Goal

The Docking tool's "orbit pair" button puts two copies of the craft in orbit 40 m apart, closing slowly, with the
second one already targeted, so docking can be practised and tested in one click. After two vessels dock and later
undock, each piece gets its own name back, not `<name>-debris`.

## Problem

1. **Orbit pair.** `DockingTool` ("orbit pair") and `SettingsUI` call `DemoFreePlayHost.SpawnOrbitalDockingPair`,
   whose doc comment promises "two copies of dock.craft … second already targeted". Since plan 034 it calls
   `Session.TrySpawnSingleCraftOrbital` (plan 034 wanted a single circular-orbit craft on F5 for its frame-rate
   check). `DemoFreePlaySession.TrySpawnOrbitalDockingPair` still exists and does the pair, but nothing calls it.
   Live (plan 077 review): after "orbit pair" the Docking tool read "no target".
2. **Undock names.** `PartActions.UndockAtPart` cuts the docked joint through `SplitAtParts`, i.e.
   `World.DecouplerSplit`, which names every split-off piece `<parent name>-debris`. `World.TryDock` keeps only the
   host's name; the target's name is lost at the merge, so nothing could restore it.

## Solution

- **Two spawn entry points, named for what they do.** `DemoFreePlayHost` gets `SpawnOrbitalDockingPair` (calls the
  session's pair spawn, then the same flight-mode/camera bookkeeping) and `SpawnSingleOrbital` (today's body). F5 and
  whatever plan 034 wired to the single craft keep calling the single spawn; the Docking tool's "orbit pair" and the
  settings "orbit pair" entry call the pair. Fix each doc comment so it states what the method does.
- The pair's craft source stays as today (`dock.craft` in the active game's `Ships/VAB`, else the selected craft).
  After the pair spawn, `TargetVesselIndex` is the second vessel (the session already sets it).
- **Docked names `[design]`.** `WorldVessel` gains `DockedNames`: docking-port part id → the name of the vessel that
  port arrived with, sparse. `TryDock` records the host port's and the target port's vessel names (the two ports
  `DockingMagnet.MergeTargetIntoHost` joins), keeping any already recorded (a vessel docked twice). Splits and merges
  carry it with `KeepForParts` like `ThrustLimits`; flight saves write and read it.
- **Undock.** `UndockAtPart` passes the names to the split: the piece that does not hold the root (the one
  `DecouplerSplit` creates) takes the name recorded for its own port on the cut edge; the root piece keeps the
  current vessel name. With no record (a vessel launched already docked, an old save) it stays `-debris` as today.
  The recorded entries for the two cut ports are dropped from both pieces.
- Split pieces keep the parent's `VesselKind` (there is no debris kind), so kind needs no change.

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `unity/.../DemoFreePlayHost.cs` | Modify | Pair vs single entry points, honest doc comments |
| `unity/.../Tools/DockingTool.cs`, `SettingsUI.cs` | Modify | Call the pair |
| `sim/World/World.cs` | Modify | `DockedNames` on `WorldVessel`; record in `TryDock`; carry through splits/merges; name pieces on undock |
| `sim/Save/FlightSave.cs`, `FlightVesselSnapshot.cs` | Modify | Save/load `DockedNames` |
| `sim/Presentation/PartActions.cs` | Modify | Undock uses the recorded names |
| `unity/.../PeriapsisHarness.cs` | Modify | `SpawnDockingPair()`, `DockReport(seconds)`, `UndockAt(partQuery)`, `DescribeVessels()` (index, name, kind, parts, distance to primary, target marker) |
| `tests/Periapsis.Sim.Tests/DockNames094Tests.cs` | New | Below |

## Implementation Order

1. **Milestone 1 — names (sim).** `DockedNames`, dock records, split naming, save round trip, tests.
2. **Milestone 2 — pair spawn + harness.** Host entry points, tool wiring, harness calls; live check.

## Verification

| Check | How | Expected |
|---|---|---|
| Pair spawn | Harness `SpawnDockingPair()`, `DescribeVessels()` | 2 vessels, ~40 m apart, target = vessel 1 |
| Docking | `DockReport(120)`: steps the session, auto-capture or `TryDockWithTarget` when within range, reports distance/relative speed over time | one vessel, both crafts' parts |
| Undock | `UndockAt(<port>)` | two vessels named as before the dock; neither ends in `-debris` |
| Save/load | Quicksave docked, Quickload, undock | names restored the same |
| Tests | dock A+B, undock → names A and B; dock A+B then B'+C … nested; launched-docked vessel → `-debris` fallback; split of a docked vessel by a decoupler keeps the records on the right piece | green |

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Plan 034's F5 single-craft check relies on the single spawn | Low | F5 keeps the single spawn; only the tool button changes |
| Two craft 40 m apart may collide/dock immediately | Low | Same as the pair's original design (0.8 m/s closing) |
| `.craft`/`.sfs` `DOCKEDVESSEL` data not read | Low | Future enhancement |

## Future Enhancements

1. Read the install's saved docked-vessel info from `.sfs` when that format is specified.

## Outcome

Live (Unity, MCP, 2026-10-09), stock `Two-Stage Lander` launched on the pad, then the harness:

| Check | Result |
|---|---|
| `SpawnDockingPair()` | 2 vessels, 40.0 m apart, target = vessel 1 |
| `DockReport(60)` | closing 0.81 m/s, docked at 20.9 m (t = 25 s); 1 vessel, 90 parts, ports joined |
| `UndockAt("dockingPort2")` | 2 vessels × 45 parts, neither named `-debris` |
| Masses (`DescribeImpact`) | docked 22,820 kg (dry 12,020); undocked 11,410 + 11,410 (dry 6,010 each); after quickload 22,820, HUD agrees |
| Quicksave docked → quickload → undock | 1 vessel / 90 parts loaded; undock gives the two named pieces |

Three bugs found on the way, all fixed here:
1. **The pair craft flipped away from each other.** Stability assist kept the hold attitude of the previous (pad)
   flight; the orbital spawns now reset the hold (`StabilityHoldMode.Current`). Measured live: nose heading 90 at spawn,
   269.9 with 90° roll 10 s later, before the fix.
2. **Undocking a re-rooted target split it in two.** `DecouplerSplit` searched pieces from the lowest part index, assuming
   parents come first; a docked target's tree is re-rooted at its port. Each piece now starts at its top.
3. **The dock kept the target's tanks owned by the host's part ids** (the `#dock` rename did not reach tank owners or the
   per-part maps), so an undock gave all propellant to the host piece: 16,810 kg = 6,010 dry + both landers'
   10,800 kg of resources.

Not checked live: two craft with different names (the stock craft names are both `#autoLOC_501252`; the sim tests
use distinct names and pass); the "orbit pair" UI button (it calls the same host method the harness calls).
