# Compiled Shaders — where they ship, how they are stored, and how to load them at runtime

**Status:** draft 2 (2026-10-13; draft 2 adds the implementation results of plan 216: §3.4 correction, §6.5, §8.2; §1.3, the atmosphere shaders' property lists, and a §1.1 correction added the same day for `16` §9). **Specified and corpus-validated:** every place the reference install ships a
compiled shader (§1); the storage format of the 2019-era Shader object and of the type-tree metadata needed to read
it (§3); a procedure that turns the player files' shaders into an AssetBundle the target engine loads with its
ordinary API (§5). **Demonstrated in the target engine** (Unity 6000.3.21f1, editor, Direct3D 12): the shipped core
bundle loads as-is and its 19 asset shaders all report supported (§2); the synthesised bundle loads **243 of 243**
shaders, **240** report supported and the other 3 are explained (§6). Real stock parts, rendered through the
implementation's own model loader with the original shaders swapped in, look correct (§6.3).
**Not established:** which of the two shipped revisions of the part shaders the original renders with (§2.2); behaviour on
any graphics API other than Direct3D and OpenGL Core (§8). A Windows player build was tested in draft 2 (§6.5, §8.2).

**Derived from:** the bytes of the reference install (Steam build `03190`), read by
`analysis-tools/shaderprobe <install-root> <mode>` (C#, no hardcoded path): the **243** Shader objects in the 7
`KSP_x64_Data/` SerializedFiles that carry one; all **234** SerializedFiles inside the `GameData/**` UnityFS bundles
(every one read, none failing; type trees present in all), of which **27** carry **184** Shader objects; the shared
type-tree string table in the install's own `UnityPlayer.dll` (§3.3). Engine behaviour in §6 was observed by loading the results in the implementation's own Unity
project through its editor, and nothing else.

**Deliberately not consulted:** the original's loader, renderer, or any decompilation of them; the reconstruction
project and its notes; and **the shader programs themselves**. Every compiled program blob in this document is
treated as opaque bytes: copied, never disassembled, decompiled or translated. Doing that would translate the
original's code, which `CONTRIBUTING.md` forbids (§7). Community tooling for the same formats was not used. The
UnityFS and SerializedFile layouts are Unity's own public container formats, re-derived here from the bytes, with the
oracles stated at each step. Unity's public scripting-API enums are used for two labels and marked `[P]` where used.

Confidence labels as in `04-specification-standard.md`.

Rerun (each mode prints its denominators):

```
dotnet run --project analysis-tools/shaderprobe -c Release -- <install-root> roundtrip   # §3.4 self-test
dotnet run --project analysis-tools/shaderprobe -c Release -- <install-root> oracle KSPedia/squadcore.ksp   # §3.5
dotnet run --project analysis-tools/shaderprobe -c Release -- <install-root> synth <out.bundle>   # §5
dotnet run --project analysis-tools/shaderprobe -c Release -- <install-root> props "^(Atmosphere|GroundFromSpace|Terrain/GroundFromSpace)"   # §1.3
```

---

## 0. Answer first

The original's shaders cannot be *recovered as source*, but they do not need to be. The compiled objects ship in the
user's own install, in a Unity version close enough to the target engine's that the engine still accepts them, given
a type tree. The working route has two parts:

1. **The 19 core part shaders in `GameData/Squad/squadcore.ksp` load directly** with `AssetBundle.LoadFromFile`. No
   processing is needed, but they are the *older* revision (§2.2).
2. **All 243 shaders in the player files** (`resources.assets`, `sharedassets*.assets`, …) can be wrapped, at runtime,
   into a synthetic AssetBundle that the engine loads. That needs a ~600-line reader/writer for two public Unity
   container formats (§3, §5), and nothing derived from the original's code.

Nothing is redistributed. The synthetic bundle is built on the user's machine from the user's install, and it is a
cache, not a project artefact (§7).

---

## 1. Where compiled shaders ship **[C]**

### 1.1 Player files — 243 objects, 242 names

| File (`KSP_x64_Data/`) | Shader objects |
|---|---|
| `resources.assets` | 137 |
| `sharedassets0.assets` | 38 |
| `sharedassets2.assets` | 24 |
| `sharedassets9.assets` | 21 |
| `globalgamemanagers.assets` | 13 |
| `sharedassets7.assets` | 9 |
| `sharedassets6.assets` | 1 |
| **total** | **243** (55,082,240 bytes) |

All seven files are SerializedFile version 21, Unity `2019.4.18f1`, **without type trees** (`enableTypeTree = 0`).
Names are the `m_ParsedForm.m_Name` string (§3.5); the object-level `m_Name` is empty in all 243. One name occurs
twice (`KSP/Scenery/Unlit/Transparent`, in `resources.assets` and `sharedassets0.assets`).

**Coverage of the model corpus [C]:** all **27** shader names that `.mu` materials reference (`02` §9) are present,
including the seven the core bundle lacks (`KSP/Bumped Specular (Mapped)`, `KSP/Emissive/Bumped Specular (Mapped)`,
`KSP/UnlitColor`, `KSP/Alpha/Translucent Additive`, `KSP/Lightwrapped/Specular`, `KSP/Alpha/CutoffBackground`,
`KSP/InternalSpace`). Beyond the part vocabulary the set includes 79 `KSP/*` names in all (scenery, editor gizmos,
reentry effects, screen-space masks, orbit line), 32 `Terrain/*` names (the planetary terrain family, scaled-space
planets, ocean, `Terrain/GroundFromSpace`), TextMeshPro, and Unity's own built-ins as the original's build included
them.

**Platforms [C for the values, P for their meaning]:** every one of the 243 carries exactly two compiled platforms,
values **4** and **15**. In Unity's public `ShaderCompilerPlatform` enum these are Direct3D 11 and OpenGL Core.
No Vulkan or Metal program exists in this install.

**Correction (2026-10-13).** The list above first read "32 `Terrain/*` names (…, atmosphere from ground/space)". The
two atmosphere shaders are **not** in the `Terrain/*` family: they are the top-level names `AtmosphereFromGround` and
`AtmosphereFromSpace` (§1.3). Only `Terrain/GroundFromSpace` is a `Terrain/*` relative. The draft-1 wording came from
reading the name list by theme, without checking each prefix; `props` (§1.3) lists every name it matches.

### 1.2 Bundles

| Bundle | Producing Unity | SerializedFile ver. | Shader objects | Loadable as assets |
|---|---|---|---|---|
| `GameData/Squad/squadcore.ksp` | 2019.2.2f1 | 20 | 30 | 19 (`KSP/*`, `Solid Color (Alpha)`); the other 11 are Unity/TextMeshPro dependencies outside the container |
| `GameData/Squad/KSPedia/squadcore.ksp` | **2019.4.18f1** | 21 | 30 | same CAB name as the above; the two cannot be loaded together |
| `GameData/Squad/squadcorefx.ksp` | 5.4.0p4 | 15 | 10 | all ten are TextMeshPro text shaders (§3.6) |
| `GameData/Squad/KSPedia/squadcorefx.ksp` | 5.4.0p4 | 15 | 10 | a second copy of the above |
| `SquadExpansion/MakingHistory/AssetBundles/makinghistory_assets` | 2019.4.18f1 | 21 | 48 | 6, **6 of 6 supported** as shipped (mission-editor biome/gizmo and UI shaders) |
| `SquadExpansion/MakingHistory/AssetBundles/makinghistory_scene` | 2019.4.18f1 | 21 | 10 | scene bundle, not tested |
| `SquadExpansion/Serenity/AssetBundles/serenity_assets` | 2019.4.18f1 | 21 | 24 | 0 (all are dependencies, none in the container) |
| 20 encyclopaedia pages | 2019.2 / 2019.4 | 20 / 21 | 1–2 each | UI/text shaders only |
| **total** | | | **184** in 27 files | |

The expansion bundles carry their own 2019.4 trees and are optional content. None of their shaders is in the model
vocabulary (all 27 are in the player files), so the procedure in §5 does not need them. If wanted, they can be loaded
as shipped, or their dependency shaders added to the synthetic bundle the same way.

The 15 bundle SerializedFiles built with **2019.4.18f1**, the player's own engine version, all carry a Shader type
tree with the player files' layout hash (§3.5). Any of them will do. The second `squadcore.ksp`, under `KSPedia/`, is
the one used for the oracle runs below. Selecting by hash instead (§5 step 1) picks an encyclopaedia page, and the
resulting bundle is byte-identical.

### 1.3 The atmosphere shaders' property surface **[C for the lists; [P] for type and flag names]**

*(Added 2026-10-13 for `16` §9. Read with `shaderprobe <install-root> props <name-regex>`, which prints
`m_ParsedForm.m_PropInfo.m_Props` and nothing else; the compiled programs were not opened, §7.)*

The two atmosphere shaders are **`AtmosphereFromGround`** (`resources.assets` pathId 286) and
**`AtmosphereFromSpace`** (pathId 280). Two relatives share their vocabulary: `GroundFromSpace` (291) and
`Terrain/GroundFromSpace` (309). Each of the four has 1 subshader with 1 ordinary pass, no `UsePass`, fallback `None`.

Every property's default is 0 in all four components (`AtmosphereFromGround`'s `_OffsetTransform` excepted, below),
and no property is a texture. Types use Unity's public `ShaderPropertyType` numbering (0 Color, 1 Vector, 2 Float, 3
Range, 4 Texture) `[P]`. Flags: **0 on every property of `AtmosphereFromSpace`, 2 on every property of
`AtmosphereFromGround`**. In Unity's public `ShaderPropertyFlags`, 2 is `PerRendererData` `[P]`, which fits values
set per object at run time (`16` §9.2) and nothing else in the data.

`AtmosphereFromSpace` — **19 properties**:

| Property | Description string | Type |
|---|---|---|
| `_v4CameraPos` | `Camera Position` | Vector |
| `_v4LightDir` | `Light Direction` | Vector |
| `_cInvWaveLength` | `Inverse WaveLength` | Color |
| `_fCameraHeight`, `_fCameraHeight2` | `Camera Height`, `Camera Height2` | Float |
| `_fOuterRadius`, `_fOuterRadius2` | `Outer Radius`, `Outer Radius 2` | Float |
| `_fInnerRadius`, `_fInnerRadius2` | `Inner Radius`, `Inner Radius 2` | Float |
| `_fKrESun`, `_fKmESun` | `KrESun`, `KmESun` | Float |
| `_fKr4PI`, `_fKm4PI` | `Kr4PI`, `Km4PI` | Float |
| `_fScale` | `Scale` | Float |
| `_fScaleDepth` | `Scale Depth` | Float |
| `_fScaleOverScaleDepth` | `Scale Over Scale Depth` | Float |
| `_Samples` | `Samples` | Float |
| `_G`, `_G2` | `G`, `G2` | Float |

`AtmosphereFromGround` — **27 properties**: the same 19, in the same order, preceded by

| Property | Description string | Type | Default |
|---|---|---|---|
| `_OffsetTransform` | `Offset Transform` | Vector | (0, 0, 0, **1**) |

and followed by

| Property | Description string | Type |
|---|---|---|
| `_fExposure` | `Exposure` | Float |
| `_fCamHeightUnderwater` | `Camera Depth` | Float |
| `_underwaterOpacityAltBase` | `Underwater Opacity Base` | Float |
| `_underwaterOpacityAltMult` | `Underwater Opacity Alt Mult` | Float |
| `_underwaterColorStart` | `Underwater Color Start` | Color |
| `_underwaterColorEnd` | `Underwater Color End` | Color |
| `_lightDot` | `Light dot with upaxis` | Float |

`GroundFromSpace` (19) and `Terrain/GroundFromSpace` (18) carry the same quantities **without the `_f`/`_v4`/`_c`
type prefixes** (`_CameraPosition`, `_LightDir`, `_InvWaveLength`, `_CameraHeight`, …, `_G2`), all defaults 0, flags 0;
the `Terrain/` copy lacks `_CameraPosition`. A loader binding values by name must use each shader's own spelling.

Every input is either per-frame view state (camera position/height, light direction, `_lightDot`) or a scattering
constant the published model names (wavelength, Kr, Km, ESun, g, scale depth, sample count, the two radii). None is
a texture, so all per-body appearance reaches these shaders as numbers, which is what `16` §9 looks for in the body
data. Only one material in the player files binds any of the four (`16` §9.1).

---

## 2. What loads directly, and the two revisions

### 2.1 The core bundle loads in the target engine **[C, editor]**

`AssetBundle.LoadFromFile` on `GameData/Squad/squadcore.ksp` succeeds in Unity 6000.3.21f1. `LoadAllAssets<Shader>()`
returns 19 shaders, **19 of 19** report `isSupported`, and they render lit, specular, emissive, translucent and unlit
output correctly (§6). This contradicts `08` §1.1 as written, which is corrected in place there.

### 2.2 The core-bundle and player-file copies are different revisions **[C]**

For each of the 19 names present in both, the property list and defaults as the engine reports them were compared.
**0 of 19 are identical.** The differences all run the same way:

- `_UnderwaterFogFactor` is present on **every** player copy and **absent from every** core copy;
- the translucent family gains `_Opacity` and `_Fresnel` in the player copies;
- the player copies of the lit part shaders default `_MainTex` to `gray` (core: `white`) and `_Shininess` to `0.400`
  (core: `0.078`);
- the core copies carry deferred / legacy-deferred passes that the player copies do not (§3.5: the player build
  stripped them).

`_UnderwaterFogFactor` is set on **547** of the model corpus's material records (`02` §9). The player copies
therefore match the data the models were authored against, and the core copies do not. **Use the player copies.**
Which revision the original actually binds at runtime is **not established** [H]. It is a behavioural question and is
listed in §8.

---

## 3. Formats

### 3.1 UnityFS data blocks — LZMA is used **[C]**

`08` §1.3 specifies the bundle header and directory. The block table that follows has one entry per data block:
`uint32 uncompressedSize, uint32 compressedSize, uint16 flags`, big-endian, with compression in `flags & 0x3F`. The
blocks are stored back-to-back after the blocks-info block (or right after the header when flag `0x80` puts the info
at the end) and decompress into one stream, which the node table indexes by `(offset, size)`.

**The data blocks of the core bundles are LZMA** (compression `1`), even though every blocks-info block is LZ4HC. An
LZMA block is the 5 property bytes followed directly by the range-coded stream, with no 8-byte size field. The size
comes from the block table. `08` §1.3's "no LZMA anywhere" holds for blocks-info only and is corrected in place.

### 3.2 SerializedFile, versions 15–21 **[C]**

Header, big-endian: `uint32 metadataSize, uint32 fileSize, uint32 version, uint32 dataOffset, uint8 endianness,
byte[3] reserved`. Then, in the file's endianness (little in every file here): `cstring unityVersion, int32
targetPlatform, uint8 enableTypeTree, int32 typeCount`, then the types.

**Type entry:**

```
int32   classId
uint8   isStripped                    (version >= 16)
int16   scriptTypeIndex               (version >= 17)
byte[16] scriptId                     if classId == 114 (version >= 16) / classId < 0 (version < 16)
byte[16] oldTypeHash                  -- the layout hash; §3.5 uses it as an identity check
if enableTypeTree:
  int32 nodeCount, int32 stringBufferSize
  node[nodeCount]                     24 bytes (version < 19) or 32 bytes (>= 19):
      uint16 version, uint8 level, uint8 typeFlags, uint32 typeNameOffset, uint32 nameOffset,
      int32 byteSize, int32 index, int32 metaFlag, [uint64 refTypeHash, version >= 19]
  byte[stringBufferSize]
  int32 depCount, int32[depCount]     (version >= 21; reference types instead carry 3 cstrings)
```

Nodes are a pre-order flattening; `level` gives depth. A string offset with the high bit set indexes the **shared
string table** (§3.3) instead of the local buffer.

**Object table:** `int32 count`, then per object: align to 4 (absolute file position), `int64 pathId, uint32 start,
uint32 size, int32 typeIndex`. Version < 16 stores the *class id* in place of `typeIndex` and follows it with
`uint16, int16, uint8`; version 16 follows it with `int16, uint8`. Then the script-type table (`int32 count`;
`int32 fileIndex`, align 4, `int64 localId`), the externals (`int32 count`; `cstring, byte[16] guid, int32 type,
cstring path`), for version >= 20 a reference-type table in type-entry form, and a trailing `cstring`. Object data
begins at `dataOffset + start`.

### 3.3 The shared string table **[C]**

A run of 107 NUL-terminated ASCII names, 1,152 bytes, beginning `AABB\0AnimationClip\0` and ending
`m_PrefabAsset\0`. Offsets in type trees index into it by byte position. It is located by that signature in the
install's own `UnityPlayer.dll` and not embedded anywhere in the project. Validation: every type tree in §3.4 resolves
every name through it.

### 3.4 Walking an object with its type tree **[C]**

| Node | Read |
|---|---|
| `bool`, `SInt8`, `UInt8`, `char` | 1 byte |
| `SInt16`, `UInt16` (`short`, `unsigned short`) | 2 |
| `SInt32`, `UInt32`, `int`, `unsigned int`, `float`, `Type*` | 4 |
| `SInt64`, `UInt64`, `long long`, `FileSize`, `double` | 8 |
| `string` | `int32 length`, bytes; align 4 if its `Array` child has flag `0x4000` |
| `TypelessData` | `int32 length`, bytes |
| any node whose sole child is `Array` (`vector`, `map`, `staticvector`, …) | `int32 count`, then `count` × the `Array` node's second child; align 4 if the `Array` node has flag `0x4000` |
| anything else with children | the children in order |

After any node, align to 4 if its own `metaFlag & 0x4000`. Alignment is relative to the object's start.

**Validation:** with this rule set, **59,325 of 59,325** objects in 232 bundle SerializedFiles are consumed to
exactly their declared size. All 59,325 re-serialise byte-identically through the inverse writer, after keeping
string values that are not valid UTF-8 (4 `TextAsset` objects) as raw bytes.

*Correction (draft 2, plan 216).* Draft 1 called those 232 files "version-20/21". They are versions **17–21**: by version,
207 files are v20 (11,775 objects), 15 are v21 (47,530) and **10 are v17 (20 objects)**, which draft 1's count included
under the wrong label. The two v15 files (`squadcorefx.ksp`, 30 objects) round-trip too: **234 of 234** files and
**59,355 of 59,355** objects in all, measured by the implementation's own port of the walker
(`data/Shaders/TypeTree.cs`) in a full sweep. The rule set was right; only the label was wrong, because the count was
taken over every file that is not v15 and described as if the probe had filtered on 20–21.

### 3.5 The Shader object, Unity 2019.4 **[C]**

Top-level fields:

```
string            m_Name                 empty in all 243
SerializedShader  m_ParsedForm           properties, subshaders, passes, render state, keywords; m_Name is the shader name
vector<uint>      platforms              { 4, 15 } in all 243
vector<uint>      offsets, compressedLengths, decompressedLengths
vector<UInt8>     compressedBlob         the compiled programs: opaque here and kept opaque (§7)
vector<PPtr<Shader>> m_Dependencies      fallback / UsePass targets
map<string,PPtr<Texture>> m_NonModifiableTextures    empty in all 243
bool              m_ShaderIsBaked        true in all 243
```

**Identity oracle.** The Shader type entry in the player files (which have no tree) carries layout hash
`ED2A06CE7FB8203F6EFB5AB5E0CE20D5`. The Shader type entry in `GameData/Squad/KSPedia/squadcore.ksp` carries **the
same hash, and a tree.** Applied to the player files, that tree consumes **243 of 243** Shader objects (2.8 KB to
582 KB each) to exactly their declared size.

**Falsification test, run.** The tree from `GameData/Squad/squadcore.ksp` (Unity 2019.2.2f1, hash
`BA38E7FA8C2561E09FAD219BD4B98F3B`) consumes **0 of 243**. So the oracle tells layouts apart and is not trivially
satisfied. A runtime implementation should select the tree by **hash match**, not by path.

**References.** The walker finds exactly one kind of reference in Shader objects: **307** `PPtr<Shader>`, all in
`m_Dependencies`. 88 point at another of the 243; **219** point into `Resources/unity_builtin_extra`, the original
engine's built-in resources, whose path IDs mean nothing to another engine version.

**Passes.** Across the 243 there are exactly **3** `UsePass` passes (`m_Type = 1`):
`UI/KSP/UnlitMeshStencil/FORWARD` and `Transparent/Cutout/DiffuseBack/FORWARD` resolve inside the set;
`Transparent/Cutout/Diffuse/FORWARD` resolves only into the built-ins. There are 8 `GrabPass` passes (`m_Type = 2`).

### 3.6 The 5.4-era Shader object (`squadcorefx.ksp`) **[C]**

Version-15 layout: `m_Name, string m_Script, string m_PathName, uint decompressedSize, vector m_SubProgramBlob,
vector m_Dependencies, bool m_ShaderIsBaked`. The shader is stored as ShaderLab text in `m_Script`, and its declared
name comes from that text. All 10 objects are consumed exactly. They are the TextMeshPro family
(`TextMeshPro/Distance Field`, `…/Bitmap`, `…/Sprite`, mobile and overlay variants). Every one of the ten names also
has a 2019 build in the player files. The target engine loads the bundle but reports all ten unsupported, with empty
names. **Nothing in this bundle is needed.**

---

## 4. Implementation consequences

1. **Do not use the core bundle's copies for parts** (§2.2). They are an older revision and lack
   `_UnderwaterFogFactor`.
2. **Bind every texture property a `.mu` material names**, not just `_MainTex` / `_BumpMap`. Shader defaults bite
   otherwise. `KSP/Bumped Specular (Mapped)` defaults `_SpecMap` to `white`, so an unbound spec map makes the
   specular term wash the albedo out to white. Binding the material's own `_SpecMap` makes it render correctly
   (§6.3).
3. **Set every scalar and colour property** from the material record (`02` §7). Defaults differ from what the authored
   materials use.
4. **Look shaders up in a name → Shader dictionary built from the loaded bundle.** In the target engine's editor,
   `Shader.Find` returns **none** of the bundle's shaders, including names that exist only in the bundle, and keeps
   returning the engine's own built-ins for shared names (`Standard`, `Legacy Shaders/*`, `Sprites/Default`, …) before,
   during and after the load [C, editor]. So loading the whole set does not shadow the engine's built-ins. Whether a
   built player behaves the same is [H].
5. The 219 nulled built-in references are fallbacks. Fallbacks are still honoured **by name**. Shaders with no
   `ShadowCaster` pass of their own (`KSP/Bumped Specular`, `KSP/Diffuse`, `KSP/Emissive/Specular`) cast shadows in the
   target engine (§6.4).

### 4.1 Altering what a shader does

An original shader cannot be edited. Its programs are compiled bytecode, and changing one would mean disassembling it,
which §7 forbids. Every change therefore happens **around** the original, never inside it:

| Route | Mechanism | Reach | Limits |
|---|---|---|---|
| **Change its inputs** | material properties, `MaterialPropertyBlock`, texture swaps | everything the shader exposes (`_Opacity`, `_TemperatureColor`, `_BurnColor`, `_RimColor`, `_Shininess`, …; §2.2 lists them per shader) | only the controls the original authors provided; keyword variants are limited to the ones compiled (§3.5) |
| **Replace it per material** | point that material at a project-authored shader | everything | that material needs a complete shader of the project's own; mixing per material is fine |
| **Layer a pass on top** | an extra material on the renderer (the engine redraws the last submesh with it), or a command buffer | additive glow, heat shimmer, highlight or outline, multiply darkening, decals | sees only the finished colour and depth the original wrote, not its intermediate terms (lighting, perturbed normal); each layer is another draw |
| **Post-process the image** | camera image effects | colour grading, fog, bloom, underwater tint | whole screen, not per material |

**What does not work:** calling an original from inside a project shader (`UsePass "KSP/Diffuse/FORWARD"`). The
engine resolves `UsePass` when the project is built. The original cannot be present then, because putting it in the
build would redistribute it. Composition is at the renderer level only, never inside a shader.

**Clean-room standing.** Layering over an original does not make that material's appearance independently
implemented; only replacement does. A replacement must be written from observed output (`11`), never from the
original's programs. The originals do make that easier: rendering the same part with the original and with a
candidate replacement, and comparing the images, is observation of output and is allowed. A replacement can be
iterated against the original as a visual oracle until the two match.

---

## 5. Runtime procedure — building the bundle on the user's machine

Inputs: the install root (configured, never hardcoded). Output: one bundle in a per-user cache directory, keyed by
the install's build identity and the Shader type hash. Rebuild when either changes.

1. **Find the type tree.** Read the Shader type hash from any player file's type table (§3.2). Search the
   `GameData/**` bundles for a SerializedFile whose Shader type entry has that hash **and** a tree (§3.1–3.2), and
   which also carries an AssetBundle type tree. If none matches, stop: the layout is unknown and copying
   blind is unsafe. From the same file, keep the raw bytes of the Shader (class 48) and AssetBundle (class 142) type
   entries, and its AssetBundle object as a template. In this install, hash selection searching the smallest bundles
   first lands on `GameData/Squad/KSPedia/kspedia_evaconstructionmode.ksp`. The bundle built from that template is
   **byte-identical** to the one built from `GameData/Squad/KSPedia/squadcore.ksp` [C], so the choice among matching
   files does not matter.
2. **Read every player-file Shader.** For each class-48 object, walk it with the tree (§3.4) and **refuse any object not
   consumed exactly**. Record its name and the byte positions of every `PPtr` the walk passes. Copy its bytes.
3. **Select** (all 243, or only the names the loaded models reference).
4. **Assign new path IDs** (2 upward; 1 is the AssetBundle object) and **re-point each PPtr**. Its target is the source
   file itself for file ID 0, otherwise `externals[fileId − 1]`. If that object is selected, write `(0, newId)`;
   otherwise write `(0, 0)`.
5. **Write the AssetBundle object** through its type tree: `m_Name` and `m_AssetBundleName` a project-chosen name;
   `m_PreloadTable` one `PPtr(0, id)` per shader; `m_Container` one `(key, {preloadIndex = i, preloadSize = 1,
   asset = PPtr(0, id)})` per shader, keys unique and project-chosen; `m_MainAsset = {0, 0, PPtr(0, 0)}`;
   `m_Dependencies` empty; the remaining fields as in the template.
6. **Write a SerializedFile:** version 21; the template's Unity version string and target platform;
   `enableTypeTree = 1`; the two raw type entries (Shader at index 0, AssetBundle at 1); the object table with each
   object 8-byte aligned in the data area; empty script-type, externals and reference-type tables; empty trailing
   string; `dataOffset` = end of metadata rounded up to 16; `metadataSize` = end of metadata − 20.
7. **Wrap it in UnityFS** (`08` §1.3): format 6, `"5.x.x"`, the same Unity version string, flags `0x40`, one
   uncompressed block, one node with flags 4 named `CAB-<32 hex>`. The name must not collide with any other loaded
   bundle, so not `CAB-2f721c13…`.
8. **Load** with `AssetBundle.LoadFromFile` (or `LoadFromMemory`), then `LoadAllAssets<Shader>()`, and build the name
   dictionary (§4.4).

The reference implementation of steps 1–7 is `shaderprobe synth`: 243 shaders from 7 files, 88 PPtrs re-pointed and
219 nulled. The result is a 55,151,133-byte bundle that reads back exactly through its own reader before it is written.
LZMA (step 1) is needed only to open the template bundle. An implementation without an LZMA decoder could instead let the
engine decompress that one bundle (`AssetBundle.RecompressAssetBundleAsync` to an uncompressed copy), which is
**untested** [H].

---

## 6. Observed in the target engine

Unity **6000.3.21f1**, built-in render pipeline, gamma colour space, **editor** on **Direct3D 12**, the implementation's
own project. Each test loaded the bundle, rendered off-screen to a texture, and unloaded with `Unload(true)`.

### 6.1 Load **[C, editor]**

| Source | Loaded | `isSupported` |
|---|---|---|
| `GameData/Squad/squadcore.ksp`, as shipped | 19 | **19** |
| `GameData/Squad/squadcorefx.ksp`, as shipped | 10 | 0 (§3.6) |
| synthetic bundle of all player-file shaders (§5) | **243** | **240** |

The three unsupported shaders, each explained from its own data (`shaderprobe detail`):

- `UI/Unlit/Text` has **zero subshaders**; the player build stripped it to its fallback.
- `Hidden/Nature/Terrain/Utilities` has one subshader with **zero passes**, an engine utility shader.
- `Transparent/Cutout/Diffuse Double sided` consists of two `UsePass`es, and one of them targets the original engine's
  built-ins (§3.5).

None of the three is in the model corpus's vocabulary.

### 6.2 Primitive renders **[C, editor]**

On a checker-textured sphere, all of these produce lit, textured output:
- from the core bundle: `KSP/Diffuse`, `KSP/Bumped Specular`, `KSP/Specular`, `KSP/Emissive/Diffuse`,
  `KSP/Alpha/Translucent`, `KSP/Unlit`;
- from the synthetic bundle: `KSP/Lightwrapped/Specular`, `KSP/Alpha/Translucent Additive`, `KSP/InternalSpace`,
  `KSP/Alpha/CutoffBackground`, `Terrain/Scaled Planet (RimAerial)`.

`KSP/UnlitColor` renders flat `_Color`.

The gameplay-state properties (`02` §9) respond:
- `_Opacity = 0.4` blends the part toward the background;
- `_TemperatureColor` adds the heat tint;
- a dark `_BurnColor` darkens the surface.

### 6.3 Stock parts **[C, editor]**

These parts were loaded through the implementation's own part loader (its `.mu` and texture readers), then had every
material's shader swapped to the one its `.mu` record names, with the record's properties re-applied (all texture
slots bound, §4.2):
- `probeCoreCube` and `smallCargoContainer` (`KSP/Bumped Specular (Mapped)`);
- `mk1pod_v2` (`KSP/Emissive/Bumped Specular`, `KSP/Alpha/Cutoff`);
- `MpoProbe` (`KSP/Bumped Specular` with the `(Mapped)` variant).

All four render correctly: albedo, normal-map relief, specular, emissive window, cutout. Next to the same parts on the
current `Standard` mapping, the original shaders show stronger specular and normal-map detail. **Negative result,
recorded:** before the spec map was bound, the `(Mapped)` parts rendered washed-out white. That was a binding error
(§4.2), not a load failure.

### 6.4 Shadows **[C, editor]**

With a shadow-casting directional light and a receiving plane:
- `Standard`, the core `KSP/Bumped Specular`, and the player `KSP/Bumped Specular`, `KSP/Diffuse` and
  `KSP/Emissive/Specular` **cast shadows**. The player copies have only `FORWARDBASE` / `FORWARDADD` passes, so
  their caster comes from the name-resolved fallback.
- The player `KSP/Alpha/Cutoff` (passes `FORWARDBASE, FORWARDADD, PREPASSBASE, PREPASSFINAL, DEFERRED`) **casts
  none**. Whether that matches the original is open (§8).

---

### 6.5 The implementation (plan 216) **[C]**

The procedure of §5 was implemented in `data/Shaders/` (no engine API) and used by the part renderer through
`unity/.../PartShaderLibrary.cs`. **Removed with the Unity head** (plans 723 and 728, 2026-10-28; owner: "if only used by
unity, just remove it"): the Godot head draws parts with its own materials and never loads the install's compiled shaders.
The format findings above stand; the code is in git history and on branch `unity`. Measured on this install, then:

| Measurement | Result |
|---|---|
| Builder output | 243 shaders from 7 files; 88 PPtrs re-pointed, 219 nulled; template chosen by hash = `GameData/Squad/KSPedia/kspedia_evaconstructionmode.ksp`, as §5 step 1 predicts |
| Project LZMA decoder vs the public-domain reference SDK | 233 of 233 LZMA bundles, 2,229,769,525 bytes, byte-identical (full sweep, run once) |
| Editor, Direct3D 12, every shader realised | **243 loaded / 240 supported** (§6.1 reproduced) |
| Editor part check | `probeCoreCube`, `smallCargoContainer` (`(Mapped)`, `_SpecMap` bound), `mk1pod_v2` (emissive window, `KSP/Alpha/Cutoff` flag), `MpoProbe` (both variants): every texture slot the record names is bound; rendered off-screen, no white wash-out |
| Cache, cold (build) / warm (hit) | 2.9–6.8 s on a background thread / 40–140 ms |
| Opening the bundle | 7–16 ms. Realising **all** 243 shaders costs ~7–11 s in the editor, so the implementation realises them on demand by name; parts use about 15–20 |
| Windows player build (Direct3D 12, and `-force-d3d11`) | bundle opens, part construction completes, no part shader reported unsupported (§8.2) |

Two behaviours observed while wiring it, both from outside the programs:
- **`_Opacity` needs the transparent queue.** The lit part shaders blend by `_Opacity`, but they sit in the opaque render
  queue, so they draw before what is behind them and have nothing to blend with: at `_Opacity = 0.4` the part looks
  altered, not see-through. With the material's queue at 3000 (Transparent) it blends as §6.2 describes.
- **The target engine's AssetBundle module must be enabled** (`com.unity.modules.assetbundle`); without it the API does
  not compile.

## 7. The provenance contract — why this route keeps it, and what would break it

Checked against `CONTRIBUTING.md` and the absolute prohibitions:

| Rule | How this route stands |
|---|---|
| No decompiled source | None read. The formats in §3 are Unity's public containers, derived from these bytes with stated oracles. |
| No copying or translating decompiled code | The compiled programs (`compressedBlob`) are **copied as opaque bytes and executed by the engine**. Nobody reads, disassembles or decompiles them, and nothing derived from their content is written anywhere. |
| No redistribution | The synthetic bundle is built at runtime from the user's own install into a per-user cache. It is never committed, shipped, or put in a release artefact. Same standing as reading the user's `.mu` and `.dds` files at runtime. |
| No hardcoded install path | The procedure takes the install root as input, and selects the type tree by hash, not path (§5.1). |
| Trademarks | Shader names, `KSP/…` prefixes and bundle file names appear only as byte-match literals: a loader must match them. Project-chosen strings (bundle name, container keys, CAB name) must not use the marks. |

**What would break it, and must not be done:**

- disassembling or decompiling a shader program "to see what it does", including to write a replacement shader;
- committing extracted shader bytes, a synthetic bundle, or a test fixture containing either;
- describing in a spec what a shader computes, beyond what is observable from the outside (its property list and
  defaults, pass tags, and rendered output, as §2.2 and §6 do).

A clean replacement shader, if one is ever wanted, must be specified from rendered output and behavioural observation
(`11`), exactly as before this document existed.

**A shader is not a texture, and the difference is the one that matters here.** Both are the original's content,
read from the user's install at runtime and never redistributed, so on redistribution they stand the same. They
differ in kind:

- A texture is **data**. The implementation's own code decides what to do with it.
- A shader program is **code**. Loading it hands part of the frame to the original's authors' logic. The
  implementation supplies inputs (meshes, textures, property values) and the original's program decides what the
  pixels are.

Precedent exists on both sides of that line. Engine reimplementations routinely run the original's *scripts* from the
user's copy, as an interpreter would, and that is treated as using the user's content, not copying it. But the
resulting claim changes. For textures, the claim is "an independent engine that displays your game's assets". For
shaders, it is "an independent engine that runs your game's rendering code for those materials".

The clean-room rules are about what enters *this* project's source. They hold either way, provided the blobs stay
opaque (the list below). What does not hold for shader-rendered materials is any claim that their *appearance* was
independently implemented. Three practical differences follow from shaders being code:
- they are tied to an engine version and a graphics API (§8, items 2–4), which textures are not;
- the project cannot fix a bug inside one;
- they cannot be ported to a platform the original never compiled for.

This is not legal advice. Licence terms that bind the user's copy apply to its textures and its shaders alike, and
this document does not assess them.

**Owner position, 2026-10-13: the original look is acceptable for now.** Altering a material later goes through
§4.1. That is a statement about the look, not yet a recorded architecture decision. `07` is unchanged, and the
implementation (wiring `MaterialBuilder` to these shaders) still needs its own plan and approval.

**The decision this leaves open.** The runtime dependency is not new: the implementation repo's `AGENTS.md`
already treats the install as always present. What is new is that the renderer would no longer be
clean-room-written for those materials. It would execute the original's shader code, though it never copies or reads
it. That is a different claim from "the engine is independent", and the architecture record (`07`) should say which
one the project makes. This document only shows the route is technically sound and keeps the provenance rules above.
If adopted, the project's existing rule that every shader found *by name* must be always-included in the build does
not apply to these: they are never looked up with `Shader.Find` (§4.4).

---

## 8. Open questions

1. **Which revision does the original bind at runtime** — the core bundle's or the player files'? Behavioural:
   underwater fog or `_Fresnel` on a translucent part in the shipped game would show it. Until then, §2.2's data
   argument stands [P].
2. **Built player, not editor.** *Answered for Windows (draft 2, plan 216) [C, loading; rendering P].* A Windows player
   build loads the bundle with `AssetBundle.LoadFromFile`, realises the part shaders and completes part construction on
   both Direct3D 12 and `-force-d3d11`, and reports none of them unsupported. That the pixels look as in the editor was
   not captured from the player and is [P]. `Shader.Find` visibility in a player was not tested; the implementation never
   uses it for these shaders (§4.4).
3. **Other graphics APIs.** The programs exist for Direct3D 11 and OpenGL Core only (§1.1). Vulkan has none, so these
   shaders will be unsupported there [P]. Installs for other operating systems were not examined.
4. **Engine upgrades.** That the target engine accepts a 2019.4 Shader object through its type tree is engine
   behaviour, not a format guarantee. Re-run §6.1 on every engine version change and fall back to the existing
   `Standard` mapping if the supported count drops.
5. **`KSP/Alpha/Cutoff` casts no shadow in the target engine** (§6.4). Shipped-game observation would say whether the
   original does.
6. The one lost `UsePass` (§3.5, `Transparent/Cutout/Diffuse Double sided`) is outside the model vocabulary. It is
   recorded, not chased.
