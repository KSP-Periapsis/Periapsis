# Periapsis

An open-source, independently-implemented spaceflight simulation engine that loads the data files of a
legitimately-owned install of the original game it is compatible with.

Original code. Player-supplied assets. **No game content is redistributed, ever.**

The model is OpenMW and OpenTTD: the engine is ours, the content is the player's.

---

## Status

**Specs + clean-room product in active development.** This directory holds the format
specifications, observations and analysis tools, plus implementation-only docs (`plans/`, `TESTING.md`). Implementation lives in
this repo's `sim/`, `data/`, `unity/`, `tools/` and `tests/` — clean-room only. For implementation status, see
`00-project-plan.md` §3–§4 and `plans/`.

| Format / layer | State |
|---|---|
| Text container (`.cfg`, `.craft`, `.sfs`, `.loadmeta`) | **Specified (read + write).** One format for all four; read: zero anomalies across 1,048 files; write: `01` §12 |
| Texture pipeline (`.mbm`, DDS, PNG) | **Specified.** Including the reference-resolution rule, which is the non-obvious part |
| Model container (`.mu`) | **Nearly complete.** Every chunk type decoded; **701/702** byte-exact (`02` draft 9); 1 residual file |
| Audio (`.wav`, `.ogg`) | Standard formats, characterised |
| Archives (`.ksp`) | Unity AssetBundles; directory reader 219/228; node payloads not yet parsed |
| **Simulation core (Phase 2)** | **Requirements skeleton** in `09` — contracts and textbook maths; implemented in `sim/` (plans 001–062) |
| **Presentation (Phase 3)** | **Requirements skeleton** in `10` — adapter, 27 shaders, UI functions, localization; implemented in `unity/` |
| Scene data / planetary textures (`KSP_x64_Data/*.assets`) | **Container specified.** `SerializedFile` header/type-table/object-table validated at zero anomalies across 39 files (`14`); texture pixels (`14` §7.3–§7.4), body catalogue and orbits (`15`), atmosphere (`16`), facilities (`17`) and the Unity mesh layout (`20`) since decoded. Open: SOI as a stored field (derivable) and the items in `15` §8 |

---

## Documents

Read in this order.

| | Document | What it is |
|---|---|---|
| — | [`CONTRIBUTING.md`](CONTRIBUTING.md) | **Read first.** Two hard rules on how knowledge enters this project |
| 00 | [`00-project-plan.md`](00-project-plan.md) | Full plan: phases, milestones, risks, next actions |
| 01 | [`01-config-container-format.md`](01-config-container-format.md) | The text container carrying nearly all non-binary content |
| 02 | [`02-mu-model-container.md`](02-mu-model-container.md) | The binary model container: hierarchy, meshes, materials |
| 03 | [`03-texture-pipeline.md`](03-texture-pipeline.md) | Texture formats and how references actually resolve |
| 04 | [`04-specification-standard.md`](04-specification-standard.md) | How specifications here are written, evidenced, validated |
| 05 | [`05-reverse-engineering-method.md`](05-reverse-engineering-method.md) | The method that produced 01–03, and the traps it hit |
| 06 | [`06-terminology.md`](06-terminology.md) | Canonical vocabulary; the one place naming is mapped |
| 07 | [`07-architecture-decisions.md`](07-architecture-decisions.md) | Decision records with the reasoning preserved |
| 08 | [`08-archives-and-audio.md`](08-archives-and-audio.md) | Unity AssetBundles, audio, and craft metadata |
| 09 | [`09-simulation-core.md`](09-simulation-core.md) | Phase 2 sim requirements: frames, orbits, physics/resource data contracts |
| 10 | [`10-presentation-layer.md`](10-presentation-layer.md) | Phase 3 presentation: sim→render seam, shaders, UI, localization |
| 11 | [`11-behavioural-observation.md`](11-behavioural-observation.md) | How behavioural knowledge enters; promotion into specs |
| 12 | [`12-moddability.md`](12-moddability.md) | Phase 4: content, patches, plugins, runtime options |
| 13 | [`13-validation-harness.md`](13-validation-harness.md) | Corpus validation CLI/profiles/exit codes |
| 14 | [`14-planetary-scene-data.md`](14-planetary-scene-data.md) | Unity `SerializedFile` scene data (`KSP_x64_Data/`): header/type-table/object-table, `Texture2D`/`GameObject`/`MonoBehaviour` field layouts, and locating `CelestialBody`/PQS by scriptId |
| 15 | [`15-celestial-body-data.md`](15-celestial-body-data.md) | `CelestialBody`'s own game-authored fields: radius, surface gravity, internal name, the derived-vs-stored μ question, and the orbital elements (§7) |
| 16 | [`16-atmosphere-data.md`](16-atmosphere-data.md) | Per-body atmosphere fields: pressure and temperature curves, cross-checked against published figures |
| 17 | [`17-ksc-facility-data.md`](17-ksc-facility-data.md) | Space-centre facility scene data: facility nodes, tiers, ground and connector geometry, materials |
| 18 | [`18-engine-part-data.md`](18-engine-part-data.md) | Engine part data: engine modules, thrust transforms, mounting-node topology, shrouds/fairings |
| 19 | [`19-camera-and-origin-contracts.md`](19-camera-and-origin-contracts.md) | Implementation-side camera/origin invariants: coordinate spaces, surface placement, `Factor = 1` precision, diagnostic recipe, failure log |
| 20 | [`20-unity-mesh-format.md`](20-unity-mesh-format.md) | Unity `Mesh` (`classId 43`) on-disk geometry inside `SerializedFile`: submesh table, vertex-channel packing and derived stride, index buffer, `StreamingInfo`. Unblocks ground-facility geometry — read with `14` §7.17 (externals) and `17` §6 |
| 21 | [`21-part-animation.md`](21-part-animation.md) | Part animation semantics on top of `02` §8.10: curve target kinds, clip wrap mode, config→clip and config→transform bindings, solar panels / antennas / radiators / landing gear, and which clip key a stored model matches |
| 22 | [`22-electrical-part-data.md`](22-electrical-part-data.md) | Electric charge part data: solar panel and generator output, stored charge, command / reaction-wheel / light / ion-engine draw, with the keys deliberately not modelled |
| 24 | [`24-air-intake-data.md`](24-air-intake-data.md) | Air intake data: the `ModuleResourceIntake` keys, the three Mach-curve shapes, the `IntakeAir` resource and its consumers, saved intake state; the supply law is left open (§7) |
| 27 | [`27-compiled-shaders.md`](27-compiled-shaders.md) | Compiled shaders: where the 243 player-file and 184 bundle Shader objects ship, the 2019.4 Shader / type-tree / UnityFS-LZMA layouts, and a runtime procedure that wraps the user's own shaders into a bundle the target engine loads (243 loaded, 240 supported); provenance contract in §7, owner decision pending |
| 28 | [`28-ladders.md`](28-ladders.md) | Ladders: the `Ladder` object tag (36 objects), the three small collider chunks they carry (tags 26 to 28), the climb axis, which ladders touch, telescopic ladders (`RetractableLadder`, clip direction, saved state) and where the stock craft have them |
| — | [`TESTING.md`](TESTING.md) | Driving the running game in the Unity Editor over MCP: the flight harness, the tooling's ways of reporting "fine" without looking, and the measurement traps |
| — | [`observations/`](observations/) | Optional dated runs; queue is documentation-only until executed |
| — | [`analysis-tools/`](analysis-tools/) | The throwaway analysis instruments the specs cite (`muprobe`, `assetprobe`, `shaderprobe`, `decalfit`, the `.py`/`.ps1` censuses and their outputs). Paths in the specs are relative to this folder; each tool takes the install path as an argument |

---

## The two rules that shape everything

**Provenance.** A decompilation of the original exists and must never enter this project. Knowledge arrives
through exactly two audited channels — a specification derived from data files, or a dated behavioural
observation. A contributor who has read the decompilation of a subsystem does not author that subsystem.

This is not caution for its own sake. Projects derived from decompilation have been taken down and litigated;
independently-reimplemented projects on this same player-supplied-assets model have not. The distinguishing
variable is authorship provenance, not licence and not intent. `CONTRIBUTING.md` §2.

**Naming.** The project does not use the original's marks in its own naming — no title, abbreviation, crew
species name, or celestial body names in project-authored text. Strings a loader must *byte-match* are
preserved verbatim and quoted as literals, because renaming them would make the specifications wrong.
`CONTRIBUTING.md` §3, vocabulary in `06`.

---

## Architecture in brief

- **`sim/`** — simulation core. Authoritative world state in float64/int64. **Zero engine types**, enforced in
  CI. Headless and unit-testable without a renderer.
- **`data/`** — format loaders, written against the specifications in this directory.
- **`unity/`** — presentation only. Consumes simulation state projected into a camera-local float32 frame.
- **`tools/`** — analysis and validation harnesses.

The layering exists so the engine choice stays reversible and the simulation stays testable. Target engine is
Unity 6; the original's floating-origin problem is solved deliberately at the projection boundary rather than
retrofitted. See `07` for the reasoning on each decision.

---

## Tools

Analysis tools take the corpus path as an argument. **No install path is ever hardcoded** — the repository
does not know where copyrighted content lives.

```bash
dotnet run --project muprobe -- <GameData-path> spans
```

Modes: `walk` (the chunk-table validator), `sizes`, `final`, `confirm`, `t25b`, `t2`, `matidx`, `spans`,
`meshhdr`, `arrays`, `normals`, `term`, `dump`, `trace`, `tagscan`. Each answers one structural question and
reports distributions with denominators.

The text-container census takes a filter, so it validates all four text formats:

```bash
powershell -File census.ps1 -Root <install-path> -OutDir . -Filter "*.sfs"
```

---

## Acceptance bar

A format loader is not done when it parses the files someone tried. It is done when it consumes the **entire**
shipped corpus with zero parse failures, zero unknown constructs, zero unconsumed bytes, and zero unexplained
anomalies. That standard is what makes the configuration container specification worth building on, and it
applies to every remaining format. `04` §3.

---

## Non-goals

- No features from the original's sequel — colonies, interstellar, multiplayer.
- No reproduction of the original's UI. Function, not appearance.
- No binary compatibility with the original's mods (`07` ADR-007).
- No redistribution of game assets in any form, including icons.
- No pixel-exact fidelity target. Behavioural fidelity where it affects play.

---

## Licence

Apache-2.0. Chosen over copyleft primarily because plain GPLv3 would likely encumber every mod — plugins
linked against an engine API are generally derivative works — which is self-defeating for a project whose
central value is its mod ecosystem. Reasoning in full at `07` ADR-005.

---

## Legal

Periapsis is an independent reimplementation. It is not affiliated with, endorsed by, or derived from the
source code of the original game or its rights holders. It ships no game content and requires the user to
supply their own legitimately-obtained install.
