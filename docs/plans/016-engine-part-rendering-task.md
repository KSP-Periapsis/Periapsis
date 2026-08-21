# 016 — Engine part rendering — Task

Read [`docs/plans/016-engine-part-rendering.md`](016-engine-part-rendering.md) first.
Read [`docs/18-engine-part-data.md`](18-engine-part-data.md) for the data spec this implements.

**Standing rules.** Zero `UnityEngine` in `sim/` and `data/`. Unity scripts are
C# 9 (no `with` on structs, no file-scoped namespaces, no `global using`, no
raw string literals). Stop before committing. `dotnet test Periapsis.sln` after
`sim/` / `data/`; `unity/sync-plugins.ps1` before Play. No trademarks in new
prose or identifiers (`docs/06-terminology.md`); quote data literals as data.

**Do not.** Build an editor, catalogue UI, symmetry, or `.craft` writer
(017 / 018). Decode the full `EFFECTS` / `PREFAB_PARTICLE` system (out of scope).
Parse engine plates (`EnginePlate_*` — different part family). Change Headless
thruster wiring beyond what Block 5 requires. Touch Surface mode. Invent a
second camera or a second Factor. Put `UnityEngine` in `sim/` or `data/`.

**Read first.** The plan; `docs/18-engine-part-data.md`; `data/Model/MuReader.cs`
(`TryReadObject` — object name discarded at ~line 227); `data/Model/MuMeshExtractor.cs`
(same discard at ~line 145); `data/Model/ModelExtract.cs` (`MeshData`, `ModelExtract`);
`data/Parts/PartDefinition.cs` (`SourceNode` retention); `sim/Craft/DemoEngineModule.cs`
(existing `TryReadStockEngineThrust`, `DemoEngineSpec`); `sim/Resources/SimpleThruster.cs`;
`sim/Presentation/DemoFreePlaySession.cs` (Create, thruster selection ~lines 350-430);
`unity/.../PartLoader.cs` (GameObject creation ~line 130); `unity/.../PartVesselRenderer.cs`;
`unity/.../PartRegistry.cs`; `sim/Physics/FlightControls.cs` (steering input).

---

## Block 1 — Preserve `.mu` object names

**Files:** `data/Model/ModelExtract.cs`, `data/Model/MuReader.cs`,
`data/Model/MuMeshExtractor.cs`, `tests/Periapsis.Data.Tests/MuReaderTests.cs`
(or new test class)

### Build

Add a `Name` property to `MeshData` (the name of the `.mu` object that contains
this mesh). Currently both `MuReader.TryReadObject` and `MuMeshExtractor.TryReadObject`
read and discard the object name string (`_ = r.ReadString()`). Change both to
capture the name and pass it through to `MeshData`.

`ModelExtract` does not need a hierarchy — just per-mesh names. Child objects
with their own names produce their own `MeshData` entries with their own names.
The flat list with names is sufficient for cfg→mesh name matching.

### Tests

- Parse a `.mu` file that has named objects (any stock engine part). Verify
  `MeshData.Name` is non-null and non-empty for each mesh.
- Existing tests still pass (name is additive, not breaking).

### Accept

`dotnet test` green. No Unity types.

---

## Block 2 — Parse stock engine modules

**Files:** `sim/Craft/DemoEngineModule.cs` (extend), `sim/Craft/StockEngineSpec.cs`
(new), `tests/Periapsis.Sim.Tests/StockEngineSpecTests.cs` (new)

### Build

Create `StockEngineSpec` record:

- `MaxThrustKiloNewtons` (double, from `maxThrust`)
- `VacuumIspSeconds` (double, from `atmosphereCurve` key 0)
- `SeaLevelIspSeconds` (double, from `atmosphereCurve` key 1, or same as vacuum if absent)
- `ThrustVectorTransformName` (string?, from `thrustVectorTransformName`)
- `Propellants` (list of name+ratio pairs from `PROPELLANT` sub-nodes)
- `EngineType` (string, from `engineType` — "LiquidFuel", "SolidFuel", etc.)

Add `TryParseStockEngine(PartDefinition, out StockEngineSpec)` to
`DemoEngineModule` (or a new static class). Walk `SourceNode` child `MODULE`
nodes looking for `ModuleEngines` / `ModuleEnginesFX`. Parse `maxThrust`,
`atmosphereCurve` (two-keyframe linear: `key = 0 <vacIsp>`, `key = 1 <seaLevelIsp>`),
`thrustVectorTransformName`, `engineType`, and `PROPELLANT` sub-nodes
(`name` + `ratio`).

Must reject commented-out modules (leading `//` on `name =` line — same
discipline as `18` §5.3).

### Tests

- Parse a synthetic PART node with a `ModuleEngines` block: verify all fields.
- Parse a PART with `ModuleEnginesFX`: same.
- Parse a PART with no engine module: returns false.
- Parse a PART with a commented-out `ModuleGimbal` (doc 18 §5.3): does not
  falsely activate.

### Accept

`dotnet test` green. No Unity types.

---

## Block 3 — Parse `ModuleJettison` (shroud/fairing)

**Files:** `data/Parts/EnginePartData.cs` (new, in `data/Parts/`),
`tests/Periapsis.Data.Tests/EnginePartDataTests.cs` (new)

### Build

Create `JettisonSpec` record:

- `JettisonNames` (string[] — split comma-separated `jettisonName` value)
- `BottomNodeName` (string, from `bottomNodeName`)
- `IsFairing` (bool, from `isFairing` — default true if absent)

Add `TryParseJettison(PartDefinition, out IReadOnlyList<JettisonSpec>)` —
a part can have multiple `ModuleJettison` blocks (the nuclear engine has two).
Walk `SourceNode` child `MODULE` nodes looking for `name = ModuleJettison`.

### Tests

- Parse a PART with one `ModuleJettison`: verify fields.
- Parse a PART with two `ModuleJettison` blocks: verify both returned.
- Parse a PART with no jettison: returns empty list.

### Accept

`dotnet test` green. No Unity types.

---

## Block 4 — Parse `ModuleGimbal`

**Files:** `data/Parts/EnginePartData.cs` (same file as Block 3),
`tests/Periapsis.Data.Tests/EnginePartDataTests.cs` (same test file)

### Build

Create `GimbalSpec` record:

- `GimbalTransformName` (string, from `gimbalTransformName`)
- `GimbalRangeDegrees` (double, from `gimbalRange` — uniform cone half-angle)
- `GimbalResponseSpeed` (double?, from `gimbalResponseSpeed` — newer parts only)
- `UseGimbalResponseSpeed` (bool, from `useGimbalResponseSpeed`)

Add `TryParseGimbal(PartDefinition, out IReadOnlyList<GimbalSpec>)` —
a part can have multiple gimbal blocks (twin-nozzle engine has two).
Walk `SourceNode` child `MODULE` nodes looking for active `name = ModuleGimbal`.

**Must check for commented-out blocks** — `liquidEngineLV-1_v2` ships a fully
commented-out `ModuleGimbal` (doc 18 §5.3). A commented-out block has `//`
before each key line; the module name itself may be present but inactive.
The check: if the `name = ModuleGimbal` line is preceded by `//`, skip it.
Actually, the config parser already strips comments — verify this by checking
whether commented-out MODULE blocks appear in `SourceNode.Nodes` at all. If
the parser already excludes them, no extra check needed.

### Tests

- Parse a PART with one active `ModuleGimbal`: verify fields.
- Parse a PART with two gimbal blocks (twin-nozzle): verify both returned.
- Parse a PART with no gimbal: returns empty list.

### Accept

`dotnet test` green. No Unity types.

---

## Block 5 — Wire real engine thrust (replace fallback)

**Files:** `sim/Presentation/DemoFreePlaySession.cs`,
`sim/Craft/DemoEngineModule.cs` (add helper),
`tests/Periapsis.Sim.Tests/DemoFreePlaySessionFlightTests.cs`

### Build

Change the thruster selection cascade in `DemoFreePlaySession.Create`:

1. Try `demo.engine` module (existing path — keep working).
2. Try stock `ModuleEngines` / `ModuleEnginesFX` via Block 2's `StockEngineSpec`.
   Use `VacuumIspSeconds` as ISP. Compute mass flow from `MaxThrustKiloNewtons`:
   `mdot = thrustN / (isp * g0)`. Build a `SimpleThruster` with these values.
3. Fall back to the 61.3 N thruster only when neither is found.

Add a helper `DemoEngineModule.TryCreateStockThruster(PartDefinition, out SimpleThruster)`
that parses the stock engine spec and converts to a `SimpleThruster`.

Resource drain: use the `Propellants` list from `StockEngineSpec` to determine
which resource to drain. For v1, use the first propellant with the highest ratio.
The existing `SimpleThruster` already takes a propellant name.

### Tests

- Session with a craft containing a stock engine part: thruster uses real
  `maxThrust` / ISP, not the fallback.
- Session with a craft containing only `demo.engine`: existing path unchanged.
- Session with no engine at all: fallback thruster.

### Accept

`dotnet test` green. No Unity types. Headless still builds.

---

## Block 6 — Shroud visibility in FreePlay

**Files:** `unity/Assets/Periapsis/Scripts/PartLoader.cs` (modify),
`unity/Assets/Periapsis/Scripts/PartVesselRenderer.cs` (modify),
`unity/Assets/Periapsis/Scripts/PartInstance.cs` (add named-child lookup)

**Note on terminology:** "Shroud" in this block refers to visual connector meshes
that show how to attach to the upper part — NOT fairings (jettisonable protective
covers). Fairings are handled via `ModuleJettison` data (Block 3). Shroud naming
is highly inconsistent in stock KSP (e.g., "BoatTail", "shroud", "adapter") and
there is no config module identifying them. For now, shroud visibility uses
pattern matching on common names; some shrouds may not be detected. This is
acceptable as shrouds are purely visual and do not affect simulation.

### Build

**PartLoader change:** When loading a part, create child GameObjects for each
named object in the `.mu` hierarchy instead of combining all meshes into one.
Each child gets its own `MeshFilter` + `MeshRenderer` if it has a mesh. The
root GameObject still represents the part; children are named transforms that
can be looked up by cfg-referenced names.

**PartVesselRenderer change:** After cloning a part template, if the part has
a `JettisonSpec` (Block 3), check whether any other part in the assembly is
attached to the `BottomNodeName`. If so, find the child GameObject(s) matching
`JettisonNames` and `SetActive(false)`.

**PartInstance change:** Add a method `FindChildByName(string name)` that
searches the part's GameObject hierarchy for a child with the given name.

For `ModulePartVariants` (20 of 58 engines): default to the first variant's
shroud selection. Full variant switching is 017.

### Accept

Compiles in the Editor (user confirms). Shroud meshes hidden when bottom node
occupied, visible when empty. No `dotnet` coverage for `unity/Assets`.

---

## Block 7 — Gimbal animation

**Files:** `unity/Assets/Periapsis/Scripts/PartVesselRenderer.cs` (modify),
`unity/Assets/Periapsis/Scripts/PartInstance.cs` (reuse Block 6 lookup)

### Build

When the engine is firing and the player is steering, rotate the
`GimbalTransformName` child object within the `GimbalRangeDegrees` cone.

Input comes from `FlightControls` (already produces pitch/yaw/roll steering
values in the sim). The renderer needs access to the current steering input —
add it to `RenderPartSnapshot` or pass it through the presentation adapter.

Find the gimbal transform by name (Block 6's `FindChildByName`). Apply a local
rotation: tilt toward the steering input direction, clamped to the cone
half-angle. When gimbal and thrust transform share a name (doc 18 §5.2),
rotating the gimbal automatically carries the thrust direction.

### Accept

Compiles in the Editor (user confirms). Nozzle tilts with steering input when
engine is firing. No `dotnet` coverage for `unity/Assets`.

---

## Block 8 — Exhaust visual effect

**Files:** `unity/Assets/Periapsis/Scripts/PartVesselRenderer.cs` (modify),
`unity/Assets/Periapsis/Scripts/EngineExhaustEffect.cs` (new)

### Build

Minimal v1: a procedural exhaust effect at the thrust transform position.

Create `EngineExhaustEffect` — a small component that spawns an additive-blended
quad or particle system at the thrust transform. Colour from engine type:
- Yellow/orange for atmospheric engines (default)
- Blue for vacuum-optimized engines (high vacuum ISP / low sea-level ISP)
- White for nuclear engines (`engineType` contains "Nuclear" or part name contains "LV-N")

Scale by throttle (0 = invisible, 1 = full size). Only active when the engine
is firing (throttle > 0 and propellant available).

Find the thrust transform by name: use `ThrustVectorTransformName` from
`StockEngineSpec` (Block 2). If not found, fall back to the gimbal transform
name (Block 4), then to the part's bottom-most child, then to the part origin.

### Accept

Compiles in the Editor (user confirms). Visible exhaust when engine fires.
No `dotnet` coverage for `unity/Assets`.

---

## Implementation order

Blocks 1-5 are data/sim layer — implement and test with `dotnet test` before
touching Unity. Blocks 6-8 are Unity-side — require Blocks 1-5 complete.

1. **Block 1** (preserve .mu names) — prerequisite for 6, 7, 8.
2. **Block 2** (parse stock engines) — independent of Block 1.
3. **Blocks 3 + 4** (parse jettison + gimbal) — can run in parallel after Block 1.
4. **Block 5** (wire real thrust) — depends on Block 2.
5. **Block 6** (shroud visibility) — depends on Blocks 1, 3. Requires PartLoader refactor.
6. **Block 7** (gimbal animation) — depends on Blocks 1, 4, and Block 6's PartLoader changes.
7. **Block 8** (exhaust effects) — depends on Blocks 1, 2, and Block 6's PartLoader changes.

Blocks 6, 7, 8 all depend on the PartLoader hierarchy change from Block 6.
Implement Block 6 first, then 7 and 8 can run in parallel.

## Play checklist (user)

After `unity/sync-plugins.ps1`:

1. Stock engine part on pad: shroud visible when nothing attached to bottom node.
2. Attach something to the bottom node: shroud disappears.
3. Fire engine: nozzle gimbals with steering input.
4. Fire engine: exhaust effect visible at thrust transform.
5. Demo craft (no install): fallback thruster still works, no crashes.

Stop. Do not commit.
