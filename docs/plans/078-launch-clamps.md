# 078-launch-clamps.md — Launch clamps hold the craft, power it, and stay behind on release

**Status:** DONE (2026-10-08). Hold-down, no consumption, mass exclusion, clamp power, release into ground fixtures and distance removal shipped (sim). The tower now unfolds to the ground. Deferred to 079: the head/arm group loads on the wrong side of the hull (model loader), live checks of the release animation and fixture hiding, and the two-height check. Companion task doc: `078-launch-clamps-task.md`.

## Goal

A craft built with launch clamps sits on the pad held by them. The player can throttle the engines up while
it stays put. When the clamp stage fires, the clamps let go: the craft lifts off, and the clamps stay standing
on the ground. While attached, the clamps supply power, as the part data says they do. On screen each
clamp's tower reaches down to the ground whatever height it was mounted at, and plays its release animation
when it lets go.

## Problem

Clamps are recognised but do nothing a clamp should do. The search of 2026-10-08 found:

- **Staging:** `LaunchClamp` counts as a decoupler (`PartStagingEligibility.cs:45, 118`). Firing its stage
  runs `World.DecouplerSplit` (`DemoFreePlaySession.cs:2586-2599`), so each clamp becomes ordinary **debris**
  with no ejection impulse. It then falls, tumbles or rests under generic physics. Nothing keeps it on the
  ground.
- **Hold-down:** none. The pad hold (`DemoFreePlaySession.cs:4916-4945`) deliberately lets go as soon as
  throttle is above zero and the craft rises. So a clamped craft leaves the pad the moment it can, before
  the clamps release.
- **Mass:** the clamps count in the launch mass (`TrySpawnCraftOnSurface`, `Inventory.TotalMassKg`), so a
  clamped craft is heavier on the pad than it should be.
- **Power:** the clamp's 1 EC/s generator (`docs/22` §1.2, `[C]`, `isGroundFixture = true`) is skipped
  outright (`EcPoolSnapshot.cs:213-217`), attached or not.
- **Data:** none of the `LaunchClamp` module's keys are parsed. The census lists `anim_decouple_name`,
  `trf_towerPivot_name`, `trf_towerStretch_name` and `trf_anchor_name`, one occurrence each. No doc
  describes what they mean.
- **Presentation:** nothing. The tower is drawn at its modelled length, wherever the clamp was mounted, and
  it does not animate.

## Solution

### Decisions (owner, 2026-10-08)

1. **Released clamps stay standing where they were, as static ground fixtures.** They are not simulated
   and nothing collides with them. They disappear once the active vessel is more than
   `ClampFixtureRemoveDistanceMetres` away from them (our choice: 2,500 m, out of view at normal zoom,
   public and tunable). They also disappear when the player leaves the flight scene, recovers, reverts or
   switches away.
2. **While any clamp is attached, the vessel cannot move.** Position and attitude are pinned, whatever the
   throttle. Engines still run and spool, so the player can check thrust on the pad.
3. **Clamp mass does not count toward the craft while it is held**, and naturally not after release.
4. **While clamped, the ground supplies everything: no resource is consumed.** Engines, RCS, reaction
   wheels and every EC draw take nothing from the craft's tanks or EC pool while any clamp is attached.
   Generation still runs (the clamp's own 1 EC/s and panels), so a drained pool fills on the pad. This
   replaces the earlier "clamp power counts only while attached".
5. **Clamps are never saved, and no clamp-specific save code is written.** A save made while clamped keeps
   the clamp parts in the craft as ordinary parts, as today. A save after release has no fixtures, because
   fixtures are not vessels the writer sees.

### Data (Block A)

- Census the `LaunchClamp` module in the install through `data/`'s part catalogue (a harness or analysis
  dump; nothing copied from the install). Record each key's value per part, and whether the named
  transforms exist in that part's model. Write it up in `docs/21-part-animation.md` (new subsection) with
  confidence labels. What each transform *does* (pivot, stretch, anchor) is `[H]` until Block C measures it
  on the rendered model, `[P]` after.
- New `data/Parts/LaunchClampData.cs`: build-by-part-name join, like `WheelMotorEcData`, holding the
  animation name and the three transform names. Synthetic-config unit tests.

### Sim (Block B)

- **Hold-down:** the session knows when the primary vessel has an attached clamp part. While it does and
  the vessel is landed, pin position and attitude every step whatever the throttle, ahead of the existing
  throttle branch. Engines run, but their thrust does not move the craft and they draw nothing (decision 4).
- **Mass:** clamps' dry mass is excluded from the primary's physics mass while held (one place: where
  spawn and staging compute mass). The inventory keeps them for the part tree.
- **Release:** the clamp's stage splits the clamps off, as today. The split-off clamp vessels then become a
  new kind, `VesselKind.GroundFixture`: frozen at their pose, never stepped, never collided with, not
  written to saves. They are dropped when the flight scene ends.
- **Resources:** while any clamp is attached, every consumer takes nothing from the craft: engine and RCS
  propellant, reaction-wheel and other EC draw. Rates and the resource panel show zero use (decision 4).
  Ground-fixture generators count while the part is in the primary's part tree, and stop once it is split
  off.
- **Fixture removal:** each step, drop fixtures farther than `ClampFixtureRemoveDistanceMetres` from the
  active vessel, and drop all fixtures on scene end, recover, revert or vessel switch.
- Unit tests:
  - held craft does not move at full throttle;
  - release splits N fixtures and the craft then accelerates;
  - fixtures are not stepped and not saved;
  - no propellant or EC is consumed at full throttle while clamped; consumption starts on release;
  - fixtures are removed beyond the distance and on scene end;
  - EC rate includes clamps before release and not after.

### Presentation (Block C)

- **Tower to ground:** at spawn (and when the craft is first settled on the pad), stretch each attached
  clamp's tower along its axis so its anchor reaches the ground under it. Measure on the rendered model which
  transform is the pivot, which is stretched and along which axis (docs/23 rules: measure, do not assume).
  Dump the candidates to a folder with screenshots and **stop and ask the owner** if it is not obvious
  (memory: dump assets for visual ID).
- **Release animation:** play `anim_decouple_name` through `DeployAnimationPresenter` (or a small sibling)
  from 0 to 1 when the clamp releases, on the fixture left behind.
- Fixtures render where the sim froze them, through the same renderer as vessels. They do not show in the
  map view, the target list or the vessel switcher.

### Editor (Block D, check only)

- Clamps can be placed radially on a tank and land in the first stage, as plan 018 already intends. Check
  live and fix only what is broken.

## File Changes Summary

| File | Change |
|---|---|
| `data/Parts/LaunchClampData.cs` | New: per-part clamp module data |
| `tests/Periapsis.Data.Tests/LaunchClampDataTests.cs` | New |
| `docs/21-part-animation.md` | New subsection: launch clamp module census and transform roles |
| `sim/World/World.cs` | `VesselKind.GroundFixture`; skip fixtures in stepping, collision and save |
| `sim/Presentation/DemoFreePlaySession.cs` | Hold-down while clamped; mass exclusion; mark split-off clamps as fixtures; drop fixtures on scene end |
| `sim/Resources/EcPoolSnapshot.cs` | Ground-fixture generators count while attached |
| `tests/Periapsis.Sim.Tests/LaunchClamp078Tests.cs` | New |
| `unity/Assets/Periapsis/Scripts/PartVesselRenderer.cs` | Tower stretch at settle; drive the release animation; hide fixtures from map, target and switch lists |
| `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` | Clamp census dump; `LaunchClampTest` scenario (spawn, full throttle held, stage, lift-off, fixture count/pose) |
| `docs/plans/known-bugs.md` | Anything found and deferred |

## Implementation Order

1. Block A data and census. Stop if the module keys contradict the plan.
2. Block B sim, with tests.
3. Block C presentation. Stop at the tower-stretch dump if the transform roles are not clear.
4. Block D editor check.
5. Live acceptance (below), then stop before commit.

## Verification

- **Unit:** data parsing; hold-down at full throttle; mass excluded while held; release creates fixtures;
  fixtures are not stepped or saved; no consumption while clamped; fixture removal by distance; EC with
  and without clamps.
- **Live (harness + MCP, screenshots):** build or load a craft with four radial clamps on its first-stage
  tank. Launch on the pad and check:
  - towers reach the ground;
  - full throttle for 10 s moves the craft less than 1 cm and drains no propellant or EC;
  - EC gain includes the clamps;
  - staging releases them and plays the animation;
  - the craft climbs;
  - the clamps still stand at the same place 30 s later, and are gone once the craft is past 2,500 m;
  - leaving to the space centre and coming back leaves no clamps;
  - a quicksave after lift-off loads without them.
- **Regression:** craft without clamps launch and rest on the pad as before (`DriveRunway`, a plain pad
  launch); decouplers still eject debris.

## Outcome (2026-10-08)

**Checked live:**
- The owner launched a craft with clamp and engine stages: the engine fires without the craft moving, and
  pressing Space releases it at full thrust.
- The harness measured 0.0000 m of movement and no propellant or EC change over 10 s at full throttle.
- The release produces a `GroundFixture` vessel.
- The tower unfolds: the anchor sits at the pad and the truss stands vertical to the mounting height
  (3.28 m in the test).

**Fixes and corrections during review:**
- The unfold first ran once, before the vessel root had its final rotation. The tower then stood upside
  down, so it now re-applies every frame while attached.
- An agent took world +Y as up. It is not up in the flight scene (now `docs/23` §1.2a).
- The editor surface-attach rule was verified correct for the clamp. No change was needed.

**Not checked live, carried into 079:**
- The head and arm group loads on the far side of the hull with the arm pointing up (model loader).
- The release arm swing.
- Fixtures hidden from the target list and vessel switcher.
- The two-height stretch check.

Sim 1593/1593, Data 681/681.

## Risk / Trade-offs

| Risk | Likelihood | Mitigation |
|---|---|---|
| Tower transform roles guessed wrong | Medium | Measure live; dump and ask before wiring |
| Hold-down fights the pad/landed logic (jitter, sink) | Medium | Pin ahead of the throttle branch; regression launch without clamps |
| Clamp mounted below the deck (tower length negative) | Low | Clamp the stretch at a minimum; note it |
| Fixtures leak across scene loads | Low | Drop on scene end; harness counts after hub return |

## Future Enhancements

- Clamps on the runway or off-pad launch sites.
- Fuel feed from the ground through clamps.
- Clamps toppling if struck.
