# 350-flags.md — Agency flag, craft flags, planted flags and the space-centre pole

**Status:** DONE (2026-10-18). Godot head plus shared code; the Unity head is frozen (ADR-017) and not touched.

## Goal

A player chooses the agency flag when starting a new game, from a grid of the install's flag images and of images they put in a
project-owned user folder, and can change it later at the space centre. Every craft carries a flag (the `.craft` `missionFlag`
field), defaulting to the agency flag and changeable in the editor with a flag button. Parts that have a flag decal draw the craft's
flag; a flag planted by a person outside draws the agency flag with its name; and the flag pole at the space centre flies the
agency flag. Follow the original's behaviour by default.

## Problem

- The game has no flag at all. `GameInfo` (`game.json`) knows name, mode, facility tier. The `.sfs` text the world writes has no
  game-level `flag` pair.
- `EditorAssemblyDraftCraftWriter` writes `missionFlag = ` empty, and the loader and `CraftAssembly.Build` ignore the field.
- `FlagDecal` modules are not read anywhere: a decal quad draws whatever placeholder texture the model carries (36 part config files
  in the install carry the module, 31 parts in the catalogue; the quad names are `flagTransform`, `FLAG`, `Flag`, ..., one per part).
- A planted flag (plan 285) is a project-authored stand-in (`CrewFigureRules.Flag`) with a flat-coloured cloth, and carries only a
  name.
- The facility flag pole's cloth (`Flag` skinned meshes, docs/17 section 8.3) keeps the model's own texture.

## Evidence (corpus, measured 2026-10-18 on the reference install; recorded in `docs/31-flags.md`)

| Field | Where | Corpus |
|---|---|---|
| `flag = <url>` | `GAME` header of a `.sfs` | 75 of 75 scenario/backup saves carry it (`Squad/Flags/default` 63, `Squad/Flags/rings` 12) |
| `flag = <url>` | each `PART` of a saved `VESSEL` (a vessel's flag, per part) | every part of every saved vessel; empty on some |
| `missionFlag = <url>` | `.craft` header | 202 of 220 crafts have the key, 198 non-empty (`Squad/Flags/default` 143, `Squad/Agencies/...` 24, `rings` 11, an expansion's `Agencies` 11, others 9); 18 have no key |
| `PlaqueText`, `placedBy` | `FlagSite` module of a planted flag | 98 of 98 planted flags, plaque empty on all 98 |
| `flagDisplayed`, `isMirrored` | `FlagDecal` module of a saved part | present; not stored in crafts, not used here |
| flag image | `GameData/<mod>/Flags/*.png` | 27 images in `Squad/Flags`, 512 x 256 px (27 of 27); flag urls omit the extension and are relative to `GameData`; the `Agencies`, `FlagsAgency` folders hold more images that saves also name; 183 of 198 non-empty craft flags resolve |

A url resolves to `GameData/<url>.<png|jpg|dds|tga>`. The picker lists the images of folders named `Flags`, as the original's flag
browser does; any url found in a save or craft resolves wherever it lies.

## Solution

**Shared (`data/`, `sim/`).**
- `data/Scene/FlagCatalogue`: finds flag images (the install's `Flags` folders and a user folder `Flags/` under the per-OS saves-root
  parent, `%LOCALAPPDATA%\Periapsis\Flags` on Windows, documented in `README.md` and `docs/31-flags.md`), lists them (url, display
  name, file) sorted with `Squad/Flags/default` first, and resolves a url to a file. A user flag's url is `User/<file name>`. The
  install is only read at run time; nothing is copied.
- `data/Parts/FlagDecalData`: the decal quad names of a part (`MODULE name = FlagDecal`, `textureQuadName`), and whether the part
  shows its flag by default.
- Game flag: `GameInfo.Flag` (`game.json`, key `flag`) is the game's setting, default `Squad/Flags/default`. The world writes it as the
  `flag` pair of its save text (file scope, the original's `GAME` header key name) and reads it from file scope or `GAME`, so the
  save point is the authority on resume and the folder mirrors it. `DemoFreePlaySession.AgencyFlag` carries it in the running game.
- Craft flag: `CraftDocument.MissionFlag`; `CraftAssembly.Build` gives every `CraftAssemblyPart` a `Flag` (the part's own
  `flag` pair when the craft carries one, else `missionFlag`, else empty = "the agency flag"). The editor draft carries
  `MissionFlag`; the writer writes it; a new draft takes the agency flag; the loader reads it. A saved vessel writes `flag` on its
  parts (the original's per-part key), so staging, docking and save/load keep it with no dictionary to carry.
- `RenderPartSnapshot.Flag`: the part's resolved url (its own, else the session's agency flag). `PlantFlag` takes the flag
  (default: the agency flag) and a plaque text; the flag vessel's part carries it, `FlagSite` data is written as the vessel's
  `PERIAPSIS_PLAQUE` pair.

**Godot.**
- `FlagTextures`: url to `ImageTexture`, cached, decoded from the file at run time (Godot `Image`), flipped to the mesh's row order.
- `Ui/FlagPicker`: a modal grid of flag thumbnails in the UiKit/UiTheme style (scrolling at `UiTheme.ScrollStep`, current one
  marked, name of the hovered one, a Select and a Cancel button). Used by the three entry points below.
- New game: the start menu's new-game step shows the agency flag and its change button; the choice is written into `game.json`
  before the first save. The hub gets a flag button (the original changes the flag at the space centre) that opens the picker and
  writes `game.json`, the session and the pole.
- Editor: the top bar gets a flag button showing the craft's flag; choosing changes `MissionFlag` and every decal in the editor
  at once; save and launch carry it through `missionFlag`.
- Decals: after a part model is instanced, the mesh named by each `FlagDecal` quad gets a per-instance material override that
  copies the quad's own surface and swaps its albedo for the flag texture (the template and its shared materials stay
  untouched); a part whose flag changes is repainted without a rebuild.
- Planted flag: the figure's cloth draws the flag texture; a small plaque node shows the flag's plaque text, else its name,
  facing the camera, only within 40 m (the original shows both in the flag's own window).
- Pole: the pole's `Flag` meshes (the cloth) get the agency flag as albedo when the facility is built and when it changes.

**Choices.**
- Per-part override: the original has no craft-file key for it (corpus: no `PART flag` in 220 crafts), so a craft carries one flag and
  the override exists where the original makes one: a planted flag chooses its own flag, and a saved vessel keeps `flag` per part.
- `flagDisplayed` and `isMirrored` are the per-part switches the original keeps in the craft's `FlagDecal` module (132 and 59 of 220 crafts): read from the craft, written by the editor, changed in the editor's part window, drawn as hide and mirror, kept in a save (`docs/31` section 3).
- A person's EVA suit carries `FlagDecal` modules too (pack and suit); the figure comes from the install's prefab (plan 348), so
  those decals stay out of this plan (listed under Future).

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `data/Scene/FlagCatalogue.cs` | New | Flag images: list, resolve, user folder |
| `data/Parts/FlagDecalData.cs` | New | FlagDecal module data of a part |
| `data/Craft/CraftDocument.cs` | Modify | `MissionFlag` accessor |
| `sim/Save/GameInfo.cs` | Modify | `flag` in `game.json` |
| `sim/Save/SavesLocation.cs` | Modify | User flags folder path |
| `sim/World/World.cs`, `sim/Save/FlightSave.cs`, `sim/Save/FlightVesselSnapshot.cs` | Modify | `flag` pair (file scope, per PART), plaque |
| `sim/Craft/CraftAssembly.cs`, `EditorAssemblyDraft.cs`, `...CraftLoader.cs`, `...CraftWriter.cs` | Modify | Part and craft flag, `missionFlag` round trip |
| `sim/Presentation/RenderFrameSnapshot.cs`, `SimPresentationAdapter.cs`, `DemoFreePlaySession*.cs` | Modify | Snapshot flag, agency flag, `PlantFlag(flag, plaque)` |
| `godot/Scripts/FlagTextures.cs`, `Ui/FlagPicker.cs`, `FlagCheck.cs` | New | Textures, picker, harness scenario |
| `godot/Scripts/VesselNodes.cs`, `FlagNodes.cs`, `CrewFigureNodes.cs`, `SpaceCentreNodes.cs`, `Editor/EditorPartModels.cs` | Modify | Decals, planted flag, pole |
| `godot/Scripts/Boot/StartMenu.cs`, `Hub/*`, `Ui/EditorTopBar.cs`, `Harness.cs`, `README.md` | Modify | Entry points, scenario, docs |
| `docs/31-flags.md`, `docs/00-project-plan.md`, `README.md` | New/Modify | Spec with the corpus counts, user folder, plan log |
| `tests/...` | New | Catalogue, round trips, decal data |

## Implementation Order

1. Data: `FlagCatalogue`, `FlagDecalData`, `CraftDocument.MissionFlag`, `GameInfo.Flag`, tests.
2. Sim: part flag through the assembly, save and load, snapshot, planting; tests (round trips).
3. Godot textures and decals in flight; planted flag; pole.
4. Picker; new game, hub and editor entry points.
5. `flags` harness scenario with pictures; docs; full test run once.

## Verification

| Check | Expected |
|---|---|
| Catalogue over the install | 27 `Squad/Flags` images listed, `default` first; every url in the corpus crafts and saves resolves (denominator printed) |
| `game.json` and save text round trip | the flag chosen at new game is read back after `persistent` is written and loaded; a game without the key reads the default |
| `.craft` round trip | draft with a flag writes `missionFlag`, loads back; a stock craft with `missionFlag` reaches every part |
| Part flag through staging and save | a vessel's parts keep their `flag` after a split and a save/load |
| Harness `flags` (pictures) | picker grid; a decal craft (Mk1 command pod, Aeris 4A) in the editor and in flight with a non-default flag; a planted flag; the hub pole with the agency flag |
| Regression | full `dotnet test` (Data and Sim `Passed!` lines), Godot build, `hub` and `editor` scenarios still pass |

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Decal quad orientation or flip differs per model | Medium | Look at the pictures for three parts with different quad names; flip in one place (`FlagTextures`) |
| Decal mesh not found by `textureQuadName` (case, nesting) | Medium | Case-insensitive search by object and mesh name; counted in the scenario's JSON (found of total) |
| Skinned pole cloth not drawn today | Medium | Check first with a picture; draw it if missing (the cloth bind pose is enough) |
| Another agent edits terrain shader and pause/debug menu | Low | Those files are not touched |

## Future Enhancements

1. Flag decals on a person's EVA pack and suit.
2. A flag-plant dialog with the flag choice and plaque text (the harness drives the shared call today).
3. Agency and organization flag folders in the picker.

## Outcome

- Built as planned, plus the decal switches (`flagDisplayed`, `isMirrored`), which the craft files do store (132 and 59 of 220 crafts); the planning corpus pass had missed them. They are the original's per-part override; a different flag per part is not in the craft format (0 of 220 `PART` carry `flag`), so a saved vessel keeps `flag` per part and a planted flag chooses its own through the shared `PlantFlag(name, flagUrl, plaqueText)` call.
- Harness `flags` (Godot, `-harness flags`) and the `eva` scenario's `flag` step produced the pictures listed in `godot/README.md`; numbers are in the report.
- `dotnet test Periapsis.sim.sln` with `PERIAPSIS_KSP_INSTALL` set: Data 1169/1169 and Sim 3145/3145 (this plan added 7 Data and 14 Sim tests, among them the corpus counts of `docs/31`). Godot build clean of new warnings. Scenarios run: `flags` (passed, pictures), `eva` (the new `flagImage` step passes; the older `flag` step's distance check, 2.0 m against a limit under 2.0 m, failed before this plan in 16 of 16 earlier runs and is unchanged), `hub`, `editor`, `editor-gizmo`, `quicksave`, `pause`, `selftest` (53 checks): all passed.
- Not done: flag decals on a person's suit, a planting dialog, decal switches in a flight part window (`docs/31` section 5).
