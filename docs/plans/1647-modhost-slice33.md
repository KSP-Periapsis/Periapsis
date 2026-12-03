# 1647: modhost native DLL layer, slice 33 (Contract Configurator with the 16 mods; RasterPropMonitor screens drawn in the IVA; the flight half of a save and resume across two launches)

**Status:** done on the experimental branch `experimental-native-modssupport` (never merged to `main`).
**Branch:** `1647-modhost-slice33`, squashed onto `experimental-native-modssupport`.
**ADR:** ADR-020 (branch scope). **Task doc:** `1647-modhost-slice33-task.md`. **Builds on:** plan 1644 ("Not done").
Slices 28 (plan 1642: MechJeb2, KER, KAC) and 32 (plan 1646: toolbar wrapper, click-through blocker, outer planets pack) ran beside this one; nothing of theirs is touched.

## Goal
1. Contract Configurator offering contracts with all 16 mods loaded, and the two-launch career round trip with the 16. 2. RasterPropMonitor: the handler
   set-up's null references, glyphs on the page, the screen drawn on the monitor in the head's IVA view, a harness picture with readable text. 3. The
   flight half of the round trip across two head launches (SCANsat coverage, a B9 subtype, the SystemHeat loop, DBS data). 4. A verified baseline.

## Provenance (unchanged from 1640)
Mod DLL metadata (member tokens of the mods' own IL in order, `NativeLoadCensus.MembersUsed`, and, new here, `MembersUsedWithOffsets`: the same tokens
with their IL offsets, to place a reported throw offset; never a body as source), exception frames as the runtime reports them, the mods' config and image
files, the public PNG specification. No original or engine-vendor assembly was opened; no decompiled source was read.

## Design and findings
- **Contract Configurator with 16 mods [C: measured, not reproduced].** `editor-part-mods -mods-career` with all 16 folders listed 10 offers at once
  (run time 6.7 s); the two-launch round trip (`-mods-roundtrip play`, then `resume` on the same `-saves`) passed both runs with the 16. Plan 1644's
  "0 offers in 45 s" did not come back on this branch (rebased on 1645 and 1646). Why it failed then is not known [H: the run shared the machine with the
  full modhost suite and the pre-loader waits 30 real seconds after its start; or a fix in slices 31 and 32]. The play run's 184 mod log lines are
  ReStock's own `LogError` lines ("No files found matching url Squad/..." from its asset blacklist, "could not find assembly url directory"), not
  exceptions; 0 mod exception groups.
- **RasterPropMonitor handler set-up [C].** The 128 null references: the page's handler set-up asks every handler module for a public `Configure`
  method and uses the result with no null check (tokens with offsets: `GetMethod` at IL 370, `GetParameters` at 379, the throw reported at 377). Only the
  page text switcher declares one. The stand-in `InternalModule` now has a public no-op `Configure(ConfigNode)`; 0 throws after [H: that the original's
  module base has such a member, inferred from the mod's unconditional call].
- **Glyphs [C].** The font was a 0 x 0 texture: `GameDatabase.GetTexture` returned an empty texture by name. It now reads the file through a host hook
  (`GameHooks.TextureFile`, `NativeModuleProvider.ReadTextureFile`): any file starting with the PNG signature (`.png`, and the `.truecolor` fonts the mod
  ships, which are PNGs [C: first 8 bytes]), one shared texture per url. DDS, MBM and TGA are not read on this path [H: not needed yet]. The B9 screen
  font is a 4-bit palette PNG, which the PNG reader refused (8-bit only): it now reads 1-, 2- and 4-bit grey and palette images (row filters on whole
  bytes, distance 1). Then the text renderer knows 128 characters and the menu page draws 566 glyph triangles.
- **Page backgrounds [C].** `Graphics.DrawTexture` (all overloads) draws into the active render texture (`SoftRaster.DrawTexture`: the rectangle in the
  pixel matrix, source rect in uv, nearest texel, tint, alpha blend; borders not applied [H]; a texture with no pixels draws nothing). The header and
  footer bars land where the page's text expects them [C: picture].
- **On the monitors [C: harness].** `IExternalModuleProvider.IvaScreens()` (default empty) returns `ExternalIvaScreen` records: prop index in the
  INTERNAL's PROP order, prop name, the screen object name the mod names (`screenTransform`), the picture bottom row first (the order the head keeps model
  textures in; top row first drew upside down [C]) and a version. Entering the IVA (`EnterIva(partId)`) now builds the part's internal space in the layer
  when it has none (its INTERNAL name from the part config). The head (`IvaView.TickModScreens`, 5 Hz) puts each picture on the meshes under that object
  of the prop holder (`InteriorNodes.PropHolders`) as an unshaded texture, copied again only when its version changed. For checks:
  `NativeModuleProvider.ShowScreenPage(name)` presses the mod's own page button on every screen. Not drawn: the 3D navball page (the flight display
  handler throws "could not get the navball mesh"; it needs the mod's model bundle) and the texture scale and offset the mod may set [H].
- **Flight round trip across two launches [C: harness].** `-harness science -science-script modroundtrip -mods-roundtrip play` (a craft with SCANsat's
  radar altimeter, a B9 HL extension and a SystemHeat sink, `-site orbit`) starts the scan and switches the subtype through the mods' own methods, flies 10
  s, records `ModStateProbe.State` and saves as F5 does (`ScienceCheck.SaveGame`). The second launch, `-resume-game sandbox` (new `BootFlow` argument: the
  direct-boot path resumes a game's quicksave instead of launching a craft) with `-mods-roundtrip resume`, compares.
  - Found on the way: **the mods' scenarios were not saved with a flight** [C: coverage 0.0291 % before, 0 after the first two-launch run]: only a scene
    start wrote `modscenarios.cfg`. A quicksave, named save or autosave now writes it too (`QuickSave.Saved`/`Autosaved`, `Boot.ModScenes.cs`). The
    layer test passed before because the mod's statics outlived the first provider in one process (plan 1644's [P] caveat, now confirmed).
  - **The heat mod's vessel module never ran** [C]: its activation reads as `FlightScene | UnloadedVessels`, and the layer enabled a loaded vessel's
    module only for `LoadedVessels`, so its simulator was never made and no heat loop existed (the sink's 0 K storage temperature hid it). A loaded
    vessel in the flight scene now also runs `FlightScene` modules, and a vessel whose loaded state changes has its modules switched again
    (`NativeWorld.Runs`, `RefreshVesselModuleActivation`) [P: the flags' meaning]. Loop 0 then runs (nominal 186.946 K, 1 member).
  - `ModStateProbe` (modhost runtime, used by the harness and `ModSetRoundTripTests`): coverage, scanning, subtype, sink save, heat loops (from the
    heat vessel module's simulator), battery vessel data.

## Outcome (2026-11-14)
- **Career round trip, 16 mods** (`C:/tmp/modcorpus-copy`): play **passed** (10 offers, 1 accepted and active with its parameter), resume **passed**
  (continued, same contract), 0 mod exception groups in both.
- **IVA** (`iva -site pad`, a one-part B9 M27 craft, mods `000_Harmony,B9_Aerospace,B9PartSwitch,JSI`): **passed**; 8 of 8 screens shown on the
  monitors, 8 of 8 with content after the menu page is shown; `iva-mod-screens-close.png` reads "Flight Displays", "Camera controls TOF LND", the button
  labels and the menu bars.
- **Flight round trip, 16 mods, two launches**: play **passed** (8 of 8 checks: scan started, subtype switched, coverage 0.0291 %, MonoPropellant, loop
  0 running, battery data, saved); resume **passed** (8 of 8: coverage 0.0291 % to 0.0291 %, still scanning, MonoPropellant kept, loop 0/186.946 K/1
  member kept, battery data, 0 mod exception groups).
- **Tests:** `RasterPropMonitorTests` 1 of 1 (0 handler throws, 566 glyph triangles, background blits, content pixels), `ModSetRoundTripTests` 1 of 1
  (heat loops compared, same), `StandInImageAndTextTests` 4 of 4 (new: 4-bit palette PNG), `ContractConfiguratorTests` 1 of 1.
- **Baseline, rebased on 1646 (78b74ef9):** `--no-incremental` builds of the solution and Godot **0 warnings, 0 errors**. Quick tier (corpus variable
  set): ModHost **36 of 36**, Data **1,329 of 1,329**, Sim **6,072 of 6,074**. The two Sim failures are not this slice's:
  `ModCompatibilityDocTests` (docs/43 stale against the corpus, which gained folders today with no compatibility note, e.g. `FerramAerospaceResearch`;
  `tools/modding-doc.ps1` refuses to write until notes exist: slice 32's / the coordinator's corpus) and
  `LandingPredictionEncounterSkipTests` (a timing bound: 5.03 ms a call on the loaded machine; this slice touches no landing code) [P: both would fail on
  the branch without this slice; not run there]. Modhost with the corpus: see the line below.
- **Modhost with the corpus** (whole project, rebased result, 24 min, summary line printed): **101 of 102**. The one failure,
  `ModLoadCensusTests` (canvas UI assemblies: missing count 0 expected, 10 found), comes from the DLLs added to the corpus on 2026-11-13/14 (UI
  members they name that no stand-in has yet) [P: not this slice's change, which adds no UI reference; for the slice that takes those DLLs].

| DLL | binds whole | runs, 0 exceptions |
|---|---|---|
| ContractConfigurator | yes | **yes, with all 16 mods: offers, accept, save, resume across two launches (new)** |
| RasterPropMonitor | yes | **handlers wired, text pages drawn in glyphs over their backgrounds, shown on the monitors in the IVA (new)**; 3D navball page not drawn |
| SystemHeat | yes | **its vessel simulation runs (it never did before), loop state survives a save and resume in the head (new)** |
| SCANsat, B9PartSwitch, DynamicBatteryStorage | yes | **coverage, subtype and vessel data survive a save and resume across two head launches (new)** |
| others | as plan 1644/1646 | as plan 1644/1646 |

## Not done (next slice)
- RasterPropMonitor: the 3D navball and flight display pages (the mod's model bundle), camera pages, texture scale/offset; pressing the monitor's own
  buttons from the head (a check presses them through the provider).
- DDS, MBM and TGA textures through `GameDatabase.GetTexture`.
- ReStock's asset blacklist finds no Squad files in the layer's file tree (184 `LogError` lines per run).
- `modscenarios.cfg` is one file per game, not per save point: loading an older save point brings the newest scenarios [H: harmless for the checks run].
- docs/43 notes for the corpus folders added on 2026-11-13/14 (for whoever owns the corpus change).
