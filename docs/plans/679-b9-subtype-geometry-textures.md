# Plan 679: a placed part's geometry follows its B9 subtype; texture, material and node modifiers (follow-up of plans 673 and 678)

**Branch:** `679-b9-subtype-geometry-textures`
**Approval:** owner pre-approved (2026-10-27).

## Problem

Plan 678 drew a placed part in its saved subtype, but its hull (ground contact), extent box (inertia, collision spheres) and computed drag cube were still those of the default
subtype's objects, and a subtype's `TEXTURE`, `MATERIAL` and `NODE` modifiers were inert.

## Source of truth

Plan 673's reading (pack configs and the mod's public documentation; no plugin file). The keys of the modifier nodes are those the mod's README names as best we read them and **no sample
config was available** (`PERIAPSIS_MOD_CORPUS` unset): every modifier below is **[H]** and labelled so in the code:

- `TEXTURE`: `texture` (also `mainTextureURL`, `_MainTex`) the main picture, a GameData-rooted path without extension; `normalMap` (also `_BumpMap`) parsed, not drawn (this head draws the main
  picture only, docs/27); each `transform` limits it to a model object, none means the whole part.
- `MATERIAL`: `shader` parsed, not drawn (install shaders are not found by name, docs/27); `color` (also `_Color`), `r, g, b[, a]`, drawn as the surface colour.
- `NODE`: `name` (also `id`; `top` is `node_stack_top`, `srfAttach` is `node_attach`, a full key is taken as written), `position`, `orientation`, `size` move, turn or resize the part's own node. A
  node a subtype does not list keeps the part's values. **Not read:** adding a node, disabling a node (the docs we read name no key for them).

## Change

- **Geometry by key (not by a new definition per lookup).** `PartDefinition.B9ExtentKey` is `b9=<hidden objects, sorted>` (`PartExtentKey.B9KeyOf`), null when the bound subtypes hide what the
  default subtypes hide (set once per binding in `ApplyB9`, so per definition, not per call). `PartExtentKey.Of(key, variant, b9Key)` and `TryGet(table, key, variant, b9Key, out)` look up the
  most specific entry (variant + B9, B9, variant, plain). `B9PartSwitch.HiddenAlternatives(part)` binds the part to every combination of its switchers' subtypes (at most 64) and returns one
  bound part per distinct non-default key. `PartMeshBounds.Build` and `PartHullPoints.Build` add the box and points of each alternative (for the default variant and for every variant that shows
  or hides objects); `ComputedDragCube.AddForModParts` adds a cube per alternative as a part entry named `<part>~b9=...`.
- **Placed parts.** `CraftAssemblyPart.B9Key` (from `CraftAssembly.Build`: `def.B9ExtentKey` after the saved subtypes are bound; a record `with` keeps it through staging and pose changes). Every
  reader of the extent table passes it: `MassBlocks`, `DemoFreePlaySession` (2), `SupportPointCache` (hull points first, then the box; the plan 618 reuse of a part's points also compares the key),
  `VesselCollisionShape` (4), and `VesselAeroSampler.ResolveCube` (tries `<part>~<b9 key>` first). A part whose subtypes all hide alike has no key and reads the old entries. A stock part with a
  stored drag cube keeps that cube for every subtype (the stored table is the author's), as the variants of a stock part already did.
- **Node edits.** `B9Subtype.NodeEdits`, resolved into `B9Resolved.NodeEdits`; `AttachmentNode.ParseAll(part)` applies them after the variant's `NODES` and before the node scale
  (`B9PartSwitch.ApplyNodeEdits`), so `GetAttachmentNodes` of a bound definition (cached per binding) is the subtype's.
- **Texture and material edits.** `B9Subtype.TextureEdits`/`MaterialEdits` into `B9Resolved.Textures`/`Materials`. `PartVariantSkin.ApplyB9` (Godot) runs after `PartVisibility` (hidden objects are
  not skinned) and after the variant's skin, in the editor (`EditorPartModels.Instance`) and flight (`VesselNodes.SkinVariant`, now also for a part with a switcher and no variants): per-surface
  instance override materials, shared per source material and picture; no transform means the picture that carries most of the model (the variant rule).

## Not done

Texture edits for a part in a flight whose subtype changes in place (no flight switch exists; a changed `B9Choices` already rebuilds the part's nodes, plan 678); normal map, shader and
emissive modifiers; adding or disabling a node; the stored drag cube of a stock part per subtype; more than 64 subtype combinations of one part (the default's entries serve the rest).
Aero per subtype is covered by a table lookup test only, not by a flight run (no install-independent fixture with a model).

## Tests

`B9Subtype679Tests` (Sim.Tests, 7): extent key null for the default and hidden-set text for another, alternatives (one per distinct set, none when subtypes hide alike, 3 of 4 combinations for two
switchers), most specific extent entry and fallbacks, launched part carries the key of its saved subtype, ground contact reads the subtype's hull and a cache is not reused across subtypes,
node edits (position, orientation, size, unlisted node unchanged, unknown node adds none, shared definition unchanged, list cached), texture and material edits read per subtype. Harness
`editor-variants` step `EditorCheck.B9Switch.cs` extended: the fixture's Truss subtype has a `TEXTURE` (a stock pod picture): not drawn by default, drawn after the switch, drawn after save and
load, 0 failures; picture `editor-b9-switch.png` (the tall shroud in the pod's white).

## Outcome

See `docs/00-project-plan.md` item 108.
