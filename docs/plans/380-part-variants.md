# Plan 380: Part variants in the editor

**Status:** implemented on branch `380-part-variants` (Godot head; shared `sim/` and `data/`; Unity frozen).

## Goal

A part with variants (the Poodle's single or double bell, the Terrier's shroud, the fuel tanks' colours, the structural parts' paint) can be switched in the editor through the right-click part window, as in the original. The choice is drawn at once (objects shown, texture, the nodes it moves, what hangs on them), counts in mass and cost, applies to the whole symmetry set, is saved in the `.craft` (`selectedVariant`) and is loaded, drawn and flown from there. The part catalogue's pictures use the default variant. One rule says which variant is active, and drawing, plumes, colliders, nodes and nozzles all ask it.

## Problem

Plan 209 read `ModulePartVariants` for mass, drag and `GAMEOBJECTS` in flight; plan 330 made the default variant apply when nothing is saved. What was missing:

- No selector in the part window; the editor drew every part with the default variant and never read a saved choice.
- Nothing used `TEXTURE` (the colour variants drew the model's baked texture), `NODES` (the single-bell Poodle's bottom node sits 1.18 m lower; nine stock `attN` values disagreed with the config, docs/01 section 7.1), `cost`, or the part's implicit base (29 parts state `baseDisplayName` and no named `baseVariant`: the base is the model as authored and is the default, *not* the first `VARIANT`; docs/26 section 2.1 assumed the first).
- RCS blocks: the model holds the nozzles of every variant, so the RV-105 drew and divided thrust over 9 nozzles where the default variant has 4 (owner report: two cones a side).

## Solution

**One rule.** `PartVariantsEntry.Active(savedName)` returns the selected variant: the saved name, else the default (`baseVariant` when it names a `VARIANT`, else the implicit base when the part has one, else the first). The implicit base is an entry of its own (`PartVariant.IsBase`, name `Base`, shown with `baseDisplayName`) with no object, texture or node change; a craft never saves it (the default is kept as no `selectedVariant`). Everything below reads `Active`:

- **Objects.** `PartVariantsData.VisibleObjects` (plan 265) and the new `IsObjectActive(def, name, object)` give the shown and hidden `GAMEOBJECTS`. Plumes, colliders and pickers that need "is this child part of the part" call `IsObjectActive`; in Godot the drawn state is the node's `Visible`, set by `PartVisibility.Apply`.
- **Nodes.** `PartDefinition.WithVariant(name)` returns a copy bound to a placed part's variant; `GetAttachmentNodes()` applies the bound variant's `NODES` (default when none), scaled like the part's own. The editor's hover, legality, diagnosis, gizmo pivot, the craft loader and `CraftAssembly` bind the entry's variant. Falsification: with each stock craft part bound to its own saved variant, 1,037 of 1,037 `attN` values agree with the config (1,028 before).
- **Texture.** `PartVariantSkin` (Godot) swaps the albedo of the part's main texture for the variant's `mainTextureURL`, per instance, from the install at run time (material override per surface; the shared template is untouched). `_BumpMap` and the shader name are parsed, not drawn (the head draws the main texture only). `EXTRA_INFO` (fairing skins) is parsed, not drawn.
- **Mass and cost.** `mass` rides on the part's mass in the draft (`EditorVariantRules` sets the entry's mass); `cost` is read (`PartVariantsData.CostDelta`) and shown in the window; the editor has no cost sum yet.
- **RCS.** `RcsEntry.ActiveNozzles(def, variant)` keeps the nozzles no object of the active variant hides and drops a nozzle at the same place pointing the same way. `BuildRcsThrusters` divides the part's thrust over those, so cones and the sim's allocation use the same set. Stock RCS parts: RV-105 and the small block 9 nozzles before, 4 after (5, 4, 3, 2 for their variants); the others unchanged (docs of the count are in `RcsNozzles380Tests`).

**Editor.** `PartWindowModel.BuildEditor` adds a variant row (one button per option, the current lit, the localised `displayName`, a dim line with the mass and cost change). The action `editor.variant:<name>` runs `EditorVariantRules.Select`: it stores the choice for the whole symmetry set (each member keeps its other settings), moves the mass, and moves what the variant's nodes move (children hanging on a moved node follow; a part hanging by a moved node moves with everything below it, so the two nodes still meet). The Godot editor then draws the draft again. Part previews and the catalogue grid use `Instance(name, false)`, which applies the default variant.

**Save and load.** The writer and loader already carried `selectedVariant`; the loader now chooses nodes with the saved variants bound, flight reads the same names (`CraftDeployStates.ReadSelectedVariants`), `VesselNodes` applies objects and texture.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `data/Parts/PartVariantsData.cs` | Modify | Display name, textures, nodes, extra info, implicit base, `Active`, `IsObjectActive`, `ApplyNodes`, cost |
| `data/Parts/PartDefinition.cs`, `AttachmentNode.cs` | Modify | Cached variants, `WithVariant`, variant nodes in `GetAttachmentNodes` |
| `data/Parts/RcsData.cs` | Modify | Nozzle paths and `ActiveNozzles` |
| `sim/Craft/EditorVariantRules.cs` | New | Select a variant: settings, mass, moved nodes, symmetry |
| `sim/Craft/EditorAssemblyDraft.cs` | Modify | `UpdateLaunchSettings`, `SetEntryMass`, `TranslateSubtree` |
| `sim/Craft/EditorPlacement.cs`, `EditorGizmoRules.cs`, `EditorAssemblyDraftCraftLoader.cs`, `CraftAssembly.cs` | Modify | Bind the entry's variant for nodes |
| `sim/Craft/CraftDeployStates.cs`, `sim/Presentation/DemoFreePlaySession.Variants.cs` | Modify | Use `Active` (implicit base) |
| `sim/Presentation/PartWindowModel*.cs` | Modify | Variant row and action |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | RCS nozzles of the active variant |
| `godot/Scripts/PartVariantSkin.cs` | New | Texture swap |
| `godot/Scripts/Editor/EditorPartModels.cs`, `EditorScene.cs`, `VesselEditor.cs`, `Ui/EditorPartWindows.cs`, `Ui/PartWindow.cs` | Modify | Draw the variant, selector, redraw |
| `godot/Scripts/VesselNodes.cs`, `ModelBuilder.cs` | Modify | Flight texture |
| `godot/Scripts/Editor/EditorCheck.Variants.cs`, `EditorCheck.cs`, `Boot/BootFlow.cs` | New/Modify | `editor-variants` harness scenario |
| `tests/...` | New | Data (nodes, base, corpus), Sim (selection, craft round trip, stock craft), RCS counts |

## Implementation Order

1. Data model (variants, base, nodes, binding); corpus falsification of the node rule.
2. Draft operations and `EditorVariantRules`; window model row and action; loader/placement binding.
3. Godot: skin, editor draw, window buttons, flight skin.
4. RCS nozzle set.
5. Harness scenario, screenshots; full test run once.

## Verification

| Check | Result |
|---|---|
| Stock craft `attN` with saved variants bound | 1,037 of 1,037 |
| Stock craft load: every saved selection kept; joints on a node-moving variant part | 422 of 422 selections; see Outcome |
| Poodle: single bell shows its objects, the tank under it follows 1.18 m, back again, default kept as none | harness `editor-variants` |
| Tank colours draw each variant's file; base draws the model's own | harness |
| Symmetry pair switches together | harness, `EditorVariants380Tests` |
| Save, load, launch: engine and tank as chosen in flight | harness |
| Stock Ariane 5 loads with its single bells and ESA tanks, engines on their moved nodes | harness |
| RCS nozzle counts | `RcsNozzles380Tests` |

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| The implicit base rule is `[P]` (baseDisplayName present, no named baseVariant) | Medium | Every stock craft without a saved choice agrees on nodes (1,037 of 1,037); texture of the base is the model's own |
| `_BumpMap`/shader not drawn | Low | The head draws the main texture only for every part |
| Dominant-texture rule for `TEXTURE` without `materialName` | Low | Mk1 pod, boosters, tanks checked by census (`PartVariantsCensus380Tests`) |
| Editor cost not summed | Low | Delta shown in the window; no cost readout exists yet |

## Future Enhancements

1. Editor cost readout using `PartVariantsData.CostDelta`.
2. Fairing skin from `EXTRA_INFO` when the head draws fairing shells (plan 378).
3. Plumes (plan 377) read `IsObjectActive` / `PartVisibility` for the active variant's nozzle objects.
