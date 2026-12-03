# Plan 2110: Procedural Parts size limits, placement and the SRB

**Status:** done on branch `2110-procedural-size-limits` (from `experimental-native-modssupport`), not merged, not pushed.

## Problem

Owner, 2026-11-30, in game (sandbox save, modded install), editor:

- "Procedural parts, tested with a battery, can be resized, but only down. I do not know the original limits, am in sandbox mode."
- The stack decoupler starts at 1.25 m and grows only to 1.75 m, "which should be higher".
- "When placing it is also 1m tall, but jumps down to the proper height when placed, but then sits with an offset until I change a property, then it jumps
  to its parent node."
- "Procedural SRB starts with a cone when on hand, but when placed it disappears, maybe inside?"
- "Adjusting thrust on srb it just goes to NaN."
- Wish: the preview of a procedural tank looks like the placed part.

## Cause (measured with the native host over the modded copy, `ProceduralPartsFromDllTests`)

1. **Size limits.** The mod keeps its limits as part upgrades: the part config's `UPGRADES` node lists `UPGRADE` blocks (`name__`, new `diameterMax`,
   `volumeMax`, ...), and the game applies the ones whose upgrade is available when a module loads (a sandbox game applies them when the difficulty setting
   "part upgrades in sandbox" is on, which the mod switches on itself in its start; a career applies the ones whose tech node is researched). The host's
   `PartModule.Load` never read the `UPGRADES` node, so every part ran on its base limits. Before: battery `diameterMax` 0.5, `volumeMax` 0.04; decoupler
   `diameterMax` 1.75 (the owner's number). The part window only showed "down" because the part's default size was already at the base maximum.
2. **Placement offset and the 1 m preview.** The editor stacks a new part on the node positions of the part's config; the mod moves the nodes when it
   builds the shape (the decoupler's top node is at y 0.1, the config says 0.5). The nodes the mod left were handed to the editor only after a property edit
   (`ATTACHNODE` nodes in the part's kept nodes, plan 1776), so a fresh part was placed on config nodes and drawn from the generated mesh (0.2 m tall): a
   0.4 m offset until a property changed. The part in hand was drawn from the config model (1 m), not from the generated meshes.
3. **SRB bell.** Placing a part drawn from generated meshes removed every mesh of the config model (plan 1868), including the SRB's bell, which the mod does not
   generate. That is the cone that disappeared.
4. **SRB thrust NaN.** Three stand-in gaps, each an exception in the SRB module's start: `ConfigNode.CreateObjectFromConfig<T>`, the setter of
   `BaseField.uiControlEditor`, `ModuleGimbal.gimbalRangeXP/XN/YP/YN`. And the bell's `atmosphereCurve` loaded as nothing (`LoadObjectFromConfig` filled
   a nested curve through persistent members, not through its own `Load`), so Isp was 0, the mass flow infinity and the thrust slider's range `[1, infinity]`:
   a drag value of `min + (max - min) * 0` is `0 * infinity` = NaN.

## Change

- `PartModule.Load` applies the module's `UPGRADES` (`modhost/Stubs/Assembly-CSharp/PartModule.cs`); `PartUpgradeHandler.IsEnabled` decides (sandbox: the
  difficulty flag; otherwise the researched tech node of the `PARTUPGRADE` config, all when the head gates nothing by tech; `GameLoading.cs`).
- `ExternalModules.WithProviderNodes` gives a definition the nodes the provider's modules leave it when it has no saved ones; `EditorPlacement.BoundTo`,
  `BoundForHand`, `CommitCore` and the controller's hover use it, so the hand, the hover candidate and the placed part stack on the same nodes.
- The ghost and the parts-list preview draw a part with generated meshes from them (`EditorScene.SetGhost`, `PartPreviewRenderer.SetUp`).
- `ReplaceWithGeneratedMeshes` replaces only the model meshes the module generated.
- The three SRB stand-in members; `LoadObjectFromConfig` loads a nested `IConfigNode` through its `Load`.
- A slider over an unbounded range (a sandbox game's unlimited sizes) runs 20 units past its minimum (`NativeModuleProvider.FiniteSliderMax`).
- Harness: `PERIAPSIS_PROCPARTS_PART` picks the part of `editor-part-mods -mods-procparts`.

## Tests

`ProceduralPartsFromDllTests` (corpus copy, 12 facts, all pass): `In_sandbox_the_size_limits_are_the_configs_largest`,
`In_a_career_only_the_researched_upgrades_apply`, `Placed_decoupler_sits_on_its_parent_node_with_no_offset`,
`Procedural_srb_thrust_and_burn_time_stay_finite_when_the_thrust_is_changed`.

## Outcome

| value | before | after (sandbox) |
|---|---|---|
| decoupler `diameterMax` / `diameterMin` | 1.75 / 1 | unlimited (config's largest) / 0.01 |
| battery `diameterMax`, `lengthMax`, `volumeMax` | 0.5, 1.0, 0.04 | unlimited, unlimited, unlimited (the config's last upgrades) |
| career, nothing researched, decoupler `diameterMax` | 1.75 | 1.75 (unchanged: upgrades follow research) |
| decoupler top node y, placed | 0.5 (config) | 0.1 (the mod's) |
| SRB Isp / burn time / thrust slider | 0 s / 0 / `[1, infinity]` | 250 s / 15.7 s / `[1, 500]` |
| SRB thrust 1, 250.5, 500 | NaN or infinity | engine 1, 251, 500 kN; burn time 7853, 31.3, 15.7 s |

Editor harness (`editor-part-mods -mods-procparts`, SRB, sandbox): the placed booster draws its bell (mesh bounds 1.25 x 3.586 x 1.25 m, before 1.25 x 2.5 x 1.25);
the part window shows thrust 500, burn time 15.71 and 427 solid fuel.

Not verified: the decoupler's look in the hand in a picture, the parts-list icon of a procedural part in a picture, a career run with research in game, an
unlimited size typed in (the slider stops 20 units past its minimum), the picked-up procedural part's ghost (drawn at its default meshes; known-bugs). A
career game that researches a node after a part loaded keeps the limits it had until the part is made again.
