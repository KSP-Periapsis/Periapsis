# Plan 623: part mods for the existing game

**Status:** proposed, awaiting owner approval. Umbrella plan: each phase below becomes its own plan number when picked up.
**Branch:** `623-part-mods`
**Task doc:** `623-part-mods-task.md`

## Goal

Third-party part packs installed into the reference install's `GameData/` for the original game (folders of `.cfg`
`PART` nodes, `.mu` models, `.dds`/`.png`/`.mbm` textures, usually text patches in the widely used patch dialect, sometimes
plugin DLLs) load in Periapsis like stock parts: editor catalogue, flight physics, resources, tech tree, saves and craft.
Periapsis ships none of it; everything is read at run time from the player's install.

## What exists today (investigated 2026-10-24)

- `docs/12-moddability.md`: requirements for Periapsis-native mods (own patch syntax, `Periapsis.Api` plugins, ADR-011 open).
  Its ladder (layers A-E) already says layer A (assets + stock-module cfgs) should "often work" and that a foreign *text*
  patch dialect is optional (M5). This plan is that M5 path, applied to the original game's mods. Plan 288 proved a .NET
  plugin host on Godot; it is not needed here (no foreign DLLs are ever loaded).
- **Part discovery already scans all of `GameData`.** `BootstrapData.ReadParts` calls `PartCatalogue.FromDirectory(gameData)`
  (every `*.cfg`, recursive, sorted by `/`-normalised path, `zDeprecated` last, first name wins, parse errors isolated per
  file). So a stock-module-only pack's `PART` nodes probably enter the catalogue now [H, untested: no mod installed].
- **Patch nodes are not applied.** `data/Patch/PatchEngine` + `PatchDocument` implement a Periapsis-owned `@PATCH` syntax
  (needsMod/forbidsMod gates), used only by tests and fixtures (`content/fixtures/needsmod-*.cfg`). Nothing at boot calls it.
  A mod's `@PART[...]` nodes are today simply not `PART` nodes and are ignored [P, from `Collect`].
- **Hardcoded `Squad/` paths** (would miss mod additions or mod patches): tech tree (`TechTreeCatalogue.RelativePath`),
  experiments (`ScienceDefs.cfg`), contracts, agents, strategies, traits, localization dictionary
  (`BootstrapData.ReadLocalization`, `CareerTexts`, `CommNetTexts`), audio fallback `Squad/Sounds`, smoke texture.
  Resources are read from the whole `GameData` (`ResourceDefinitionConfig.DensitiesKgPerUnitFromDirectory(gameData)`).
- **Drag cubes come from the install's `PartDatabase.cfg`** (`BootstrapData.ReadDragCubes`), not from part cfgs. That file
  is written by the original game; it only covers mod parts if the original game has been run with the mod installed [P].
  A mod part without a cube today gets "no drag data".
- **Missing parts in a craft:** `CraftSpawn` throws unless `allowMissingParts`; the session passes `true` everywhere, so a
  craft with a missing part spawns without it [H: effect on attachment tree/staging not checked]. `CraftMassEstimate`
  reports `MissingPartNames`. Unknown `MODULE` names: each module reader looks up the names it knows, so an unknown module
  is silently inert [P]; nothing tells the player.
- **Install today:** `GameData/` holds only `Squad` and `SquadExpansion` (listed read-only). No mod corpus yet.
- Shaders: part materials resolve through `PartShaderLibrary` (plan 216) by stock shader name; a mod `.mu` that names a
  stock shader works the same; a mod that ships its own shader bundle does not [P].

## Scope tiers

**a. Config + asset packs on stock modules (primary).** Make the existing whole-`GameData` scan the stated contract: model
paths (`mesh =`, `MODEL { model = ... }`, `texture = old, new` overrides) resolve against `GameData` for any folder,
textures by the `.mu` table + `.mbm`/`.dds`/`.png` rule already in `docs/03`, resources/tech/localization from every folder,
drag cubes computed when the part is absent from `PartDatabase.cfg`.

**b. The patch dialect.** Nearly every pack ships patches, and many packs are *only* patches. Implement a clean-room
reader specified from public author documentation and from the patch files in the test corpus (never from the patcher's
source or binary), as a second front end on the existing tree-patch engine. Subset worth implementing, in order:
1. operators on nodes: `@` edit, `+`/`$` copy, `-`/`!` delete, `%` edit-or-create; same for values;
2. selectors: `NODE[name]`, wildcards `*`/`?`, `|` alternatives, `:HAS[...]` (`@key[value]`, `#key`, `~key`, `!NODE`, nested);
3. passes and ordering: `:FIRST`, default pass, `:BEFORE[X]`, `:FOR[X]`, `:AFTER[X]`, `:LAST[X]`, `:FINAL`; `:NEEDS[...]`
   with `&`/`,`/`|`/`!`. "Mod present" = a `GameData` top folder name, a `:FOR` name, or a loaded DLL file name (file name
   only, never loaded) [P];
4. value arithmetic `*= += -= /=`, `^=` regex replace, indexed values `key,N`;
5. later or never: `#$...$` variable references, `@` across top-level nodes, `MM_PATCH_LOOP`, `:HAS` numeric compares.
Output: the patched tree plus a report (patches applied, zero-match patches, unsupported constructs by file:line). An
unsupported construct skips that patch, logs it, never aborts boot (unlike `docs/12` §8 for native patches) [owner Q3].
Pass order follows the documented pass names; inside a pass, file path order (`/`-normalised, ordinal-ignore-case) [H that
this matches what authors rely on; verify against corpus by diffing the patched tree with the original game's
`ModuleManager.ConfigCache` if the owner can provide one, read-only, as an oracle].

**c. Modules from plugin DLLs.** DLLs are never loaded, read or decompiled. Feasible clean-room:
- a fixed list of very common plugin modules whose behaviour is fully described by their config fields and public docs
  (first candidate: the part/mesh/resource switcher used by many packs, which selects subtypes, meshes, textures and tank
  contents from config), implemented as Periapsis modules keyed by that `name` [H: which ones; decided per corpus census];
- every other unknown module: part loads, module inert, part window shows "module X not supported", boot log and a
  "mod report" list it per part; a part whose *only* function needed the module is still placeable.
- A part whose `PART` is gated on a DLL via `:NEEDS` behaves as the patch rules say (DLL file name counts as present).

**d. Out of scope (listed only):** planet packs and terrain mods, visual mods (sky, clouds, scatterers), career/contract
packs, crew/suit mods, UI and autopilot plugins, life support, physics overhauls (real-scale, aero replacements), waypoint
and science-definition packs beyond what part modules reference, Workshop/zip installation. Periapsis-native mods
(`docs/12`, ADR-011) stay a separate track.

## Loading, discovery, collisions, order

- One pass builds a **config database**: every `*.cfg` under `GameData` (excluding `zDeprecated` as today), parsed once,
  each node tagged with its file URL (`Mod/Path/file`). The patch dialect runs on it; then every catalogue (parts,
  resources, tech tree, experiments, localization, agents) reads from the patched database instead of fixed `Squad/` paths.
  This removes the per-catalogue `RelativePath` constants (they become "nodes of type X").
- **Name collisions:** two `PART` nodes with one `name` after patching: first in path order wins (today's rule), the
  others are logged in the mod report [P: original behaviour for duplicates not observed; owner Q5].
- Part URL (`Mod/Folder/partName`) is kept on the definition for model-relative paths and the report.
- **Stock-only mode:** a setting/flag (`-stock-only`, test hook) that limits the database to `Squad/` and `SquadExpansion/`.

## Asset resolution

- `mesh = x.mu` relative to the cfg folder; `MODEL { model = Mod/Path/name }` is a `GameData` URL without extension; `scale`,
  `position`, `rotation`, `texture = old, Mod/Path/new` per `MODEL`. Existing resolvers (`PartModelPathResolver`,
  `RcsData`, `LadderData`) already take `GameData` URLs; audit them to go through one resolver.
- Textures: `.mu` texture table names resolve in the model's folder first, then the `GameData` URL index (all
  `.dds/.png/.mbm/.tga/.jpg` under `GameData`, extension stripped) [P: tga/jpg support needs checking in `docs/03`].
- Shaders: stock shader names go through `PartShaderLibrary`; an unknown shader name falls back to the existing `Standard`
  path and is reported. Shader bundles shipped by mods are not loaded (they are compiled for the original's renderer).
- Paths never escape `GameData` (`docs/12` §6).

## Saves and craft with missing parts

- Load: a craft or save naming an unknown part opens with a clear list ("3 parts from mods not installed: ...").
  Editor: load without them, children of a missing part become a detached subassembly or are dropped [H: decide;
  original game refuses to load such a craft, owner Q4]. Flight/save: a vessel with a missing part stays in the save
  untouched (its `PART` nodes preserved verbatim) and is not loaded into flight; tracking station marks it.
- Unknown `MODULE` nodes and unknown `RESOURCE` names on a part are round-tripped verbatim on save, so uninstalling and
  reinstalling a mod, or opening the save in the original game, loses nothing.

## Licensing and provenance

- No mod content in the repo, tests, fixtures or releases: no cfg, model, texture or patch file. Tests that need mod data
  read the install (`KspCorpus`) and return early without it. Fixtures are hand-written minimal cfgs.
- The patch dialect is specified in `docs/` from public author documentation and observed corpus files; the patcher's
  source and DLL are never read. Same for plugin modules in tier c: config fields and public docs only.
- Mod names appear in docs only as the names of test corpora and module `name` literals a loader must match.

## Testing

- Corpus acceptance, like stock: every `*.cfg` under a mod folder parses (0 failures), every patch is applied or reported as
  a listed unsupported construct (0 unexplained), every `PART` resolves its model and textures (0 missing), every
  unknown module is in the report (0 crashes), every mod part spawns alone on the pad and in the editor.
- Install contamination: the owner plays from this install, so mods will also appear in normal runs and in the existing
  install-backed tests. Every stock-count test and stock 0-anomaly census (part counts, `.mu` 701/702, cfg census, drag cube
  counts) must filter to `Squad/` + `SquadExpansion/` (a `KspCorpus.StockGameData` view) or it fails as soon as a mod is
  installed. Phase 1 does this before anything else. Mod corpus tests are separate and count per mod folder.
- Harness: a `mods` scenario that opens the editor catalogue, spawns each mod part, writes the mod report to JSON.

## Phases (each a plan with its own number)

1. **Stock filter + mod report skeleton.** `KspCorpus` stock view; install-backed tests and censuses use it; boot writes
   a per-folder report (folders, cfg count, parse errors, `PART` count, `@`-nodes ignored). *Accept:* full suite green with
   and without a mod folder present (test with a hand-made dummy folder in a temp copy layout / env var).
2. **Config database (done: plan 625).** All catalogues read from one parsed `GameData` tree with file URLs; `Squad/` constants go.
   *Accept:* stock catalogues byte-identical in counts and values to today (parts, resources, tech nodes 63/81, experiments).
3. **Tier a end to end (done: plan 629).** Model/texture URL resolver unified; computed drag cube for parts absent from `PartDatabase.cfg`;
   mod resources and tech nodes. *Accept:* corpus pack 2 (below): every part listed, placed, flown on the pad, 0 missing
   assets. *Result:* FuelTanksPlus 48 of 48 listed, placed, spawned and held on the pad, 0 missing assets; Mk2Expansion 91 of 91 models and
   textures load (B9 modules inert, phase 7); the stock results unchanged; the stock expansions' definition files are read too.
4. **Patch dialect spec (`docs/`) + parser (done: plan 659; `docs/40-patch-dialect.md`, `data/Patch/Dialect`; 28 of 28 corpus patch files parse, 259 top-level statements, 216 fully supported, 43 use an unsupported construct: variable refs, node paths, `#` copy, numeric `:HAS`).** From public docs and a census of every patch line in the corpus. *Accept:*
   100% of corpus patch files parse; every construct classified supported/unsupported with counts.
5. **Patch apply + passes (done: plan 660; `data/Patch/Dialect/PatchApplier`, `docs/40` §10).** *Accept:* fixtures per operator and pass; corpus packs patched with 0 unexplained skips; if an
   oracle cache is available, patched `PART` trees equal it for every corpus part. *Result:* 17 fixtures (every operator, selector, `:HAS` kind, `:NEEDS` form, pass, reference);
   corpus 259 statements: 32 run, 227 gated off, 0 skipped (variable references became supported: 225 of 259 supported, the other 34 are gated off), 176 nodes changed, 706 parts, 68 with a
   B9 switch module, no temp node left; no oracle cache existed that day;
   stock install: 0 statements, 1.7 ms, every file tree equal; modded 87 ms. **Oracle (plan 669, 2026-10-26, `docs/40` §11):** the owner ran the original game on the modded copy; its
   `ModuleManager.ConfigCache` was read. 630 of 630 cache `PART` entries equal our patched parts (stock 489 of 489, mod 141 of 141) once four format differences are read away (dictionary keys resolved,
   values before nodes, escapes, trimming); 76 of our 706 parts are absent from the cache, all under `zDeprecated`; 0 unexplained. One patch-apply bug: `PluginData` folders are not read by the
   original (25 parts had a stray `node_stack_disabled`); fixed in `ConfigDatabase.Build`.
6. **Unknown modules and missing parts (done: plan 663; `docs/plans/663-unknown-modules-missing-parts.md`).** Inert modules with player notice; craft/save missing-part handling and verbatim
   round-trip. *Accept:* a craft with a removed part loads with the notice; save round-trip keeps unknown nodes byte-equal. *Result:* a module is unsupported when no stock part
   declares it (`data/Parts/ModuleSupport`; the modded copy: `ModuleB9PartSwitch` and `ModuleB9PartInfo` on 68 parts each), listed once at boot and in the part window; a
   craft or saved vessel that names a part the catalogue does not hold loads without it (editor, launch, resume) and the player is told (status line 30 s, message log,
   `LastMissingParts`); **[H]** parts that hung on a missing one are joined to the nearest part above that is left, the largest piece left becomes the root when the root was
   missing (the original refuses such a craft: nothing to follow). Unsupported `MODULE` nodes are kept verbatim through the editor draft and the flight save. The nine corpus
   crafts (`preexisting-ships`): 9 of 9 load whole with the pack, 6 carry unsupported module nodes (35 nodes, 35 written back with identical text), 9 of 9 load without the pack
   with the notice. 15 fixtures. Not done: a missing-part vessel is not kept untouched in the save file (the save of a resumed game writes it without the parts); unknown
   `RESOURCE` names are kept by the existing resource code only.
7. **Tier c switcher module** (and any next module the census ranks high). *Accept:* corpus pack 3 parts switch subtype
   in the editor with correct mass, resources and mesh.
   *Done in part: plan 673 (`docs/plans/673-b9-part-switch.md`, `data/Parts/B9PartSwitch`).* The B9 part switch is reimplemented from its configs and public docs (tank types, subtype
   mass, cost, resources, parent volume, hidden and shown transforms); the catalogue binds every switched part to its default subtype, a craft's saved `currentSubtype` sets the launched
   mass, the module is known to `ModuleSupport` and its saved node is kept. *The player's own subtype switch in the editor (part window dropdown per module, symmetry set, save, drawing in
   editor and flight): plan 678. Hull, extent box and drag cube per subtype, texture/material/node modifiers ([H] keys): plan 679.* **Not done:** a switch in flight, module switching inside a subtype.

## Owner answers (owner, 2026-10-24; plan approved, phase 1 is plan 624)

1. Corpus, in order: ModuleManager alone, then one small stock-module pack needing only ModuleManager, then a
   B9PartSwitch-dependent pack (for example Near Future Propulsion). The owner installs them with stock CKAN into the
   original install's `GameData`. Mods are read directly from there. A separate Periapsis mod folder plus a CKAN "Periapsis
   game" definition (CKAN is MIT and supports several games) is a possible later phase, not now.
2. Tier c reimplements modules from their configs only; DLLs are never loaded or read.
3. An unsupported patch is skipped and reported; it does not stop boot.
4. A craft with a missing part loads without the part and the player is told.
5. Duplicate part names: the first by path order wins.
6. The original game's patched-config cache may be used read-only as an oracle.
7. The native `@PATCH` syntax stays for now.

## Test corpus as installed (2026-10-24)

A modded copy of the reference install exists at `<modtest>` (the owner's `KSP-modtest` folder beside the install; read-only like the
stock install). CKAN v1.36.4 added to its `GameData`: `ModuleManager.4.2.3.dll` (a DLL dropped straight into `GameData`, not a
folder), `B9PartSwitch`, `CommunityResourcePack`, `FuelTanksPlus`, `Mk2Expansion` (versions as CKAN resolved them; the folders
carry their own version files). The copy's pre-existing `Ships/` M2X craft were moved to `preexisting-ships/`. Point
`PERIAPSIS_KSP_INSTALL` at it for mod-corpus work; the stock install stays the default.

## Open questions for the owner (all answered above; kept for the record)

1. **Test corpus (installed with CKAN), in order:**
   (1) *ModuleManager alone*: proves boot and stock tests survive a DLL-only folder and gives the patch census its baseline
   (it ships no patches of its own); (2) *a small stock-module pack with no plugin dependency* (proposal: a pack of
   "stock-alike" parts such as one of the small Near Future/Tantares-style add-ons, the agent to pick one CKAN lists with
   only ModuleManager as dependency) for tier a + b; (3) *a popular pack depending on B9PartSwitch* (e.g. a Restock-free
   tank pack or Near Future Propulsion) for tier c. Agree, or name others?
2. ADR-011 stays open; this plan needs no plugin host. Confirm tier c means config-only reimplementation, never loading DLLs.
3. Unsupported patch construct: skip-and-report (proposed) or refuse boot (`docs/12` §8 for native patches)?
4. Craft with a missing part in the editor: refuse like the original, or load without it and report (proposed: load + report)?
5. Duplicate part names across mods: first by path wins (today) - acceptable?
6. Would you provide (read-only) the original game's patched-config cache from a modded run as a correctness oracle for
   phase 5? It is generated output of the patcher, not its code [H: provenance acceptable - owner to decide].
7. Should the native `@PATCH` syntax (`data/Patch`) remain, or be replaced by the foreign dialect as the only patch language?
