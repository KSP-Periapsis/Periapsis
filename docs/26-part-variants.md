# Part Variants Data -- `ModulePartVariants`, variant selection, what a craft saves

**Status:** draft 1 (2026-10-13, plan 209 M1). Census only: this states what the shipped configs and stock craft say.
Rules a simulation applies (which drag label a variant flies, how mass is added) are decided in plan 209 and are `[H]`/`[P]`
there until a reference reading agrees; they are not specified here.
**Derived from:** the bytes of the shipped part configs under `GameData/Squad/Parts` (**358** parts, none under a deprecated
folder), `PartDatabase.cfg` (drag-cube labels), and the **59** stock `.craft` files under `Ships/VAB` and `Ships/SPH`, read by
`tests/Periapsis.Data.Tests/PartVariantsCensus209Tests.cs` (corpus path found by `KspCorpus`, never hardcoded). Rerun:
`dotnet test tests/Periapsis.Data.Tests --filter PartVariantsCensus209Tests --logger "console;verbosity=detailed"`.
**Deliberately not consulted:** the game's own loader, assemblies and decompiled source. Everything below is config text and
counts. Module, key and node names are data literals a loader must byte-match and appear in backticks only.

## 1. Denominators

| Thing | Count |
|---|---|
| Parts loaded | 358 |
| Parts with `ModulePartVariants` | **78** of 358 (1 module each, 0 deprecated) |
| `VARIANT` nodes in those parts | **200** |
| Of the 78, parts with a `PartDatabase.cfg` entry | 77 (`rocketNoseCone_v3` has none) |
| Stock craft parsed | 59 of 59 |
| Variant-part instances in stock craft | **478**; 225 carry a `ModulePartVariants` block, 253 carry none |

## 2. The module `[C]`

Module-level keys (parts having it, of 78): `name` 78, `useMultipleDragCubes` 65, `baseVariant` 50, `baseThemeName` 33, `primaryColor` 33,
`secondaryColor` 30, `baseDisplayName` 29. The only child node kind is `VARIANT`.

Variants per part: **1 x20, 2 x24, 3 x24, 5 x5, 7 x5** (78 parts, 200 variants). The 20 single-variant parts (decouplers, separators, lights, some
tanks, claws) state one colour scheme.

`VARIANT` keys (variants having it, of 200): `name` 200, `displayName` 200, `primaryColor` 200, `secondaryColor` 160, `themeName` 122,
`sizeGroup` 51, `description` 41, `attachRules` 15, `mass` 10, `cost` 10, `useMultipleDragCubes` 2, `disabledAnimations` 1, `disabledEvents` 1.
Child nodes (variants having it): `TEXTURE` 150, `GAMEOBJECTS` 56, `EXTRA_INFO` 15, `NODES` 7.

### 2.1 The default variant `[C]`
`baseVariant` over the 78 parts: absent 28; equal to the first `VARIANT` 46; equal to a later `VARIANT` 2 (`RCSTank1-2` = `YellowAndWhite`,
`mk2LanderCabin_v2` = `Lander`); present but **naming no variant** 2 (`engineLargeSkipper_v2`: `Full` against variants `Shroud, TrussMount, Bare`;
`liquidEngine2-2_v2`: `TwoBell` against `DoubleBell, SingleBell`). So a rule "saved name, else `baseVariant`, else first `VARIANT`" needs a
further fallback for a `baseVariant` that names nothing (the first variant is the natural one) `[H]`.

## 3. Mass and cost `[C]`

Only **10 of 200** variants carry `mass`/`cost` (always both together), and all belong to two parts, the five-variant RCS blocks:

| Part | part `mass` / `cost` | variants `name:mass/cost` |
|---|---|---|
| `RCSBlock_v2` | 0.04 / 45 | `Angled:0/0 5Horn:0.01/7 4Horn:0/0 3Horn:-0.01/-8 2Horn:-0.02/-15` |
| `RCSblock_01_small` | 0.005 / 30 | `Angled:0/0 5Horn:0.00125/5 4Horn:0/0 3Horn:-0.00125/-5 2Horn:-0.0025/-10` |

Mass values: -0.02, -0.01, -0.0025, -0.00125, 0 (x4), 0.00125, 0.01. Cost values: -15, -10, -8, -5, 0 (x4), 5, 7. They are signed around 0 with the
default at 0 and are small against the part's own figures, so they read as a **delta added to the part**, not an absolute `[P]` (negative absolute mass
is impossible; the config does not say "delta"). The other 76 parts have no variant mass. Stock craft write `useVariantMass = True` in all 225
saved blocks (section 6), so that flag does not distinguish parts.

## 4. `GAMEOBJECTS`, `TEXTURE`, `NODES`, `EXTRA_INFO` `[C]`

**`GAMEOBJECTS`** (56 nodes, one per variant that has it): every entry is a plain `<childName> = true|false` pair (233 pairs: `true` 124, `false` 109);
no child nodes, no other values. Each variant of a part lists the same child names with its own true/false set. Example (`Rockomax32_BW`, three
variants): `Rockomax_32_White`, `Rockomax_32_Orange`, `Rockomax_32_ESA`, exactly one `true` per variant. Engine variants list cowl/mount/fairing children
(`liquidEngineMainsail_v2` `Bare`: `Truss = true`, `Engine = true`, `UpperCowl`/`LowerCowl`/`...Foil` `= false`, `fairing = false`, `fairingSmall = true`).
`mk2LanderCabin_v2` lists 12 children per variant. Whether each child name exists in the part's `.mu` hierarchy is not checked here `[H]`.

**`TEXTURE`** (150 nodes, one per variant that has it): keys (nodes having it) `mainTextureURL` 115, `_BumpMap` 66, `shader` 46, `backColor` 35,
`backTextureURL` 30, `materialName` 15, `_Shininess` 13, `_Color` 8, `_SpecColor` 8, `_Emissive` 6, `_AmbientMultiplier` 5, `_SpecMap` 5, `_SpecTint` 3,
`_Opacity` 2, `_RimFalloff` 2, `color` 2. Values are texture URLs (no extension), `#rrggbb` colours, numbers, and shader names (e.g. `KSP/Bumped Specular`).
Example (`fuelTank`, `BlackAndWhite`): `mainTextureURL = Squad/Parts/FuelTank/Size1_Tanks/125Tanks_BW`, `_BumpMap = .../125Tanks_N`,
`shader = KSP/Bumped Specular`. The flag parts use `backTextureURL`/`backColor` instead (a background texture, not the model texture).

**`NODES`** (7 nodes in 7 variants): keys `node_stack_bottom` 7 and `node_stack_top` 2; the value has the same text form as a part's own attach node
(`x, y, z, dx, dy, dz, size`), e.g. `engineLargeSkipper_v2` `Bare`: `node_stack_bottom = 0.0, -1.362, 0.0, 0.0, -1.0, 0.0, 2`. These replace the part's
attach node position for that variant (attach node moves), seen on the large engines with a bare variant.

**`EXTRA_INFO`** (15 nodes; the fairing parts): `BaseMaterialName`, `BaseNormalsName`, `BaseTextureName`, `FairingsNormalURL`, `FairingsTextureURL` (15 each),
`_SpecMap` 9, `FairingsSpecularURL` 3, `_AmbientMultiplier`/`_Opacity`/`_RimFalloff`/`_Shininess`/`shaderName` 6 each. Fairing-skin textures only.

`attachRules` (15 variants, the flag parts' panel variants) is `0,1,0,1,1`-style text; `sizeGroup` (51 variants) is a group name such as `GroupA`,
`GroupC`, `Can`, `Lander`, `structural`, `nonStructural`.

Share of switching versus recolouring: 56 of 200 variants (28%) switch child objects; 150 of 200 (75%) swap a texture; both occur together on some variants
(e.g. `Rockomax32_BW` `Orange`: `GAMEOBJECTS` and `TEXTURE`). 7 of 200 move attach nodes. Whether a variant has neither is not counted.

## 5. Drag-cube labels versus variant names `[C]`

Over the 77 parts with cubes: **0 have a cube label equal to a variant name**, and none even partially overlaps. The label sets fall in three groups:

| Cube label set | Parts | Notes |
|---|---|---|
| exactly one cube, `Default` | **57** | cannot distinguish variants; drag shared by all variants |
| numeric labels `0..n-1` | **14** | label count **equals** variant count in 14 of 14; 5 of the 14 also carry `Fairing`, `Clean` |
| other: `A`,`B` (2 parts); `Fairing`,`Clean` only (4 parts) | **6** | `GrapplingDevice`, `smallClaw` (1 variant); `liquidEngine_v2`, `liquidEngine2_v2`, `solidBooster_v2`, `solidBooster_sm_v2` (labels unrelated to their 3 / 3 / 2 / 2 variants) |

The 14 numeric-label parts (variants/cubes): `RCSBlock_v2` 5/5, `RCSblock_01_small` 5/5, `RCSLinearSmall` 2/2, `Rockomax32_BW` 3/3, `Rockomax64_BW` 2/2,
`Rockomax8BW` 2/2, `microEngine_v2` 2/2, `radialEngineMini_v2` 2/2, `roverBody_v2` 3/3, and with `Fairing`, `Clean` also: `engineLargeSkipper_v2` 3/5,
`liquidEngine3_v2` 3/5, `liquidEngineMainsail_v2` 3/5, `liquidEngineMini_v2` 3/5, `liquidEngine2-2_v2` 2/4.
The numeric labels appear to index the **variant order** in the part's `VARIANT` list (label `k` for the k-th variant) `[P]`: counts match in 14 of 14, but
the config states no name-to-label link, and it was not tested against a reference. Consequences for plan 209's draft rule "fly the label equal to the
variant name": it matches **0 of 77** parts, refuted `[C]`; an index-keyed rule would cover 14 of 78 parts `[P]`. Module key `useMultipleDragCubes`:
`false` 64, `true` 1 (`RCSLinearSmall`), absent 13; the per-variant key is `false` on both variants of `microEngine_v2`.

## 6. What stock craft save `[C]`

Of 478 variant-part instances in 59 craft, **225** have a `MODULE { name = ModulePartVariants }` block; the other 253 have none (they fly the default).
Keys in the 225 blocks: `name` 225, `isEnabled = True` 225, `useVariantMass = True` 225, `stagingEnabled = True` 225, **`selectedVariant`** 81, plus
empty `EVENTS`, `ACTIONS`, `UPGRADESAPPLIED` nodes. There is no `moduleVariantName` key in any craft (the plan's draft name is wrong). Raw block:

```
MODULE { name = ModulePartVariants  isEnabled = True  useVariantMass = True  stagingEnabled = True
         selectedVariant = White  EVENTS{} ACTIONS{} UPGRADESAPPLIED{} }
```

`selectedVariant` values over the 81: `BlackAndWhite` 30, `White` 26, `ESA` 6, `YellowAndWhite` 5, `TransparentBackground` 4, `TrussMount` 3, `Dark` 2,
`Lander` 2, `Gold` 1, `Orange` 1, `SingleBell` 1. Against the default (`baseVariant`, else first): 37 equal it, **44 are non-default, in 14 craft**:
`fuelTank=White` x9, `fuelTankSmallFlat=White` x5, `flagPartSize2=TransparentBackground` x4, `Rockomax32_BW=ESA` x3, `fuelLine=White` x3, `fuelTank_long=White` x3,
`liquidEngine3_v2=TrussMount` x3, `pointyNoseConeB=BlackAndWhite` x3, `solidBooster_v2=YellowAndWhite` x3, `MassiveBooster=ESA` x2, `noseCone=Dark` x2, and one each
`Rockomax16_BW=ESA`, `Rockomax64_BW=Orange`, `fairingSize2=Gold`, `liquidEngine2-2_v2=SingleBell`. The other 144 blocks save no `selectedVariant` (default).

Of the 44 non-default selections, 8 are on numeric-cube parts whose cubes differ by variant (`Rockomax32_BW` x3, `Rockomax64_BW` x1, `liquidEngine3_v2` x3,
`liquidEngine2-2_v2` x1); the other 36 are on single-`Default`-cube parts, so drag cannot change. No non-default selection is on a part with variant mass
(only the two RCS blocks have it), so no stock craft changes mass.

## 7. Existing readers of saved module fields (for a variant reader to follow)

`sim/Craft/CraftDeployStates.cs` (plans 074/075/193/208): iterates `craft.Parts`, then `craftPart.ChildNodes` with `Name == "MODULE"`, matches `GetValues("name")[0]`
against a module-name constant (e.g. `AnimationGroupData.ModuleName`) and reads a saved key (`isDeployed`, via a local `IsTrue(node, key)`).
`AnimateGenericDeploy.ReadAnimTime(craftPart)` reads `animTime` the same way. Parts are keyed by `craftPart.PartValue` (instance id), catalogue lookup by
`craftPart.GetPartName()`. Config-side module readers live under `data/Parts/` as `*Data.ReadPart(PartDefinition)` (e.g. `AnimationGroupData`). A variant reader
should be a `data/Parts/` config parser for `ModulePartVariants` plus a saved-key read of `selectedVariant` in that style.

## 8. Correction and additions, plan 380

**The default is not always the first `VARIANT` (section 2.1 corrected).** 29 parts state a `baseDisplayName` (and a `baseThemeName`) and no `baseVariant` that names a `VARIANT` (the fuel tanks, decouplers, separators, lights, claws, the Mk1 pod). For them the part as authored is a variant of its own, the *implicit base*, and it is the default: the fuel tank with no saved choice draws its own dark texture, not the first listed colour. Evidence: with each stock craft part bound to the variant it saved (the base when none), all 1,037 resolvable `attN` values agree with the config nodes (1,028 before, section 4 `NODES`), and the Terrier default (`Shroud`) moves its bottom node. A craft never saves the base (no `selectedVariant`); `[P]` for the base texture until a shipped-game reading agrees.

`NODES` positions are scaled by the part node factor like the part own nodes (Ariane 5 single-bell Poodle, saved bottom node -2.67668 at factor 1). `TEXTURE` without `materialName` swaps the main texture of the material that carries most vertices (`PartVariantSkin`); `_BumpMap` and `shader` are not drawn. RCS blocks: the model holds the nozzles of every variant; the active variant hides the rest (RV-105 9 nozzles, 4 in the default `Angled`, 5/4/3/2 for the horn variants).

## 9. Mount layouts: `ModuleDynamicNodes` (plan 753)

The engine plates and the rotors have a second selector beside `ModulePartVariants`: the **mount layout**. Derived from the bytes of the 13 configs that declare it (`SquadExpansion/MakingHistory/Parts/Coupling/EnginePlate_{1p5,2,3,4,5}.cfg`, `SquadExpansion/Serenity/Parts/Robotics/` `rotor_01/01s/02/02s/03/03s`, `RotorEngine_02/03`), the plate's `Assets/EnginePlate.mu` hierarchy, and the stock craft that use them (`Ships/VAB/Acapello.craft`, the Serenity SPH craft).

- **Shape `[C]`.** `MODULE { name = ModuleDynamicNodes  NODE_SET { DisplayText  MeshTransform = N<k>  NodePrefix = N<k>_  SetCount  Symmetry } ... }` and one config `NODE { name = N<k>_<i>  transform = N<k>_<i>  size = 1 }` per mount. The five plates list seven sets with counts 1, 2, 3, 4, 5, 7, 9 (Single, Double, Triple, Quad, the 4x1 set of a centre mount and four around it, 6x1, 8x1; config order is not by count, the 4x1 set precedes Quad on the first plate read); `Symmetry` is 0, 1, 2, 3 for the first four and 3, 5, 7 for the centre-mount sets (not count - 1 for those); `SetCount` equals the number of `NODE` blocks with the set's prefix in every one of the 13 parts and every set (`DynamicNodes753Tests`).
- **The model holds every layout `[C]`.** In the plate's model the mounts of all seven layouts are sibling objects of one root: `N1`..`N9` carry the mount meshes (one mesh each), `N<k>_<i>` carry none and only stand where a node is. A head that draws the model as it is shows every layout at once ("tons of points" on the bottom). The chosen set's `MeshTransform` object is drawn and the other sets' are not.
- **Node position `[C]`.** A node stands at its `transform` object's position (the chain of local positions below the model root, root transform not applied) times the `MODEL` block `scale` (1.5 for `EnginePlate3`) times `rescaleFactor`; it points along the object's forward axis, which is down (0, -1, 0) for all 155 plate mounts (5 plates x 31), at y = 0 (`Every_engine_plate_mount_points_down`). Checked against the Acapello craft's `attN` pairs for `EnginePlate3`: `N2_1` (0.9375, 0, 0), `N3_1` (0, 0, 0.9837), `N4_1` (0.7558, 0, -0.7558), `N5_2` (0.84, 0, -0.84), all within 2e-3 m.
- **The part's own nodes stay `[C]`.** `node_stack_top`/`node_stack_bottom` (and the variant's moved bottom node) are offered in every layout; the mounts are extra attach points. In a craft a part on a mount is saved as `attN = N2_1,<part>_...` (the key is the node's name; ours is `node_stack_N2_1`).
- **What a craft saves `[C]`.** `MODULE { name = ModuleDynamicNodes  setIndex = k  NodeSetIdx = k ... }`, both keys equal (index into the `NODE_SET` list; 20 of 20 saved blocks across the stock craft hold `0`, `2` or `3`, the same on both keys). A craft that has no block is in the first layout `[P]`.
- **Switching with parts on mounts: not in the data.** Whether the original detaches a part hanging on a mount the new layout lacks is not recorded in any file. Ours refuses the switch (names the mount) rather than leave a part hanging on nothing `[H]`; the symmetry the set implies (`Symmetry`) is read and not applied.
