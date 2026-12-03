# 1859: remaining Kopernicus digest items on the 1857 integration (partial)

**Status:** on branch `1859-kopernicus-final` (worktree `C:/tmp/p1859-kp`, removed after the run). Committed locally, not pushed, not merged. **Not finished:** the four targeted digest items are not all gone, and the fixes exposed further missing members. Base: `1857-last-kopernicus-far` (`5e3f1eb7`).

## Digest, measured with `-harness launch`

Command: the brief's modtest install and 60-entry mod list, `PERIAPSIS_MODHOST_NATIVE=1`, `-mod-log info`, `--max-fps 30 --audio-driver Dummy --log-file`, fresh `-saves`, temporary `-content-settings`, TEMP and TMP under `C:/tmp/p1859-temp`. Run folder `C:/tmp/p1859-run1`.

| run | `modExceptions.total` | altitude at end |
|---|---|---|
| 1857 final (before this plan) | 18 | 4,029.31 m |
| 1859 run 1 | 41 | 4,029.3074 m (unchanged; no flight physics touched) |

Run 1 groups, by count (from `harness-launch.json`):

| n | group |
|---|---|
| 10 | `RuntimeUtility.AtmosphereLightPatch`, MissingFieldException: `AtmosphereFromGround.mainCamera` |
| 10 | `KopernicusStar.LateUpdate`, MissingFieldException: `Sun.sunRotationPrecisionMapView` (and `Sun.useLocalSpaceSunLight`, 1) |
| 10 | `KopernicusSunFlare.LateUpdate`, MissingMethodException: `UnityEngine.LensFlare.set_fadeSpeed` |
| 2 | `ShadowMan.Utils.FixSunsCoronaRenderQueue`, NullReferenceException (still present) |
| 1 | `RuntimeUtility.PatchStarReferences`, NullReferenceException (still present, from `PatchContracts`) |
| 1 | `RuntimeUtility.ApplyFlagFixes`, MissingFieldException (`PSystem.mainToolbarSelected`) |
| 1 | `KopernicusStar.Awake`, MissingFieldException; `KopernicusSunFlare.Awake`, MissingFieldException; `KopernicusStar.Start`, MissingFieldException (per the JSON; the first is the `Sun.light`-typed reflection or a field named in the log, not yet traced) |
| 1 | `GameEvents.OnKSCFacilityUpgraded` field missing (in the log) |
| 2 | `Camera.onPreCull` field missing (in the log) |
| rest | TweakScale sanity coroutines (not in this plan) |

Before this plan, the digest had `OrbitRendererBase/DrawIcons` (10), `PSystem.systemScale` (1) and the two NRE groups (2, 1). In run 1:
- `OrbitRendererBase/DrawIcons` TypeLoadException: **gone** (enum and `drawIcons`/`drawMode` fields added).
- `PSystem.systemScale` MissingFieldException: **gone** (field added; `ApplyStarPatchSun` now runs past it).
- `ShadowMan.FixSunsCoronaRenderQueue` NRE (2): **still present**.
- `PatchStarReferences` NRE (1): **still present**.

## What was changed

- **`OrbitRendererBase`** (`modhost/Stubs/Assembly-CSharp/StockTypesLoadable.cs`): nested enums `DrawMode` (`REDRAW_AND_RECALCULATE`) and `DrawIcons` (`ALL`), with the names Kopernicus's source uses. Fields `drawMode`, `drawIcons`, `lowerCamVsSmaRatio`, `upperCamVsSmaRatio`, `discoveryInfo`, `nodeColor`, `orbitColor`; method `SetColor`. Types and member names checked against `modsigs` output. **The numeric values of the enum members are not verified** (only names); the other stock members are not modelled.
- **`PSystem.systemScale`** (double, 1.0).
- **`SunFlare`**: static `Instance` made on first read (as `Sun.Instance`), fields `AU`, `brightnessMultiplier`, `sun`, `brightnessCurve`, `sunFlare`, `target`, `sunDirection`. New `UnityEngine.LensFlare` stand-in (`Rendering.cs`).
- **`Sun`**: a private `Light` field, set on the placeholder, so the reflection in `KopernicusStar.Awake` finds a field of that type.
- **`NativeWorld.EnsureSunInstance`** also sets `SunFlare.Instance.sun`.

## Why the NREs are still there

`ShadowMan.Utils.FixSunsCoronaRenderQueue` and `RuntimeUtility.PatchStarReferences` both call `KopernicusStar.GetBrightest(body)`. In the non-multi-star branch that returns `null` while `KopernicusStar.Stars` is null. `Stars` is filled only by `KopernicusStar.Awake`, which is reached only when `ApplyStarPatchSun` creates the star component. The `systemScale` fix lets that path run, so a star now exists, but the star's own `LateUpdate`/`Awake`/`Start` then throw on the missing members listed above, and the NREs remain. These are the follow-on members the brief asked to iterate on; they were not reached in this run's time.

## Tests

`modhost/Tests/KopernicusStandInTests.cs` gains five (class now 42, all passing): `SunFlare.Instance` takes the host's star and is made once; the placeholder is readable before the host sets a star; `PSystem.systemScale` defaults to 1; the orbit renderer keeps its colour and draw settings.

Native tests: `KopernicusStandInTests` **42 passed, 0 failed**. The full native suite and the quick tier with `PERIAPSIS_KSP_INSTALL` were not run (time cap).

## Build

`dotnet build godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors.

## Open (next plan)

1. `KopernicusStar`/`KopernicusSunFlare` `LateUpdate` and `Awake`/`Start`: add `Sun.sunRotationPrecisionMapView`, `Sun.useLocalSpaceSunLight`, `AtmosphereFromGround.mainCamera`, `UnityEngine.LensFlare.fadeSpeed` (setter), `PSystem.mainToolbarSelected`, `GameEvents.OnKSCFacilityUpgraded`, `Camera.onPreCull`. Check each with `modsigs` and the Kopernicus call sites.
2. Re-run `-harness launch` and trace `FixSunsCoronaRenderQueue` and `PatchStarReferences` NREs once `Stars` is populated.
3. TweakScale sanity coroutines (4), not in this plan.
