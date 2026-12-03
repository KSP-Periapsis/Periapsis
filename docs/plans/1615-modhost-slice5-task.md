# 1615 task: modhost native DLL layer, slice 5

Plan: `1615-modhost-slice5.md`. Done by delegated agents (one paused mid-work, resumed by a second) on the experimental branch.

## Steps
- [x] Converter stand-ins (`Converters.cs`): `FloatCurve`, `ResourceRatio`, `ConversionRecipe`, `BaseConverter`, `ModuleResourceConverter`, `ModuleCoreHeat`; `StandInStockModules` seam.
- [x] Near Future Electrical binding gaps: `TimeWarp.fetch` field, `BaseFieldList` struct enumerator, `PartModuleList.GetModule`, `KSPUtil`/`IDateTimeFormatter`,
      `Rect`/`RectOffset`, `KeyCode`, `UnityEngine.InputLegacyModule`, toolbar stand-ins and events, `GameDatabase.GetTexture`, `Texture2D`.
- [x] Model objects from the `.mu` files with renderers, materials and lights; a component's name is its object's; module `snapshot`s.
- [x] Invariant culture around mod code.
- [x] Ground ray hook (`Physics.PeriapsisGround`, `ExternalVesselState.GroundBelowMetres`/`UpInVessel`); part poses in the original's frame.
- [x] Editor DLL fields (`ExternalEditorPart.Readouts`, `ExternalModules.EditorReadouts`, `PartWindowModel.BuildEditor`).
- [x] Harness: capacitor on the dmagic science craft and a non-vacuous readout/control check.
- [ ] The hammer's thump reaching our ground (see plan "Not done").
- [ ] Godot harness run (no double-precision Godot binary was found on this machine by the resuming agent; `GODOT_BIN` unset).

## Tests run
- `PERIAPSIS_MOD_CORPUS=<modded copy> dotnet test modhost/Tests/Periapsis.ModHost.Native.Tests.csproj`: 21 of 21 passed.
- Quick tier `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: three `Passed!` lines (ModHost.Native 5 of 5; Data 1,325 of 1,329, 4 skipped;
  Sim 6,060 of 6,064, 4 skipped; 0 failed).
- `dotnet build Periapsis.sln` and `godot/Periapsis.Godot.csproj` with `--no-incremental`: 0 warnings, 0 errors.
