# 114 task — vessels collide by their parts

Read `docs/plans/114-part-geometry-vessel-collision.md`, `AGENTS.md` ("Review the seams": frames and signs), and
`docs/23` (axes and handedness).

Read:
- `sim/Physics/VesselActivationRanges.cs` (whole).
- `sim/Physics/VesselCollisionShape.cs` (whole, especially `BoxClearanceBelowCentre` and `SupportPoints`: copy their
  frame chain exactly).
- `sim/Physics/DockingMagnet.cs`.
- In `sim/Presentation/DemoFreePlaySession.cs`: `ApplyDockingMagnet`, `ResolveUnpackedCollisions`,
  `IsExemptFromPrimaryCollision`, `TryDockWithTarget`.
- In `sim/Presentation/DemoFreePlaySession.Debris.cs`: `ResolveHeldPieceCollisions`.
- Tests: `DockingMagnetTests`, `DockingTargetTests`, `SeparatingPieces090Tests`, `VesselCollisionShapeTests`.

## Milestone 1 — geometry (sim only)

1. `VesselCollisionShape.PartBoxes` (plan §1), using the same frame chain as `BoxClearanceBelowCentre`. Add a test
   that the lowest box corner along up equals `BoxClearanceBelowCentre` for a few attitudes.
2. `sim/Physics/OrientedBoxCollision.cs`: SAT with depth and normal (plan §2), plus tests.
3. `sim/Physics/VesselPartCollision.cs`: `TryCompute` (plan §3), returning the same four out changes as
   `VesselActivationRanges.TryComputeSphereCollision`, with a parameter for part instance ids whose boxes are
   skipped. Tests: station and probe (no contact beside it; pushed out of a tank), parallel long craft.

## Milestone 2 — wire in

4. Find out first how docking currently gets to capture through the sphere collision, and write the answer in your
   report.
5. `ResolveUnpackedCollisions` and `ResolveHeldPieceCollisions` use `VesselPartCollision.TryCompute` when both
   vessels have part boxes, and the sphere otherwise. Use the primary's `EffectiveAttitude` and the other's
   `World.Vessels[i].Attitude` (identity if null, as elsewhere). Skip the port parts and their parents while an
   acquired docking pair exists (plan §4).
6. A session-level test: two vessels in the bubble, a probe beside a long craft, with no push. Run the existing
   docking and plan 090 tests unchanged.
7. `dotnet test Periapsis.sln` green; `powershell -File unity/sync-plugins.ps1`.

Do not commit. Do not touch `unity/` except through the sync script. Report test counts and anything that moved.

## Acceptance

- [x] PartBoxes + SAT + vessel-pair tests
- [x] Wired into both resolvers; docking answer recorded; docking/090 tests unchanged
- [x] `dotnet test` green; plugins synced
- [x] Live harness check (reviewer)
