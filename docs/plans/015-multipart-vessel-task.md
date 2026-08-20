# 015 — Multipart vessel — Task

Read [`docs/plans/015-multipart-vessel.md`](015-multipart-vessel.md) first.

**Standing rules.** Zero `UnityEngine` in `sim/` and `data/`. Unity scripts are
C# 9 (no `with` on structs, no file-scoped namespaces, no `global using`, no
raw string literals). Stop before committing. `dotnet test Periapsis.sln` after
`sim/` / `data/`; `unity/sync-plugins.ps1` before Play. No trademarks in new
prose or identifiers (`docs/06-terminology.md`); quote data literals
(`demo.probeCore`, `demo.fuelTank`) as data.

**Do not.** Build an editor, catalogue UI, snap-to-node, symmetry, or
`.craft` writer (017 / 018). Parse a flight `.sfs` (save PART `position` /
`parent`). Reconstruct poses from `node_stack_*` / `attN`. Change Headless
`--activate-stage-at` into a vessel split. Touch Surface mode. Invent a
second Factor or a second camera. Put `UnityEngine` in `sim/`. Keep the
current "skip `demo.*`, pick a random stock part for the whole vessel"
path. Use the `PartRegistry` singleton GameObject as a live instance for
more than one slot. Commit the player's craft or any game asset. Hardcode
an install path. Compose orientations as `q' = B * q` — conjugate them
(`q' = B * q * B.Inverse`). See `09-simulation-core.md` §1.1.1.

**Read first.** The plan; `docs/09-simulation-core.md` §1.1.1 (axis frames
and why conjugation, not composition); `content/demo-craft.craft`;
`sim/Craft/CraftAssembly.cs`; `sim/World/World.cs` (`WorldVessel`,
`SplitPartNames`, `Decouple`); `sim/Presentation/RenderFrameSnapshot.cs`,
`SimPresentationAdapter.cs`, `DemoFreePlaySession.cs` (Create,
`StageRequested`, `SeedAttitude`); `sim/Physics/FlightControls.cs` (body +Z
forward); `sim/Math/Quat.cs`; `data/Parts/PartCatalogue.cs`
(`FromDirectory`); `unity/…/DemoFreePlayHost.cs` (`loadRealParts`),
`PartVesselRenderer.cs`, `PartRegistry.cs`, `PartLoader.cs`,
`VesselDisplay.cs`, `PlaceholderRenderer.cs`.

---

## Block 1 — Assembly frame → vessel body

**Files:** `sim/Craft/CraftAssembly.cs` (or a small neighbour in `sim/Craft/` /
`sim/Presentation/`), `sim/Math/Quat.cs` (render orientation conversion),
`tests/Periapsis.Sim.Tests/CraftAssemblyTests.cs` (or a new test class next to it)

### Build

Two pure functions:

1. **Assembly→body position mapping:** assembly **+Y** (stack, as written in
   `.craft` `pos`) becomes vessel **+Z** (nose). A passive change of basis,
   not an active rotation.

2. **Assembly→body orientation mapping:** conjugation, `q' = B * q *
   B.Inverse`. Identity in → identity out. **Do not compose** (`q' = B * q`)
   — that turns identity into `B`.

3. **sim-Quat → Unity-Quaternion** named conversion function in `Quat.cs`.
   Accounts for right-handed → left-handed flip (quaternions do not convert
   by swapping components the way vectors do). Write and test as its own
   named function; do not inline at call sites.

**Assembly +X/+Z are not independently established** (only +Y is pinned by
corpus evidence — `node_stack_top` = `0,1,0`). The position mapping (+Y→+Z)
is safe. If the full orientation mapping requires the other two axes, settle
them against corpus evidence before implementing — do not guess.

### Tests

- Demo tank `pos = 0,2,0` → about **2 m along +Z**, ~0 on X/Y.
- `pos = 0,0,0` stays origin.
- Identity quat in → identity quat out (conjugation). **Necessary but not
  sufficient** — also test with a non-identity, non-180° rotation to
  distinguish conjugation from composition.
- sim-Quat → Unity-Quaternion: known values, handedness flip verified.

### Accept

`dotnet test` green on the new helpers. No Unity types.

---

## Block 2 — World and snapshot carry every part

**Files:** `sim/World/World.cs`, `sim/Presentation/RenderFrameSnapshot.cs`,
`sim/Presentation/SimPresentationAdapter.cs`,
`sim/Presentation/DemoFreePlaySession.cs`,
`tests/Periapsis.Sim.Tests/PresentationAdapterTests.cs`,
`tests/Periapsis.Sim.Tests/WorldTests.cs` (only if `AddVessel` call sites
need the new optional arg)

### Build

- `WorldVessel` keeps the assembly part list (instance id, type name, pose)
  alongside `PartNames`. `AddVessel` / dock merge take it optionally.
  `PartNames` remains the type-name list (same order).
- `DemoFreePlaySession.Create` already builds `CraftAssembly` — pass it in
  instead of names only.
- Optional craft path: if set, parse that `.craft` and take the part
  catalogue from a caller-supplied dictionary (tests: a tiny synthetic
  three-part file + inline catalogue). Host later passes GameData via
  `PartCatalogue.FromDirectory`. Missing path or parse failure → demo
  craft + log, do not throw past session create.
- **Persistent id naming:** when resolving part type names from the craft
  file's `part = <name>_<id>` token, try the name as-is first, then with
  `'.' → '_'` substitution (see `01-config-container-format.md` §12.6).
- `RenderVesselSnapshot` lists per-part name + **vessel-body** local pose
  (Block 1). Vessel camera-local origin / forward / up unchanged.
- Adapter maps with the Block 1 helper. Empty/missing assembly → `Parts`
  empty or null; `PartNames` as today.

### Tests

- `DemoFreePlaySession.Create` → `CaptureFrame`: **two** parts on the
  primary vessel; type names `demo.probeCore` then `demo.fuelTank`; second
  local position ≈ 2 m on +Z.
- Create with an explicit synthetic three-part craft path: snapshot has
  three parts in document order.
- Probe-fallback session (no craft files) still has a vessel; parts list
  empty/null is fine.

### Accept

`dotnet test` green. Headless still builds. No Unity types in `sim/`.

---

## Block 3 — Split, rebase, FreePlay Space

**Files:** `sim/World/World.cs`, `sim/Presentation/DemoFreePlaySession.cs`,
`tests/Periapsis.Sim.Tests/WorldTests.cs`,
`tests/Periapsis.Sim.Tests/DecoupleTests.cs` (or a new neighbour),
`tests/Periapsis.Sim.Tests/DemoFreePlaySessionFlightTests.cs`

### Build

- Mass-fraction `Decouple` / `Undock` partition the pose list the same way
  as `SplitPartNames`, then **rebase** each subset so its first remaining
  part is at local origin (Block 1 frame).
- New tail-split: move the last N parts (N ≥ 1, leave ≥ 1 on A) onto a new
  `-debris` vessel with the existing radial separation. Rebase both sides.
- `DemoFreePlaySession.Step`: on `StageRequested`, keep
  `Staging.ActivateStage`, then if primary assembly count > 1, tail-split
  N = 1. Do **not** change Headless `--activate-stage-at`.

### Tests

- Demo assembly tail-split: two vessels; A has the core at origin; B has
  the tank at origin; `CaptureFrame` after a Space-equivalent
  `StageRequested` step shows two vessels.
- Three-name mass-fraction decouple: both sides have poses, counts match
  names.
- Existing Headless decouple-at test still passes (two vessels).

### Accept

`dotnet test` green. One vessel in, Space, two vessels out, in tests.

---

## Block 4 — Registry clones + renderer

**Files:** `unity/Assets/Periapsis/Scripts/PartRegistry.cs`,
`unity/Assets/Periapsis/Scripts/PartVesselRenderer.cs`,
`unity/Assets/Periapsis/Scripts/VesselDisplay.cs`

### Build

- Registry: cache an inactive template per type; each load-for-slot
  **instantiates** a clone. Do not hand the same GameObject to two slots.
- `PartVesselRenderer`: one root per vessel index (pose / Factor / landed
  attach as today). One child per `Parts` entry (or per `PartNames` if
  `Parts` is empty but names exist — names at origin is the degrade).
  Unloadable type → per-part placeholder child, not a random stock part
  for the whole vessel.
- No vessel-level cylinder when the vessel has any part slot. Probe
  fallback (no names) keeps one `CreatePlaceholder` root.
- Remove the `N`-key random-root / stand-in cycle. The craft is the source
  of truth.
- `ApplyVisual` on the **root**, mesh span = assembly extent (or 1 m if
  unknown). One map icon per vessel.
- `FocusTarget` on the root. Rebuild children when instance identity
  changes; repose every frame. Destroy clones with the root; never destroy
  templates from the renderer.

C# 9 only in these scripts.

### Accept

Compiles in the Editor (user confirms). No `dotnet` coverage for
`unity/Assets`.

---

## Block 5 — Host: player craft path + real parts on

**Files:** `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs`,
`sim/Presentation/DemoFreePlaySession.cs` (Create arguments if not already
in Block 2)

### Build

- Inspector string: craft path **relative to the install root**. Empty =
  demo craft. If the string looks like an `.sfs`, log and ignore (use
  demo). Resolve with `ContentRootService.Roots.InstallRoot`; no baked-in
  drive path.
- When that file exists, pass it into session create with a GameData
  `PartCatalogue.FromDirectory`. `allowMissingParts` only as a last
  resort so a missing def still draws via the registry.
- Fallback thruster when no `demo.engine` (stock engines).
- `loadRealParts` default **true**. Missing install or missing craft →
  demo placeholders, not a random stock part.

C# 9 only on the host script.

### Accept

Empty path = demo two-part session in tests. Relative path + synthetic
file works in Block 2 tests. Play uses the player's file.

---

## Block 6 — Docs

**Files:** `docs/00-project-plan.md` (M2 / next-actions: 015 is a real plan,
not a sketch), `unity/README.md` (lift "root part only"; mention the
Inspector craft path), `sim/README.md` (World carries assembly parts)

### Build

Short factual updates. Do not claim M2 done. Do not mention marks.

### Accept

Wording matches Blocks 1–5.

---

## Play checklist (user)

After you have saved the three-part `.craft` and `unity/sync-plugins.ps1`:

1. Demo-only (no install / empty craft path): two placeholders ~2 m along
   the nose.
2. Install + Craft Path set: command pod, tank, engine as **real meshes**
   on the pad, stacked like the original editor, nose radial-out.
3. Space: engine becomes a second vessel; Space again drops the tank.
4. Icon / System zoom: one icon per vessel.
5. `G` Surface still works.

Stop. Do not commit.
