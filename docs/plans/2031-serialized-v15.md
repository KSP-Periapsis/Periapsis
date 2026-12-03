# Plan 2031: serialized-file version 15 (KerbalEngineer's icons)

**Status:** done on branch `2031-serialized-v15` (not pushed). Spec: `docs/08-archives-and-audio.md` §1.5.

## Problem

The native host's bundle reader (`data/Bundles/BundleFile.cs`) accepted serialized-file versions 17 to 21 and refused the rest. Two
kinds of mod asset fail for that reason:

- KerbalEngineer's `AssetBundles/images` and `AssetBundles/prefabs` (Unity 5.4.0p4, serialized version 15). The log said
  `serialized file version 15 not handled (17 to 21 are)`, and the editor's `buildAppLauncher` button had no picture: its
  `app-launcher-icon` texture is in the images bundle.
- The stock `Squad/squadcorefx.ksp` (and its `KSPedia` copy) is version 15 too, so the same refusal applies to stock content.

FAR's `Could not find asset CountPixels` is not this problem: FAR's shader bundle is version 21, and its `CountPixels` is a
`ComputeShader` the host's object switch does not make (see `docs/plans/known-bugs.md`).

## Method

The layout differences come from the bytes of the install's bundles, not from any Unity source.

1. Census of every UnityFS container under `GameData` by serialized version (`docs/analysis-tools/shaderprobe versions`).
2. Hex dumps of the smallest version 15 node (`AssetBundles`, 4,408 bytes), with the header, type table and object table walked by hand.
3. The probe reader (`shaderprobe meta`) reads the metadata of every node and checks that it ends at `20 + metadataSize`.
4. The data reader decodes every object through its type tree and checks that each consumes its byte size exactly.

The first hypothesis misread the object record's `int32`: it is the object's type class id (a MonoBehaviour's type has a negative
class id), not an index into the type table. The decoder failed on the first version 15 file with `names type 142 of 2`, which showed it.

## Census (install `KSP-modtest`)

| Serialized version | Unity | Nodes | Note |
|---|---|---|---|
| 15 | 5.4.0p4 | 6 | KerbalEngineer's four bundles; stock `Squad/squadcorefx.ksp` and its `KSPedia` copy |
| 16 | none | 0 | no sample; stays refused |
| 17 | 2017.1.1p4, 2017.1.3p1 | 12 | read before and after |
| 20 | 2019.2.2f1, 2019.2.21f1 | 217 | read before and after |
| 21 | 2019.4.18f1 | 26 | read before and after |
| **all** | | **261 nodes in 260 bundles** | |

The 261st node is a second serialized file in `SquadExpansion/MakingHistory/AssetBundles/makinghistory_scene` (version 21). Both
readers take the first serialized node of a bundle, as before this plan.

- Probe reader: metadata ends at `20 + metadataSize` in **261 of 261** nodes [C].
- Data reader, before this plan: **254 of 260** bundles read (the six version 15 bundles refused).
- Data reader, after: **260 of 260** bundles read, **70,561 objects** decoded, every one consuming its byte size exactly [C].
  The six version 15 nodes hold 237 of those objects (the stock `KSPedia` copy included).
- Version 15 objects read in detail (the five files other than the `KSPedia` copy): 222, of which 148 non-MonoBehaviour and 74 MonoBehaviour.

## Changes

- `data/Bundles/BundleFile.cs`: versions 15 and 17 to 21 accepted, 16 refused. Version-gated type entries (no stripped byte or
  script index before 16 and 17; script hash for a negative class id before 16). Version 15 object records: the type class id is
  looked up in the type table, and the record's class id, script index and stripped byte are read (`BundleObject.ClassId` takes the
  record's class id, so a MonoBehaviour reads as 114).
- `tests/Periapsis.Data.Tests/BundleSerializedVersion2031Tests.cs` (install tier): every UnityFS bundle under `GameData` opens and
  lists its objects, with the census by version; `app-launcher-icon` decodes; version 15 MonoBehaviours keep class 114.
- `godot/Scripts/Harness/Editor/EditorCheck.ModScenes.cs`: the `editor-part-mods -mods-scene-toolbar` check gives the KerbalEngineer
  rail button's picture a check (its texture must be published with pixels) and reports it as `kerButtonPicture`.
- `docs/analysis-tools/shaderprobe`: `versions`, `meta` and `extract` modes (census and hex dumps), and the probe reader records the
  version 15 object fields and the metadata end.
- `docs/08-archives-and-audio.md` §1.5: the spec with the confidence labels and the census.
- `docs/plans/known-bugs.md`: the FAR `CountPixels` entry (a host gap, not a version problem).

## Tests

- `BundleSerializedVersion2031Tests` (install tier): 3 of 3 pass. Census: 260 bundles read, 260 of 260; `app-launcher-icon`
  38 x 38, format 5, decodes with more than a tenth of its pixels opaque.
- Data tests filtered on `Bundle` (install tier, includes the three above): 7 of 7 pass.
- Modhost bundle tests (`BundleTexture`, `Both_mod_bundles`) and the quick tier: see the hand-back.
- `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.

## Harness: `-harness editor-part-mods -mods-scene-toolbar`, full standard list

60 entries (`modhost/README.md`, the standard list), set as `PERIAPSIS_MODHOST_NATIVE_MODS` and `-mods`, `PERIAPSIS_MODHOST_NATIVE=1`,
`--resolution 1280x720 --max-fps 30 --audio-driver Dummy -harness-stall 600`, fresh run folders under `C:\tmp\p2031-runs`.

| | Before (origin reader) | After (this plan) |
|---|---|---|
| `serialized file version 15 not handled` warnings | **2** (`images`, `prefabs`) | **0** |
| KerbalEngineer rail button picture | none (`kerButtonPicture` empty) | `external-texture:7:app-launcher-icon (38x38)` |
| Scenario | failed (only the new KER check) | passed, no failures |
| `Could not find asset CountPixels` (FAR) | 2 lines | 2 lines (unchanged: a host gap) |

The picture of the rail with the KerbalEngineer icon is in the session scratchpad (`p2031-editor-rail-ker.png`).

## Not done

- FAR's `ComputeShader` (`CountPixels`): a `ComputeShader` case in `BundlePrefabs.Resolve`. Left open in `known-bugs.md`.
- Version 16: no sample in the install; refused with a message that says so.
- A bundle's second serialized node (`makinghistory_scene`): the reader takes the first, as before.
