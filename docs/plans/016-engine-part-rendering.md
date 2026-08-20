# 016-engine-part-rendering.md — Shrouds, gimbal, real thrust, and exhaust

**Status: SKETCH.** Not a ready-to-implement plan. No task doc. Assumes 015 (multipart vessel
rendering works). Informed by `18-engine-part-data.md` (mounting topology, `ModuleJettison`,
`ModulePartVariants`, `ModuleGimbal` — all corpus-validated across 58 engine parts).

## Goal

When a stock engine part is on a vessel, you see: the correct shroud mesh (hidden when something
is attached to the bottom node), the nozzle gimbals with steering input, real thrust values from
the engine's `maxThrust` / `atmosphereCurve` instead of the 61.3 N fallback, and a visible exhaust
effect at the thrust transform when the engine is firing. Textures on engine parts work the same
as any other part (already handled by 015's registry path); this plan is about the engine-specific
visual and behavioural layer on top of that.

## Why this is its own plan

015 renders every part as a static mesh. Engines are not static — they have shrouds that appear
and disappear, nozzles that tilt, thrust that varies with altitude, and exhaust that should be
visible. The data for all of this is now specified (`18-engine-part-data.md`), but none of it is
parsed, preserved, or rendered yet. The fallback thruster (61.3 N, 250 s ISP, fixed values) is
the only thing that fires today. This plan closes that gap without building an editor (017) or
a craft writer (018).

## Likely contains

### Block 1 — Preserve `.mu` object names

The `.mu` reader currently discards per-object name strings (`_ = r.ReadString()` in both
`MuReader.cs` and `MuMeshExtractor.cs`). Every transform name in doc 18 (`obj_gimbal`,
`thrustTransform`, `fairing`, `Shroud2x2`, …) is a cfg-only string today — there is no way to
match it to a mesh object. Fix: keep the name when reading, carry it through `ModelExtract` /
`MeshData` into a per-object name table. Small change in `data/Model/`, no sim impact.

### Block 2 — Parse stock engine modules

`DemoEngineModule.cs` already reads `maxThrust` from `ModuleEngines`/`ModuleEnginesFX`. Extend
to a proper `StockEngineSpec` record:

- `maxThrust` (kN, stock units — already read)
- `atmosphereCurve` (keyframes: altitude or pressure → ISP multiplier, or just the two key
  values `key = 0 <vacuumIsp>` / `key = 1 <seaLevelIsp>` that cover most engines)
- `thrustVectorTransformName` (the transform the exhaust and gimbal reference)
- `propellants` (name + ratio pairs from `PROPELLANT` sub-nodes)
- `EngineType` (LiquidFuel, SolidFuel, etc. — determines resource drain behaviour)

Parse from `PartDefinition.SourceNode` (already retained). No new file format; the config
parser already handles `MODULE` / `PROPELLANT` / `atmosphereCurve` nested nodes.

### Block 3 — Parse `ModuleJettison` (shroud/fairing)

Per doc 18 §3: 29 of 58 engines carry a `ModuleJettison`. Fields to extract:

- `jettisonName` — comma-separated mesh object name(s) to hide/detach
- `bottomNodeName` — the attach node whose occupancy gates shroud visibility
- `isFairing` — `True` (27 of 30) = base shroud; `False` = special (nuclear side panels, intake cowl)

Store on the part definition alongside the engine spec. The shroud mesh names from cfg must
match object names in the `.mu` hierarchy (Block 1) — if no match, log and skip (degrade
gracefully, not a hard failure).

### Block 4 — Parse `ModuleGimbal`

Per doc 18 §5: 35 of 58 engines carry a `ModuleGimbal`. Fields to extract:

- `gimbalTransformName` — the mesh object to rotate
- `gimbalRange` — uniform cone half-angle in degrees (every stock engine; no per-axis cases)
- `gimbalResponseSpeed` + `useGimbalResponseSpeed` — animation speed (newer parts only)

Must check for commented-out blocks (doc 18 §5.3 — `liquidEngineLV-1_v2` ships a disabled
gimbal that a structural-presence check would wrongly activate).

### Block 5 — Wire real engine thrust (replace fallback)

`DemoFreePlaySession.Create` currently falls back to `DemoEngineModule.CreateFallbackThruster()`
when no `demo.engine` module is found. Change the lookup order:

1. Try `demo.engine` (synthetic demo parts — keep working as today).
2. Try stock `ModuleEngines` / `ModuleEnginesFX` — use `maxThrust` and `atmosphereCurve` to
   build a `SimpleThruster` with the correct vacuum ISP and mass flow.
3. Fall back to the 61.3 N thruster only when neither is found.

`atmosphereCurve` → ISP at altitude: most stock engines have two keyframes (vacuum at 0,
sea-level at 1). Linear interpolation between them is sufficient for v1; the full curve
format (arbitrary key count) can wait.

Resource drain: use the `PROPELLANT` ratios + `maxThrust` to compute mass flow, honouring
`flowMode` semantics already in `sim/Resources/`.

### Block 6 — Shroud visibility in FreePlay

When a vessel is assembled (015 already carries the assembly part list), check each engine
part's `ModuleJettison.bottomNodeName`: if any other part in the assembly is attached to that
node, hide the shroud mesh(es) named in `jettisonName`. Implementation in
`PartVesselRenderer` — after cloning the part template, find the named child objects and
`SetActive(false)`.

For `ModulePartVariants` (20 of 58 engines): the variant determines which shroud mesh is
visible. Default to the first variant's selection; full editor variant switching is 017.

### Block 7 — Gimbal animation

When the engine is firing and the player is steering, rotate the `gimbalTransformName` object
within the `gimbalRange` cone. Input comes from `FlightControls` (already produces pitch/yaw/roll
steering values). The gimbal transform is a child of the part's root GameObject — find it by
name (Block 1), apply a local rotation clamped to the cone.

When gimbal and thrust transform share a name (doc 18 §5.2 — confirmed on several engines),
rotating the gimbal automatically carries the thrust direction. This is the intended mechanism.

### Block 8 — Exhaust visual effect

Minimal v1: a small particle system or additive-blended quad at the thrust transform position,
scaled by throttle. The cfg's `fx_*` keys (`fx_exhaustFlame_yellow`, `fx_exhaustSparks_flameout`,
etc.) are already in the census data but decoding the full `EFFECTS` / `PREFAB_PARTICLE` system
is a separate, larger plan. For 016: a procedural placeholder (colour + size from engine type:
yellow for atmospheric, blue for vacuum, white for nuclear) attached at the thrust transform.

## Depends on

- 015 (multipart vessel rendering — you need the part hierarchy to find shroud/gimbal objects).
- `18-engine-part-data.md` (the data spec this plan implements against).
- Block 1 is a prerequisite for Blocks 3, 4, 6, 7, 8 (all need named object lookup in the mesh).

## Open questions (for the real plan)

- Does `atmosphereCurve` need full keyframe interpolation, or are two-keyframe (vacuum/sea-level)
  engines the entire stock roster? (Doc 18 doesn't enumerate the curve shapes — needs a census.)
- Shroud occupancy: which side shows the shroud? Doc 18 §3.2 holds this at `[H]` — the natural
  reading (shroud shows when bottom node is empty) needs a behavioural observation to confirm.
- Gimbal response: instant clamp to input, or `gimbalResponseSpeed`-based lerp? The two paths
  (instant vs animated) produce different visual feel.
- Exhaust effect: procedural placeholder (this plan) vs decode `EFFECTS`/`PREFAB_PARTICLE` from
  cfg (much larger scope, probably its own plan).

## Out of scope here

- Editor catalogue, snap-to-node, symmetry (017).
- `.craft` writer, staging UI, craft save/load (018).
- Full `EFFECTS` / `PREFAB_PARTICLE` decode (separate plan if pursued).
- Engine plate shrouds (doc 18 §3.4 — structural decouplers that shroud engines below them;
  different part family, can wait).
- Per-part drag cubes, reentry heating shaders (§4.2 of project plan).
- The fuel-tank-with-embedded-engine outlier (doc 18 §1.1 — recorded, not explained).
