# 015-multipart-vessel.md — Draw every part, not just the root

**Status: implementing.** 014 is closed. This replaces the M2 sketch of the
same name. No editor, no symmetry, no `.craft` writer — those stay 017 / 018.

## Goal

A three-part rocket you built in the original editor — command pod, tank,
engine — sits on our pad as those three real meshes, stacked the way the
craft file says. Demo-only still works: two placeholders two metres apart,
no install required. Staging that drops a part in FreePlay makes that part
a second vessel you can see.

## Problem

### What you see

FreePlay draws **one** GameObject per vessel. `PartVesselRenderer` reads
`RenderVesselSnapshot.PartNames[0]`, loads that mesh (or a random stock part
when the name starts with `demo.`), and parks it at the vessel origin. The
demo craft is two parts (`demo.probeCore` at the origin, `demo.fuelTank` at
`pos = 0,2,0`). You never see the tank. Headless already splits vessels on
`--decouple-at`; FreePlay Space only jettisons resource tanks, so nothing
visually leaves the stack.

### Why

The assembly already exists and is thrown away.

| Layer | What it has | What it keeps |
|---|---|---|
| `data/Craft` (`CraftDocument` / `CraftPart`) | `pos`, `rot`, `link`, raw `attN` | Full document |
| `sim/Craft/CraftAssembly` | Per-part `LocalPose` from `pos`/`rot`, CoM | Built at spawn, then discarded |
| `WorldVessel` | `PartNames` — a flat `string` list | Names only |
| `RenderVesselSnapshot` | One camera-local position + one attitude + `PartNames` | Names only |
| `PartVesselRenderer` | One GameObject per vessel index | `PartNames[0]` |
| `PartRegistry` | One cached GameObject **per part type name** | Cannot instance two tanks |

`World.Decouple` / `Undock` split that name list by mass fraction. Staging
(`Staging.ActivateStage`) never touches it. `PartVesselRenderer` also disables
`PlaceholderRenderer`, then draws a vessel-level cylinder only when *the root*
fails to load — there is no per-part fallback.

### Why this is its own plan, and why it is next

M2 is "assemble a multi-part craft, save and reload it." That is three jobs.
017 cannot snap a part onto another part you cannot see. 018 cannot stage a
tree you cannot draw. This plan is the FreePlay / flight problem: **the
assembly the sim already parsed must survive to the frame, and Unity must
instance every part.**

014 made the pad a bench you can stand a stack on. 013 made Factor → 1 so a
2 m offset is a readable gap, not a sub-pixel. Both are done.

## Decisions

1. **Sim owns assembly-local poses. Unity does not reconstruct from attach
   nodes.** `CraftAssembly` already reads craft `pos`/`rot` as a rigid
   snapshot in one assembly frame (absolute, not parent-relative). Stack and
   surface-attached parts both have those poses. Walking `node_stack_*` /
   `attN` to snap children is 017. This plan copies the snapshot onto the
   vessel and draws it.

2. **World carries the parts, not just the names.** `WorldVessel` keeps the
   assembly part list (instance id, type name, local pose). `PartNames`
   remains as the type-name projection so saves and existing tests keep
   working. `AddVessel` grows an optional argument; callers that omit it
   behave as today (names only, no local offsets).

3. **One vessel-root GameObject; children are parts.** Same Factor + Y↔Z +
   landed attach as today's single part, applied to the **root**. Children
   use assembly poses as local metres. `VesselDisplay.ApplyVisual` (mesh vs
   icon vs hide) runs on the root; the icon is one billboard for the vessel,
   not per part. Focus stays on the root (`FocusTarget` vessel index).

4. **Assembly +Y (stack) maps onto vessel +Z (nose). Conjugation, not
   composition.** Vessel body axes are already `+Z` forward / `+Y` up
   (`FlightControls`). Pad attitude points `+Z` radial-out. Demo tank at
   `(0, 2, 0)` must appear **2 m along the nose**, not sideways along body
   up. One change-of-basis, applied in sim when the render DTO is built
   (and on split/rebase), so Unity children are in the vessel GameObject's
   local frame with no second swap.

   **This is a passive change of basis, not an active rotation** (see
   `09-simulation-core.md` §1.1.1). Position vectors transform as
   `p' = B.Rotate(p)` for the fixed quaternion `B`. Part orientations must
   be **conjugated**: `q' = B * q * B.Inverse` — never composed as
   `q' = B * q`. Composition would turn an identity orientation into `B`,
   making a part with no local rotation in the craft file appear rotated in
   the vessel body frame. Conjugation preserves identity:
   `B * I * B.Inverse = I`.

   **Only assembly +Y is pinned by corpus evidence** (`node_stack_top` =
   `0,1,0`, `node_stack_bottom` = `0,-1,0`). What assembly +X and +Z mean
   physically is not independently established. The change-of-basis must
   not assume an answer for the under-determined axes — settle them against
   corpus evidence (a second attach-node pair, or a known part's modelled
   orientation) before implementation, and record the finding in §1.1.1.

5. **`PartRegistry` caches a template and instances clones.** Today's
   one-GameObject-per-name cache cannot draw two of the same tank, and it
   cannot give a part to two vessels after a split. Load once, `Instantiate`
   per part slot. Templates stay inactive.

6. **Play fixture is a player-authored `.craft`, not a flight save and not
   random stand-ins.** The original editor writes `part` / `pos` / `rot` —
   the schema `CraftDocument` already parses. A career/quicksave `.sfs`
   uses a different PART vocabulary (`name`, `parent`, `position`,
   `rotation`); `FlightSave` currently keeps type names only and drops
   poses. Do not parse `.sfs` in this plan. The player builds a **three-part
   inline stack** (command pod, fuel tank, liquid engine), saves the craft,
   and points FreePlay at that file via a path **relative to the install
   root** (Inspector on `DemoFreePlayHost`). Never commit that file; never
   hardcode an absolute install path. Empty path → today's demo craft.

7. **GameData catalogue for that craft; demo catalogue otherwise.** Spawn
   still goes through `CraftSpawn.ToSurface` onto **our** pad (stock
   lat/lon from 011, not the original's launch site transform). Mass and
   `RESOURCE` tanks come from `PartCatalogue.FromDirectory(GameData)` when
   loading the player craft. Stock engine `MODULE`s are not `demo.engine`
   — keep the existing fallback thruster so the stack can still loft.
   Unloadable type names get a per-part placeholder. No vessel-level
   cylinder once the vessel has any part slot. Probe-fallback (no part
   list) keeps today's one cylinder. Drop the `N`-key random-root path;
   it fights the craft.

   **Persistent id naming:** the craft file's `part = <name>_<id>` token
   uses `_` as delimiter, so a catalogue type containing `_` is written
   with `.` (`mk1pod_v2` → `mk1pod.v2_4294…`). Loaders must try both
   forms against the PART name table (see `01-config-container-format.md`
   §12.6).

8. **Space drops the tail part as debris.** `StageRequested` still runs
   `Staging.ActivateStage` (inventory). If the primary vessel has more than
   one assembly part, it also splits off the **last part in document order**
   as a new vessel (`-debris`), small radial separation, poses rebased so
   each vessel's remaining first part sits at its local origin. This is a
   FreePlay visual, not a decoupler graph. Headless `--activate-stage-at`
   stays inventory-only; Headless `--decouple-at` keeps the mass-fraction
   split but must take the pose list with it. 018 replaces both with real
   staging.

9. **Split rebases each subset.** After a split, do not leave the debris
   tank at `(0, 2, 0)` relative to a point-mass that has already jumped
   10 m. Subtract the subset's first remaining part pose (assembly frame,
   after the +Y→+Z map) so each vessel is compact; the bookkeeping
   separation is the visible gap. Dock concat is allowed to stay dumb
   (names+poses appended, no frame alignment) — docking visuals are not
   this plan.

10. **Not a joint solver, not an editor, not a save loader.** Point-mass
    vessels stay point-mass. No `attachRules`, no size class, no symmetry,
    no part picker UI, no `.craft` write, no `.sfs` round-trip, no stock
    shaders, no Surface-mode change. Turning `loadRealParts` on for this
    scene is in scope (it is currently off).

11. **Render orientation conversion is a named function, not inlined.**
    Single-part vessels build their Unity `Quaternion` from
    `Quaternion.LookRotation(forward, up)` using converted direction
    vectors — they never convert a sim `Quat` directly. A multi-part
    renderer needs an actual sim-`Quat` → Unity-`Quaternion` conversion,
    which must account for the right-handed → left-handed flip (a quaternion
    does not convert between opposite-handedness systems by swapping
    components the way a vector does). Write and test this as its own named
    function (`09-simulation-core.md` §1.1.1).

## Player fixture (you do this in the original)

Not a repo file. Not a flight quicksave.

1. Sandbox (or any save). Open the **editor** (the VAB-equivalent).
2. Stack exactly three parts, inline, no extra junk: command pod (root),
   one fuel tank under it, one liquid engine under that. No radial parts,
   struts, fairings, or decouplers — three parts is the test.
3. Save the **craft**. The file is
   `saves/<save-name>/Ships/VAB/<craft-name>.craft` under the install
   (SPH folder if you built it there).
4. In FreePlay, set `DemoFreePlayHost` **Craft Path** to that path
   **relative to the install root**, e.g.
   `saves/default/Ships/VAB/ThreeStack.craft`. Play. The pad should show
   those three meshes.

If the Inspector field is empty, FreePlay keeps `content/demo-craft.craft`
(placeholders). Tests never read the player file.

## Solution

### Data flow

```
player .craft  (install, optional)     demo-craft.craft (default)
  → CraftDocument / CraftAssembly          (already)
  → WorldVessel.AssemblyParts + PartNames  (new: keep the snapshot)
  → RenderVesselSnapshot.Parts             (new: name + vessel-local pose)
  → PartVesselRenderer                     (one root, N children)
```

`DemoFreePlaySession.Create` already calls `CraftAssembly.Build` and then
stores only `partNames`. Pass the assembly through `World.AddVessel`.
When a craft path is set and the install is present, read that file and
`PartCatalogue.FromDirectory` on `GameData` instead of demo parts. Spawn
is still `ToSurface` on our pad.

The render DTO is camera-local **for the vessel origin only**. Part poses
stay in the vessel body frame (metres, +Z forward). Unity parents them.
Recomputing world-inertial per-part positions every frame is unnecessary:
the craft is rigid, the vessel is a point-mass, Factor lives on the root.

### Unity instance graph

Per vessel index:

- Root transform: today's `PosePart` (display position, `LookRotation` of
  snapshot forward/up, landed attach via `TryPlaceOnBody` /
  `TryPlaceOnSessionPad`). Scale = Factor (true metres). Mesh-vs-icon uses
  the assembly bounding size (span of part locals + ~1 m), not a single
  mesh's metres.
- Child *i*: `localPosition` / `localRotation` from `Parts[i]`. Load via
  registry clone, or a per-part placeholder (reuse `VesselDisplay` cylinder
  at a smaller scale, or a cube — pick one and use it for every failed
  slot).
- Rebuild children when the part-instance identity of that vessel changes
  (count, instance ids, or type names). Repose every frame.

When the snapshot vessel disappears, destroy the root (placeholders) and
drop registry clone references. Do not destroy templates.

### Staging / debris

`World` gains a tail-split used by FreePlay (last N parts, N ≥ 1, leave at
least one part on A). Existing `Decouple` / `Undock` mass-fraction split
must also partition the pose list the same way it partitions names, then
rebase. Tests: demo craft → Space / tail-split → two vessels, primary has
`demo.probeCore`, debris has `demo.fuelTank`, debris local origin is the
tank. Play: first Space drops the engine, second drops the tank.

> **Superseded by plan 045** (`045-flight-staging-split.md`). The tail-split
> has been replaced by a decoupler-based tree cut. Assembly poses are now
> preserved exactly on both sides (no rebase), and both vessels are
> re-anchored to their own CoM so world positions are unchanged across the
> split. `TailSplit` remains as a test helper but is no longer called from
> the flight path.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/World/World.cs` | Carry assembly parts on `WorldVessel`; split/merge/rebase; tail-split | Source of truth for every vessel |
| `sim/Presentation/RenderFrameSnapshot.cs` | Per-part render DTO on the vessel snapshot | Sim→render seam (ADR-002) |
| `sim/Presentation/SimPresentationAdapter.cs` | Fill part DTOs with +Y→+Z mapping (conjugation for orientations) | One mapping, testable |
| `sim/Presentation/DemoFreePlaySession.cs` | Pass assembly into `AddVessel`; optional craft+GameData catalogue; Space tail-splits | Spawn and FreePlay stage |
| `sim/Craft/CraftAssembly.cs` | Assembly→vessel-body helper (pos + rot, conjugation) | Shared by adapter and split rebase |
| `sim/Math/Quat.cs` | sim-`Quat` → Unity-`Quaternion` named conversion | Handedness flip for orientations |
| `tests/Periapsis.Sim.Tests/*` | Snapshot part count/offset; split rebase; Space → 2 vessels; conjugation identity test; override path with a **synthetic** craft | Accept in `dotnet test` |
| `unity/…/DemoFreePlayHost.cs` | Craft path relative to install; `loadRealParts` on | Player fixture |
| `unity/…/PartRegistry.cs` | Template + instantiate | Two of the same type |
| `unity/…/PartVesselRenderer.cs` | Vessel root + all parts; drop random-root; per-part fallback | The visible feature |
| `unity/…/VesselDisplay.cs` | Assembly-span mesh/icon on the root | One icon per vessel |
| `docs/00-project-plan.md` | 015 no longer a sketch | Standing plan |
| `unity/README.md` | Lift the "root part only" limitation | Matches Play |
| `sim/README.md` | World carries assembly parts | Implementer note |

Do not add an editor scene, a craft picker, or a second camera.

## Implementation Order

1. Assembly→vessel-body mapping + tests (demo tank 2 m along +Z; conjugation
   identity test).
2. `WorldVessel` carries parts; spawn from `DemoFreePlaySession` keeps them;
   snapshot lists them. `PartNames` still matches type names. Optional
   craft path + GameData catalogue; default remains demo craft.
3. Decouple / undock / tail-split partition and rebase. FreePlay Space calls
   tail-split after `ActivateStage`.
4. `PartRegistry` instantiate. `PartVesselRenderer` draws every part.
   Placeholders for unloadable names. Remove the random-root `N` path.
   Host: relative craft path, `loadRealParts` on.
5. Overlay / README / standing-plan wording. `dotnet test`. Sync plugins.

## Verification

### Unit (sim)

- `DemoFreePlaySession.Create` snapshot: two parts; first at local origin;
  second ≈ 2 m along +Z, not along +Y.
- Identity `rot` stays identity after the mapping (conjugation, not
  composition — see §1.1.1).
- Tail-split on the demo assembly: two `WorldVessel`s; names/poses as in
  Decisions 8–9; `CaptureFrame` has two vessels each with one part.
- Create with an explicit craft path pointing at a **synthetic** three-part
  file under `tests/` (not a stock file): snapshot has three parts in
  document order.
- Mass-fraction `Decouple` on a three-name assembly still splits names
  **and** poses (no null poses on the debris side).
- Existing `CraftAssemblyTests`, `WorldTests` dock/undock, presentation
  adapter, Headless decouple tests stay green. Headless
  `--activate-stage-at` still does not spawn a vessel.

### Play (FreePlay, user)

Cannot be delegated. After `unity/sync-plugins.ps1`:

| Check | Expect |
|---|---|
| Demo-only, pad, Factor close-up | Two placeholders, ~2 m apart along the nose (radial-out), not a single cylinder and not a sideways T |
| Install + player `.craft` (3 parts) | Command pod, tank, engine as **real meshes** on the pad, stacked like the original editor, nose radial-out |
| Install, empty craft path | Demo two-placeholder stack (no random stock part) |
| Space on the 3-stack | Engine becomes a second vessel; then tank; pod remains |
| Zoom to icon / System | One icon per vessel, not three overlapping icons at the same origin |
| Landed on pad | Whole stack sits on the pad via the existing attach; children follow the root |
| No craft files (probe fallback) | Today's single cylinder |

### Regression

Single-part vessels still draw. Surface mode (`G`) still suspends the
renderer. Demo-only does not require the player file.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Axis mapping looks wrong in Play (stack sideways or into the pad) | High (the whole feature) | Mapping is sim-side and unit-tested; Play is the confirm. If it is 90° off, fix the helper, not the renderer. |
| Assembly +X/+Z under-determined (only +Y pinned) | Medium | Do not guess — settle against corpus evidence before implementing the full rotation. The position mapping (+Y→+Z) is safe; the orientation mapping needs the missing axis info. |
| Conjugation vs composition test is not independent | Medium | Test must use a non-identity, non-180° rotation to distinguish conjugation from composition. Identity-in → identity-out alone is necessary but not sufficient. |
| `PartRegistry` clones leak or share a mesh unsafely | Medium | Templates stay; clones are per slot; destroy clones with the vessel root, not the template |
| Space-as-tail-split surprises Headless / inventory tests | Low | Only `DemoFreePlaySession` calls tail-split; Headless stage unchanged |
| GameData catalogue walk is slow at FreePlay start | Medium | Same walk `PartRegistry.ScanAvailableParts` already does; fail soft to demo craft + log if the path is missing |
| Stock engine has no `demo.engine` | Low / accepted | Fallback thruster; 016 can wire real engines |
| Player points at an `.sfs` | Low | Reject / log: this field is `.craft` only |
| Docked pair looks like two overlapping stacks | Low / accepted | Frame-aligned dock is out of scope |
| `.mu` mesh +Y vs vessel +Z (part model itself sideways) | Medium, pre-existing | Single-part FreePlay already parents the mesh with identity in a LookRotation'd GO. Do not "fix" mesh axes in 015 unless Play shows children right and the root mesh lying on its side worse than today. |
| sim-Quat → Unity-Quaternion handedness | Medium | Named function with its own test; do not inline at call sites |

## Future Enhancements

1. 016 — engine shrouds, gimbal, real thrust, exhaust effects.
2. 017 — catalogue, snap to `node_stack_*` / `node_attach`, symmetry.
3. 018 — staging UI, `.craft` write, in-engine craft picker (this plan is
   one Inspector path, not a browser).
4. Load a flight `.sfs` vessel (save PART `position` / `parent`) instead
   of a `.craft`.
5. Real decoupler graph (drop everything aft of the staged decoupler),
   replacing tail-split.
6. Per-part world pose if a joint solver ever moves children.
