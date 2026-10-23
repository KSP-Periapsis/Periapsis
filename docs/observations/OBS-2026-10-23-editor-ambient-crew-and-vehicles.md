# OBS-2026-10-23 — Ambient crew figures and vehicles in the two vessel-editor buildings

**Status:** complete
**Date of run:** 2026-10-23
**Observer:** Claude (static analysis of the shipped data files; nothing was run in-game)
**Reference install:** build id 03190 (`buildID64.txt`, 2022-12-12)
**Question id:** Periapsis research request of 2026-10-23 (not queued in `QUEUE.md`)
**Cites / promotes into:** plan 546 (`docs/plans/546-editor-ambient-crew.md`) builds from it; `17-ksc-facility-data.md` §14 and `30-crew-figure.md` §1.1
point here. One correction in place: §2.2 (the `level17` rows' composition).

---

## 0. Provenance (read first)

Everything here was derived from the **bytes of the shipped files** under `KSP_x64_Data/`. No decompiled source
and nothing under `unity-merged/` was read. Layouts are the public Unity 2019.4 ones that `assetprobe` already
validates on the whole corpus: `GameObject` and `Transform` (`14` §7), `MonoBehaviour` base (`14` §7.8),
`Animation` (`30` §4, 44 + 12n bytes), `AnimationClip` (`30` §5), and `SkinnedMeshRenderer` (`30` §2).
Nothing here is capped by provenance. The labels below reflect the evidence only.

**What this record can't tell you.** The data names the scripts only by `scriptId`. It stores their fields, but
not what the scripts do with them. Anything about *behaviour* — walking speed, waypoint order, how long an actor
idles — is runtime code and isn't in the data. That's §5.

Reproduce with (corpus path as argument, never hard-coded):

```
dotnet run --project format-docs/analysis-tools/assetprobe -- <KSP_x64_Data> ambientcrew level17 VABCrew
dotnet run --project format-docs/analysis-tools/assetprobe -- <KSP_x64_Data> clipkeys sharedassets17.assets 75
dotnet run --project format-docs/analysis-tools/assetprobe -- <KSP_x64_Data>/level17 animcomp level17
```

Two new modes were written for this record: `ambientcrew` and `clipkeys`, both in
`analysis-tools/assetprobe/AmbientCrew.cs`. `AnimClip.cs` now also keeps each key's (time, value) pairs.
The tables in §2 were produced from `ambientcrew` output; they are in
`data/OBS-2026-10-23-editor-crew-actors.csv` (243 rows) and `data/OBS-2026-10-23-editor-crew-waypoints.csv`
(210 rows).

## 1. Where the editor interiors are **[C]**

`level10` (`VABscenery`) and `level11` (`SPHscenery`) are the editor scenes `17` §2.4 already describes. Each has
an `Interior` node with **no children**: the room isn't in those files. It is in six separate scenes, one per
building per tier:

| Scene file | Root | Building | Interior subtree | Crew root (`m_Name`) |
|---|---|---|---|---|
| `level12` | `SPHlvl1` | horizontal hangar, tier 1 | `SPH-1_Interior` | `SPHCrew` |
| `level13` | `SPHlvl2` | horizontal hangar, tier 2 | `SPH_2_interior` | `SPHCrew` |
| `level14` | `SPHmodern` | horizontal hangar, tier 3 | `SPH_interior_modern` (scale 0.8) | `SPHCrew` |
| `level15` | `VABlvl2` | vertical assembly building, tier 1 | `VAB_lev1_interior` | `VABCrew` |
| `level16` | `VABlvl3` | vertical assembly building, tier 2 | `vab_interior_lev3` | `VABCrew` |
| `level17` | `VABmodern` | vertical assembly building, tier 3 | `VAB_interior_modern` (scale 0.9) | `VABCrew` |

The building is `[C]`: the scene names say it, and the crew-root names agree. The tier order is `[P]`. The root
names give it (`lvl1 < lvl2 < modern`, `lvl2 < lvl3 < modern`), but nothing in these files links them to the
facility tier array (`17` §5.1).

**The ambient figures are objects in these scenes, not separately referenced models** `[C]`. Each crew root's
subtree holds every actor's complete rig and skinned meshes, inline. The scene references only the clip and mesh
*data* from other files (§3).

## 2. The actors

### 2.1 Count per building per tier **[C]**

Each crew root has the same four groups: `GroundCrew`, `Mechanics`, `Scientists` (`Scientist` in the hangar),
and `Waypoints`. Counts are direct children of each group, walked with `ambientcrew`. Every actor is active, and
none has an inactive ancestor below the crew root.

| Scene | `GroundCrew` | `Mechanics` | `Scientist(s)` | **Actors** | Waypoint nodes |
|---|---|---|---|---|---|
| `level12`, `level13`, `level14` (hangar) | 8 | 28 | 5 | **41** | 35 |
| `level15`, `level16`, `level17` (assembly building) | 8 | 27 | 5 | **40** | 35 |

`Mechanics` splits by node name into 7 kinds: `Mechanic`, `MechanicDriller`, `MechanicHammer`,
`MechanicLugWrench`, `MechanicScrew`, `MechanicWrench` and `MechanicWrenchEnglish`. There are 4 of each, except
`MechanicLugWrench`, which has 4 in the hangar and **3** in the assembly building. That one node is the whole
41-vs-40 difference.

The data confirms a second count independently. The scene-wide `Animation` census (`animcomp`) finds 41 / 41 /
43 / 40 / 40 / 43 components in `level12`–`17`. The actors account for 41 / 41 / 41 / 40 / 40 / 40 of them. The
2 + 3 left over in `level14`/`level17` are the vehicle and lighting animations in §4.

**No vehicles sit under the crew roots** `[C]`. The vehicles are a separate prop group, only in the tier-3 scenes
(§4).

### 2.2 Placement and frame **[C]**

Every actor is a single node with these components: `Transform`, `Animation`, `Rigidbody`, and one
`MonoBehaviour`. Its rig sits below it: `globalMove01/joints01/bn_spA01/…`, the same naming as the full-size figure
in `30` §1.1.

**Room frame**, as used in the CSVs: the scene root's local frame, with the root's own transform excluded. To get
there, compose the crew root's transform with its ancestors' transforms:

| Scene | Crew-root local pos | Crew-root rot | Crew-root scale | Ancestor scale | **Net scale** |
|---|---|---|---|---|---|
| `level12` | (2.4579, −0.1673, 4.7525) | identity | 1 | 1 | **1** |
| `level13` | (2.4579, −0.0692, 4.7525) | identity | 1 | 1 | **1** |
| `level14` | (2.0043, −0.0865, 0) | identity | 1.25 | 0.8 | **1.000** |
| `level15` | (0, −0.2689, 0) | +90° about y | 0.99999 | 1 | **1** |
| `level16` | (0, −0.2689, 0) | +90° about y | 0.99999 | 1 | **1** |
| `level17` | (0, −0.2988, 0) | identity (the interior node above it turns **+90° about y**, see below) | 1.1111 | 0.9 | **1.000** |

The scene author has evidently cancelled the tier-3 interior's 0.8 / 0.9 scale on the crew root. As a result, **the
actors are at a net scale of 1 in every scene** `[C]` (the arithmetic is exact to float32).

**One layout per building, placed rigidly** `[C]`, by comparing node name, x/z and yaw in the room frame:
- Hangar: `level13` matches `level12` on **40 of 41** actors. The exception is one `MechanicWrenchEnglish`,
  which moved from (22.03, 6.13) to (20.05, 4.82). `level14` matches `level12` on **41 of 41** up to a translation
  of (−0.855, −4.752).
- Assembly building: `level16` matches `level15` on **40 of 40**. `level17`'s rows, as the probe composed them, have the same layout rotated −90° about y.
  **Corrected 2026-10-23 (plan 546).** That "rotation" was the probe's omission: the interior node the `level17` crew root hangs from (`VAB_interior_modern`)
  carries a **+90° turn about y** (and the 0.9 scale), which the probe's composition into the room frame left out (it took the ancestors' scale and position
  and not their rotation; the other five scenes' interior nodes have none). Composed with it, `level17`'s figures stand exactly where `level15`'s do, so the
  assembly building has one layout in all three levels, and the figures turn with the room they stand in, as they must (the room's geometry hangs from the
  same node). The `level17` rows of `data/OBS-2026-10-23-editor-crew-actors.csv` and `-waypoints.csv` are left as measured; true room-frame values are those
  rows turned a quarter turn (x', z', yaw') = (z, −x, yaw + 90°), which is what `EditorAmbientCrewTests` applies. The earlier reading was wrong because a
  rotation sat in an ancestor, which the table above did not list; the net-scale check (§2.2) covers scale only.

Footprints in the room frame (x, z in m):

| | x | z |
|---|---|---|
| hangar (`level12`) | −29.1 … 33.4 | −9.7 … 58.8 |
| assembly building (`level15`) | −22.0 … 29.9 | −19.1 … 23.0 |

Actors stand at y = 0.01–0.15 m.

Every actor's yaw is a multiple of 90°, except `Scientist01`–`03` at 40° / −130° (crew-root frame). The 8
`GroundCrew` stand in two mirrored diagonal rows of 4, all facing −z in the crew-root frame. They are at
x = ±10, ±9, ±8, ±7 and z = 20.85 + 3k, so 1 m apart in x and 3 m in z. All per-actor positions and yaws are in
the CSV.

### 2.3 Mesh, and scale against the full-size figure **[C]**

Skinned meshes per actor kind (`SkinnedMeshRenderer.m_Mesh`, resolved through the externals table):

| Actor kind | Body meshes | Source file |
|---|---|---|
| `Mechanic*` (27/28) | `body01`, `headMesh01`, `hand_left01`, `hand_right01`, `helmetConstr01`, eye/teeth parts | `sharedassets0.assets` — the **same mesh objects** as the full-size figure set (`30` §2) |
| — plus all eight tool sets, every mechanic | `driller_*`, `lugWrench_*`, `screwdrvr_*`, `sldHammer_*`, `wrench_*`, `wrenchE_*` (24 meshes, one bone each) | `sharedassets12.assets` |
| `Scientist*` (5) | `coat01`, `pants01`, `headMesh01`, `hand_*01`, `lens01`, `lensGlass01`, `sciNotes01`, `sciPen01`, `sciPin01` | `sharedassets12.assets` |
| `GroundCrew*` (8) | `groundCrew01_body01`, `groundCrew01_hand_left01/right01`, `headMesh01`, `wand_wand01`, `wand_wand03` | `sharedassets12.assets` |

Every mechanic carries **all** the tool meshes. Each tool hangs under a left and a right node, for example
`grp_l_screwdriver` / `grp_r_screwdriver`. Those nodes are mostly stored inactive. In `level17`, 50 of 54
screwdriver nodes are inactive (27 mechanics × 2 hands) and 4 are active, which equals the number of
`MechanicScrew`. That figure is 52 of 56 in the hangar scenes. So each kind's own tool is selected by which node
is active in the scene data `[P]`; the active nodes weren't individually attributed to their owners.

**Scale relative to the full-size figure: 1.0** `[C]`. Two independent checks agree:
1. The net world scale of every actor is 1 (§2.2).
2. The rig's bind offsets are identical. Here are the local positions of `bn_spA01` (0, 0.2006359, −0.0332792),
   `bn_l_hip01`, `bn_l_knee_a01`, `bn_l_foot01`, `bn_neck01` and `bn_headPivot_a01`, compared on
   `Scientist01` (`level17`) against `maleEVA` (`sharedassets0.assets`): they agree to every printed digit.

The figures look small only because the rooms are large. There is one difference: the full-size prefab carries a
`globalMove01` offset of y = −0.26143 that the ambient actors don't have (0).

### 2.4 Animation clips **[C]**

Every actor's `Animation` has `m_PlayAutomatically` = 1, `m_WrapMode` = 0 (use the clip's own setting), no default
clip, and culling type 1. Within each scene, the clip lists come in **exactly 9 distinct sets**, one per actor kind,
and they are the same in all six scenes. Stored names, in slot order:

| Kind | Clips |
|---|---|
| `GroundCrew` (19) | `idle_a`…`idle_h`, `animA`…`animI`, `wkC_casual`, `wkC_run` |
| `Scientist` (16) | `idle`, `idle_b`…`idle_g`, `notes_a`…`notes_d`, `reading_a`…`reading_c`, `wkC_forward01`, `wkC_run01` |
| `Mechanic` (10) | `idle`, `idle_a`…`idle_d`, `push_a_start`, `push_a_mid`, `push_a_end`, `wkC_forward01`, `wkC_run01` |
| `MechanicDriller` (8) | `idle`, `idle_a`…`idle_d`, `left_drill_a`, `wkC_lugDrill_right_forward01`, `wkC_run01` |
| `MechanicHammer` (10) | `idle`, `idle_a`…`idle_d`, `right_hit_a_start/_mid/_end`, `wkC_run01`, `wkC_forward01` |
| `MechanicLugWrench` (6) | `idle_right_lugDrill`, `right_lug_a_start/_mid/_end`, `wkC_lugDrill_right_forward01`, `wkC_run01` |
| `MechanicScrew` (10) | `idle`, `idle_a`…`idle_d`, `right_screwdriver_a_start/_mid/_end`, `wkC_forward01`, `wkC_run01` |
| `MechanicWrench` (10) | `idle`, `idle_a`…`idle_d`, `right_hit_a_start/_mid/_end`, `wkC_forward01`, `wkC_run01` |
| `MechanicWrenchEnglish` (10) | `idle`, `idle_a`…`idle_d`, `left_pipe_a_start/_mid/_end`, `wkC_forward01`, `wkC_run01` |

The clips are legacy clips in `sharedassets12.assets`, sampled at 24 fps. The walk and run cycles loop: in
`wkC_forward01` / `wkC_casual` / `wkC_lugDrill_right_forward01` (0.9583 s) and in `wkC_run01` / `wkC_run`
(0.6667 s), clip wrap is 2. The `idle` clips have wrap 0 (1.9583 s). `sharedassets12.assets` holds more than one
clip object under some names, for example two `wkC_forward01` (86 and 101 curve paths). The 101-path one plausibly belongs to the scientist
rig, with its extra coat bones `[P]`. The table names clips; it doesn't say which object of a shared
name each kind binds.

**The walk and run clips are in place** `[C]`. `wkC_forward01` has 258 curves and no curve on `globalMove01` or
`joints01`. The pelvis (`bn_spA01`) only sways (x from +0.018 to −0.011 over the cycle). So the clips themselves
move nobody across the floor.

## 3. How they move

### 3.1 Waypoint objects in the scene **[C]**

`Waypoints` holds 35 empty `Transform`s per scene, in four families:

| Family | Count | y (crew-root frame) |
|---|---|---|
| `MechanicWaypoint01`–`20` | 20 | 0.280 |
| `PlatformWaypoint01`–`08` | 8 | 0.320 |
| `ScientistWaypoint01` | 1 | 0.300 |
| `ShellWaypoint01`–`06` | 6 | 0.379, each yawed 90° |

The eight `PlatformWaypoint`s form an octagon around the crew root's origin, 45° apart. Four are at 9.18 m and
four at 9.23 m (on the diagonals). That reads as a walkway around the central build area `[P]`. All 210 waypoint
positions are in the CSV.

### 3.2 The per-actor component holds a waypoint list **[C]** (layout), **[H]** (meaning of the two scalars)

Each actor kind has its own `scriptId`: 9 distinct ones, one per kind (listed in the `ambientcrew` output). After
the `MonoBehaviour` base, the custom region is exactly this, in every scene:

```
float32              field0      0.7 on every Mechanic*/Scientist* (32 of 40 / 33 of 41); 0 on every GroundCrew (8)
int32                n           waypoint count
n × PPtr<Transform>  (int32 fileId = 0, int64 pathId)   each resolves to a node under that scene's Waypoints group
int32                tail        0 on all 243 actors
```

**Falsification test, run.** The custom-region length must equal 12 + 12n, and the number of resolving PPtrs must
equal n. Both hold on **243 of 243** actors across the six scenes (41 + 41 + 41 + 40 + 40 + 40), for region
lengths 12, 36, 84, 108, 132 and 144 B. No byte is unaccounted for.

Even with 9 distinct `scriptId`s, the serialized layout is the same across kinds. The trailing int32 could be an
empty list's count `[H]`. Lists in `level17`:

| Actors | n | Waypoints |
|---|---|---|
| 8 mechanics | 11 | `MechanicWaypoint01`–`11` |
| 4 mechanics | 10 | `MechanicWaypoint01`–`10` |
| 7 mechanics | 11 | `MechanicWaypoint10`–`20` |
| 4 mechanics | 11 | `11`–`20`, then `10` |
| 4 `Mechanic` (push) | 6 | `ShellWaypoint01`–`06` |
| `Scientist01`, `Scientist02` | 8 | `PlatformWaypoint01`–`08` |
| `Scientist03` | 2 | `ScientistWaypoint01`, `PlatformWaypoint04` |
| `Scientist04`, `Scientist05`, all 8 `GroundCrew` | 0 | — |

The four list shapes split the floor into two halves (waypoints 01–11 and 10–20, overlapping at 10–11). The data
doesn't say whether the order is a sequence or a set to choose from.

`field0` = 0.7 is a plausible walk speed in m/s, but its meaning is **`[H]`**: nothing in the data defines it.

Each actor also has a `Rigidbody`. Its fields weren't decoded for this record.

### 3.3 No baked paths for the figures **[C]**

No `AnimationClip` that any actor references animates the actor node or `globalMove01` (§2.4). No other
`Animation` in these scenes targets a crew node (§2.1 accounting).

The **movement law** — how an actor travels between its waypoints, at what speed, when it switches between
walk / run / idle / work clips, and how long it dwells — **is not in the data. It's runtime behaviour.** This is a
negative result `[C]`, bounded by the census in §2.1.

## 4. Vehicles: baked looping paths, tier 3 only **[C]**

Neither the crew roots nor the tier-1/2 scenes contain a vehicle. The `Animation` census in `level12`, `level13`,
`level15` and `level16` is 100 % actors (41 / 41 / 40 / 40). The vehicles are `MeshFilter` props under a
`model_props` node in the two tier-3 interiors, driven by **one legacy clip on the group node**.

Three of those clips animate vehicles; the fourth (§4.2) animates a truck riding an elevator. All are legacy clips
at 60 fps with clip wrap **2** (`[P]` that this means the public `WrapMode.Loop`):

| Clip (stored name) | File:pathId | Length | Curves |
|---|---|---|---|
| `model_sph_interior_props_anim` | `sharedassets14.assets`:34 | 30.000 s | 5 rotation + 4 position |
| `model_vab_interior_props2_anim` | `sharedassets17.assets`:75 | 30.000 s | 5 rotation + 4 position |
| `model_vab_interior_props1_anim` | `sharedassets17.assets`:74 | 62.017 s | 1 rotation + 3 position |

### 4.1 Truck paths in the `model_props` group

**Frames.**
- `level14`: `model_props` sits at (0, 0.2, 0) under `SPH_Interior_Geometry` → `SPH_interior_modern` (scale
  0.8).
- `level17`: `model_props` sits at (0, 0.2, −30.079) under `VAB_Interior_Geometry` → `VAB_interior_modern`
  (scale 0.9).

So the props are at **0.8× / 0.9×** scale in the room frame. Unlike the actors, nothing cancels this.

The units in the next table are `model_props`-local. A "chord length" is the sum of straight segments between
keys, so it is a lower bound on the true path length `[P]`. Every path is closed: its last key equals its first,
except `truck_h03` in `props2`, whose ends are 2.01 m apart.

| Node | `level14` | `level17` | Pos keys | Chord length / 30 s |
|---|---|---|---|---|
| `model_prop_truck_m01` | animated | **no such node** — the curve has no target `[C]` | 21 | 709 m (23.6 m/s) |
| `model_prop_truck_m02` | animated | animated | 10 | 439 m (SPH) / 506 m (VAB); both last key 28.783 s |
| `model_prop_truck_h02` | animated | animated | 7 | 536 m (17.9 m/s) |
| `model_prop_truck_h03` | animated, plus `Spotlight` rotation (84 keys) | animated, plus `Spotlight` rotation | 10 / 9 | 364 m (SPH) / 552 m (VAB) |
| `model_prop_truck_h01` | **static** — no curve | **static** | — | — |

So `level14` animates 4 of 5 trucks, and `level17` animates 3 of 4: its clip also carries an `m01` curve for a
truck that isn't in the scene.

The paths lie at y = 0 and span roughly x −155…138, z −51…146 (local). The starting positions (first key) are 98–
180 m from the origin, and the static `h01` is at 190 m (`level17`). That puts them so most of each loop is well outside the crew footprint of §2.2. The trucks appear to drive
around **outside** the building, seen through its doors, rather than across its floor `[H]`. A viewing check would
settle that.

The `level17` group's `Animation` lists **two** clips: `model_sph_interior_props_anim` and, as its default,
`model_vab_interior_props2_anim`. Only the default is consistent with that scene's node set.

Truck meshes are all `Mesh1`, `MeshFilter`s that resolve into `sharedassets14.assets`:
- pathIds 10, 15, 16, 17 for `truck_h03`, `h01`, `m02`, `h02`;
- pathId 12 for `level17`'s elevator truck (§4.2).

### 4.2 The assembly-building elevator truck (`level17` only)

`model_vab_interior_props1_anim` sits on `VAB_Interior_Geometry`, under `VAB_interior_modern` (scale 0.9). It moves
three nodes.

**`model_vab_prop_truck_01`** has 25 position keys and 80 rotation keys over 62.017 s.
- Path: a closed loop from (11, 0, −28) back to the same point. Chord length 306 m (4.9 m/s).
- Bounds: x −18.8…32.0, z −29…21, and **y 0…64**. The truck rides up 64 m.
- Yaw: 0° at the first and last keys.

**`model_vab_elevators/elevator_platform1`** moves in y only:

| t (s) | 25 | 30 | 35 | 45 | 47.333 | 61.667 |
|---|---|---|---|---|---|---|
| y (m) | 101 | 64 | 64 | 0 | 0 | 101 |

**`model_vab_elevators/elevator_platform2`** moves in y only:

| t (s) | 5 | 10 | 15 | 24.967 | 30 | 40 |
|---|---|---|---|---|---|---|
| y (m) | 0 | 16 | 16 | 64 | 64 | 0 |

`elevator_platform3` and `elevator_platform4` exist but have no curves.

The truck's y = 64 matches the platforms' 64 m stop, so the truck appears to be carried by a platform `[P]`. The key
times are in the `clipkeys` output.

### 4.3 Other animation in these scenes

These lighting clips account for the rest of the `Animation` census; they don't move anything:

| Clip | Length | Wrap | Curves |
|---|---|---|---|
| `model_vab_interior_lights_anim` (`sharedassets17.assets`:73) | 1 s | 2 | 12 float, 6 paths |
| `model_sph_interior_lights_anim` (`sharedassets14.assets`:33) | 4 s | 2 | 6 float, 3 paths |

## 5. Sound **[C] negative**

There are **0 `AudioSource` components** (classId 82) anywhere in the six interior scenes. That covers the full
scene-root subtrees, actors and props included: classId histogram from `subtree <file> <rootPathId> 40`.

The actor `MonoBehaviour`s hold no PPtr to an `AudioClip`. Their custom regions are fully accounted for by
waypoint PPtrs and two scalars (§3.2, 243 of 243). If there is any ambient sound for the figures or
trucks, it comes from runtime code or from elsewhere in the scene graph. None is attached to these objects.

## 6. Is it enough to reproduce?

| Element | In the data | Not in the data |
|---|---|---|
| Who, where, how many | yes, fully (§2.1–2.2, CSVs) | — |
| Figure model and scale | yes: full-size rig, scale 1, meshes named, tool chosen by active node (§2.3) | — |
| Clips | yes: per-kind sets by stored name (§2.4) | when each clip plays, blending |
| Figure movement | waypoint positions and per-actor waypoint lists (§3) | the movement law: speed (`field0` = 0.7 `[H]`), order, dwell, clip switching. Designer's choice. |
| Vehicles | yes, completely: baked looping curves (§4) | — |
| Sound | nothing attached (§5) | — |

**Verdict.** The trucks and elevators can be reproduced exactly from the data. The figures can be placed,
dressed and animated exactly. Their wandering, though, needs a small behaviour of Periapsis's own design: walk
between the listed waypoints, play the walk clip while moving, and play idle or work clips at stops. The data
supplies the inputs to that behaviour, not the behaviour itself.

## 7. Follow-ups

- Decode the `Rigidbody` flags (kinematic or not), if the behaviour design needs them.
- A viewing check would settle the `[H]` that the trucks are outside the building (§4.1).
- Attribute the 4 active tool nodes to their owners, to promote §2.3's tool selection from `[P]`.
- Promote §1–§4 into `17-ksc-facility-data.md`.
