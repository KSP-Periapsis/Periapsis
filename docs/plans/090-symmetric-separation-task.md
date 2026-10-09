# 090 task — boosters of a pair separate symmetrically

Read `docs/plans/090-symmetric-separation.md` for context. Also read before writing code:

- `AGENTS.md` (hard rules; "Writing a flight test"; epsilon comparisons)
- `sim/Physics/VesselActivationRanges.cs` (`CollisionRadius`, `ResolveSphereCollision`)
- `sim/Presentation/DemoFreePlaySession.cs`: `MaintainNearbyPhysics` (~4280-4330), `ResolveUnpackedCollisions`
  (~4376), every `_unpacked.Clear()` / `_unpacked.Remove`, the stage press that calls `SplitAtParts` (~2739)
- `sim/Presentation/DemoFreePlaySession.Debris.cs`: `ResolveHeldPieceCollisions`, `RemoveDebrisVessel`, `LandDebris`
- `sim/Presentation/DemoFreePlaySession.Eva.cs` (vessel index remapping on control switch)
- `sim/Presentation/PartActions.cs`: `SplitAtParts` (~493) — the one place every split goes through
- `sim/World/World.cs`: `DecouplerSplit` (~919-1110)
- Tests: `tests/Periapsis.Sim.Tests/DecouplerSplitTests.cs`, `DebrisPadDeck087Tests.cs`,
  `StagingKeepsAttachedTanksTests.cs` (a radial decoupler with `ejectionForce`), `TestCraftHelper.cs`

## Block 1 — order-independent resolution (milestone 1)

- `ResolveUnpackedCollisions`: resolve every unpacked piece against the primary's state **as it was at the start of
  the pass**. Accumulate the primary's position and velocity corrections and apply the sum once at the end. A
  non-mutating helper in `VesselActivationRanges` that returns the two corrections is fine; keep `ResolveSphereCollision`
  for its other callers.
- `ResolveHeldPieceCollisions`: the same rule (snapshot, accumulate, apply once).
- Unit test (`tests/Periapsis.Sim.Tests/SymmetricSeparation090Tests.cs`): a primary at the origin and two equal pieces
  at ±x, both overlapping. Run the resolution via the new helper the way the session does. The pieces' results are mirror
  images within 1e-9, and the primary's x is unchanged.
- `dotnet test Periapsis.sln` green. **Stop and report** (no commit).

## Block 2 — separating pieces are exempt (milestone 2)

- Keep a set of separating pieces keyed by a stable id: the piece's first part instance id (`AssemblyParts[0]`).
  Vessel indices shift, so never key on the index.
- In `SplitAtParts` (or right after `World.DecouplerSplit` returns), when the split vessel is the primary, record
  every new piece. Ground fixtures (released clamps, `VesselKind.GroundFixture`) are not recorded; they are excluded
  from these collisions already.
- `ResolveUnpackedCollisions` and `ResolveHeldPieceCollisions` skip a separating piece. On any step where its
  bounding sphere and the primary's no longer overlap, remove it from the set; from then on it collides normally.
- Clear the set when the primary changes identity (control switch / EVA / boarding / dock / undock remap, or a new
  spawn / revert / load: every place `_unpacked.Clear()` runs at a spawn). Removing a piece (crash, packed to rails,
  destroyed) needs no bookkeeping beyond the id simply never matching again, but do not let the set grow without bound
  (prune ids that match no vessel when you check).
- Session tests: a pad-spawned craft (`spawnOnPad: true`, physics config) with a core and two radial boosters on
  radial decouplers with `ejectionForce` (copy the part-config style from `StagingKeepsAttachedTanksTests`), boosters
  placed at ±x mirror positions. Stage the decouplers, step 3 s at 0.02 s:
  - both pieces' horizontal distances from the core's position differ by < 1 % (assert against each other);
  - the first-step displacement of each piece is no more than (ejection Δv + parent speed) × dt + 1 cm: no teleport;
  - each piece's lateral speed right after the split equals J / m within 5 % (J = the decoupler's `ejectionForce` in
    kgf·s × 9.80665, m = the piece's mass), not more.
  - A piece moved back into the core after it once separated is pushed out again (the exemption ended).
- `dotnet test Periapsis.sln` green. **Stop and report** (no commit).

## Block 3 — harness (milestone 3)

- `PeriapsisHarness.SeparationReport(double seconds, double dt = 0.02)`: press stage through the session (the same way
  `StageSequenceReport` does), then step synchronously; every 0.25 s log, per non-primary vessel: index, first part
  name, distance from the primary's CoM, horizontal distance from the pad centre (as `DescribeVesselRest` computes it),
  radial height above the deck/terrain, speed relative to the primary; and whether it is still in the separating set
  (expose a read-only count or query on the session).
- C# 9 only. Grep changed lines for lines starting with `"`. Offline compile per AGENTS.md (sync plugins first).

## Acceptance

- [x] Mirror pieces resolve to mirror results (unit test)
- [x] Booster pair: equal distances within 1 %, no teleport, Δv = J/m (session test)
- [x] Exemption ends once separated (session test)
- [x] Existing collision/docking/held-piece tests pass unchanged
- [x] Harness compiles; live `Kerbal X` first pair within 0.2 m of each other after 3 s

## Notes

- Never compare doubles with `==`. Fixture tanks need stock densities (AGENTS.md).
- Do not commit. Do not touch anything outside the repo.
