# Plan 1390: B9 part switch completion (item F10 of plan 1387)

**Branch:** `1390-b9-part-switch`
**Builds on:** plans 673, 678, 679 (tank types, mass and cost, resources, transforms, nodes, textures and the editor choice), 1387 (the Near Future census).
**Task doc:** `1390-b9-part-switch-task.md`.

## 0. Provenance

Public information only: the mod's documentation (https://github.com/blowfishpro/B9PartSwitch/wiki, LGPL, published source at https://github.com/blowfishpro/B9PartSwitch) and the configs of the packs
that use it (read-only modded copy of the install). No plugin file is opened or decompiled. Every behaviour below is **[P]** (probable): the wiki states the fields, the exact rule of a few edge cases
(a module patch that matches several modules, a transform several modules manage) is the reading named under each.

## 1. What was missing (plan 1387 section 3, measured with `b9-census`)

188 of 907 catalogue parts carry `ModuleB9PartSwitch` (279 modules, 924 subtypes); 5 carry `ModuleB9DisableTransform`. Before this plan 102 of the 188 switch parts had every subtype key read.

| Gap | Subtypes / parts | Now |
|---|---|---|
| `MODULE { IDENTIFIER { name = X ... } DATA { ... } }` in a subtype: the subtype changes another module of the part (solar panel `chargeRate`, engine thrust and propellants, RCS power) | 91 patches in 34 parts (ModuleDeployableSolarPanel 78, ModuleCurvedSolarPanel 12, ModuleSystemHeatFissionReactor 1) | applied to the part definition's module nodes; the engine thruster and the solar panels of a launched vessel read the bound definition |
| `ModuleB9DisableTransform` (`transform =` lines hide model objects for good) | 5 parts, 3 of them with no switch module | hidden in the editor and in flight (same path as a switch's hidden objects) |
| `node = name` lines in a subtype (the nodes that subtype enables; a node another subtype lists and this one does not is gone) | 106 subtypes | the part's attachment nodes follow the bound subtype |
| `attachNode = x,y,z,dx,dy,dz` (the surface attach node) | 6 subtypes | a node edit of `srfAttach` |
| subtype part values `maxTemp`, `skinMaxTemp`, `crashTolerance`, `breakingForce`, `breakingTorque`, `stackSymmetry` | 106 subtypes | written into the bound definition's config (every reader sees them); nothing reads `stackSymmetry` yet |
| `switchInFlight` | 0 modules here (the default is false) | read per module; a flight part window offers the other subtypes of such a module and the session switches them |
| `upgradeRequired` | 0 subtypes here | parsed; no part upgrade system exists in this build, so no subtype is gated (every upgrade counts as unlocked, the sandbox rule) |
| `ModuleB9AssignUiGroups` | 0 parts left after patching | counted as implemented: it only orders fields in the original's part menu |

## 2. Semantics chosen (each **[P]**)

- **Module patch.** The first `MODULE` of the part whose keys equal every key of `IDENTIFIER` (`name`, and `engineID` etc. when given) is loaded with `DATA` on top: a key replaces all values the module had for it,
  a node name replaces all nodes of that name (the way an engine's own load replaces `PROPELLANT` nodes or a curve). A patch that matches nothing changes nothing. The patches of the bound subtypes apply in module order.
- **Bound definition.** `PartDefinition.WithB9Choices` returns the same instance for the same choices (cached per definition): a flight step asks for every engine's bound definition every tick, and every cache keyed by a definition needs the same instance back.
- **Disabled transforms** join the hidden set of every bound state, whatever a subtype shows.
- **Nodes.** A node id in any subtype's `node` lines of a module is that module's to manage (`top` is `node_stack_top`, `srfAttach` is `node_attach`); it stays only when the active subtype lists it.
- **In flight.** Only a module with `switchInFlight = True`. The part keeps the choice (`currentSubtype` in its kept module node), weighs the new subtype's dry mass, and holds the new subtype's tanks: a resource it held keeps its fill fraction,
  a new one starts at the subtype's amount, one the subtype no longer holds is gone with its mass. The vessel's inventory dry mass, the physics state's mass and the centre of mass follow.

## 3. Fixes found on the way

- `CraftResourceBuilder.BuildInventory` and `CraftMassEstimate.EstimateDryMass` read the **default** subtype's resources and mass for a saved craft whose part is set to another subtype (the craft files the editor writes carry `RESOURCE` nodes, so it showed only for pack crafts). Both bind the saved choices.
- `LiveMassRefresh` and the session's split mass table were keyed by part name (the default subtype's dry mass): a part set to another subtype weighed the default's dry mass plus the tank contents after the first refresh. The tables now carry the bound name (`CraftAssemblyPart.BoundName`) first.

## 4. Measured (modded copy, `b9-census`; headline in the 1387 follow-up table)

| | Before | After |
|---|---|---|
| parts with `ModuleB9PartSwitch` / modules / subtypes | 188 / 279 / 924 | same (reading unchanged) |
| switch parts whose every subtype key is read | 102 of 188 | 187 of 188 (the one left carries the pack's typo `stacksSymmetry` in 4 subtypes) |
| module patches applied (`IDENTIFIER`/`DATA`) | 0 of 91 | 91 of 91 found their module, 91 of 91 carry the DATA values; 34 of 34 parts whose patches all work |
| `ModuleB9DisableTransform` parts hiding their objects | 0 of 5 | 5 of 5 (3 have no switch module) |
| subtypes with part values (`maxTemp`, `crashTolerance`, `stackSymmetry` ...) applied | 0 of 106 | 106 of 106 |
| `node` lines honoured | 0 of 106 subtypes | 106 of 106; `attachNode` 6 of 6 |
| modules with `switchInFlight` | n/a | 0 here (default false); the fixture test switches one |

Harness (`-harness editor-part-mods -mods-parts 0 -mods-b9 1 -install <modded copy>`, passed, 20.6 s after the 102 s load): three NF tanks (`nfa-fueltank-25-1`, `-2`, `-3`) switched through the part window
in 3 subtypes each (Structural, LF, LF/O): mass 4.0 / 4.5696 / 4.5696 t (each step's difference equals the rule's added mass plus volume x tank mass, checked to 1e-6 t), resources LiquidFuel 6400, LiquidFuel 2880 + Oxidizer 3520, all equal to the tank type's units per volume
x the volume; then `nfa-fueltank-25-3` launched in LF/O: inventory tanks LiquidFuel 720, Oxidizer 880, dry mass 1192.4 kg (tank 1.1424 t + probe core 0.05 t), total = physics state = 9192.4 kg.

Tests: `B9ModulePatchTests` (11), `B9InFlightSwitchTests` (2); quick tier 1108 Data + 5194 Sim passed.

## 6. Outcome

Done on the branch; numbers in section 4. The in-flight switch has no owner-visible case in the packs measured (no module sets `switchInFlight`); it is covered by the fixture test and the part window action only.

## 5. Not done (stays in plan 1387's table or here)

- Flight systems that cache data by part name still read the default subtype's definition: converters, EC generators and consumers, reaction wheels, batteries, thermal, ablator, parachutes. Engines (every thruster call) and solar panels read the bound one.
  None of the 91 NF patches names those modules.
- A subtype's `ModuleSystemHeatFissionReactor` patch (1) reaches the definition; nothing reads that module yet (plan 1387 F8/F9).
- Switching in flight does not rebuild the part's hull, drag cube and support points (they follow the next pose or list change); the drawn objects follow at once.
- The pack's own typo `stacksSymmetry` (4 subtypes) is not a B9 field and is ignored, as in the original **[P]**.

