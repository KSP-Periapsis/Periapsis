# Plan 1769: Procedural Parts (procedural tanks, SRBs and structural parts) on the native mod layer

**Status:** partly done on branch `mod-procparts` (owner's request, 2026-11-18). The DLL loads, its part modules instantiate on the pad, and the
exceptions the start-up logs are down from 23 to 4 (all four are known and pinned by a test). The parts do not yet build their shapes: their
texture sets are not found, so the procedural mesh, the mass and the fuel are not produced. The editor resize, the head's drawing of the built
mesh and the harness screenshots are not done (see Not done).

## Problem

Procedural Parts (KSP-RO/ProceduralParts) is a popular mod: its tanks, solid rocket boosters and structural parts take a diameter and a length
and build their own mesh. Before this plan its DLL was never opened in the native host (the census showed 60 stand-in members missing and 66
methods that fail to compile), and its parts had no working shape.

## What was installed

| Item | Value |
|---|---|
| Mod | Procedural Parts 2.8.0.0, `GameData/ProceduralParts` (`ProceduralParts.version` KSP_VERSION_MAX 1.12.99; the release is the latest, not a pre-release) |
| Source | GitHub release `KSP-RO/ProceduralParts` tag `v2.8.0.0`, asset `ProceduralParts-v2.8.0.0.zip` (`https://github.com/KSP-RO/ProceduralParts/releases/download/v2.8.0.0/ProceduralParts-v2.8.0.0.zip`) |
| Size | 3,815,589 bytes; SHA-256 `2a306673f3094f431f855ce8ad738061b7cfd85183492938b905ff32ee12b45e` |
| Dependency 1 | ROUtils 1.2.0.0 (`KSP-RO/ROUtils` tag `v1.2.0.0`), 46,954 bytes, SHA-256 `3118abbe9cbf61cbaa6f395d3bf0786ed402a8eaa54833799869dd57fdc99d39` (new in 2.8.0.0; `ROUtils.version` KSP 1.12.x) |
| Dependency 2 | ModuleManager 4.2.3 (`sarbian/ModuleManager` tag `v4.2.3`), 58,463 bytes, SHA-256 `100ae8dc1d3ab13ba15309633fe9cd15c9b54d7a50a9c779ebdf61c143b94c2a` |
| Dependency 3 | KSPCommunityFixes 1.41.1 (`KSPModdingLibs/KSPCommunityFixes` tag `1.41.1`), 535,663 bytes, SHA-256 `3b63c37d7da9ec0c93063374df1c7a365b02fa66ad6b033c7a2b6ae6ff18215e` |
| The copy | `C:\tmp\pp1-install`: a copy of the reference install (4,508 files) with those four folders added (`ProceduralParts`, `ROUtils`, `KSPCommunityFixes`, `ModuleManager.4.2.3.dll`). The download folder is `C:\tmp\pp1-dl`. Both are removed before the report. |

The CKAN entry lists ModuleManager, KSPCommunityFixes and ROUtils as dependencies, and the release notes name ROUtils as new in 2.8.0.0.

## Census (before and after)

`ModLoadCensusTests` over the copy (`PERIAPSIS_CENSUS_OUT`). The test's corpus gate now accepts a copy with `GameData/ProceduralParts/Plugins`.

| DLL | Types loaded | Methods compiled | Stand-in refs present |
|---|---|---|---|
| `ProceduralParts.dll` (before) | 87 of 87 | 689 of 755 | 634 of 694 (60 missing) |
| `ProceduralParts.dll` (after) | see Outcome | | |

The 60 missing members were the ones the mod's methods bind to: `AttachNode.breakingForce`, `AttachNode.FindOpposingNode`, `Part.FindAttachNodeByPart`,
`Part.variants`, `Part.isClone`, `Part.orgPos`, `Part.SetResource`, `AvailablePart.iconPrefab`, `GameEvents.onTimeWarpRateChanged`,
`GameParameters.AdvancedParams.PartUpgradesInSandbox`, `UI_Control.onSymmetryFieldChanged`, `Mathf.Ceil`, `Vector2.Dot`, `Vector2.Normalize`,
`Quaternion.normalized`, `Quaternion` `==`/`!=`, `Mesh.RecalculateTangents`, `MonoUtilities.RefreshPartContextWindow`, `ModuleEngines.SetupPropellant`,
`ModuleGimbal.gimbalTransformName`, `ConfigNode.CreateObjectFromConfig`, `ConfigNode.SetValue(string, Vector4, bool)`, `BaseField.SetValue`.

## What was built

- **Dependency rule (`modhost/Runtime/NativeModLoader.cs`).** `Ionic.Zip` is a game-side assembly (`KSP_x64_Data/Managed`), so a DLL referencing it
  (ROUtils) was held back as "needs Ionic.Zip". It is now in the game-side names, with the other game names the rule already accepts.
- **Stand-ins.** Partial declarations so the new members join the existing types:
  `modhost/Stubs/Assembly-CSharp/PartShapeMembers.cs` (the part, node, event, variant and editor members above; `FindOpposingNode` follows the attached part's
  node back to this part, `FindAttachNodeByPart` searches the part's nodes; the others are the engine's names with the stand-in's default values),
  `modhost/Stubs/UnityEngine.CoreModule/ShapeMathMembers.cs` (`Vector2.Dot`, `Vector2.Normalize`, `Quaternion.normalized`, the quaternion comparisons with
  Unity's 1e-6 dot test, `ToAngleAxis`, `Mathf.Ceil`, `Mesh.RecalculateTangents` as a no-op [H]). The classes that are now partial: `AttachNode`,
  `Vector2`, `Quaternion`, `AdvancedParams`, `UI_Control`, `AvailablePart`, `MonoUtilities`, `ModulePartVariants`.
- **Typed texture lookup (`Stubs/UnityEngine.CoreModule/Camera.cs`).** `Resources.FindObjectsOfTypeAll(Type)` returned `Object[]`, so the caller's
  `as Texture[]` was null. It now returns an array of the requested type (the engine's behaviour).
- **Editor icon prefab (`modhost/Runtime/NativeWorld.cs`).** `AvailablePart.iconPrefab` is set for each part a host builds: an `icon` object with a `model`
  child holding the part's model objects (the same .mu roots). Procedural Parts finds its icon's meshes by name in its start.
- **Probe (`modhost/Tests/ProceduralPartsFromDllTests.cs`, corpus-gated).** Two tests: the DLL loads with its folders and registers its 8 part module
  classes; `proceduralTankLiquid`, `proceduralStackDecoupler` and `proceduralHeatshield` start on the pad with their DLL modules (11, 4 and 3 modules),
  and the only logged exceptions are the known ones (below). The test prints the exceptions with their first frames in the mod's own source lines
  (the release's `.pdb` carries them).
- **Corpus gate (`modhost/Tests/DMagicFromDllTests.cs`).** `ModRoot()` accepts a copy with `GameData/ProceduralParts/Plugins`, so the census test runs on it.

## Outcome

- **Load.** `ProceduralParts.dll`, `ROUtils.dll`, `KSPCommunityFixes.dll` and `ModuleManager.4.2.3.dll` load with 0 types failing; 17 part module
  classes register (the mod's 8 used by the parts, and the shape classes of its other parts).
- **On the pad.** The three probe parts instantiate their DLL modules: 11, 4 and 3 modules. Exceptions logged while they start, before this plan 23, now 4:
  - 3 `NullReferenceException`/`InvalidOperationException` chains in `LegacyTextureHandler` and `ProceduralPart.UpdateTexture` ("Sequence contains no
    elements"): the texture set the part names (`STRETCHYTANKTEXTURES`, `STTextures.cfg`, texture `ProceduralParts/Parts/sides`) is not found, because
    the texture objects of the GameData folder are not loaded in the host. Known, see Not done.
  - 1 `ModuleManager.ElectionAndCheck` ("Sequence contains no elements") in ModuleManager's `Awake`: its patch election finds no patch files in the
    host (the sim applies the patches; the DLL is loaded only because KSPCommunityFixes and ROUtils name it as a dependency). Known.
  - The test pins these four: any other exception fails it.
- **Harness, screenshots, editor resize, mass and fuel: not done.** See below.

## Not done

- **Texture objects.** The texture sets need a `Texture` whose `name` is the GameData url without extension (`ProceduralParts/Parts/sides`), and a
  `GameDatabase` texture of that url. Nothing creates them in the host. Until they exist, the part's shape step (`InitializeMeshes`, the
  attachment nodes, the tank mass, the fairing) does not run.
- **The procedural mesh and its drawing.** The mod writes its vertices and triangles into the part's mesh (`SidesMesh`, `EndsMesh`). The head draws
  the part from its .mu model only. A seam for a mod's own mesh (the object, its vertices, triangles and uvs, and its attach node positions) to the
  head is not built.
- **Mass and fuel.** `TankContentSwitcher.UpdateTankMass` and the resource amounts follow from the shape; not measured.
- **The editor resize** (a diameter and a length change through the part window) and the **save and load** of a resized tank.
- **Harness screenshots** (default and resized tank) and the **compatibility row** in `sim/Docs/ModCompatibilityNotes.cs` (added with this plan;
  status `Broken`: the parts load and instantiate, but their shapes are not built).
- The `docs/43` table is generated from the owner's full copy and was not regenerated here.
