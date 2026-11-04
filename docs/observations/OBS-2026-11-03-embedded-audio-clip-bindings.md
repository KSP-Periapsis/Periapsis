# OBS-2026-11-03 — What binds each embedded audio clip (jetpack, footsteps, docking)

**Status:** complete for the data part; the behavioural part is queued (`QUEUE.md` §"Ready — sound (`29`)")  
**Date of run:** 2026-11-03  
**Observer:** Claude (data census only; nothing was played or observed in-game)  
**Reference install:** the read-only reference install's `KSP_x64_Data/` (39 `SerializedFile`s) and `GameData/`  
**OS:** Windows 11

**Question id:** Q-29-clips, Q-29-unnamed-groups (new, `QUEUE.md`)  
**Cites / promotes into:** `29` §8 Q2; `08` §2.2; Periapsis docs/29 §8 Q2 and the known-bugs entry "Sound that is still missing"

---

## 0. Provenance

Derived only from the bytes of the shipped data files. Nothing under `unity-merged/`, `decompiled/` or
`RECONSTRUCTION-NOTES.md` was read. The one engine layout used beyond `14`/`08` is the public `AudioSource`
field order (`m_audioClip` at +28, `m_PlayOnAwake` +40, `m_Volume` +44, `m_Pitch` +48, `Loop` +52; AssetStudio,
same provenance category as `AudioClip.cs`). It is checked by the data: **17 of 17** non-null `+28` slots
resolve to an `AudioClip`, and the `+28` offset is where every `AudioSource` hit lands (§3.1).

Script names below (`MusicLogic`, `AmbienceControl`, …) are `MonoScript.m_Name` strings read from the data,
quoted as identifiers. Clip names are verbatim byte-matched literals, not project text.

## 1. Questions

1. Which of the 170 embedded clip names that no config names are the EVA jetpack, EVA footsteps/landing/jump,
   or docking latch/undock? Can any serialized record show it?
2. Does any data bind the 104 `EFFECTS` groups no module key names (`29` §2.5)?

## 2. Method

New `assetprobe` mode `audiorefs` (`analysis-tools/assetprobe/AudioRefs.cs`):

- every `AudioClip` (class 83) in the 39 player files: **187 objects, 185 distinct names** (two names,
  `sound_click_empty` and `sound_vent_large`, exist in both `sharedassets0` and `sharedassets6`);
- every object in every file scanned at 4-byte alignment for a 12-byte PPtr `(fileId, pathId)` resolving to a
  clip — `fileId 0` in the clip's own file, `fileId k` through externals entry `k-1` (`14` §7.17);
- per hit: referencing class, owning `GameObject`, the `MonoBehaviour`'s script name, byte offset;
- `ResourceManager` (class 147, `globalgamemanagers`) hits print their container key (the `Resources/` path);
- every `AudioSource` (class 82): clip, play-on-awake, volume, pitch, loop, and the scripts on the same
  `GameObject`.

Cross-checked against `audioref.py` (config side): **15 of 185** embedded names are named by a config; **170 are
not** — the same denominator the request gives.

```
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data> audiorefs
python audioref.py <GameData> --audiores <assetprobe audiores list output>
```

## 3. Results

### 3.1 Every clip is referenced by something **[C]**

**1,228 PPtr hits; 187 of 187 clip objects referenced.** Hits by referencing class:

| Referencer | Hits | Reading |
|---|---|---|
| `Shader` (48), `Mesh` (43), `Material` (21), `AnimationClip` (74), `TMP_FontAsset` MB | 516 | **Scan coincidences** — binary payload that happens to spell a PPtr; ignored |
| `PreloadData` (150) | 125 | Scene preload lists; say which scene loads the clip, not which event plays it |
| `ResourceManager` (147) | 92 | The clip is in `Resources/` under the printed key (`sounds/…`, `music/…`) |
| `VFXSequencer` MB | 233 | Facility demolition / repair effect prefabs (`sharedassets9`, `sharedassets7`) |
| `KerbalInstructor` / `MCAvatarController` MB | 82 | Instructor/avatar voice sets |
| `MusicLogic` / `MenuMusic` MB | 56 | Music playlists |
| `GameDatabase` MB (`level0`) | 53 | **The by-name clip table** — every `Resources/sounds/` clip, i.e. the set a bare config `clip = name` can resolve to |
| `FXMonger` MB (flight scene `level7`) | 17 | Flight explosions and splashes |
| `EditorLogic`, `EVAConstructionModeEditor`, `StageManager`, `UIPartActionControllerInventory` MB | 22 | Editor / construction UI clicks |
| `AudioSource` (82) | 17 | A clip pre-assigned on a source, all at +28 |

**85 `AudioSource` objects exist in the whole corpus; 68 have a null clip** (assigned at run time by a script on
the same object). None sits on an EVA crew prefab or a docking-port prefab: the sources' owners are music,
instructors, editor/staging UI, fireworks, splash prefabs, explosion prefabs, demolition prefabs, one
`airspeedNoise` source in the flight scene, and five on `FX Sound` under `GameManagement` in `level9`
(`PSystemSpawn`, `14` §3) driven by `AmbienceControl`.

### 3.2 Clip → event table for the 170 config-unnamed names

Full per-clip table (codec, channels, rate, length, file:pathId, proposed event, label, evidence):
`data/OBS-2026-11-03-embedded-audio-clip-bindings.tsv` (170 rows). **Label meaning here:** `[C]` = a serialized
PPtr binds the clip to the named owner; the event wording for that owner is still an interpretation of its
name. `[P]` = name plus `Resources/` key only. `[H]` = one guess among several.

| Proposed event | Clips | Label | Evidence |
|---|---|---|---|
| Facility / vessel destruction (explosion, debris, flames, underwater) | 63 | [C] binding | 57 by `VFXSequencer` on `*_DemolitionFX` / `Repairs_Thump_*` / `Explosion 4/5`; 6 `sound_explosion_*`, `shipXplosion` in `GameDatabase`, 5 of those also `FXMonger` |
| Music and scene ambience (main menu, space centre buildings, VAB/SPH, space, tracking station, credits, mission builder) | 35 | [C] binding | `MusicLogic`/`MenuMusic` + `ResourceManager` `music/<scene>/…`; `editorLoop01` by name [P] |
| Crew: instructor / mission-control avatar voice (`kbGeneKerman_*`, `kbWernher_*`) | 30 | [C] binding | `KerbalInstructor`, `MCAvatarController` |
| UI: editor, staging, part-action, construction | 13 | 8 [C], 5 [P] | `EditorLogic`/`StageManager`/`EVAConstructionModeEditor`; `sound_click_tock`, `sound_tab_extend/retreat`, `sound_alarm_beep/intermitent` by name |
| Ambience loop on `AmbienceControl` (`level9`) | 5 | [C] binding | `AudioSource`s on `FX Sound`: `sound_wind_constant` (loop, pitch 0.15), `sound_splutter_loop` (loop, 0.8), `THRUSTER Weak (loop mono)` (loop), `AMBIENCE SCI-FI Large Space Hangar…` (loop), `sound_ambience_industrial`; all vol ≈ 0.22–0.42, none play on awake |
| Other ambience by name (`sound_ambience_nature`, `sound_wind_constant_gusts`, `airspeed`) | 3 | [P] | `GameDatabase` only |
| **Docking: couple** (`couple1` … `couple8`) | 8 | **[P]** | `Resources/sounds/couple1..8`, `GameDatabase` only; no config, no `AudioSource`, no other referencer. Stereo PCM16, 1.30–3.68 s, 48 kHz (7) / 44.1 kHz (1); an 8-way variant set fits a randomly-chosen one-shot |
| Docking: undock / release (`sound_release_quick`) | 1 | [H] | `GameDatabase` only; mono 11 kHz 6.2 s; could equally be a clamp or fairing release |
| EVA construction welding sparks (`sound_welding_sparking_01..03`) | 3 | [P] | `Resources/sounds/weldingsparks/`; the EVA part config names its sibling `sound_welding_attachment = weldingLaser` |
| Prefab one-shots with a pre-assigned source (`explosion2/3`, `kerb-o-splat` on `SplatMark`, `sound_splash_heavy/soft` + `ExplosionWaterSpl…` on `fx_splashdown*`/`fx_waterSurface` via `Splashdown`, `reentry_burn` on flight-scene `airspeedNoise` (loop), `desertsstvsignal` on `AudioMuter` (loop)) | 8 | [C] binding | `AudioSource` +28 |
| `sound_click_engage` | 1 | [H] | `GameDatabase` only; 2.1 s mono — UI click or engine-ignition click |
| **EVA jetpack** | **0** | **[P] none exists** | see §3.3 |
| **EVA footsteps / landing / jump** | **0** | **[P] none exists** | see §3.3 |

Total 63 + 35 + 30 + 13 + 5 + 3 + 8 + 1 + 3 + 8 + 1 = **170 of 170**, zero unclassified.

### 3.3 Jetpack and footsteps: no clip in the data **[P]**

- No clip name among all 185 embedded and 86 loose contains `jetpack`, `eva`, `step`, `foot`, `walk`, `land` or
  `jump`. Raw byte scans of all `level*`, `*.assets` and `globalgamemanagers` for `footstep`/`Footstep`:
  **0 hits**. `jetpack`/`Jetpack` hits (≈ 6,800) are all mesh, bone, collider, texture and animation names
  (`bn_jetpack` 6,339, `jetpackControls` 89, `openJetpack`/`closeJetpack` 10 each, …) — none is an audio object.
- No `AudioSource` exists on any EVA object (§3.1).
- The only clip near the idea, `THRUSTER Weak (loop mono)`, is bound to `AmbienceControl` in `PSystemSpawn`
  together with wind, splutter and hangar ambience — an ambience layer, not the jetpack. Proposing it as the
  jetpack sound is **refuted by its binding** (it has an owner, and the owner is not EVA).
- The EVA part configs name two clips by the legacy key (`29` §4.2): `sound_click_tick = placementNotAllowed` and
  `sound_welding_attachment = weldingLaser`, plus the `golf`/`banana*` groups → loose `ksp1_*` files. Nothing else.

So from data, either the shipped game plays **no** jetpack/footstep sound, or it reuses a clip already named
elsewhere (the RCS loops `sound_rocket_mini`/`sound_rocket_spurts` are the obvious candidates) by a name that
lives only in code. Data cannot separate those; only listening can (`QUEUE.md` Q-29-clips).

### 3.4 The 104 unnamed `EFFECTS` groups: data does not bind them **[C negative]**

- No `AudioSource`, `MonoBehaviour` or prefab references a group by name: raw scans for `running` and
  `disengage` find **0** hits in any player file; `bananaOne` **0**; `golf` hits are font/glyph data.
- `engage` occurs once per file in `globalgamemanagers` and `sharedassets0` — both are the clip name
  `sounds/sound_click_engage`. `flameout` occurs only in the prefab names `fx_exhaustSparks_flameout[_2]`
  (already `29` §3.3) and one UI string; no record carries a default effect name.
- Part modules are configured from `.cfg`, not serialized prefabs, so there is nowhere in the player files a
  default `engageEffectName` could be stored.

Result: data cannot settle `29` §8 Q2. The behaviour is queued as Q-29-unnamed-groups.

## 4. What this changes

- `29` §8 Q2: add the negative data result (§3.4) and point at the queue entry.
- Periapsis "Sound that is still missing": docking may use `couple1..8` [P]; jetpack and footsteps have no
  dedicated clip in the shipped data [P] — wait for Q-29-clips before choosing stand-ins, or choose them as a
  project decision.
- `08` §2.2: `GameDatabase` in `level0` is the by-name index for **53** `Resources/sounds/` clips — the set a bare
  config clip name resolves against.

## 5. Not done

Nothing was played or listened to; every event label above is from names and bindings, not from sound.
