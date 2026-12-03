# 1647 task: modhost slice 33

Plan: `1647-modhost-slice33.md`. Branch `1647-modhost-slice33` from `origin/experimental-native-modssupport`.

## Steps
- [x] Contract Configurator with all 16 mods: reproduce plan 1644's "no offers in 45 s" (not reproduced: 10 offers at once), then the two-launch career
      round trip (`editor-part-mods -mods-career -mods-roundtrip play`, then `resume`) with the full 16-mod set.
- [x] RasterPropMonitor page handlers: the 128 caught null references in the handler set-up (`InternalModule.Configure`).
- [x] Glyphs on the page: GameDatabase textures read from their files (`GameHooks.TextureFile`: PNG and PNG-in-`.truecolor`), 1-, 2- and 4-bit
      grey and palette PNGs, `Graphics.DrawTexture` into the active render texture (`SoftRaster.DrawTexture`).
- [x] The screen pictures on the monitors in the head's IVA view (`IExternalModuleProvider.IvaScreens`, `ExternalIvaScreen`, the layer builds the
      part's internal space on entering, `IvaView.TickModScreens`, `InteriorNodes.PropHolders`); harness `iva` with a B9 M27 cockpit.
- [x] Flight half of the round trip across two head launches: `science -science-script modroundtrip -mods-roundtrip play|resume`, `-resume-game
      sandbox` (BootFlow), F5 writes the mods' scenarios (`Boot.ModScenes.cs`), `ModStateProbe`; the heat mod's vessel module now runs (activation).
- [x] Tests: `RasterPropMonitorTests` (glyphs drawn, no handler throw), `ModSetRoundTripTests` (heat loops compared), `StandInImageAndTextTests`
      (4-bit palette PNG).
- [x] Rebase on `origin/experimental-native-modssupport`, quick tier three lines, modhost with the corpus, builds with 0 warnings.
