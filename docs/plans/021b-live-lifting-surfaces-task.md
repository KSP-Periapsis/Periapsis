# 021b-live-lifting-surfaces-task.md — Implementation task doc

Read `docs/plans/021b-live-lifting-surfaces.md` for full architectural context before starting. This
plan is independent of `021a`/`021c`/`021d` — implement, test, and commit-ready it on its own.

**Follow existing conventions strictly.** Read `sim/Aero/VesselAeroSampler.cs` in full before touching
it, to match its existing style, XML-doc density, and null/validation conventions exactly. **Stop
before committing** — this is Stage 3 of `docs/plans/how-to-implement-a-plan.md`; the user reviews the
diff before anything is committed.

**Run `unity/sync-plugins.ps1` (or `sync-plugins.sh`) before considering this done** — the Unity
Editor compiles against the precompiled plugin DLLs in `unity/Assets/Periapsis/Plugins/`, not the
`sim/`/`data/` source, so a type or member added there is invisible to Unity until this resync runs.

## Context to read first

- `sim/Aero/LiftingSurfaceSampler.cs` — the complete, already-tested evaluator. Do not modify its
  math; this plan only wires it up.
- `sim/Aero/VesselAeroSampler.cs` — read in full, including its own remarks on the part-name join
  (`ResolveByPartName`, `UrlToPartName`) and its explicit note on why lifting surfaces were skipped in
  `020`. This plan follows the same join shape for the new data source.
- `data/Parts/PartDefinition.cs` — `SourceNode` (the full `ConfigNode` for a `PART`), `SourceNode.
  Nodes` (child nodes, filterable by `.Name == "MODULE"`), `ConfigNode.GetValues(key)`.
- `data/Parts/DragCubeSet.cs` — read as the structural precedent for a new per-part data reader (a
  `Parts`/`ByUrl`-shaped container, corpus-parsed via the existing `ConfigParser`).
- `sim/Physics/PhysicsIntegrator.cs`, `sim/Physics/PoweredPhysics.cs`, `sim/Physics/FlightSession.cs`
  — every existing call site that passes `dragCubesByPartName` into `VesselAeroSampler.Sample` needs
  the new lifting-surface join threaded alongside it.
- Note: if `021a` (atmosphere co-rotation) has already landed when you start this work,
  `VesselAeroSampler.Sample`'s velocity input may already be a corrected relative-wind vector rather
  than a raw one — this plan's own change (adding the lifting-surface join and aggregating its
  contribution) is independent of that and composes with it either way.
- **Before writing the parser**: find and open one real part `.cfg` (or `PartDatabase.cfg` entry) from
  the reference install that has wings/control surfaces (e.g. a stock wing or control-surface part)
  and inspect its actual `MODULE` node — confirm the module's `name` value (the convention is a module
  type name, but confirm the exact string used in this corpus), and which keys hold reference area and
  orientation/reference-axis data. Do not guess these from outside knowledge; confirm them against the
  file you're actually parsing, matching this project's own reverse-engineering discipline even though
  this is plain-text `.cfg` data, not a binary format.

## Implementation

1. **`data/Parts/LiftingSurfaceData.cs`** (new): given a `PartDefinition`, inspect its `SourceNode`'s
   `MODULE` children and, if one matches the confirmed lifting/control-surface module name, produce a
   record with at least: reference area, an orientation/reference-axis vector (in the part's own
   frame), and which `LIFTING_SURFACE_CURVES` set name applies (default to `"Default"` when the module
   doesn't specify one — mirror `VesselAeroSampler.DefaultDragCubeLabel`'s existing convention for
   this same kind of default). Provide a `Build`/`Parse`-style entry point over a part catalogue,
   parallel to how `DragCubeSet` is built from `PartDatabase.cfg`.
2. **Part-name join**: add a `ResolveByPartName`-shaped helper (either on the new type or alongside
   `VesselAeroSampler.ResolveByPartName`) keyed exactly like `CraftAssemblyPart.PartName` — reuse
   `VesselAeroSampler.UrlToPartName` if the new data is also keyed by a `url`-shaped identifier;
   otherwise key directly off `PartDefinition.Name`, whichever the confirmed corpus data shape
   actually supports.
3. **`VesselAeroSampler.Sample`**: extend to accept the lifting-surface join (new parameter, following
   the existing `dragCubesByPartName` parameter's shape/placement) and, per part with a resolved
   lifting-surface record, compute the part-frame relative wind (reuse the existing `partToVessel`
   composition already used for drag cubes), derive angle of attack against the part's own reference
   orientation, call `LiftingSurfaceSampler.Sample` then `.Force`, and accumulate the result — force
   directly, torque via the same `Vec3.Cross(part.LocalPose.Position, forceVesselFrame)` lever-arm
   pattern the drag-cube path already uses — into the same running `netForce`/`netTorque`. A part with
   no lifting-surface entry contributes nothing, exactly like a part with no drag-cube entry today.
4. **Wire into `PhysicsIntegrator`/`PoweredPhysics`/`FlightSession`**: every call site that already
   passes `dragCubesByPartName` into `VesselAeroSampler.Sample` needs the new lifting-surface join
   threaded alongside it — adding one more parameter next to `dragCubesByPartName` at each call site,
   not a new code path.
5. **`tools/Headless`**: surface a lifting-surface force/torque probe consistent with this file's
   existing telemetry conventions.
6. **Tests**: a new `tests/Periapsis.Sim.Tests/LiftingSurfaceIntegrationTests.cs` (or extend
   `VesselAeroSamplerTests.cs`) with a hand-built two-part fixture (fuselage + wing, wing off-CoM) at a
   known nonzero angle of attack, confirming nonzero lift and correctly-signed torque. Also a
   corpus-wide test parsing every part with a `MODULE` node and reporting matched/total against the
   confirmed lifting-surface module name.

## Acceptance checklist

- [ ] Real lifting/control-surface module name and key names confirmed against an actual corpus part
      file before the parser was written (not guessed) — implementer records what was found.
- [ ] `data/Parts/LiftingSurfaceData.cs` corpus-wide parse reports "N of `<total parts with a MODULE
      node>`" resolved — denominator reported, not a sample.
- [ ] `VesselAeroSampler.Sample` produces nonzero, correctly-signed lift and torque for the hand-built
      fixture.
- [ ] A craft with zero lifting-surface parts produces identical `NetForce`/`NetTorque` before and
      after this change (every pre-existing `VesselAeroSamplerTests` fixture still passes unchanged).
- [ ] `docs/09-simulation-core.md` gets a short correction/addendum recording the confirmed module
      shape and the `Default`-only curve-set convention chosen, per this project's provenance
      standard.
- [ ] `unity/sync-plugins.ps1` (or `.sh`) run once after this lands.
- [ ] Full existing test suite (`dotnet test`) passes with zero regressions.

**Stop here once complete.** Do not commit — show the user the diff and wait for review, per Stage 4
of `docs/plans/how-to-implement-a-plan.md`.
