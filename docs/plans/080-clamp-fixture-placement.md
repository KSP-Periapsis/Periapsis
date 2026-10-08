# 080-clamp-fixture-placement.md — Split pieces stay where they were drawn

**Status:** DONE (2026-10-08). Split pieces are placed in the drawn frame, the ground residual follows the parts, and released clamps stay unfolded. Deferred: the debris snap at the pad and a small release tilt (known-bugs).
**Branch:** `080-clamp-fixture-placement`
**Fixes:** known-bugs "Released launch clamps stand 5.4 m too high and mirrored across the craft"

## Goal

When a stage fires, nothing on screen jumps. The released launch clamps stay standing where they held the
rocket, with their towers unfolded to the ground, and then play their release swing. The rocket does not drop
or hop when its clamps or boosters go. Pieces that break off or undock appear exactly where they were.

## Problem

Measured live on stock `Kerbal X` on the pad, clamps released at zero throttle (`PeriapsisHarness.MarkPartPositions`
→ stage → `PartJumpReport`, added on this branch). The sim CoM of the rocket did not move (`DistanceFromMark`
0.0000 m), so every jump below is in the display.

| Piece | On-screen jump at the split |
|---|---|
| 3 clamp fixtures | +5.41 m radial; horizontal 4.07 m (clamp at body x = +2.03) and 2.03 m (x = −1.02): exactly −2x |
| The rocket (70 parts) | **−2.00 m radial**, plus 0.07 m sideways |

Two independent causes.

**1. The sim places split pieces on the mirror image of the craft.** `World.DecouplerSplit` puts each piece at
`parent CoM + attitude · AssemblyToBodyPosition(pieceCom − parentCom)`. The vessel root on screen is the body frame
**with X negated** (`docs/23` §1.2 [C]): children are cast straight into a root built by `LookRotation`. So a part
the player sees at root-local +x is, for the sim's split, at body +x, which the screen draws at −x. The piece lands
on the other side of the craft. Symmetric pairs of boosters swap places with identical meshes, which is why this
hid until three-way clamps showed it. The same unmirrored offset is used by every other "place a vessel from
part geometry" path in `World`: `RemoveParts` (parts breaking off), `ShiftRailsToCombinedCom` (dock merge CoM
shift) and `ComputeSplitStates` (undock / fraction split), and by the ejection push direction in `DecouplerSplit`.

**2. The ground residual is re-measured at every rebuild.** `PartVesselRenderer` (Block 13) shifts each vessel
root along its aft axis by `realLowestZ − (−AftClearanceMetres)`: the gap between the real lowest mesh point and
the sim's part-origin estimate. It is measured in `RebuildChildren`, which runs on every part-layout change. A
split therefore re-measures the rocket (residual 1.62 → 3.62 m, a 2.0 m visual drop) and measures each clamp alone
(−3.75 m, a lift). The residual is a display-only correction that exists so the craft as spawned sits right on the
pad; re-measuring it is what makes things jump.

**Also:** the released clamp is a fresh clone and `LaunchClampPresenter.Apply` never unfolds a fixture, so it
stands folded. The 079 review tried unfolding it and the fixture's ground probe hit the departing rocket, because
`TryFindGround` ignores only its own vessel's colliders.

## Solution

**A. One sim helper for "part-geometry offset → body offset, as drawn".** Add a `CraftAssembly` function that is
`AssemblyToBodyPosition` followed by negating X, with a doc comment citing `docs/23` §1.2 and saying when to use it:
**only** to place something in inertial space that the player will see where the parts were drawn. Use it in the
four `World` placement paths and the ejection direction. Do **not** change torque lever arms, CoM maths, docking
alignment, collision spheres or anything else that stays inside the sim's own (consistent, mirrored) model; that
is the wider open `[H]` in `docs/23` and needs a handedness fix at craft load (Future 1).

The dock merge case needs care: the merged vessel's shift to the combined CoM must use the helper, but the parts
re-based into the host's assembly frame stay in assembly frame (unchanged).

**B. The ground residual follows the parts, not the vessel.** The renderer keeps the residual each part was last
drawn with, keyed by part instance id. When it rebuilds a vessel:
- if any of its parts already has a residual, the vessel takes that residual (use the root part's when parts
  disagree, i.e. after a dock merge; else the first found);
- only a vessel none of whose parts were drawn before (a fresh spawn, a load, a revert) is measured.
Entries are dropped when a vessel is destroyed and its parts are not drawn by any other vessel. A scene reload
clears the map. The residual's doc comment gains a paragraph saying why it is inherited.

**C. A released clamp stays unfolded.** `LaunchClampPresenter` unfolds a fixture once, on its first frame as a
fixture, against the ground under its head, then plays the release clip. Its ground probe ignores the colliders
of **every** vessel root (all `Vessel_N` under the renderer), not only its own, so a departing or still-overlapping
rocket cannot be the "ground". Since A and B put the fixture where the clamp stood, the head, truss and anchor land
where they were while attached.

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `sim/Craft/CraftAssembly.cs` | Modify | New mirrored placement helper beside `AssemblyToBodyPosition` |
| `sim/World/World.cs` | Modify | `DecouplerSplit` (position + ejection), `RemoveParts`, `ShiftRailsToCombinedCom`, `ComputeSplitStates` use it |
| `tests/Periapsis.Sim.Tests/DecouplerSplitTests.cs` (+ any test the change breaks) | Modify | Pin the mirrored placement; update tests that encoded the old offset, saying why |
| `unity/Assets/Periapsis/Scripts/PartVesselRenderer.cs` | Modify | Residual inherited per part instance id; harness accessors (already added) |
| `unity/Assets/Periapsis/Scripts/LaunchClampPresenter.cs` | Modify | Fixture unfolds once; ground probe ignores every vessel |
| `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` | Modify | `MarkPartPositions` / `PartJumpReport` (already added) |
| `docs/23-axes-and-handedness.md` | Modify | §1.2: record the split fix and its measurement under "What we did about it" |
| `docs/plans/known-bugs.md` | Modify | Close the clamp entry; add the zero-throttle hover note if seen |

## Implementation Order

1. Sim helper + the five call sites + unit tests (Block A). `dotnet test`, `sync-plugins.ps1`.
2. Renderer residual inheritance (Block B).
3. Clamp fixture unfold and probe (Block C).
4. Live acceptance (reviewer).

## Verification

**Live (harness, stock `Kerbal X` on the pad, zero throttle):** `MarkPartPositions`, stage once, let a frame
render, `PartJumpReport`.

| Check | Before | Target |
|---|---|---|
| Max jump, any part | 6.77 m | < 0.05 m |
| Rocket radial jump | −2.00 m | < 0.05 m |
| Fixture residual | −3.75 m | equal to the rocket's |
| Fixture `unfolded` (`DescribeClamps`) | False | True, head height within 0.05 m of attached (4.44 m) |

Then full throttle: the rocket leaves, the fixtures stay standing, release clip plays (side capture). Radial
boosters: stage the Kerbal X boosters in flight and check `PartJumpReport` < 0.05 m for the boosters and core.
Turn test (`docs/23` rule 6): it is the 3-way clamp layout itself (not symmetric under X mirror) that tests it.

**Unit:** a two-part craft with the piece at assembly +x, identity attitude: the piece's inertial offset has body
−x. The ejection velocity points along the same offset. `RemoveParts` and the dock-merge shift likewise.

**Regression:** full `dotnet test`; `LaunchClamp078Tests`; docking tests.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Sim now places pieces at the drawn place, not its own model's place: a broken-off part's sim position differs from where the sim's parent model had it | Low | Laterally symmetric craft unchanged; the drawn place is what the player sees and what collides with the drawn world |
| Residual inheritance keeps a stale value after a big layout change (e.g. a landed rocket that dropped its lowest stage) | Low | The value was only ever right at spawn; a jump is worse than a stale offset. Future 2 fixes it properly |
| Dock merge with two different residuals | Low | Root part's wins; offsets were tiny for orbital craft |

## Future Enhancements

1. Fix handedness at craft load, so the sim's body frame is the drawn craft and the `docs/23` §1.2 mirror (and this
   helper) go away.
2. Give the sim the real lowest mesh point (aft clearance from geometry), so no display residual is needed.
3. The clamps hold a rocket 7.1 m above where it rests on its engines, so a zero-throttle release drops it 7.1 m
   (it lands at 8.1 m/s; nothing breaks). Measured in the review below.

## Outcome (2026-10-08)

Implemented by a delegated model (Blocks A-C), then reviewed live. All numbers below were measured by the
reviewer on stock `Kerbal X` on the pad, launched with `LaunchStock`. Launches went into the active game's saves.

| Check | Before | After |
|---|---|---|
| Max on-screen jump of any part at clamp release, zero throttle | 6.77 m | **0.079 m** |
| Rocket radial jump | −2.00 m | −0.016 m |
| Clamp fixture jump | +5.41 m radial, −2x horizontal | below 0.08 m |
| Residual: rocket / each fixture | 3.624 / −3.753 m | 1.657 / 1.657 m |
| Fixture head above ground (`DescribeClamps`) | folded (0) | 4.437 m (attached: 4.438), truss ×1.747 (attached ×1.747) |
| Fixture head after the rocket left the pad | — | 4.426-4.444 m, unchanged |

- **Review fix.** The task's unfold "once, on the first fixture frame" stood the towers 11 m tall: that frame comes
  before the fresh clone's root is posed. A fixture now unfolds every frame like an attached clamp. That is safe
  because the probe ignores every vessel. Captures: `unity/Temp/captures/080-fixture-released.png`,
  `080-fixture-after-liftoff.png`.
- **Boosters.** The first booster pair dropped on the pad moves outward, not across. A mirror error would be
  ±3.5 m sideways. They then snap 9.4 m down to the terrain, a separate debris issue (known-bugs).
- **Not checked live:** an undock or a part breaking off. Both are covered by the `ComputeSplitStates` /
  `RemoveParts` unit tests.
- **Seen in passing:** stock `Kerbal X` lifts with TWR 0.72, because its core engine `liquidEngine1-2` exists only
  under `zDeprecated` and is not in the catalogue. Plan 081 covers this.
- **Tests:** Data 691/691, Sim 1597/1597 (+4 in `DecouplerSplitTests`).
