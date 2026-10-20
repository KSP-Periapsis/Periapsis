# Plan 444: known-bugs sweep

**Fixes:** "Godot editor: the protective rocket nose cones have no catalogue picture and draw nothing" (plan 353/397/431);
"Godot harness `science` pad script: the Keep step fails" (plan 429); "Runway launch at facility tier 1 or 2 stands off the strip"
(plan 417). Removed from `known-bugs.md`.

## Re-check against current main

- **Science Keep step**: `-harness science -science-script pad` at 1600x900 passes every step on current main (0 failures);
  plan 418 moved Keep into the pod's own container and the check was updated with it. Entry deleted.
- **Runway at tier 1 or 2**: the entry already records the code fix and the Godot hub measurement of plan 417; deleted.
- **Protective nose cones**: fixed here (below).

## Nose cones

`PartModelPathResolver.Resolve` took the first `MODEL` only. For a part with several `MODEL` blocks and a `ModulePartVariants`
whose base variant hides every object of the first model, the part drew nothing. `ChooseVariantModel` reads the base variant's
`GAMEOBJECTS`; when the first model's file names an object the variant hides and none it shows, the first later model that names a
shown object is used. Any other part (engine plates, tubes, `LiquidEngineKE-1`: their first model names none of the listed
objects, or one that is shown) keeps the first model, which is what plan 431's rejected "last MODEL" rule broke.

Tests: `PartModelPathResolverTests` (second model selected, first kept when it holds a shown object, first kept when it names no
listed object, several models without variants). Harness: `editor-catalogue` at 1600x900 passes with the three cones no longer
left out by name (`KnownBlankPreviews` removed), every one of the catalogue's previews rendered.

## Left open (checked, not touched)

Unity-only entries (frozen); entries that need owner measurements or observation (rotation periods, `Aeris 4A` assist off, Unity
sky, the observation queue); the Vorbis banks, heat-shield char and Ion glow (features); harness `tour` hub nodes, `report`
exit segfault, hub CPU, working set, large-craft press (performance and harness, not gameplay).
