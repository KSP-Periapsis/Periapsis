# Plan 2113: the Procedural Parts SRB keeps its bell when the length changes

**Status:** done on branch `2113-pp-srb-bell-resize` (from `experimental-native-modssupport`), not merged, not pushed.

## Problem

Owner, 2026-11-30, in game (sandbox editor, modded install, native mod host): "adjusting length of procedural srb makes cone disappear". The cone is the
SRB's nozzle bell, which plan 2110 had made stay when the part is placed.

## Cause (measured with the native host over the modded copy, and the editor harness)

The bell is not drawn from the model the config names first. The SRB config has four `MODEL` blocks (`cylinderTank`, `SRBBell`, `HighRatio`, `LowRatio`,
the last three at y -1.25). The mod takes the bell models out of their blocks and puts them under its `SRBBell` object, then sets that object's position
to the bottom of the tank every time the shape is built (stand-in part, length 4: `SRBBell` at y -1.97, length 1: -0.47) and switches `LowRatioBell` and
`HighRatioBell` on and off for the bell option. The editor's copy of the model (`clone_HighRatio`, `clone_LowRatio` under the copy's root, from
`ModelBuilder.AddExtraBlocks`) kept them where the config puts them, at the default length's bottom. Lengthening the tank moved its bottom past the
bell, which then sat inside the tank (harness: mesh bounds grew only by the tank's top, 3.586 to 4.336 m for 2.5 to 4.0 m of length instead of 5.061). The
second bell model was not built at all (inactive in the file), so choosing it drew no bell either.

## Change

- `ExternalPartScale.ModelObjects` (`ExternalModelObject`: name, position in the part's frame, active) for a part that generates meshes: the model objects the
  modules left, only names that are the only one of that name in the part (`NativeModuleProvider.ModelObjectsOf`, in `PartScale`).
- `EditorPartModels.ApplyModelObjects` (called by `ReplaceWithGeneratedMeshes`, which the placed part, the hand ghost and the parts-list preview use): the
  objects inside the later model blocks are moved to the reported position (position only) and shown or hidden as reported.
- The template of such a part is built with its inactive objects too (hidden), so the other bell model exists when chosen.

## Tests

`ProceduralPartsFromDllTests.Procedural_srb_keeps_its_bell_at_the_bottom_when_the_length_or_diameter_changes` (corpus copy): at the default and at lengths 4, 1
and 6 the reported bell object is at the lowest vertex of the generated tank (within 0.03 m: the mod leaves it 0.025 m above), finite and on; a diameter
change, a thrust change and the second bell option keep it at the bottom, and the second option switches `HighRatioBell` on and `LowRatioBell` off.

## Outcome

| value | before | after |
|---|---|---|
| bell object y, length 4 / 1 / 6 (stand-in part) | config's -1.25 in the editor copy | -1.97 / -0.47 / -2.97 (the tank's bottom less 0.025) |
| editor harness (`editor-part-mods -mods-procparts`, SRB, length 4, diameter untouched, sun 70 degrees), mesh bounds height | 3.586 then 4.336 m (bell inside the tank) | 3.561 then 5.061 m (grows by the 1.5 m of length) |

The picture `editor-procparts-set.png` of the run shows the bell under the lengthened booster. Tests: modhost Procedural classes 14 of 14; quick tier Data
1392, Sim 6279, ModHost 578 passed; `godot/Periapsis.Godot.csproj` 0 warnings.

## Open

- The mod does not scale the bell with the diameter (the stand-in's bell scale stays 1 at every diameter); the same as the mod's own behaviour, not changed.
- Only the editor's drawing is changed: how a flight vessel draws a resized procedural SRB's bell was not checked in this plan.
- Not verified in a picture: the second bell option (checked in the stand-in's object state only), a diameter change.
