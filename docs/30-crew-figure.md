# The crew figure — skinned meshes, skeleton, and animation clips

**Status:** draft 3 (2026-10-18; draft 1 2026-10-13, non-legacy clip values added in §5.5; draft 2 the same day; draft 3 plan 348: bind-pose order closed §3, measured clip speeds and the pack variants §6.5, product reader §11). **Located and parsed completely.** The crew figure is not a `.mu` model: it ships
only as Unity prefabs inside `KSP_x64_Data/sharedassets0.assets` (§1). Every figure prefab there — **28** roots — has
been walked: **831 of 831** `SkinnedMeshRenderer`s parse with zero slop, have `bones == bindposes`, and resolve every
bone inside their own prefab; the skin weights pass an independent oracle on every vertex (§3). The legacy
`Animation` component (`classId 111`) and `AnimationClip` (`classId 74`) are specified (§4, §5) and consume **406 of
406** and **474 of 474** objects in the whole 39-file corpus exactly. The walking figure carries **86** clip slots per
prefab (§6); **174** distinct legacy clip objects are reachable from the 28 figure prefabs, all parse, and their curve
paths are checked against the prefab hierarchy. Facial expression is **bone-driven, not blend shapes** (§7): **0** blend
shapes on any figure mesh; expressions are non-legacy (`Mecanim`) clips on the in-cockpit figure. **Boundaries, stated
plainly:** (a) *superseded 2026-10-18:* the *values* of non-legacy clips were consumed but not decoded; they are now
decoded and checked against the clip's own first/last-value array (§5.5), so those clips can be played; (b) three curve families
(compressed rotation, Euler, object-reference) and one muscle-clip array occur **nowhere** in the corpus and are layout
`[P]`; (c) which clip plays in which state is out of scope (open question 5).
**Derived from:** the 39-file `SerializedFile` corpus of `20-unity-mesh-format.md` (all files directly under
`KSP_x64_Data/` that are not `.resS`/`.resource` payloads), reference install Steam build `03190`, Unity
`2019.4.18f1`, no type trees (`enableTypeTree=False`). Within it: 474 `AnimationClip`, 406 `Animation`, 8,507
`SkinnedMeshRenderer`, 2,156 `Mesh` objects; the figure work concentrates on `sharedassets0.assets` (358 clips, 82
`Animation`, 27 `Animator`). Also searched: every `GameData` `.mu` and `.cfg` (§1.2).
**Deliberately not consulted:** the game's own code, its assemblies, and any decompiled source. `Animation`,
`AnimationClip`, `GenericBinding`, `Animator` and `SkinnedMeshRenderer` are **Unity engine** classes, so — exactly as
`14` §7.5/§7.9 and `20` treat `GameObject`/`Transform`/`Mesh` — the public Unity 2019.4 type-tree layout was the
starting hypothesis and nothing more; every field claim below is checked by exact byte consumption over the corpus,
and the two semantic claims that matter most (curve paths, binding hashes) are checked by an oracle independent of the
byte parse: resolution against the figure's own `Transform` hierarchy.

Companion to `14` §7 (scene objects, `SkinnedMeshRenderer` tail at §7.19.9), `20` (the `Mesh` object, including the
`m_BindPose`/bone-hash arrays and vertex channels), `21` (part animation in `.mu`, a different container), and `28`
(ladders, which the `ladder_*` clips serve).

---

## 1. Where the figure ships

### 1.1 Found: prefabs in `sharedassets0.assets` [C]

The `Animation` census (§4, mode `animcomp`) lists every legacy animation component with its owning node and prefab
root. In `sharedassets0.assets`, **28** prefab roots carry the figure rig (root bone `bn_spA01` under
`globalMove01/joints01`). By role:

| Role | Roots (`m_Name` literals) | Clip slots |
|---|---|---|
| Walking figure, full set | `maleEVA`, `femaleEVA`, `kerbalEVA_SlimSuitMale`, `kerbalEVA_SlimSuitFemale`, `kerbalEVA_RD_Future`, `kerbalEVA_RD_Exp`, `kerbalEVA_female_Future`, `kerbalEVA_female_Exp` | 86 (+ 3 parachute `Animation`s, 2 clips each) |
| Walking figure, reduced | `kerbalEVA`, `slimSuitKerbalEVA`, `femaleSlimSuitKerbalEVA`, `slimSuitKerbalEVAPreview` | 14 slots, 5 non-null |
| Suit preview | `maleDefaultPreview`, `femaleDefaultPreview`, `maleVintagePreview`, `femaleVintagePreview`, `maleFuturePreview`, `femaleFuturePreview`, `FemaleSlimSuitKerbalEVAPreview` | 73 (= slots 1–73 of the full set, same clip objects) |
| Single-clip poses | `kbEVAVintage`, `kbEVAFuture`, `kbEVAFemaleVintage`, `kbEVAFemaleFuture`, `kbFemale@idle` | 1 (`idle`) |
| In-cockpit figure | `kerbalMale`, `kerbalFemale`, `slimSuitIVAMale`, `slimSuitIVAFemale` | `Animation` with 1 null slot; driven by an `Animator` (§7) |

The full-set walking roots also carry an `Animator` on the same node as the `Animation` (mode `subtree`), plus
colliders, a `Rigidbody`, cameras (`PortraitCamera` with four children) and anchor nodes. The suit variants differ
by mesh set (§2) and, in the clip table, by **one slot**: slot 65 (male) / 66 (female) holds `idle_c`, `idle_c_02` or
`idle_c_03` depending on the prefab — a different clip object of a different name in the same position `[C]` (pathId
set comparison, mode `animbind`).

Instances of the same rig also occur in scene files (`level2`, `level12`–`level17`, `sharedassets2/5/12`; raw string
count of `bn_spA01` per file in Measurements) — e.g. `level2` has a scene node `maleEVA` under `Kerbals`. These are
scene placements, not separate figure definitions; they were not walked `[P]`. The `level12`–`level17` ones (the vessel editors' ambient crew: 41 and 40 small figures, scale 1.0, with the same bind offsets, their own meshes and clip lists) are walked in `observations/OBS-2026-10-23-editor-ambient-crew-and-vehicles.md` and `17-ksc-facility-data.md` §14.

### 1.2 Searched and not found

- **`GameData` `.mu` models: no figure.** A raw byte search of all **702** `.mu` files for `bn_spA01` and
  `globalMove01` finds **0** files (names in `.mu` are stored as plain strings, `02`); the crew-related `.mu` files are
  accessories (`Seat_Pilot_Helmet.mu`, the cargo-part jetpack and cylinder).
- **`GameData/Squad/Parts/Prebuilt/kerbalEVA*.cfg`** (4 files) define the figure as a part (`MODULE`s, effects,
  `partRendererBoundsIgnore` naming figure nodes such as `helmet`, `visor`, `kbEVA_flagDecals`) but have **no `MODEL`
  / `mesh` key**: the model is not file-referenced from config.
- **`resources.assets`, `globalgamemanagers.assets`:** zero occurrences of `bn_spA01` or `wkC_forward` (raw byte grep).
- **Not searched to completion:** the `UnityFS` bundles (`squadcore.ksp`, the two expansions' `AssetBundles/*`). Their
  blocks are LZ4-compressed (`08` §1.3), so a raw grep is meaningless and node payloads are not yet parsed (`00` §2.3).
  Whether an expansion bundle carries further suit meshes is open question 6.

## 2. The figure's hierarchy and meshes

Figures are ordinary `GameObject`/`Transform` trees (`14` §7.5, §7.9). The male full-set root `maleEVA` has **237**
nodes; `femaleEVA` 242; `kerbalEVA_RD_Exp` 419 (it keeps authoring-rig nodes the others strip, §6.3). Skeleton:
`globalMove01/joints01/bn_spA01/…`; meshes: under `model01/` (body, head, helmet, jetpack) and `model/` (parachute,
backpacks — rigid, `MeshFilter`).

Male walking figure (`maleEVA`), skinned renderers (from mode `animbind`; vertex/triangle counts are the referenced
`Mesh`'s own, `20`):

| Node | Mesh `m_Name` | Verts | Tris | Bones | Skin channels |
|---|---|---|---|---|---|
| `model01/body01` | `body01` | 2,891 | 3,486 | 35 | 4 weights |
| `model01/body01/neckRing` | `neckRing` | 140 | 154 | 12 | 2 weights |
| `model01/head02/headMesh02` | `headMesh02` | 912 | 1,522 | 38 | 4 weights |
| `model01/head02/eyeball{Left,Right}`, `pupil{Left,Right}`, `upTeeth0{1,2}` | same | 55–72 | 80–86 | 1 each | rigid (1 index) |
| `model01/helmet01/helmet`, `…/visor` | `helmet`, `visor` | 929, 252 | 1,392, 416 | 1 each | rigid |
| `model01/jetpack01/…` | `jetpack_base01`, `tank1`, `tank2`, 18 `thruster_*`, 10 `arm_*` | 62–607 | 64–600 | 1 each | rigid |

**42** `SkinnedMeshRenderer`s, **76** distinct skin bones. The female figure has 43 renderers and 67 bones (her head is
`mesh_female_kerbalAstronaut01_kerbalGirl_mesh_polySurface51`, 19 bones); the in-cockpit male `kerbalMale` has 11
renderers and 64 bones, with a 22-bone `headMesh01` and a 4-bone `tongue` mesh the walking figure lacks. Across all 28
prefabs: **831** renderer instances referencing **463** distinct `Mesh` objects. The suit differences (helmet/visor
geometry, slim suit body) are mesh swaps on the same rig.

## 3. Skinning data — what the figure adds to `20`

`20` decodes the skinned-mesh arrays structurally. The figure is where they carry weight, so it is where they are tested.

| Claim | Evidence | Label |
|---|---|---|
| `SkinnedMeshRenderer` tail per `14` §7.19.9 | 831 of 831 figure renderers, slop 0 | `[C]` |
| `m_Bones.size == Mesh.m_BindPose.size == m_BoneNameHashes.size == m_BonesAABB.size` | 831 of 831 | `[C]` |
| Every `m_Bones` entry resolves to a `Transform` inside the same prefab | 831 of 831 renderers, every bone | `[C]` |
| `m_RootBone` resolves inside the prefab | 831 of 831 | `[C]` |
| Skin attributes live in **stream 2**, channel 12 `BlendWeight` (`Float32`) and 13 `BlendIndices` (`UInt32`), same dimension | 831 of 831; dimensions seen: 4 (58 renderers), 2 (4), 1 (769) | `[C]` |
| **Dimension 1 means rigid binding with no weight channel**: `BlendIndices` has dimension 1 and `BlendWeight` dimension 0; the implied weight is 1 | 769 renderers; the weight-sum oracle below holds with weight 1 assumed | `[P]` |
| **Skin oracle:** every `BlendIndices` value with non-zero weight is `< m_Bones.size`, and every vertex's weights sum to 1 (±1e-3) | **242,982** vertex visits across the 28 prefabs (shared meshes counted per use): **0** out-of-range indices, **0** bad sums | `[C]` |
| Some bones carry no weight in their mesh (`neckRing` 10–11 of 12, `headMesh02` 19 of 38) | measured | `[C]`; why they are listed is not determined |
| **Blend shapes:** `m_Shapes` empty, `m_BlendShapeWeights` empty | 831 of 831 (corpus-wide per `20` §11) | `[C]` |
| Figure meshes are inline, never streamed | 831 of 831 | `[C]` |

**`m_BindPose` element order is row-major, the translation in the last column [C]** (draft 3, closing open question 2 and `20` §12 item 7 for scene meshes). The test is the exact
oracle the question named. Compose each bone's world matrix from the prefab hierarchy and multiply it by the stored bind pose, read both ways; the product must be the skinned
renderer's own world matrix. Over the **124 (renderer, bone) pairs of the 42 male renderers** (76 distinct bones): read row-major, every matrix element of
`world(bone) · bind` equals `S · world(renderer)` within **2.3 × 10⁻⁵**; read column-major, the worst element is off by **2**. `S` is one translation, by the local position of
`globalMove01` (0, −0.2614, 0): the rest hierarchy holds the skeleton's root-motion carrier 0.2614 m below where the bind poses were taken, and every clip leaves that node where it is
(§6.5), so a figure drawn by `Σ weight · bone · bind · vertex` stands with its feet on the prefab root's origin plane (0.262 m below it for the male body mesh at the idle pose). The
first reading of a bind pose here was column-major (the order matrices are kept in memory); it was wrong, and the oracle is what told the two apart.
Test: `CrewFigure348Tests.Bind_poses_are_row_major_and_agree_with_the_rest_hierarchy`.

## 4. The legacy `Animation` component (`classId 111`) [C]

```
PPtr<GameObject>             m_GameObject        12
uint8 m_Enabled, align 4                           4
PPtr<AnimationClip>          m_Animation         12   -- the default clip
int32 size; PPtr<AnimationClip> x size  m_Animations   4 + 12n   -- the clip slots, in order; null PPtrs occur
int32                        m_WrapMode           4
uint8 m_PlayAutomatically, uint8 m_AnimatePhysics, align 4    4
int32                        m_CullingType        4
```

**44 + 12n bytes, exact on 406 of 406** components in 14 files (`animcomp`). Slot order is data: the preview prefabs'
73 slots are the first 73 of the full set, and the reduced 14-slot prefabs hold nulls in 9 slots. `m_WrapMode` on the
full-set walking roots is `2`, on the reduced ones `0`; reading these as Unity's public `WrapMode` values
(`0` default, `1` once, `2` loop, `4` ping-pong, `8` clamp-forever) is `[P]` — the numbers are data, the meaning is
public engine knowledge not verifiable from bytes.

## 5. `AnimationClip` (`classId 74`)

### 5.1 Layout

All alignment is to 4 bytes relative to the object start. Strings are `int32` length, bytes, align.

```
string                       m_Name
uint8 m_Legacy, uint8 m_Compressed, uint8 m_UseHighQualityCurve, align
vector m_RotationCurves      { AnimationCurve<quat>;   string path }
vector m_CompressedRotationCurves
                             { string path; PackedInt times; PackedQuat values; PackedFloat slopes; int32 pre; int32 post }
vector m_EulerCurves         { AnimationCurve<vec3>;   string path }
vector m_PositionCurves      { AnimationCurve<vec3>;   string path }
vector m_ScaleCurves         { AnimationCurve<vec3>;   string path }
vector m_FloatCurves         { AnimationCurve<float>;  string attribute; string path; PPtr script (12); int32 classID }
vector m_PPtrCurves          { vector{float time; PPtr value (12)}; string attribute; string path; int32 classID; PPtr script (12) }
float32 m_SampleRate
int32   m_WrapMode
AABB    m_Bounds                                      24
uint32  m_MuscleClipSize
ClipMuscleConstant m_MuscleClip                       §5.3
vector  GenericBinding m_ClipBindingConstant.genericBindings   28 bytes each, §5.4
vector  PPtr m_ClipBindingConstant.pptrCurveMapping           12 bytes each
uint8 m_HasGenericRootTransform, uint8 m_HasMotionFloatCurves, align
vector  AnimationEvent m_Events { float time; string functionName; string data; PPtr obj (12); float f; int32 i; int32 messageOptions }

AnimationCurve<T> = int32 n; Keyframe<T> x n; int32 preInfinity; int32 postInfinity; int32 rotationOrder
Keyframe<T>       = float time; T value; T inSlope; T outSlope; int32 weightedMode; T inWeight; T outWeight
                    -> 28 bytes (float, as 16 §3.1), 68 (vec3), 88 (quat)
```

**Corpus result: 474 of 474 clips in 8 files consumed exactly**, zero errors (`animclip`). Exercised-field census (clips
in which the structure is non-empty, out of 474): rotation curves 301, position 303, scale 297, float 14, muscle
streamed block 167, dense samples 12, constant block 159, value deltas 167, generic bindings 167, PPtr mapping 8,
events 1. **Never non-empty, therefore `[P]` in internal layout although `[C]` in position:** compressed rotation
curves (0 — every clip has `m_Compressed = 0`), Euler curves (0), PPtr curves (0), value-array reference pose (0).

### 5.2 Legacy versus non-legacy clips [C]

`m_Legacy = 1` on **307** clips, `0` on **167**, and the split is clean: every legacy clip stores keyframed curves
(§5.1 vectors) and has `m_MuscleClipSize = 0`, an empty streamed/dense/constant block and **no** generic bindings;
every non-legacy clip has **no** keyframed curves and a populated muscle clip and bindings. **307 + 167 = 474**, no
mixed cases. The walking figure plays legacy clips through `Animation`; the in-cockpit figure plays non-legacy clips
through `Animator` (§7).

Legacy curve semantics needed to play the walking figure:

- **Path** is the `/`-joined node-name chain **relative to the node that owns the `Animation` component** (empty string
  = that node). `[C]`: 7,444 of 8,157 path instances on `maleEVA` resolve, and every non-resolving one is classified
  (§6.3) — none is a near-miss of a real node.
- **Length** = the largest key time over all curves; the first key is at `t = 0` on 173 of the 174 figure clips (the
  exception: female `chute_rightTurn`, first key 0.2333 s) `[C]` measured; that playback length is "last key" is `[P]`.
- Rotation, position and scale curves each carry the full `Keyframe` (value, both tangents, weights). Every figure clip
  has `weightedMode`/weights present in the bytes; whether any key uses weighted tangents was not measured (open
  question 3).
- **Clip wrap** (`m_WrapMode` on the clip) on the 86 male slots: `0` ×71, `2` ×8, `1` ×5, `8` ×2; on the female set
  `0` ×80, `1` ×5, `8` ×1 — the female clips do not carry `2` at all. The component-level wrap (`2` on the full set)
  is the only loop signal then. **"Looping" is therefore not a single per-clip flag in this data** `[C]`; the rule
  combining clip and component wrap is engine behaviour `[P]`/open question 5.

### 5.3 `ClipMuscleConstant` [C in total size, P inside the fixed part]

```
HumanPose m_DeltaPose:  xform rootX (40); float3 lookAtPosition (12); float4 lookAtWeight (16);
                        vector HumanGoal (64 each); HandPose left, right {xform 40; vector<float> DoF; float x4};
                        vector<float> DoF; vector<float3> TDoF (12 each)
xform m_StartX, m_StopX, m_LeftFootStartX, m_RightFootStartX     40 each  (xform = float3 t, quat q, float3 s)
float3 m_AverageSpeed                                            12
StreamedClip { vector<uint32> data; uint32 curveCount }
DenseClip    { int32 frameCount; uint32 curveCount; float sampleRate; float beginTime; vector<float> samples }
ConstantClip { vector<float> data }
float m_StartTime, m_StopTime, m_OrientationOffsetY, m_Level, m_CycleOffset, m_AverageAngularSpeed
vector<int32> m_IndexArray; vector{float start, stop} m_ValueArrayDelta; vector<float> m_ValueArrayReferencePose
uint8 m_Mirror, m_LoopTime, m_LoopBlend, + 8 more flags; align
```

The human-pose arrays have **the same element counts in all 474 clips** (4 goals, 20+20 hand DoF, 55 DoF, 21 TDoF,
200 index entries) — present even in legacy clips. Because they never vary, exact consumption fixes their *total*
size but cannot distinguish e.g. a 64-byte goal stride from a different split of the same bytes; the internal layout
of that fixed part is `[P]`. The variable parts (streamed, dense, constant, value deltas, bindings) vary per clip and
are `[C]`.

For non-legacy clips, `m_StopTime − m_StartTime` gives the length and `m_LoopTime` (1 on 59 of 474 clips) is a
per-clip loop flag `[P]` (meaning from public engine knowledge; value is data).

### 5.4 `GenericBinding` and the path hash [C]

```
uint32 path        -- CRC-32 of the bound node's path, see below
uint32 attribute
PPtr   script      12
int32  typeID      -- Unity class id of the bound component
uint8  customType, uint8 isPPtrCurve, align
```

**28 bytes, exact on 167 of 167** clips with bindings. **The path field is the standard CRC-32** (IEEE 802.3,
reflected polynomial `0xEDB88320`, init and final XOR `0xFFFFFFFF`) of the `/`-joined node path relative to the
`Animator`'s node. Falsification test run (`mecbind`): hash every node path under each of the 27 `Animator`s in
`sharedassets0.assets`; **127 of 132** non-legacy clips there have *every* binding resolve against at least one of them
(5,687 transform bindings among them). A random 32-bit value would land in a ~250-entry set with probability
~6 × 10⁻⁸; hundreds of hits are not chance. The 5 clips that resolve 0 bindings are open question 4.

Binding tuples seen in `sharedassets0.assets` (typeID / customType / attribute): `4/0/1`, `4/0/2`, `4/0/3` — a
`Transform`'s position, rotation, scale, 5,687 each `[C]` count, `[P]` attribute meaning; `95/8/7…13` — seven
`Animator`-level values, 94 each (root-motion-style curves, not node animation) `[P]`; `212/23/0` with
`isPPtrCurve = 1` — sprite swaps, 8, only in the user-interface app-icon clips (`anim_*`), not the figure.

### 5.5 Non-legacy clip values (added 2026-10-18; closes open question 1)

Measured over **all 167** non-legacy clips in the corpus (`mecvalues`). The oracle is `m_ValueArrayDelta`, which
stores each value's first and last sample separately from the sample blocks. A decode can be checked against it
without reference to any program.

**Curve count and index order [C].** Write `S` = streamed `curveCount`, `D` = dense `curveCount`, `K` = constant
array length. Then `S + D + K` = `m_ValueArrayDelta` length on **167 of 167** clips, and equals the sum of binding
widths on **167 of 167**: `Transform` position 3, rotation 4, scale 3, every other binding 1. The global curve index runs
streamed `0…S−1`, then dense `S…S+D−1`, then constant. Each block's values match the deltas at those indices (below).
Bindings take curve indices **in binding order**, each consuming its width. Test: on that mapping, a rotation binding's
four start values form a unit quaternion on **8,697 of 8,697** rotation bindings. Shifted by one curve, they do so on only
5,895, so 2,802 fail. That control is weak, because many rotations sit near identity and neighbouring values often come
out unit too. It is the zero failures against thousands that settle it.

**Constant block [C].** One `float` per curve, constant over the clip: equals delta start **and** stop on **70,488 of
70,488** curves.

**Dense block [C].** Samples are frame-major: sample `(frame, curve)` is at `frame × D + curve`. Frame 0 and frame
`frameCount − 1` equal delta start/stop on **757 of 757** dense curves. The sample time is `beginTime + frame / sampleRate`.
This is `[P]`: `sampleRate` and `beginTime` are read, but the time formula is not tested by this oracle.

**Streamed block [C].** The `uint32` words are a run of frames, decoding exactly on **167 of 167** clips:

```
frame = float32 time; uint32 n; n × key
key   = uint32 curveIndex (< S); float32 k0, k1, k2, k3
```

- Frame times are non-decreasing in every clip. Every curve index is below `S`. The words are consumed exactly.
- **Sentinels.** Every block ends with a frame at `time = +∞` (**167 of 167**). Every block with curves opens with a
  frame at `time = −3.4028235 × 10³⁸`, the most negative `float32` (**165 of 165**). The other **2**
  (`head_idle`, `S = 0`) hold only the `+∞` frame, so the block is 2 words.
- **`k3` is the value at the key [C].** It equals delta start at the curve's first key, and delta stop at its last key at
  or before `m_StopTime`, on **16,391 of 16,391** streamed curves. `k0`–`k2` match only where all coefficients are zero
  (1,112 / 1,055).
- **Between keys the value is a cubic [C]:** `v(t) = ((k0·dt + k1)·dt + k2)·dt + k3`, with `dt = t − key time`.
  Falsification test: evaluate each segment at the next key's time and compare with that key's `k3`.
  - Continuous on **247,692 of 247,720** segments.
  - Controls: the reversed coefficient order, 10,244; a linear reading `k2·dt + k3`, 133,416.
  - The **28** misses all lie in 6 user-interface clips (`anim_contractsapp`, `anim_sms`, `anim_missionsapp*`,
    `anim_missionssapp`). Each has one curve that steps through whole numbers `0, 1, 2, …` with `k0 = k1 = k2 = 0`, so
    the value is held and jumps at each key. That this is the sprite-swap curve of §5.4 (`typeID 212`, `isPPtrCurve = 1`)
    is `[P]`. The clip names match, but the per-clip binding was not cross-tabulated.
- A key's coefficients describe the segment **from** that key to the curve's next key. A curve with no key in a frame
  holds its previous segment `[P]`. That follows from the per-curve key lists, but no partial-frame case was counted
  separately.

What remains open is semantics, not bytes: how the seven `Animator`-level values (`typeID 95`) map to motion, and the
quaternion convention (component order of the four rotation curves). Unit norm holds whatever the order. Order is `[P]`
x, y, z, w, by analogy with §5.1's legacy `quat` keys, and is not separately tested.

## 6. Walking-figure clip inventory

### 6.1 Denominators

| Set | Count |
|---|---|
| `AnimationClip` objects, whole corpus | **474** (307 legacy, 167 non-legacy), all parse |
| … in `sharedassets0.assets` | 358 (226 legacy, 132 non-legacy) |
| Legacy clips there referenced by any `Animation` component | 206 of 226 (the other 20 are §6.4) |
| … reachable from the 28 figure prefabs | **174** distinct objects, 174 of 174 parse exactly |
| Clip slots on one full-set walking figure | **86** (+ 2 parachute clips × 3 parachute nodes) |
| Distinct clip objects over the 4 male full-set prefabs / 4 female | 90 / 90 (88 each + the slot-65/66 variants) |
| Clip objects shared between the male and female full sets | 6 (`ladder_lean_up`, `ladder_lean_down`, `ladder_lean_grabDown`, `weldingGunLift`, the 2 parachute clips) |

Male and female sets have the same 86 names except: male `chute_declerate` / female `chute_decelerate`, male `idle_f`
/ female `idle_e`; slot order differs slightly (the chute and welding blocks). Lengths differ on 48 of 86 slots: the
female clips are separate animations, not retargeted copies `[C]`.

### 6.2 The 86 slots

`fps` = `m_SampleRate`; `clip wrap` = the clip's own `m_WrapMode` (§5.2), male / female where they differ; `max keys`
= the most keys on any one curve (male); "paths / resolved / on skin bones" counts distinct curve paths, those found
in that prefab, and those that are skin bones. Generated by `animbind sharedassets0.assets 9702` and `… 6663`.

| # | Clip (male / female where the name differs) | fps | clip wrap | length s (male / female where different) | max keys | curves rot/pos/scale | paths / resolved / on skin bones, male | same, female |
|---|---|---|---|---|---|---|---|---|
| 1 | `idle` | 24 | 0 | 3.2917 | 5 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 2 | `wkC_forward` | 24 | 2 / 0 | 0.9583 | 23 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 3 | `wkC_run` | 24 | 2 / 0 | 0.625 | 16 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 4 | `jp_wkC_forward` | 24 | 0 | 0.9583 / 0.9167 | 23 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 5 | `openJetpack` | 24 | 0 | 1.125 / 1.0833 | 21 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 6 | `closeJetpack` | 24 | 8 / 0 | 1.1667 / 0.9583 | 22 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 7 | `ladder_grab` | 24 | 0 | 1.0417 | 20 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 8 | `ladder_idle` | 24 | 0 | 1.0417 | 5 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 9 | `ladder_release` | 24 | 0 | 1.2083 / 0.5833 | 18 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 10 | `ladder_up` | 24 | 0 | 1.2083 / 1.1667 | 18 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 11 | `ladder_down` | 24 | 0 | 1.2083 / 1.1667 | 17 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 12 | `ladder_lean_down` | 24 | 0 | 0.7917 | 19 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 13 | `ladder_lean_up` | 24 | 0 | 0.6667 | 16 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 14 | `jp_idle` | 24 | 0 | 3.2917 | 5 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 15 | `wkC_loG_forward` | 24 | 0 | 2.4167 | 30 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 16 | `jumpStill_start` | 24 | 0 | 0.4167 / 0.5 | 11 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 17 | `jumpStill_end` | 24 | 0 | 0.5833 / 0.75 | 12 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 18 | `jump_forward_start` | 24 | 0 | 0.75 / 0.8333 | 16 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 19 | `jump_forward_end` | 24 | 0 | 0.6667 / 0.75 | 11 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 20 | `stUp_back` | 24 | 0 | 2.4583 / 2.125 | 43 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 21 | `stUp_front` | 24 | 0 | 2.4583 | 48 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 22 | `suspended` | 24 | 0 | 1.9583 | 5 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 23 | `jp_suspended` | 24 | 0 | 1.9583 | 5 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 24 | `jp_stUp_back` | 24 | 0 | 2.4583 / 2.125 | 43 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 25 | `jp_stUp_front` | 24 | 0 | 2.4583 | 47 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 26 | `swim_idle` | 24 | 0 | 1.9583 | 5 | 76/76/76 | 76 / 76 / 67 | 89 / 89 / 67 |
| 27 | `swim_forward` | 24 | 0 | 1.4583 | 25 | 76/76/76 | 76 / 76 / 67 | 89 / 89 / 67 |
| 28 | `jp_jumpStill_start` | 24 | 0 | 0.4583 | 11 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 29 | `jp_jumpStill_end` | 24 | 0 | 0.5833 / 0.75 | 7 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 30 | `jp_jump_forward_start` | 24 | 0 | 0.5833 / 0.4583 | 11 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 31 | `jp_jump_forward_end` | 24 | 0 | 0.625 | 13 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 32 | `leftTurn` | 24 | 2 / 0 | 0.875 | 19 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 33 | `rightTurn` | 24 | 2 / 0 | 0.8333 / 0.7917 | 21 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 34 | `jp_leftTurn` | 24 | 2 / 0 | 0.9583 | 18 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 35 | `jp_rightTurn` | 24 | 0 | 0.9583 | 18 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 36 | `swim_stUp_back` | 24 | 0 | 1.9583 | 21 | 71/71/71 | 71 / 71 / 65 | 89 / 89 / 67 |
| 37 | `swim_stUp_front` | 24 | 0 | 1.9583 | 19 | 76/76/76 | 76 / 76 / 67 | 89 / 89 / 67 |
| 38 | `wkC_sideRight` | 24 | 0 | 0.9583 / 0.9167 | 24 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 39 | `wkC_sideLeft` | 24 | 0 | 0.9583 / 0.9167 | 23 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 40 | `jp_wkC_sideRight` | 24 | 0 | 0.9583 / 0.9167 | 24 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 41 | `jp_wkC_sideLeft` | 24 | 0 | 0.9583 / 0.9167 | 23 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 42 | `wkC_backwards` | 24 | 0 | 0.9583 / 0.9167 | 24 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 43 | `jp_wkC_backwards` | 24 | 0 | 0.9583 / 0.9167 | 24 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 44 | `ladder_lean_left` | 24 | 0 | 0.9583 / 0.9167 | 22 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 45 | `ladder_lean_right` | 24 | 0 | 0.9583 / 0.6667 | 22 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 46 | `ladder_lean_grabDown` | 24 | 0 | 0.75 | 16 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 47 | `ladder_lean_release` | 24 | 0 | 0.5833 / 0.375 | 15 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 48 | `jp_wkC_loG_forward` | 24 | 0 | 2.4167 | 30 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 49 | `jump_sideLeft_start` | 24 | 0 | 0.4583 / 0.375 | 9 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 50 | `jump_sideRight_start` | 24 | 0 | 0.5833 / 0.2917 | 13 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 51 | `wkC_loG_forward_left_sus` | 24 | 2 / 0 | 0.375 / 0.3333 | 7 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 52 | `wkC_loG_forward_right_sus` | 24 | 2 / 0 | 0.375 / 0.2917 | 6 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 53 | `wkC_loG_sideLeft` | 24 | 0 | 2.4583 / 2.4167 | 23 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 54 | `wkC_loG_sideRight` | 24 | 0 | 2.4583 / 2.4167 | 22 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 55 | `flag_plant` | 24 | 0 | 7.4583 / 7.0417 | 67 | 76/76/76 | 76 / 76 / 67 | 89 / 89 / 67 |
| 56 | `docking` | 24 | 0 | 0.0417 | 2 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 57 | `climb` | 24 | 0 | 1.2083 | 59 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 58 | `chute_idle` | 30 | 2 / 0 | 2.4667 | 5 | 120/112/77 | 191 / 79 / 69 | 79 / 77 / 64 |
| 59 | `chute_accelerate` | 30 | 0 | 4.6333 / 5 | 20 | 119/113/77 | 190 / 79 / 69 | 79 / 77 / 64 |
| 60 | `chute_declerate` / `chute_decelerate` | 30 | 0 | 4.4333 / 4.6333 | 18 | 120/112/77 | 191 / 79 / 69 | 79 / 77 / 64 |
| 61 | `chute_leftTurn` | 30 | 0 | 4.6333 | 34 | 120/112/77 | 191 / 79 / 69 | 88 / 77 / 64 |
| 62 | `chute_rightTurn` | 30 | 0 | 4.6333 / 4.8667 (first key 0.2333) | 30 | 120/113/77 | 191 / 79 / 69 | 83 / 77 / 64 |
| 63 | `idle_a` | 24 | 0 | 5.125 / 4.125 | 45 | 89/89/89 | 89 / 89 / 76 | 87 / 87 / 65 |
| 64 | `idle_b` | 30 | 0 | 12.6333 / 11.7333 | 130 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 65 | `idle_c` (suit variants: `idle_c_02`, `idle_c_03`) | 30 | 0 | 5.1333 / 5.1667 | 43 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 66 | `idle_d` | 30 | 0 | 8.1333 / 7.2667 | 58 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 67 | `idle_f` / `idle_e` | 30 | 0 | 5.9667 / 4.7333 | 40 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 68 | `idle_g` | 24 | 0 | 4.375 / 5.0667 | 28 | 89/89/89 | 89 / 89 / 76 | 87 / 87 / 65 |
| 69 | `idle_i` | 30 | 0 | 4.3 / 4.2667 | 50 | 89/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 70 | `controlPanel_a` | 30 | 0 | 4 / 4.9667 | 62 | 87/89/89 | 89 / 89 / 76 | 89 / 89 / 67 |
| 71 | `controlPanel_b` | 30 | 0 | 6.9667 / 7.3 | 118 | 98/89/90 | 98 / 89 / 76 | 104 / 89 / 67 |
| 72 | `controlPanel_c` | 30 | 0 | 4.5667 / 4.9667 | 68 | 99/98/90 | 107 / 89 / 76 | 106 / 89 / 67 |
| 73 | `rockSample` | 30 | 0 | 6.3333 | 92 | 98/95/90 | 104 / 89 / 76 | 104 / 89 / 67 |
| 74 | `welding` | 30 | 1 | 2.4333 | 25 | 98/89/90 | 98 / 89 / 76 | 98 / 89 / 67 |
| 75 | `weldGun_draw` | 30 | 1 | 0.9667 | 21 | 98/89/90 | 98 / 89 / 76 | 98 / 89 / 67 |
| 76 | `weldGun_putAway` | 30 | 1 | 1.5 | 22 | 98/89/90 | 98 / 89 / 76 | 98 / 89 / 67 |
| 77 | `weldingGunLift` | 30 | 8 | 0.3 | 6 | 103/103/103 | 103 / 90 / 76 | 103 / 90 / 67 |
| 78 | `jp_weldGun_draw` | 30 | 0 | 1.2333 | 23 | 88/25/70 | 88 / 79 / 69 | 98 / 89 / 67 |
| 79 | `jp_weldGun_putAway` | 30 | 0 | 1.3333 | 22 | 88/25/70 | 88 / 79 / 69 | 98 / 89 / 67 |
| 80 | `welding_suspended` | 30 | 0 | 3.4667 | 21 | 88/25/70 | 88 / 79 / 69 | 98 / 89 / 67 |
| 81 | `golfSwing` | 60 | 0 | 13.9833 / 13.2833 | 263 | 89/89/89 | 89 / 89 / 76 | 93 / 89 / 67 |
| 82 | `welding_up` | 30 | 1 | 2.4333 | 25 | 98/89/90 | 98 / 89 / 76 | 98 / 89 / 67 |
| 83 | `welding_down` | 30 | 1 | 2.4333 | 25 | 98/89/90 | 98 / 89 / 76 | 98 / 89 / 67 |
| 84 | `frozenBanana` | 60 | 0 | 9.3167 | 83 | 87/24/66 | 88 / 79 / 69 | 95 / 86 / 66 |
| 85 | `spinningObject` | 60 | 0 | 5.9667 | 60 | 67/6/46 | 68 / 59 / 49 | 96 / 87 / 67 |
| 86 | `jp_spinningObject` | 60 | 0 | 5.9667 | 49 | 70/18/53 | 71 / 62 / 50 | 73 / 64 / 47 |

Slot numbers are the male order; female positions differ for slots 58–60, 67 and 80 but the set is the same. The three
parachute `Animation`s (`model/EVAparachute`, `…_standalone`, `…_container`) each hold `semiDeploySmall` (0.5833 s)
and `fullyDeploySmall` (0.4167 s), one path each (`canopyrot`), position and scale curves only.

### 6.3 The animated bone set

The dominant male path set (61 of 86 slots, "89 / 89 / 76") is the **76 skin bones plus 13 non-skinning nodes**:
`globalMove01` (the figure's root-motion carrier), the two `be_*_footEnd01` and two `be_*_thumb_d01`/`be_*_mid_c01`
end nodes per side, the eye drivers `jntDrv_l_eyeEnd01`/`jntDrv_r_eyeEnd01`, `jntDrv_mouthCenter01`, and the jetpack
handle pivots/ends. `joints01` itself is never animated. Every one of the 76 skin bones is animated by that set `[C]`.
Swim and flag clips drop the jetpack-arm bones (76 paths, 67 skin bones); the female rig has 67 skin bones, of which
her full set animates all 67.

One bone name contains a space, `bn_l_arm01 1` / `bn_r_arm01 1` (the upper arms); path matching must be on raw bytes,
not whitespace-tokenised `[C]`.

**Curve paths that resolve to nothing are normal, and every one is classified** (all 24 clip-carrying figure prefabs,
4,014 non-resolving path instances, 157 distinct paths):

| Class | Distinct paths | Where |
|---|---|---|
| Authoring-rig control nodes absent from shipped hierarchies | 116 | under `globalMove01/controlObjects01/` (lip, eye, foot, hand, centre-of-gravity controls), `globalMove01/iks01/`, `globalMove01/jetpackControls01/`, `globalMove01/joints01/jntDrv_spA01/…`, `extraNodes01/…` |
| Real bones present in a *sibling* figure but not this one | 35 | e.g. jetpack-arm bones on suits whose jetpack has no arms; the male `bn_l_arm01 1` chain inside female-only clips |
| Bone-like names present in **no** figure | 6 | `bn_{l,r}_arm03`, `…05`, `…07` under `bn_jetpack01` |

`kerbalEVA_RD_Exp` keeps most control nodes in its hierarchy (419 nodes), so only 5 of its paths fail. A player must
ignore a curve whose path does not resolve `[P]` (the data requires it; that the original does so silently is
behaviour, open question 5).

### 6.4 Legacy clips not referenced by any component

20 legacy clips in `sharedassets0.assets` (gesture names: `true_noddingA`, `false_disagreeB`, `idle_sigh`, …, several
twice) are referenced by no `Animation` component in the file. They share names with the non-legacy expression clips
of §7 and probably serve the same figures by a non-component reference `[H]`; not part of the walking set.

### 6.5 What plan 348 measured to play the walking figure (draft 3)

- **The locomotion clips carry no root motion [C]**: the spine's position (`bn_spA01`) at the first and the last key differs by at most 0.004 m in `wkC_forward`, `wkC_run`, `wkC_backwards`,
  `wkC_sideRight`, `wkC_loG_forward`, `leftTurn` and `ladder_up`/`down`, and none of those 16 clips examined has a position curve on `globalMove01`. The exceptions are the one-shot `climb`
  (0.131 to 0.200 m) and the stand-up clips. A player moves the figure itself; the clip only works the limbs.
- **Ground speed each locomotion clip walks at**, from the planted foot's slide against the body (`be_l_footEnd01` in the figure's frame over the clip's longest low-foot run, 49 samples a cycle):
  `wkC_forward` **0.64 m/s**, `wkC_run` **1.62 m/s**, `wkC_backwards` 0.46 m/s, `wkC_loG_forward` 0.31 m/s; `wkC_sideRight` shows no clean planted stretch (−0.06 m/s). The rates a player plays them at
  to keep the feet on the ground are those over the figure's speed (`CrewFigure348Tests.Locomotion_clips_walk_at_the_speeds_the_table_plays_them_at` was the measurement; the constants are in `CrewClipTable`).
- **The prefab root is inactive** (`m_IsActive = 0` on `maleEVA`), and the `model/` subtree holds every pack variant active at the same time: `EVAparachute` (canopy inactive), `EVABackpack`,
  `EVAStorage`, `EVAStorageSlim`, and three `_standalone`/`_container` copies. Which one a figure shows is not in the data; the product shows none of them, only the figure's own jetpack under
  `model01/jetpack01` (`[H]`). `model01/helmet01/headlamp` carries four additive flare sprites, `jetpack01/jetpackColliderModel` a collision mesh and `FXGroupHolder` six empty effect anchors.
- **The visor is a Standard-shader material in transparent mode** (`_Mode = 3`) whose `_MainTex` has an alpha channel; drawn with that alpha the face shows through it.
- **Grounding**: the male body mesh at the idle pose reaches 0.262 m below the prefab root's origin (the feet), measured from the skinned vertices.

## 7. The in-cockpit figure and facial expression

**Facial expression exists as data, and it is bone animation** `[C]`: no figure mesh has blend shapes (§3), and the
expression clips animate the jaw/mouth/tongue/eye-driver bones of the head rig. They are non-legacy clips bound
through `GenericBinding` hashes (§5.4) and played by the `Animator` on the in-cockpit roots (`kerbalMale`,
`kerbalFemale`, `slimSuitIVAMale`, `slimSuitIVAFemale`), whose `Animation` component holds only a null slot.

The 132 non-legacy clips in `sharedassets0.assets`, grouped by which `Animator` hierarchies resolve *all* their
bindings (`mecbind`):

| Group | Clips | Resolve against | Content |
|---|---|---|---|
| In-cockpit male only | 30 | `kerbalMale`, `slimSuitIVAMale` | 18 `head_faceExp_*` clips binding **29 nodes**: the `Animator`'s own node plus 28 head nodes (both jaws and their end nodes, 14 mouth bones, both teeth bones, 5 tongue nodes, `jntDrv_mouthCenter01`); 12 `idle_anim*` body idles binding 82 nodes |
| In-cockpit, both sexes | 13 | the 4 in-cockpit roots (+ one portrait prefab) | `idle_animA`…`idle_animK`, `idle_animNull`, `head_idle`, 77 nodes |
| Head/eye only, every crew rig | 51 | all 24 figure `Animator`s | `head_rotation_*` (6 nodes: head pivot and eye drivers), `facialExp_*` (24–25 nodes), `head_idle` |
| Named-character portraits | 25 | the `Strategy_*`/`Archives_*` roots only | gesture clips (`true_*`, `false_*`, `idle_*`) |
| User-interface app icons | 8 | trivially (empty path) | `anim_*`, sprite swaps, not crew |
| No hierarchy in this file | 5 | none (0 of 303–306 bindings) | `positive`, `curious`, `notSoSure`, `idleBreathing`, `idle_animK_footStretch` |

Lengths range 0.0417 s (`head_idle`, single pose) to 27.04 s; all 24 fps; `m_LoopTime = 1` on 59 of the 132 (these are all 59 such clips in the corpus). Per-clip
lines (name, length, loop flag, binding and node counts, owners) are printed by `mecbind sharedassets0.assets`; they
are not duplicated here because nothing can *play* them until open question 1 is closed.

## 8. What an engine can do with this today

- Build every walking-figure variant from `sharedassets0.assets`: hierarchy (`14`), meshes and skin (`20`, §3), bind
  poses (row-major, §3; *corrected draft 3*: this line said "matrix order open").
- Play all 86 walking-figure clips: legacy keyframe curves are fully specified (§5.1–5.2) and resolve against the rig.
- Play the in-cockpit and expression clips too: their streamed (cubic), dense and constant values are decoded (§5.5).
  *Corrected 2026-10-18:* this line said "inventory and bind, but not play", because the value blocks were
  undecoded then.

## 9. Open questions

1. **~~Decoding non-legacy clip values.~~ Closed 2026-10-18, §5.5.** *Original text, kept for the record:* the streamed block (`uint32` words), dense sample array and constant array are
   consumed exactly but not interpreted; nor is the mapping from `GenericBinding` order to curve index. *Settle by*
   data analysis: a single-node clip (`head_rotation_zigzagMotion`, 2 nodes) gives few curves to fit; `m_ValueArrayDelta`
   start/stop pairs give per-curve first/last values to check a decode against.
2. **~~`m_BindPose` matrix order.~~ Closed 2026-10-18, §3.** Row-major, translation in the last column; the oracle ran on all 124 bone pairs of the male figure. *Original text, kept for the record:*
   settle by data: compose each bone's rest world transform from the hierarchy and check which order makes `bindpose × world ≈ identity` across the 76 bones (an exact oracle).
   The "≈ identity" of that wording was too strong: the product is the renderer's world matrix shifted by `globalMove01`'s local position, §3.
3. **Weighted tangents** — whether any figure key has `weightedMode ≠ 0`. *Settle by* data (add the census to
   `ClipParser`).
4. **The 5 unbound non-legacy clips.** Their 303–306 binding hashes match no hierarchy in `sharedassets0.assets`.
   *Settle by* data: run the hash match against the hierarchies in the `level*` files and `sharedassets12.assets`
   (60 more clips, also unexplored).
5. **Which clip plays in which state** (walk, run, low-gravity bound, swim, ladder, parachute, jetpack, idle
   rotation), crossfade times, the combination of clip and component wrap, playback speed scaling with `walkSpeed` and
   friends in `kerbalEVA.cfg`, and whether unresolved curves are silently ignored. Not determinable from data:
   *settle by* behavioural observation (`11`); a candidate entry for `observations/QUEUE.md`.
   **Plan 348 chose, as `[H]`, one table** (`sim/Presentation/CrewAnimationRules.cs`, `CrewClipTable`; hand-value tests in `CrewAnimationRules348Tests`): by clip name and by what the figure does
   (§6.5 gives the measured speeds the playback rates are taken from). It is a choice, not a finding: the table stays `[H]` until observed in the original.
   *Checked against the rendered result:* the wrap flags the data carries (§5.2) did not decide it either way. The table loops by state (idle, walk, run, turns, ladder climb, swim, float,
   chute hang) and holds the last pose of the one-shots (ladder grab, chute opening, a fidget, the flag plant); nothing looked wrong with either flag read as inert.
6. **Expansion bundles.** Whether `serenity_assets` / `makinghistory_assets` carry further suit meshes or clips.
   *Settle by* data once `UnityFS` node payloads are parsed (`00` §2.3).
7. **Why bones with zero weight are listed** in `neckRing` and `headMesh02` — harmless for skinning; recorded only.

## 10. Measurements

| Measurement | Value | Mode |
|---|---|---|
| `Animation` components, whole corpus, consumed exactly | **406 of 406** (14 files) | `animcomp` |
| `AnimationClip` objects, whole corpus, consumed exactly | **474 of 474** (8 files; `sharedassets0` 358, `sharedassets12` 60, `sharedassets5` 43, `sharedassets9` 4, `sharedassets17` 3, `sharedassets2` 3, `sharedassets14` 2, `sharedassets4` 1) | `animclip` |
| Legacy / non-legacy, no mixed form | 307 / 167 | `animclip` |
| `m_SampleRate` distribution | 24 ×391, 30 ×50, 60 ×25, 12 ×6, 20 ×2 | `animclip` (`list`) |
| Clip `m_WrapMode` distribution | 0 ×435, 2 ×27, 1 ×10, 8 ×2 | `animclip` |
| Clips with `m_Compressed = 1` | 0 of 474 | `animclip` |
| Human-pose array counts (goals, hand DoF, DoF, TDoF, index) | 4, 40, 55, 21, 200 on 474 of 474 | `animclip` |
| Figure prefab roots in `sharedassets0` | 28 | `animcomp`, `animbind` |
| `SkinnedMeshRenderer`s in them: slop 0, bones = bindposes, all bones in-prefab | 831 of 831 | `animbind` |
| Distinct skinned meshes | 463 | `animbind` |
| Blend shapes on figure meshes | 0 of 831 | `animbind` |
| Skin oracle (index range, weight sum) | 0 and 0 failures over 242,982 vertex visits | `animbind` |
| Skin bones: male walking / female walking / male in-cockpit / female in-cockpit | 76 / 67 / 64 / 58 | `animbind` |
| Distinct legacy clips reachable from figure prefabs | 174, all exact | `animbind` |
| `maleEVA` curve-path instances resolved | 7,444 of 8,157; distinct animated paths 207 (91 resolve) | `animbind … 9702 v` |
| Non-resolving curve paths, all figures | 157 distinct = 116 rig controls + 35 sibling-only bones + 6 orphan names | `animbind … v` |
| Non-legacy clips in `sharedassets0` fully bound by CRC-32 path hash | 127 of 132 | `mecbind` |
| Non-legacy curve count `S+D+K` = value deltas = binding widths | 167 of 167 | `mecvalues` |
| Streamed blocks decoding exactly; `k3` = value at key; cubic continuity | 167 of 167; 16,391 of 16,391; 247,692 of 247,720 (28 in 6 stepped user-interface clips) | `mecvalues` |
| Dense first/last frames; constant values vs deltas | 757 of 757; 70,488 of 70,488 | `mecvalues` |
| Rotation bindings unit at start, in-order mapping | 8,697 of 8,697 (shift-by-one control 5,895) | `mecvalues` |
| Product reader, plan 348 (`CrewFigure348Tests`): roots / skinned renderers / vertex visits / bad indices / bad sums | 28 of 28 / 831 / 242,982 / 0 / 0 | `data/Scene/CrewFigureReader` |
| Bind pose read row-major: worst element of `world(bone) · bind − S · world(renderer)` over 124 bone pairs; column-major | 2.3 × 10⁻⁵; 2 | `CrewFigure348Tests` |
| Locomotion clip ground speed (planted-foot slide): `wkC_forward` / `wkC_run` / `wkC_backwards` | 0.64 / 1.62 / 0.46 m/s | `CrewFigure348Tests.Locomotion_clips_walk_at_the_speeds_the_table_plays_them_at` (draft 3, §6.5) |
| Raw `bn_spA01` occurrences | `sharedassets0` 10,700; `sharedassets12` 3,332; `sharedassets5` 424; `level12`–`17` 34–38 each; `sharedassets2` 40; `level2` 13; `resources.assets` 0 | byte grep |

## 11. The product reader (plan 348)

The figure is read at run time from the player's install, by `data/Scene`, and nothing of it is kept in the repository: `CrewFigureReader.Read(dataDirectory, rootName)` returns the prefab's node tree with
meshes (the skinned ones carry `SkinData`: bone names in the renderer's order, four (bone, weight) pairs per vertex, row-major bind poses), the materials and textures, and the clips of the root's `Animation`
component in slot order (`FigureClipParser`, `FigureCurve`: cubic Hermite between keys, an infinite slope holding the earlier key). `FigureAnimator` plays them with crossfades. Tests against this
document's numbers (`CrewFigure348Tests`, install-backed): 28 of 28 roots found; **831 skinned renderers**, **242,982** vertex visits, 0 bad bone indices, 0 bad weight sums; bones 76 / 67 / 64 / 58 for
`maleEVA` / `femaleEVA` / `kerbalMale` / `kerbalFemale`; 237 and 242 nodes, 86 clips each, 0 unreadable slots; the wrap distribution of §5.2 (male 71 / 8 / 5 / 2, female 80 / 5 / 1); the curve counts, rates
and lengths of eight rows of §6.2; **8,151 of 8,157** path instances on the root's own 86 clips (7,438 resolve, 206 distinct paths of which 90 resolve; the spec's 6 more instances and 1 more distinct path
are the three parachute nodes' `canopyrot` clips, which belong to those nodes, not the root). The in-cockpit clips of §5.5 and the `GenericBinding` hashes are read by plan 352 (below).

### 11.1 Non-legacy clips and the crew portraits (plan 352)

`FigureClipParser.ParseNonLegacy` returns a `MecanimClip` (`data/Scene/MecanimClip.cs`): name, start and stop, loop flag, the bindings (path hash, attribute, type, first curve, width), the streamed cubic keys per
curve, the dense samples, the constants and the clip's own first/last value array. Tests (`MecanimClip352Tests`): **167 of 167** non-legacy clips parse and end exactly at their events; `S + D + K` equals the
delta count and the sum of binding widths on **167 of 167**; evaluating every curve at the clip's start and stop equals the stored delta on **87,636 of 87,636** curves (worst relative error 0); **127 of the 132**
non-legacy clips of `sharedassets0.assets` bind completely to one of its **27** Animator hierarchies (15,834 transform bindings among them). `m_MuscleClipSize` is **not** the serialized length of the muscle block:
it runs 388 bytes over on every clip, so it cannot serve as an end oracle (the object's end after the events does). The quaternion order x, y, z, w gave upright heads in the first picture, which settles it as far as a picture can.
`ToFigureClip` turns a bound clip into keyframed curves for `FigureAnimator`: a streamed cubic is reproduced exactly by Hermite from the key values and the slopes at both ends of each piece; the in-cockpit
prefabs bind **69** (`kerbalMale`) and **41** (`kerbalFemale`) clips (the user-interface icon clips bind only the root and are left out).

**The portrait table, `[H]`** (`CrewPortraitTable`; the data does not say which clip goes with which state): body layer `head_idle` looped (a 20.8 s whole-upper-body loop with the blinks), with an `idle_anim*` one-shot
every 6 to 12 s; head layer a `head_rotation_*` look-around every 4 to 9 s when calm, and while afraid the looped `head_rotation_panicLookingUp`, `panicShakeFront`, `panicShakeCircle`; face layer a happy or excited face
every 8 to 16 s when calm, and the male rig's looped `head_faceExp_panic_smallAmount`, `_halfOpen`, `_extremeVar2` in the three stages of fear (the female rig has no `head_faceExp_*` clips and shows the head shakes
only). The mood is entered at a g-load of 3, 5 or 8 g or a spin of 1, 2.5 or 5 rad/s and left below 80 % of that (`CrewPortraitRules`).

**Tooling** (`analysis-tools/assetprobe`, corpus path as the first argument, never hardcoded):

```
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> animcomp [file-to-list]
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> animclip [file-to-list]
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> animbind sharedassets0.assets <rootGoPathId> [v]
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> mecbind sharedassets0.assets [v]
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> mecvalues [v]
```

Root pathIds used above (this build): `maleEVA` 9702, `femaleEVA` 6663, `kerbalEVA` 4051, `kerbalMale` 3011,
`kerbalFemale` 4944; the rest are printed by `animcomp sharedassets0.assets`.

### 11.2 In a room (plan 403)

The in-cockpit figure sits in the rooms of the crewed parts (`32`): the figure's `IVA EyeTransform` node (0, 0.602, 0.154 of its root) is the first-person eye, the seat's `kerbalEyeOffset` shifts it, the head (`model01/head02` and the rigid pieces hung from the head bones) is not drawn for its own viewer, and the portrait's three layers (`CrewPortraitController`) play on the seated figure with the vessel's g-load mood, updated at 20 Hz and at most three figures a frame. The seat transform puts the figure at the seat facing its +z; in the Mk1 Command Pod, the Mk1 Cockpit and the Mk1-3 Pod that is the part's nose with the part's -z as the person's up (`32` section 4).
