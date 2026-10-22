# 485-fairing-build.md — Fairing bases: the right nodes, a bare ring in hand, a build mode, the variant on the shell

**Status:** DONE (2026-10-22). Godot head and shared sim/data (Unity frozen).
**Branch:** `485-fairing-build`
**Fixes:** the known-bugs entry "Fairing bases (e.g. AE-FF2): attach nodes in the wrong place, and no fairing build mode" (owner 2026-10-21), all five items. Owner pre-approved; no separate approval stop.

## Problem and cause

1. **Nodes.** Every fairing base lists twelve `node_stack_interstage..a/b` nodes (six levels, 1.19 m to 6.25 m up) before its `top` and `bottom`. The editor treated them as ordinary stack nodes: the first of them (a downward one, listed before `bottom`) was chosen as the base's mating node, so a placed base sat 1.19 m off its stack, and the markers of a placed base drew inside the shell. The positions of top and bottom were right.
2. **Held ring.** A base with no saved shell was drawn with the config's default shell (plan 378), in the catalogue, in hand and as placed.
3. and 4. There was no build mode and no "Build fairing" action.
5. Variants: plan 380 swaps a `TEXTURE` node's picture, but the base's variants name theirs in `EXTRA_INFO` (`FairingsTextureURL`, `BaseTextureName`, `BaseMaterialName`), which nothing read; the panels always used the module's `TextureURL`.

## Solution

- **Interstage nodes** (`FairingBuild.IsInterstageNode`) are neither snap points nor a base's mating node (`EditorPlacement.TryGetMatingNode`), and no marker is drawn for them. Flight and loading still read them.
- **Bare ring.** `PartLaunchSettings.Fairing == null` now means no shell (the writer saves the module with no `XSECTION`; the loader reads it back as null). Saves with `XSECTION` load as before.
- **Build mode** (`EditorFairingBuild`, input in `EditorPlacementController`). Placing a base from the catalogue (also as the root) starts it; so does the part window's **Build fairing** (`PartWindowModel.EditorActionFairingBuild`). The cursor is read on the plane through the base's axis that faces the camera; height above the base and distance from the axis give the next section, kept inside the config's limits by the shared rule `FairingBuild.Place` (the keys `baseRadius`, `maxRadius`, `capRadius`, `snapThreshold[FineAdjust]`, `xSectionHeightMin/Max[FineAdjust]`, read from each base's config by `FairingBuildSpec`). A translucent preview shows the surface the next section adds; a left click adds it (Alt: fine limits); Backspace takes the last away; a right click or Escape ends the build and keeps the shell as built. The shell is in the draft from the second section on, for every part of the symmetry set. Building again starts from the base ring; ending it before the first new section keeps the old shell. Limits and the snap onto the cap are `[P]` (the limits are the config's; how the original snaps is not measured). Panel count and ejection force take the stock values (2, 100) unless a shell is being replaced.
- **Variants on the shell.** `FairingSkin.For(definition, variant)` takes the panel picture and the ring picture from the variant's `EXTRA_INFO`, else the module's. `FairingShellNodes.Build` and the flight's call take the variant; `PartVariantSkin` paints the ring's `FairingBase` material. The variant name is saved as before (`selectedVariant`). Normal and specular maps and the Gold/Silver shader are not drawn (docs/27).

## File changes

| File | Change |
|---|---|
| `data/Craft/FairingBuild.cs` | New: spec, skin, build rules, interstage test |
| `sim/Craft/EditorPlacement.cs` | Interstage nodes never mate |
| `sim/Craft/EditorAssemblyDraftCraftWriter.cs`, `PartLaunchSettings.cs` | Bare ring saves as the module without sections |
| `sim/Presentation/PartWindowModel.Editor.cs` | "Build fairing" action |
| `godot/Scripts/Editor/EditorFairingBuild.cs` | New: the build mode |
| `godot/Scripts/Editor/EditorPlacementController.cs`, `EditorScene.cs`, `EditorPartModels.cs`, `VesselEditor.cs`, `Ui/EditorPartWindows.cs` | Wiring, bare ring, redraw of one shell |
| `godot/Scripts/FairingShellNodes.cs`, `PartVariantSkin.cs`, `VesselNodes.cs` | Variant texture on panels and ring, build preview |
| `godot/Scripts/Editor/EditorCheck.Fairing.cs` (+ `EditorCheck.cs`, `Boot/BootFlow.cs`) | Harness `editor-fairing` |
| `tests/Periapsis.Sim.Tests/Fairing485Tests.cs` | Tests |
| `docs/plans/known-bugs.md`, `godot/README.md` | Entry removed, scenario row |

## Verification

Harness `editor-fairing` (pictures `editor-fairing-*.png`): the base in hand has no shell and mates by its bottom node over the tank's top node (before: no candidate or the interstage node); placing it starts the build; three clicks give a four-section shell; a right click ends the build and keeps it; Build fairing then an immediate right click keeps it; the four variants change panels and ring; save and load keep shell and variant. Sim tests `Fairing485Tests` (9, corpus-guarded) plus `Fairing378Tests` unchanged.

## Not done

Interstage nodes and interstage fairings; the clamshell flag and panel groups of the saved module (not written back, as before).
