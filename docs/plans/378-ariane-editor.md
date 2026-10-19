# 378-ariane-editor.md — Editor launch clamps to the floor, a drawn fairing from its cross-sections that deploys, no gap in the stack

**Status:** DONE (2026-10-19). Godot head and shared sim/data (Unity frozen).
**Branch:** `378-ariane-editor`

## Goal

The stock Ariane 5 opened in the assembly building looks like the craft: the launch clamps reach down to the floor, the payload fairing is as tall and shaped as the craft file says
and splits into its panels when it deploys (staging, or a Deploy button in its part window), and no two stacked parts leave a gap.

## Problem (owner, three symptoms and one follow-up)

1. **Clamps hang in the air.** The assembly building holds the craft about 32 m above the floor. The flight head stretches each clamp's tower from its head to the ground
   (`LaunchClampNodes.Unfold`, plan 264), the editor never called it: the tower stayed its stored 2.54 m (lowest drawn point 30 to 47 m above the floor).
2. **The fairing's height was wrong, because it was not the fairing.** `fairingSize2`'s model carries two things: its base ring (`Mesh`) and a catalogue picture, the node `icon`
   (`iconFairing`, 3.17 m tall). Nothing drew the shell: the editor and the flight both showed the catalogue picture, 3.17 m against the craft file's
   `XSECTION` list (h 0 to 6.79 m, r 1.25 down to 0.375, `nArcs = 2`, `ejectionForce = 245`). The reading of `XSECTION` was right (plan 131, used for drag and shielding); the
   drawing never used it. The same picture was in flight.
3. **A 1.12 m gap under the upper-stage engine.** The craft saves the Poodle in its `SingleBell` variant (bottom node 2.67668 m, not the base variant's 1.5 m). The editor drew
   the base variant, so the bell ended 1.12 m above the decoupler that the file puts at the variant's node. **Fixed concurrently by plan 380** (variant passed to the
   editor's model build); this plan measured it before and after and keeps the check.
4. **The fairing could not be deployed (owner follow-up).** The sim deployed it (staging and the part action, plan 131), but with only the catalogue picture drawn nothing
   happened on screen; the action's label said "Deploy fairing", and the shell's mass was never counted at all, so there was nothing to drop.

## Solution

- **Clamps in the editor.** `EditorScene` captures each clamp's anchor and truss (`LaunchClampNodes.Capture`) and unfolds them after every rebuild and pose refresh with up = the
  editor's up and the ground = the building's floor (height 0 once the interior is up, else the plain floor). Same shared rule (`LaunchClampRule`), same code as flight. The plain
  floor ignores the towers when it looks for the craft's lowest point.
- **The shell, from the cross-sections.** `FairingShell` also reads `nArcs` and `ejectionForce`. `FairingShellNodes` (godot) hides the model's `icon` node and builds `nArcs` panels:
  a body of revolution through the (h, r) list from the part origin up, smooth normals from the profile's slope, a flat top disc, the part config's `TextureURL` (the white panel
  is the left half of the texture [H]). The editor draws it for every fairing (the config's default shell for a freshly placed one, `FairingShell.DefaultFor` [H]); the flight draws
  it from `RenderPartSnapshot.Fairing`.
- **The editor keeps the shape.** `PartLaunchSettings.Fairing` carries the profile through the draft: the loader reads it from the craft's module, the writer writes
  `nArcs`, `ejectionForce` and the `XSECTION` nodes back (the default shell for a part with none), so save and load keep the height.
- **Deploy.** Staging the fairing's stage and the part window's **Deploy** button (the shared `ActivatePart` action, label "Deploy", disabled once deployed) put the fairing in the
  vessel's activated set. The snapshot says `FairingDeployed`; the head lets the panels go: each swings outward about the axis at `clamp(ejectionForce * 0.02, 1.5, 8)` m/s [H]
  while tumbling and drifting back along the axis, is gone after 7 s, and the base stays.
- **Mass and drag leave with the panels.** A closed fairing now carries its shell's mass, side area times the config's `UnitAreaMass` (0.012 t/m2): 0.567 t for the Ariane against
  the file's saved `modMass` 0.575 t (within 1.4 %). It is in the data layer's dry-mass sum and in the assembly's part mass. On deploy `DemoFreePlaySession.DropFairingMass` takes it off
  the part and the vessel's dry mass once and moves the centre of mass (the shared `CommitFreshPrimaryParts`, extracted from `RefreshLiveMass`); a fairing separated while closed
  is counted at its full mass when it leaves. The drag shell cube already left at deploy (plan 131).

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `data/Craft/FairingShell.cs` | Modify | `nArcs`, `ejectionForce`, shell mass, unit area mass, default shell |
| `data/Craft/CraftMassEstimate.cs` | Modify | The closed shell's mass in the dry-mass sum |
| `sim/Craft/CraftAssembly.cs` | Modify | The closed shell's mass in the part mass |
| `sim/Craft/PartLaunchSettings.cs`, `EditorAssemblyDraftCraftLoader.cs`, `EditorAssemblyDraftCraftWriter.cs` | Modify | The draft keeps the shell; save writes `XSECTION` |
| `sim/Presentation/RenderFrameSnapshot.cs`, `SimPresentationAdapter.cs` | Modify | `Fairing` and `FairingDeployed` on the part snapshot |
| `sim/Presentation/DemoFreePlaySession.cs`, `.Fairings.cs`, `PartActions.cs` | Modify | Drop the shell's mass on deploy, label "Deploy", dry-mass lookup |
| `godot/Scripts/FairingShellNodes.cs` | New | The shell, its panels and their ejection |
| `godot/Scripts/VesselNodes.cs` | Modify | Build and pose the shell in flight |
| `godot/Scripts/Editor/EditorScene.cs`, `EditorPartModels.cs` | Modify | Unfold clamps; build the shell in the editor |
| `godot/Scripts/Editor/EditorCheck.Stack.cs` (+ hooks in `EditorCheck.cs`, `Boot/BootFlow.cs`) | New | Harness `editor-stack` |
| `tests/Periapsis.Sim.Tests/Fairing378Tests.cs`, `FairingAero131Tests.cs` | New / Modify | Tests; label |
| `godot/README.md`, `docs/01-config-container-format.md` | Modify | Scenario row; module fields |

## Verification

Harness `editor-stack` (Ariane 5, ComSat Lx, Z-MAP, Kerbal X, then the Ariane flown): all pass.

| Check | Before (61a30292) | After |
|---|---|---|
| Clamp tower's lowest point above the floor (Ariane's 3 clamps) | 30.2, 30.2, 47.3 m | 0.07, 0.07, 0.11 m (the anchor's own 0.1 m) |
| Same, ComSat Lx / Z-MAP (2) / Kerbal X (3) | 30.9 / 34.6 / 35.1 m | 0.075 / 0.075 / 0.084 m |
| Ariane fairing drawn height above its base | 3.17 m (catalogue picture) | 7.00 m (shell 6.79 m plus the base ring) |
| Gaps between stacked parts (four craft) | Poodle to decoupler 1.117 m | none over 2 cm (plan 380's variant fix) |
| Fairing mass on the part / after deploy | 175 kg / 175 kg | 742 kg / 175 kg |
| Panels' distance from the axis after 0.5, 1.3, 2.7, 4.1 s | no panels | 2.7, 6.4, 13.2, 20.4 m, on opposite sides |

Stock craft with clamps and fairings checked beyond the Ariane: ComSat Lx (1 clamp, 1 fairing), Z-MAP Satellite Launch Kit (2 clamps, 1 fairing); clamps only: Kerbal X.
Sim tests (`Fairing378Tests`, 10; corpus-guarded): module fields and defaults, shell mass by independent arithmetic and against the file's `modMass`, the Ariane's profile, the editor's
load-save-load of the shell and the Poodle's variant, the part mass and dry mass before and after deploy and a refused second deploy, the render snapshot's flags, the stage that holds the
fairing dropping the mass, and the part window's Deploy button.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Panel look (texture half, ejection speed and tumble, 7 s life) is ours | Low | Marked [H]; presentation only, the sim does not read it |
| The panels are not debris in the sim | Low | The panels leave the picture, the mass and the drag leave the sim; they cannot be hit or tracked |
| The craft's total mass rises by the closed shell (0.57 t on the Ariane) | Low | Matches the file's saved `modMass`; flight and editor figures move together |
| Shell texture mapping | Low | White panel half of the shell texture [H] |

## Future Enhancements

1. Shape the shell in the editor (drag cross-sections), the module's own editor tool.
2. Panels as real debris vessels, with drag and collision.
3. Interstage fairings (the `interstage` nodes and a shell between two stacked parts).
