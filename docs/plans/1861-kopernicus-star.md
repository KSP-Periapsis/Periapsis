# 1861: Kopernicus star follow-on members (on 1859, digest 41 to 16)

**Status:** on branch `1861-kopernicus-star` (worktree `C:/tmp/p1861-kp`, base `1859-kopernicus-final`). Committed locally, not pushed, not merged. **Partly finished:** the digest is under 18 and every named member is provided, but the sun-flare `LateUpdate` NRE, the star's `Start` index error and one early corona NRE remain (see "Open").

## Quick tier, as the branch stood

Run first, before any change (1859 did not run it). `PERIAPSIS_KSP_INSTALL="<Kerbal Space Program>" dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: three `Passed!` lines, zero failures, zero warnings (ModHost native 224, Data 1335, Sim 6192). No failure to fix. The quick tier after the change is in the Outcome.

Quick tier after the change (`PERIAPSIS_KSP_INSTALL` set): `Passed!` 246 (ModHost native), 1335 (Data), 6192 (Sim, 1 skipped); zero failed; the Godot head builds with 0 warnings.

## Digest, measured with `-harness launch`

Same command as 1859 (modtest install, the 60-entry mod list, `PERIAPSIS_MODHOST_NATIVE=1`, `-mod-log info`, `--max-fps 30 --audio-driver Dummy --log-file`, fresh `-saves`, temporary `-content-settings`, TEMP and TMP under `C:/tmp/p1861-temp1`).

| run | `modExceptions.total` | altitude at end |
|---|---|---|
| 1859 run 1 (base) | 41 | 4,029.3074 m |
| 1861 run 2 (stand-ins for the named members) | 38 | 4,029.3074 m |
| 1861 run 3 (`Sun.sunFlare`, `SunlightEnabled`, `IVASun`) | 27 | 4,029.3074 m |
| 1861 run 4 (`ScaledSpace` child per body, `Flare`, `useMipMap`, `SetGlobalVector`) | 28 | 4,029.3074 m |
| 1861 run 5 (`fadeStart`, sun-flare fields) | 27 | 4,029.3074 m |
| 1861 run 6 (map-object `Renderer`, `Camera.AddCommandBuffer`, `fadeEnd`) | 26 | 4,029.3074 m |
| 1861 run 7 (map-object `SphereCollider`, `FlightGlobals.getUpAxis`) | 26 | 4,029.3074 m |
| 1861 run 8 (`Sun.localTime`) | 26 | 4,029.3074 m |
| **1861 run 9 (`Light.shadowStrength`), final** | **16** | **4,029.3126 m** |

Altitude: the final run is 0.005 m above base (4,029.31 m, the same to a centimetre). The flight physics is not touched.

Final run 9 groups (from `harness-launch.json` in `C:/tmp/p1861-run9`):

| n | group |
|---|---|
| 10 | `KopernicusSunFlare.LateUpdate`, NullReferenceException (open, see below) |
| 1 | `ShadowMan.Utils.FixSunsCoronaRenderQueue`, NullReferenceException (open, early in start-up) |
| 1 | `KopernicusStar.Start`, IndexOutOfRangeException (open) |
| 4 | TweakScale / TweakScaleCompanion sanity coroutines (not this plan) |

The named members of the brief are gone from the digest: `Sun.sunRotationPrecisionMapView`, `Sun.useLocalSpaceSunLight`, `AtmosphereFromGround.mainCamera`, `LensFlare.fadeSpeed`, `PSystem.mainToolbarSelected`, `GameEvents.OnKSCFacilityUpgraded`, `Camera.onPreCull`, and `PatchStarReferences` (its NRE is no longer raised). `ShadowMan.FixSunsCoronaRenderQueue` went from 2 to 1 (below).

## Why `KopernicusStar.GetBrightest` returned null (the Awake question)

`KopernicusStar.Awake` **does run** when the star is added: the host's `EngineRuntime.Attached` wakes an active behaviour at once (`Wake` sends `Awake`). In run 1 it ran and threw `MissingFieldException` (`Sun.light`-typed reflection and then the members the star's `LateUpdate` reads). `Send` records a throw and carries on, so the body stopped before `Stars = new List<KopernicusStar>()` and `Stars.Add(this)`. Its `Stars` list stayed null.

IL reading of the public Kopernicus DLL (the operands only, no source) shows `GetBrightest(CelestialBody)` returns null when `Stars` is null, and the corona fix then does `ldfld Sun::sun` on that null. Once `Awake` completes (no `KopernicusStar.Awake` entry in the digest since run 2), `Stars` is filled. A test pins that `AddComponent` on an active object runs `Awake` at once (`AddComponent_on_an_active_object_runs_Awake_at_once`).

## What changed (`modhost/Stubs`, `modhost/Tests`)

- `Sun`: `sunRotationPrecision`, `sunRotationPrecisionDefault`, `sunRotationPrecisionMapView` (int), `useLocalSpaceSunLight` (bool), `target` (Transform), `scaledSunLight` (Light), `sunFlare` (LensFlare), `fadeStart`, `fadeEnd`, `localTime` (float). The placeholder Sun makes a light, a scaled light and a flare.
- `SunFlare`: `sunlightEnabled` and `SunlightEnabled(bool)`; the placeholder makes its lens and target.
- `AtmosphereFromGround`: `mainCamera` (Transform), `dawnFactor`, `lightDot` (float).
- `PSystem.mainToolbarSelected` (int).
- `LensFlare`: `fadeSpeed`, `brightness`, `color`, `flare` (type `Flare`, new, a `UnityEngine.Object`).
- `Light`: `cullingMask` (int), `shadowStrength` (float).
- `RenderTexture.useMipMap` (bool); `CommandBuffer.SetGlobalVector(int, Vector4)`; `Camera.AddCommandBuffer(CameraEvent, CommandBuffer)` with a new `CameraEvent` enum (type only; values marked `[H]`); `Camera.onPreCull` (static `CameraCallback` field, delegate nested in `Camera`).
- `GameEvents.OnKSCFacilityUpgraded` (`EventData<UpgradeableFacility, int>`), `GameEvents.OnKSCStructureRepaired` (`EventData<DestructibleBuilding>`, new type).
- `ContractSystem.ContractWeights` (static `Dictionary<string,int>`).
- `GameObjectExtension.DestroyGameObjectImmediate(GameObject)`.
- `FlightGlobals.getUpAxis(Vector3d)`: the position's direction (+Y at the origin) [H: one body at the origin].
- `ScaledSpace`: `InverseScaleFactor` changed from double to float (the signature is Single; no other user in the repo); a `scaleFactor` field; `Instance` made on first read, and each read gives it one child per FlightGlobals body (ShadowMan looks the body's child up by name right after reading `Instance`).
- `CelestialBody`: `rotation` (`QuaternionD`, identity). `CelestialBody.MapObject` gets a `Renderer` and a `SphereCollider` (the map icon's; nothing drawn).
- `OrbitDriver.referenceBody` gained a setter (writes `orbit.referenceBody`).
- `IVASun` (new type, `sunT`), so the star's `Start` loads.

## Tests

`modhost/Tests/KopernicusStandInTests.cs`: 64 pass (42 before, 22 new). Each new member has a set/read test, or a behaviour test: `AddComponent` runs `Awake`; `Instance` returns one object; `getUpAxis` is the position's direction; a body's `Find` child is not null; `OnKSCFacilityUpgraded` hands the level to a handler; `onPreCull` is a delegate field; `DestroyGameObjectImmediate` destroys and takes null. The native test project `Periapsis.ModHost.Native.Tests` builds with no warnings.

## Open (the next plan)

1. **`KopernicusSunFlare.LateUpdate` NRE (10 a run).** Its IL reads, after `SphereCollider.radius`, `PlanetariumCamera.fetch.targets.Count`, then `AtmosphericScattering` and `CheckAtmoDensity`. `CheckAtmoDensity` loops `CelestialBody.orbitingBodies` and reads the body's atmosphere fields, which the stand-in bodies do not have. Needs the stand-in bodies' atmosphere data (or an early return the host can own).
2. **`KopernicusStar.Start` IndexOutOfRangeException (1).** Its IL does `GetComponentsInChildren(...)` on the scaled body and then indexes the result, so the scaled body has no `LightShifter` child. Kopernicus's star patch should add it; check the patch's order against `Start`.
3. **`ShadowMan.FixSunsCoronaRenderQueue` NRE (1, from 2).** The first call runs in `ShadowMan.DelayedInit` before `RuntimeUtility.ApplyStarPatches` has created the star, so `KopernicusStar.Stars` is still null and `GetBrightest` returns null (IL: `Stars == null` returns null). The second call (the scaled-child lookup) is fixed. Needs the host to create the star before ShadowMan's delayed init, or ShadowMan's init to wait for the star.
4. TweakScale sanity coroutines (4), not in this plan.

Method note: the member lists and call sites came from `docs/analysis-tools/modsigs` and a throwaway reader over the public Kopernicus DLL's IL (operands only). No decompiled source was read, and the public Kopernicus source was not fetched (the clone failed).
