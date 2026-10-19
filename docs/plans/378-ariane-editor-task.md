# 378-ariane-editor-task.md — Task document

Read `docs/plans/378-ariane-editor.md` for the architecture. Implement every block, follow the existing conventions, stop before committing.

## Read first

`godot/Scripts/LaunchClampNodes.cs`, `sim/Presentation/LaunchClampRule.cs`, `godot/Scripts/Editor/EditorScene.cs`, `godot/Scripts/Editor/EditorPartModels.cs`, `data/Craft/FairingShell.cs`,
`sim/Presentation/DemoFreePlaySession.Fairings.cs`, `sim/Presentation/PartActions.cs` (the activation), `godot/Scripts/VesselNodes.cs`, `docs/plans/131-fairing-aero-shell.md`.

## Blocks

1. **Data** (`data/`): `FairingShell` reads `nArcs` and `ejectionForce`; shell mass from side area and the config's `UnitAreaMass`; default shell for a part config. The dry-mass sum adds a closed shell.
2. **Draft and file** (`sim/Craft`): `PartLaunchSettings.Fairing`, read by the loader from the craft's module, written by the writer (module with `nArcs`, `ejectionForce`, one `XSECTION` per section; the default shell when none).
3. **Snapshot and mass** (`sim/Presentation`, `sim/Craft/CraftAssembly.cs`): the part mass carries a closed shell; `RenderPartSnapshot.Fairing` and `FairingDeployed`; deploy drops the shell's mass from the part and the vessel's dry mass and moves the centre of mass; the action's label is "Deploy".
4. **Shell nodes** (`godot/Scripts/FairingShellNodes.cs`): hide the model's `icon`; panels through the profile; deploy animation.
5. **Editor** (`EditorScene`, `EditorPartModels`): unfold the clamps after each rebuild and pose refresh (floor = ground), the shell on every fairing.
6. **Flight** (`VesselNodes`): build the shell, pose it each frame from the snapshot.
7. **Harness and tests**: `editor-stack` scenario, `Fairing378Tests`, the 131 test's label; README row; `docs/01` note.

## Acceptance

- [ ] Every clamp tower of the Ariane 5, ComSat Lx, Z-MAP and Kerbal X ends within 0.15 m of the floor in the assembly building.
- [ ] The Ariane's drawn fairing rises 6.79 m (the file's last cross-section) above its base; the catalogue picture is hidden in editor and flight.
- [ ] No two stacked parts of those craft leave a gap over 2 cm.
- [ ] Load, save, load keeps the shell's profile, panel count and ejection force.
- [ ] Staging until the fairing's stage, and the window's Deploy button, deploy it: the panels leave on opposite sides, the base stays, 567 kg leaves the part and the dry mass.
- [ ] `dotnet test Periapsis.sln` prints two `Passed!` lines with `PERIAPSIS_KSP_INSTALL` set; `dotnet build godot/Periapsis.Godot.csproj` and `sim/` for every target.

## Notes

No game content in the repo (the shell texture is read from the install at run time). The shell, panel motion and texture half are `[H]`; say so in code comments.
