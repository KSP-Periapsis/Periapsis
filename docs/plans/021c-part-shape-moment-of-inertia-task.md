# 021c-part-shape-moment-of-inertia-task.md — Implementation task doc

Read `docs/plans/021c-part-shape-moment-of-inertia.md` for full architectural context before
starting. This plan is independent of `021a`/`021b`/`021d` — implement, test, and commit-ready it on
its own. It is the smallest of the four plans in this series.

**Follow existing conventions strictly.** Read `sim/Physics/MomentOfInertia.cs` in full before
touching it — it's a short file; match its existing style and XML-doc density exactly. **Stop before
committing** — this is Stage 3 of `docs/plans/how-to-implement-a-plan.md`; the user reviews the diff
before anything is committed.

**Run `unity/sync-plugins.ps1` (or `sync-plugins.sh`) before considering this done** — the Unity
Editor compiles against the precompiled plugin DLLs in `unity/Assets/Periapsis/Plugins/`, not the
`sim/`/`data/` source, so a type or member added there is invisible to Unity until this resync runs.

## Context to read first

- `sim/Physics/MomentOfInertia.cs` — the entire current implementation; read its own remarks on why
  it's scalar/point-mass, and why that's a documented simplification, not a bug.
- `data/Parts/DragCubeSet.cs` — `DragCube.Extent` (a `Vec3d` bounds half-extent in the part's own
  frame).
- `sim/Aero/VesselAeroSampler.cs` — `ResolveByPartName`/`UrlToPartName`, the existing part-name join
  this plan reuses to look up each part's `DragCube.Extent` by `CraftAssemblyPart.PartName`.

## Implementation

1. Extend `MomentOfInertia.Compute` to accept the same drag-cube-by-part-name join
   `VesselAeroSampler.ResolveByPartName` already builds (or a plain `Extent`-by-part-name map, if that
   is a cleaner shape here — implementer's call, but do not duplicate the join logic itself; reuse the
   existing helper).
2. For each part with a resolvable extent, add its own solid-box self-inertia about its own centre —
   a standard box-inertia formula (`(1/12) · m · (dim1² + dim2²)`-style, using the part's own extent
   dimensions), collapsed to the single-scalar convention this type already uses (pick one
   representative combination — e.g. an average across the box's three axis-pair terms — and document
   the exact choice in this method's own remarks, the same way the existing point-mass formula is
   documented). Add this to the existing `mass * offset.SqrMagnitude` term for that part, not in place
   of it (parallel-axis: point-mass-about-CoM term plus part's-own-shape term).
3. A part with no resolvable extent keeps exactly today's point-mass-only contribution.
4. **Tests**: extend `tests/Periapsis.Sim.Tests/` wherever `MomentOfInertiaTests` (or equivalent)
   already lives:
   - A single large, flat part at a known offset yields a strictly larger `Compute` result than the
     same mass as a bare point at the same offset.
   - A part with no drag-cube/extent entry produces the exact pre-existing point-mass-only value.
   - A hand-computed fixture (known masses, known extents, known offsets) checked against the formula
     worked out independently, the same discipline `020`'s own `MomentOfInertia` tests used.

## Acceptance checklist

- [ ] `MomentOfInertia.Compute` result strictly increases (for a fixture with a large, flat,
      resolvable part) relative to the pre-existing point-mass-only computation.
- [ ] A part with no resolvable extent contributes exactly the pre-existing point-mass term —
      regression fixtures using only such parts produce byte-identical totals.
- [ ] The exact box-inertia-to-scalar collapse convention chosen is documented in `MomentOfInertia`'s
      own XML remarks, the same density of documentation the existing point-mass formula already has.
- [ ] `unity/sync-plugins.ps1` (or `.sh`) run once after this lands.
- [ ] Full existing test suite (`dotnet test`) passes with zero regressions.

**Stop here once complete.** Do not commit — show the user the diff and wait for review, per Stage 4
of `docs/plans/how-to-implement-a-plan.md`.
