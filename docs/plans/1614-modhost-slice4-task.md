# 1614 task: modhost native DLL layer, slice 4

Plan: `1614-modhost-slice4.md`. Done by a delegated agent (owner: keep implementing on the experimental branch).

## Steps
- [x] Hook: `ExternalField`/`ExternalFieldKind`, `IExternalPart.Fields`/`SetField`/`TakeHeatKw`, `ExternalVesselState.PartTemperatures`,
      `IExternalModuleProvider.DescribePart`/`MirrorUnloaded`, `ExternalEditorPart`, `ExternalUnloadedVessel`/`ExternalUnloadedPart`, `ExternalModules.EditorActions`.
- [x] Session: fields (`ExternalFields`, `ExternalField:` ids, switches as buttons), readouts and sliders in `PartWindowModel.Build`, the port's readouts of a
      supplied module hidden, DLL heat into `StepThermal`, part temperatures mirrored, unloaded crafts mirrored.
- [x] Editor: `EditorActionGroups` through `ExternalModules.EditorActions`; the Godot editor installs the provider when the layer is on.
- [x] Provider: fields and edits, heat and temperature, `DescribePart`, `MirrorUnloaded`; `NativeWorld.UnloadedVessel`/`DropUnloaded`/`SupplyScience`;
      stub `BaseField.PeriapsisDeclaredControl`.
- [x] Harness: the dmagic science script checks that the window draws every DLL readout, slider and switch (`IModPartWindowView.InfoTexts`/`SliderIds`).
- [ ] Near Future Electrical converters/reactors (not started; next slice).
- [ ] Seismic hammer/pod modules (need renderer stand-ins).

## Tests run
- `PERIAPSIS_MOD_CORPUS=<modded copy> dotnet test modhost/Tests/Periapsis.ModHost.Native.Tests.csproj`: 16 of 16 passed.
- Quick tier `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: three `Passed!` lines (ModHost.Native 5 of 5, Data 1,325 of 1,329 with 4 skipped, Sim 4,688 of 4,691 with 3 skipped; 0 failed).
- Godot `-harness science -science-script dmagic`, `PERIAPSIS_MODHOST_NATIVE=1`, modded copy as the install: 9 of 9 checks passed.
- `dotnet build Periapsis.sln` and `godot/Periapsis.Godot.csproj` with `--no-incremental`: 0 warnings, 0 errors.
