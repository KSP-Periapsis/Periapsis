# Flags — the agency flag, the craft flag, the part flag and the planted flag

**Status:** draft 1 (2026-10-18, plan 350).
**Derived from:** the text files of the reference install (`GameData/**/*.cfg`, `Ships/**/*.craft`, `saves/**/*.sfs`) and the image files under `GameData/*/Flags`, counted by `tests/Periapsis.Data.Tests/FlagCatalogue350Tests.cs` and `FlagDecalCensus350Tests.cs`, and by one-off scripts over the same files (counts below carry their denominators). The config container is `01`; the part config is `18` and its relatives.
**Deliberately not consulted:** the game's code and its assemblies. Every field name below is a key that appears in the shipped data files, or a name this project chose and says so.

## 1. A flag is a url

A flag is named by a text value: a path relative to `GameData`, with no file extension, for example `Squad/Flags/default`. The same form is used by every
field in section 2. It resolves to `GameData/<url>.<ext>` for the first extension that exists (`.png` first; `.jpg`, `.jpeg`, `.tga`, `.dds` are also accepted).
The install's flag images are **512 x 256** pixels, 2 : 1 (27 of 27 PNGs listed from the `Flags` folders, `FlagCatalogue350Tests`).

**Where the images are.** `GameData/Squad/Flags` holds **27** images (`default` is the stock default). The saves and crafts also name images that live in other folders:
`Squad/FlagsAgency/<name>` (the ESA flag; 22 part entries in the saves), `Squad/Agencies/<name>`, and an expansion's `Agencies` folders. A save or craft may name an image the install
does not hold: of the **198** non-empty `missionFlag` values in the **220** stock crafts, **183** resolve and **15** do not (`Mk2Expansion/Agencies/IA`, `Mk3Expansion/Agencies/AI`,
`Squad/Flags/esa_dark_blue`: the first two folders are not installed, the third is kept under `FlagsAgency`). An unresolved url draws the default flag.

**The picker** lists the images of folders named `Flags` directly under each `GameData/<mod>` (the original's flag browser lists the same), `default` first, then the player's own.

**The player's own flags** (a name chosen by this project, not in the data): images placed in the folder `Flags` next to the saves root (`%LOCALAPPDATA%\Periapsis\Flags` on Windows,
`~/Library/Application Support/Periapsis/Flags` on macOS, `$XDG_DATA_HOME/Periapsis/Flags` or `~/.local/share/Periapsis/Flags` on Linux). A PNG of 2 : 1 (512 x 256 is the stock size) reads best.
The flag's url is `User/<file name without extension>`. The folder is created when the picker opens. Nothing is copied from the install: the images are read where they lie, at run time.

## 2. Where a flag is stored

| Field | File | Meaning | Corpus |
|---|---|---|---|
| `flag = <url>` | `GAME` header of a `.sfs` | the agency flag | 75 of 75 saves (`Squad/Flags/default` 63, `Squad/Flags/rings` 12) |
| `missionFlag = <url>` | `.craft` header | the craft's flag | 202 of 220 crafts have the key, 198 non-empty (`Squad/Flags/default` 143, `Squad/Agencies/...` 24, `Squad/Flags/rings` 11, an expansion's `Agencies` 11, `Squad/Flags/esa_dark_blue` 4, `stripes` 3, `kerbal2` 2) |
| `flag = <url>` | each `PART` of a saved `VESSEL` | the part's flag (the craft's flag copied at launch) | on every saved part; no `.craft` `PART` carries it (0 of 220) |
| `PlaqueText`, `placedBy` | `FlagSite` module of a planted flag part | text on the plaque; who planted it | 98 of 98 planted flags, the plaque empty on all 98 |
| `flagDisplayed`, `isMirrored` | `FlagDecal` module of a part in a `.craft` or a saved vessel | the decal is shown; it is flipped | `flagDisplayed` in 132 of 220 crafts (`True` 202 modules, `False` 12); `isMirrored` in 59 crafts |
| `MODULE { name = FlagDecal  textureQuadName = <object> }` | part config | the model object whose material shows the flag | 36 config files; **31** parts in the catalogue, **26** with a model file, **27** quad names, **25** found as mesh objects of their model (`FlagDecalCensus350Tests`); `Size2LFB_v2` and `Size3AdvancedEngine` name `FlagTransform`, which their model does not have |

Quad names seen: `flagTransform`, `FLAG`, `Flag`, `FlagTransform`, `FLAG01`/`FLAG02`, `mesh_flag`, and the suit decals `kbEVA_flagDecals`, `EVAStorage_flagDecals`.

## 3. What this project writes

- **The agency flag.** `game.json` `flag` (the game's own file; the game list and a new session start from it) and the save text's file-scope pair `flag = <url>` (the key the original keeps in its
  `GAME` header; this project's save text has no `GAME` node, so the pair stands at file scope; a `GAME`-wrapped one is read too). The save is the authority on resume; `game.json` is the fallback.
- **The craft's flag.** The editor writes `missionFlag = <url>` (empty when none was chosen). A new craft in the editor starts with the agency flag. A craft with an empty or missing key draws the agency flag.
- **A part's flag.** `CraftAssemblyPart.Flag`: the part's own `flag` pair when the craft document has one, else `missionFlag`. A saved vessel writes `flag = <url>` on every part that has one, so staging,
  docking and save and load keep it with no extra bookkeeping.
- **A part's decal switches.** `flagDisplayed` and `isMirrored` of the part's `FlagDecal` module are read from a `.craft` (`CraftAssemblyPart.FlagShown`, `FlagMirrored`; null is the default, shown and not mirrored), written back by the editor (every decal part writes both, as the reference's crafts do), changed by the editor's part window (rows `Flag: Shown` or `Hidden`, `Flag: Mirrored` or `Not mirrored`, applied to the whole symmetry set), and kept in a save as `flagShown = False` and `flagMirrored = True` on the part when they differ from the defaults.
- **A planted flag.** The flag vessel's one part carries the flag (default: the agency flag, taken when it is planted) and the vessel carries `PERIAPSIS_PLAQUE = <text>` (a name chosen by this project).

## 4. What is drawn

A part with a `FlagDecal` module draws its flag on the mesh of the object `textureQuadName` names: the object's material is copied and its albedo replaced by the flag image (textures are in the Unity head's
row order: see `godot/Scripts/TextureCache.cs`); a hidden decal hides the mesh, a mirrored one reads the picture right to left. The space centre's flag pole flies the agency flag: the `Flag` meshes under the pole prefab (`17` §8.3) take the image the same way. A planted flag
is the install's own flag prefab (section 6; plan 1561 replaced the project-authored pole and cloth, which stay as the stand-in while the prefab is read), its cloth drawing the image, and a small sign with the plaque text that shows within 40 m.

## 6. The planted flag's own model and deployment clip (plan 1561)

**Derived from:** the object tables of `KSP_x64_Data/sharedassets0.assets` (the readers of `02`/`14`/`17`/`30`), counted on the reference install by `FlagModelReaderTests`; `Prebuilt/flag.cfg` for the part's own numbers. The config names no model: the part is a prefab in the player file.

- **The prefab.** One root object named `flag` (the install has other objects of that name that hang from a parent) with 9 components; below it `model` (carries the animation), `flag_joints01` (the bone hierarchy `jntDrv_flagPole01` and the `bn_flag_*`/`be_flag_*` joints), `flag_model01` (the meshes: skinned `mesh_flag` with 24 bones and 252 vertices, `mesh_poleA`, `mesh_thingyB`, `mesh_thingyC` skinned to one bone each) and the plain `mesh_poleB`, `mesh_thingyA`, `mesh_topA`, `mesh_topB` under the driven joint. 8 materials (`Legacy Shaders/Specular`; the cloth `Parallax Specular (Alpha)`), 4 textures. The root's own transform is not a placement (position y 3.52); the flag stands with its lowest pole point at the vessel's origin.
- **The clip.** The legacy `Animation` component on `model` holds one clip, `flag_plant`: 10.375 s, 102 curves on 34 objects (every curve path resolves below `model`), plays automatically, wrap default: it plays once. The pole is 0.11 m tall in the first pose and 1.01 m from about the middle of the clip on; the cloth unfurls (span 0.62 to 0.88 m).
- **The part's numbers.** `FlagSite` `deployVisibilityDelay = 1` (s before the flag is shown), `unbreakablePeriodLength = 3`, `deployFailRevertThreshold = 3` (not used here); `FlagDecal` `textureQuadName = mesh_flag` (the cloth).
- **Colliders.** `flagpolecollider`, a capsule, radius 0.1 m, height 1.0 m, enabled; `flagcollider`, a box on the cloth, disabled.
- **The person's clip.** `flag_plant` in the crew prefab (7.4583 s, `30` section 6.2), the one `CrewAnimationController` plays at planting.
- **What this project draws.** The prefab through the space centre's builder, the cloth painted with the flag picture (section 4), the clip played once from the planting (a flag already standing, from a save or planted before the session, at its last pose), the flag hidden for `deployVisibilityDelay`. The clip's start against the person's clip is `[H]`: both start at the planting.

## 5. Not done

- The decal switches (`flagDisplayed`, `isMirrored`) have no buttons in a flight part window yet: a craft flies with the state the editor gave it.
- Flag decals on a person's suit and pack (the person comes from the install's prefab, `30`).
- A planting dialog (flag choice and plaque text): the plaque and flag are arguments of the shared `PlantFlag` call; the key press plants the agency flag with an empty plaque.
