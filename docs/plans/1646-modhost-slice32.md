# 1646: modhost slice 32, shared mod libraries, the outer planets pack's landing and sea, pack asteroids

**Status:** done on the experimental branch `experimental-native-modssupport` (never merged to `main`). Limits in "Not done".
**Branch:** `1646-modhost-slice32`, squashed onto `experimental-native-modssupport`.
**ADR:** ADR-019 (mod support per mod), ADR-020 (branch scope), ADR-002 (no engine in `sim/`/`data/`). **Task doc:** `1646-modhost-slice32-task.md`.
**Builds on:** plans 1641, 1643, 1645 (the pack's bodies, science, surfaces), 1619/1620 (toolbar stand-in), 1617 (immediate-mode GUI). Runs beside plans 1642
(the autopilot, readout and alarm mods and the stock alarm-clock disabler) and 1644 (career round trip, hub and tracking failures, the IVA screens, the
compatibility doc test); this slice touches none of their mods or tests.

## Goal
1. The DLLs added since the 27-DLL corpus that plan 1642 does not own: census, then close the gaps; the toolbar wrapper and the click-through blocker
   (shared libraries many mods need) load and run with 0 exceptions.
2. The outer planets pack: a real dropped landing on a pack moon, the sea moon's ocean drawn and acted on as water, display names in the tracking station and
   the body labels, normal maps if cheap.
3. The body-config mod's own features the pack relies on beyond bodies: take the cheap ones.

## Provenance
The mods' own DLL metadata (the census of member references, plan 1620; the `modsigs` instrument: names, signatures, string literals, never a method
body), the mods' config files read as text, the engine vendor's public script reference for the stand-in members. No original or engine-vendor assembly
opened, no decompiled source read. The `Squad` folder's own plugin is the original's and is not worked on.

## Goal 1: census and the shared libraries
- **Census before [C].** 47 DLLs. Outside plan 1642's (MechJeb2 and its two libraries, the readout mod and its UI library, the alarm mod, the stock
  alarm disabler, the two MechJeb add-ons in other folders) the gaps were: the click-through blocker (methods 139 of 152, game refs 222 of 245), the
  toolbar wrapper (204 of 214, 237 of 248), the contract mod's two add-ons, the body-config mod and its loaders (not run, plan 1641), the facility-level mod
  (plan 1639's area), the patch library itself (6 uncompiled, its emit back end; our stand-in replaces it, plan 1635) and the Steam bridge (the original's).
- **The add-ons' gaps are absent dependencies [C].** `CC_RemoteTech` (24 of 28 types) and `KerKonConConExt` (136 of 149 methods) fail only on
  `RemoteTech` and `KerbalKonstructs`, which are not in the corpus: a soft dependency, the right result. Nothing to close.
- **Stand-in members added** (the census's missing list for the two libraries; each labelled at its point of use): the toolbar button's
  `Enable(bool)`/`Disable(bool)` (run onEnable/onDisable [P]), `IsEnabled`, `IsHovering` (set by the head's hover), `onLeftClick` (a press runs it after
  the toggle [P]) and `onRightClick` (nothing raises it [H]); `ApplicationLauncher.DisableMutuallyExclusive` (accepted, not enforced [H]); the events
  `onGameStateCreated`, `onGameNewStart`, `OnGameSettingsWritten` (nothing fires them [H]); `ConfigNode.SetNode` (replace or create [P]);
  `Mouse.HoveredPart` (null [H]); `EditorActionGroups.HasSelectedParts`/`ClearSelection`/`AddToSelection` and `EditorActionPartSelector.Deselect`;
  `GUI.Window` with a texture title and every `GUI.ModalWindow` form (drawn as plain windows [H]); `GUILayout.Window` with a texture title;
  `GUI.matrix` (identity, kept not applied [H]); `FocusType`, `GUIUtility.GetControlID` (a fresh id per call [H]); `GUILayout.Box(Texture)`;
  `Rect.MinMaxRect`; `GameSettings.UI_SCALE` (1 [H]); the patch library's `HarmonyPatch(Type[])` and `HarmonyTargetMethods` (recorded, not applied).
- **Two behaviours.** (a) The toolbar wrapper reads its intro text by the relative path `GameData/001_ToolbarControl/PluginData/Intro.txt` [C: a string
  literal of the DLL]: the original runs with the install as its working folder. The provider now makes the install root the working folder while it calls
  into the mods (scene start, scene and flight steps, the GUI pass) and restores the previous one after, so the head's own relative paths do not move
  [P]. (b) The intro window's first frame threw a null reference in its own `OnGUI` (not in a callee: the stack was the same with inlining off): the
  stand-in skin's styles had no background texture. Every skin style's states now carry a 1 x 1 texture named after the style (`skin-window`), as an
  engine skin has one [H: the size; nothing draws it]. With both, the exception went away.
- **Census after [C].** Click-through blocker **152 of 152** methods, **246 of 246** game refs; toolbar wrapper **214 of 214**, **249 of 249**. Corpus totals:
  methods 61,232 to **61,266** of 63,134, game refs 18,342 to **18,391** of ~21,020, distinct missing members 2,489 to **2,453**. The alarm mod gained 2
  methods and 1 ref as a side effect (`UI_SCALE`), not this slice's to finish.
- **Running [C].** `SharedLibraryModsTests`: both libraries loaded, through the main menu (4 of their addons), space centre (6), editor (3), tracking station
  and the space centre again, 5 scene steps and GUI passes each: **0 exceptions**, the intro window ("Toolbar Controller Intro", 7 elements) and the
  click-through blocker's one-time focus window (13 elements) drawn. The flight scene is not in this test (its fixture spawns another mod's parts).

## Goal 2: the outer planets pack
- **Sea on a pack body.** `BodySurface.HasOcean`: the body's config has an `Ocean` node, or its template is a stock sea body and the template does not say
  `removeOcean = true` [P: the body-config mod's documented keys]. The pack's sea moon has its own `Ocean` node over a template with `removeOcean = true`.
  **1 of 15** pack bodies has a sea [C]. The elevation catalogue passes the sea bodies to the sampler (`SetOcean`): `FloorsContactAtDatum` is then true on a
  procedural body too, so the sim's existing water path (plan 333: buoyancy where the ground lies 5 m or more under the datum) takes over there.
  `TerrainDisplayRule.IsOceanBody(id)` = the stock list or a pack surface with a sea; the head's three sea uses (terrain water, relief bake, underwater view)
  ask it. On this branch the stock list is still the home body only; plan 1623 on `main` added two stock bodies, which this branch gets when it next takes `main`.
  The water is drawn with the stock water look, not the pack's `oceanColor` [H].
- **Display names.** The tracking station's body strip and the map's body labels show `DisplayName` (plan 1645 had only the map's focus label).
- **Dropped landing, sim [C].** `PlanetPackTests.A_craft_dropped_on_an_outer_moon_lands_on_its_terrain` (a whole session from `FlightSessionBootstrap` over
  the corpus install): the highest point of a 4-degree grid on the egg-shaped moon (ground **13,945 m** above its datum, from the pack's height map), the
  craft let go 40 m above where it would rest: touchdown after **111 s** (the moon's gravity is small), landed, not crashed, surface speed 0, height over the
  terrain **0.00 m**. A first attempt sampled the map at the readout's latitude and longitude and found a 13 km gap: the readout and the elevation map use
  different conventions (`BodyFixedFrame.ToElevationSpherical`); the test and the harness convert.
- **Dropped landings, harness.** `tour -tour-body-names Ovok,Tekto -tour-drop 40` on `C:/tmp/modcorpus-copy-1641` (install plus the pack), 1280x720,
  `--max-fps 30`, quality 0: see Outcome.
- **Normal maps:** not done (below).

## Goal 3: the body-config mod's own features
- **What the pack uses beyond bodies** [C: the pack's files]: its `Asteroid` groups (`Patches/OPM_KopernicusAsteroids.cfg`, three groups around the three
  outer giants), the texture loader's bundle (plan 1645), localisation (plan 1645), science definitions and resources (`PLANETARY_RESOURCE` under
  `NEEDS[CommunityResourcePack]`, absent here), and patches for other mods (comms networks, distant-object, planet shine, research bodies). No star or
  ring setting beyond plan 1645's rings. The base system file adds one more group (`Stock`, around the stock dwarf planet).
- **Asteroid groups, built.** `IBodySystemSource.SpaceObjectGroups` (default null) and `SpaceObjectSpawnGroups` (once per config database);
  `KopernicusAsteroids.Read`: each `Locations { Around { Body { body, <element> { minValue, maxValue } } } }` is a group about that body with its
  `spawnGroupMinLimit`/`spawnGroupMaxLimit` [P]. The session (`SpaceObjectGroups`, set by the bootstrap when spawning is on) fills each group to its lower
  limit of untracked rocks orbiting its body and adds one on a spawn below the upper limit; elements uniform in the ranges from the game seed [H]; class A
  to E [H: the group's `Size` curve, `interval`, `probability` and lifetimes are not read]; a rock that would meet the body or leave its sphere is skipped.

## Outcome (2026-11-13)
- **Shared libraries:** above (0 exceptions; 152/152 and 214/214 methods).
- **Pack asteroid groups [C].** `The_outer_planets_pack_asteroid_groups_spawn_around_their_bodies`: **4 groups** (Stock about the dwarf planet 3..8;
  OPMSarnus 4..8, a 17,225,000 to 22,909,250 m; OPMUrlum 4..8; OPMNeidon 4..8), 0 warnings; one spawn pass of a corpus session gives **3, 4, 4, 4** rocks
  (each its lower limit), every one inside its group's semi-major axis range.
- **Sea moon [C].** `The_sea_moon_of_the_outer_planets_pack_has_a_sea`: 1 of 15 with a sea (the sea moon); in the catalogue's sea ids; contact floored at the
  datum there and not on a dry moon; the display rule true there and false on the dry moon; **159 of 612** grid points of its ground lie under the datum.
- **Harness dropped landings [C], run 2 passed (0 failures).** Kerbal X let go 40 m above its resting height. Pack moon (egg-shaped): **landed**, not
  crashed; centre 174.8 m above the datum over ground the sampler gives at 164.9 m (9.9 m: the craft's reach below its centre); `landing-Ovok.png`. Sea moon:
  **splashed** on the sea (0.02 m above the datum) over sea floor 783 m down, biome readout "Splashed, Medikohl Lake"; `landing-Tekto.png` (the sun was low
  there: a dark picture). Run 1 waited a fixed 20 s and caught the dry-moon craft still falling (small gravity): the check now waits for the touchdown.
- **Tests.** Quick tier: ModHost **35 of 35**, Data **1,329 of 1,329**, Sim **6,073 of 6,074** (1 skipped; the docs/43 doc test did not fail in this run).
  Targeted, with corpus and install: `PlanetPackTests` + `ProceduralBodies347Tests` **15 of 15**; the whole ModHost project with the corpus **100 of 100**
  (stand-in changes in; run before the sea and asteroid edits, which touch no modhost code). Builds `--no-incremental`: sln and Godot **0 warnings, 0 errors**.
- **Per-DLL table (plan 1641's), rows changed by this slice:**

| DLL | runs |
|---|---|
| ClickThroughBlocker | **runs: loads whole (152/152 methods, 246/246 refs), its addons in every scene tested, 0 exceptions (1646)** |
| ToolbarControl | **runs: loads whole (214/214, 249/249), its addons and intro window, 0 exceptions (1646)** |
| CC_RemoteTech, KerKonConConExt | load; the parts that need the absent `RemoteTech`/`KerbalKonstructs` fail to bind, as they should (1646) |
| Kopernicus | not run (option b); natively: bodies (1641), science (1643), terrain, biomes, colour maps, rings, names (1645), **seas, asteroid groups (1646)** |

## Not done
- Normal maps of the pack bodies: the bundle has 15; their encoding (object or tangent space) is not checked and the far globe's plain material would need a
  lit normal path keyed for pack bodies [H]. Left.
- The pack's `oceanColor` and its water textures; the asteroid groups' size curve, interval, probability and lifetimes.
- The shared libraries in the flight scene; their right-click callbacks (nothing raises one).
- Display names elsewhere (the editor's body dropdown, the debug window) still show the body's name (the same text in English for this pack).
