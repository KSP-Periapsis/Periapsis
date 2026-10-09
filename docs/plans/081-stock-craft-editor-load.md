# 081-stock-craft-editor-load.md — Stock craft open in the editor and fly with every engine

**Status:** DONE (2026-10-09). 43 of 59 stock craft open in the editor (the other 16 need parts the install lacks), and deprecated engines fly. Deferred: old parts' `scale = 0.1` nodes when edited after load (known-bugs).
**Branch:** `081-stock-craft-editor-load`
**Fixes:** known-bugs "Most stock VAB craft do not load into the editor" and "A large liquid engine is not found in
the part catalogue". Also makes stock `Kerbal X`'s core engine produce thrust (found in the plan 080 review).

## Goal

Every stock craft whose parts are in the install opens in the assembly building, and flies with every engine it
was built with. A craft that names parts the install does not have says so, as it does today.

## Problem

Baseline, measured with the new corpus test `StockCraftEditorLoadTests` (this branch): **12 of 59** stock craft
(`Ships/VAB` 27 + `Ships/SPH` 32) load into the editor draft. Two causes, plus a third the census exposed.

**1. Parents never resolve in stock files (17 craft).** `EditorAssemblyDraftCraftLoader.ResolveParent` matches the
other part in `attN`/`srfN` by raw string. Stock values carry a geometry tail after the id
(`bottom,fuelTank_4293980560_0|-0.9|0`); the loader keeps the whole tail, so the lookup fails ("unresolved parent
attachment"). `FindBackPointerNode` has the same problem. The flight path (`CraftAssembly.Build`) avoids both: it
takes parents from `link` (parent → child, exact ids, order-independent) and strips the tail with
`CraftAssembly.OtherInstanceId`. The editor loader also assumes file order puts parents first, which `link` makes
unnecessary.

**2. Old part names are not in the catalogue (26 craft).** `PartCatalogue.FromDirectory` skips everything under
`zDeprecated`. Stock craft still name those parts. Census of every missing name (this branch, throwaway test):

| Missing name | Uses | Where it is defined |
|---|---|---|
| `RCSBlock` | 48 | `Squad/zDeprecated/Parts/Utility/rcsBlockRV-105_v1` |
| `engineLargeSkipper`, `liquidEngine1-2`, `microEngine`, `radialEngineMini` | 2 each | `zDeprecated/Parts/Engine/…_v1` |
| `fuelTank1-2`, `fuelTank3-2`, `toroidalFuelTank`, `stackDecouplerMini`, `rocketNoseCone`, `probeCoreOcto` | 1–2 each | `zDeprecated/…` |
| 74 `M2X_*`, `M3X_*` names and `mk3_OMSystem` | — | **not in the install** (`GameData` holds `Squad`, `SquadExpansion` only) |

So every missing name that exists at all exists only under `zDeprecated`. The same exclusion hits flight. Flight
builds its catalogue the same way, so `Kerbal X`'s core `liquidEngine1-2` has no definition and gives no thrust
(TWR 0.72 at launch, plan 080 review), and `GDLV3`'s `engineLargeSkipper` likewise.

**3. Craft that need parts the install lacks (16 craft, the M2X/M3X set).** These cannot load and must keep failing
with "Missing part". They are the denominator's exclusions, not bugs.

## Solution

**A. Deprecated parts resolve but are not listed.** `PartCatalogue.FromDirectory` reads the `zDeprecated` trees
**after** everything else, so a current part always wins a shared name (the reason the exclusion was added). It
records which definitions came from there. `Parts` / `ByName` / `TryGet` include them (flight and craft loading need
them), and a new `ListedParts` leaves them out. The editor part picker (`PartCatalogueUI`) lists `ListedParts`. The
class doc keeps the duplicate-row story and adds this. `PartCatalogue`'s constructor stays as is for callers that
build a catalogue by hand. Deprecated parts appear only through loading a craft.

**B. The editor loader resolves parents the way flight does.**
- Parent of each part from `link` (any part listing it as a child). When a file has no `link` lines at all, fall
  back to today's `attN`/`srfN` reading. Every id goes through `CraftAssembly.OtherInstanceId`.
- Attach parts in parent-first order (breadth-first from the root over the parent map), not file order.
- Node keys from the attach links, as `CraftAssembly.ReadAttachLinks` reads them. The parent's node is its entry
  pointing at the child; the child's node is its entry pointing at the parent. `node_attach` is used for surface.
  Inference by distance stays as the fallback.
- **Never throw.** If the chosen parent node is already occupied or not on the parent's definition (deprecated
  parts name nodes differently), attach through the surface path, with the synthesised node the loader already uses.
  The saved pose places the part either way. Collect a warning on the success result (a new optional list on
  `Success`, empty by default) instead of failing.
- `sym` values are matched through `OtherInstanceId` too.

**C. Harness.** `EditorLoadStockCensus()` loops every stock craft through `EditorLoadCraft`'s real path (the editor
scene's catalogue) and returns "N of M loaded", each failure's first problem, and the warning count. If no harness
call opens the editor scene yet, add `OpenEditor("VAB"|"SPH")` that loads `VesselEditorVAB` / `VesselEditorSPH`
the way the start menu does.

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `data/Parts/PartCatalogue.cs` | Modify | Deprecated trees read last, `ListedParts` |
| `tests/Periapsis.Data.Tests/PartCatalogueTests.cs` | Modify | Replace `FromDirectory_skips_zDeprecated_folder` with "resolvable, not listed, current wins" |
| `sim/Craft/EditorAssemblyDraftCraftLoader.cs` | Modify | `link` parents, parent-first order, suffix stripping, link node keys, no-throw fallback, warnings |
| `tests/Periapsis.Sim.Tests/EditorAssemblyDraftCraftLoaderTests.cs` | Modify | Stock-style suffixes, child-before-parent order, occupied-node fallback |
| `tests/Periapsis.Sim.Tests/StockCraftEditorLoadTests.cs` | Modify (new on branch) | Corpus acceptance; exclusions computed, not listed |
| `unity/Assets/Periapsis/Scripts/VesselEditor/PartCatalogueUI.cs` | Modify | Picker lists `ListedParts` |
| `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` | Modify | `EditorLoadStockCensus`, `OpenEditor` if missing |
| `docs/plans/known-bugs.md` | Modify | Close both entries |

## Implementation Order

1. Catalogue (A) and its tests.
2. Loader (B) and its unit tests; corpus test to target.
3. Picker + harness (C). `dotnet test`, `sync-plugins.ps1`, Unity compile.
4. Live acceptance (reviewer).

## Verification

| Check | Before | Target |
|---|---|---|
| `StockCraftEditorLoadTests` | 12 of 59 | Every craft loads with all parts, **except** craft whose only problems are "Missing part" for names defined nowhere in `GameData` (computed by the test from the install, expected 16) |
| Editor picker row count | n | unchanged (no deprecated rows) |
| Stock `Kerbal X` launch TWR | 0.72 | > 1, core engine in `DescribeEngineFeed` |
| `GDLV3` core `engineLargeSkipper` | no definition | `GetPartInfo` title + thrust |

Live (reviewer): `OpenEditor("VAB")`, `EditorLoadStockCensus()` matches the corpus test; load `Kerbal X` and frame
it (`EditorFrameCraft`, capture). Then launch from the editor and check thrust. Also load an SPH craft
(`Aeris 4A`, which uses `RCSBlock`).

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| A deprecated part shares a name with a current one and wins | High | Deprecated trees read last; test pins it |
| Deprecated parts' old nodes (`scale = 0.1`, known-bugs) snap badly when edited after load | Medium | Out of scope; poses come from the file, so the loaded craft is right. Known-bugs entry stays |
| Surface fallback hides a real attach error | Low | Warnings counted in the census; reviewer reads them |
| Flight craft gain parts that used to be absent (mass, drag, thrust change) | Medium | Intended: that is the craft as built. Kerbal X TWR checked |

## Future Enhancements

1. Map deprecated parts to their current replacements on load, opt-in.
2. Report a missing-part craft in the load dialog by listing the names.

## Outcome (2026-10-09)

The first delegated implementer was cut off by a network error. A second one finished from its working tree. Its
numbers were re-run by the reviewer.

| Check | Before | After |
|---|---|---|
| `StockCraftEditorLoadTests` (corpus) | 12 of 59 | **43 of 59**, 16 excluded (only parts defined nowhere in `GameData`), 0 failed |
| Live `EditorLoadStockCensus()` in the VAB | — | 43 of 59; the 16 failures are exactly the M2X/M3X set |
| Loader warnings | — | 44: 36 parts the file names no node for (34 of them Ariane 5's radial parts, 2 Dynawing SSMEs), 2 nodes not on the parent, 4 no `node_attach`, 2 reached against the link direction (Prospector Rover) |
| `Kerbal X` in the editor | load failed | 73 parts assembled, Total dV 5817 m/s (stage 7: 3264 m/s, TWR 2.21) |
| `Kerbal X` launch | TWR 0.72 (core engine missing) | 7 engines lit, core 1500 kN; init TWR 2.09; 870 m up after ~8 s |
| `GDLV3` core `engineLargeSkipper` | no definition | 650 kN once staged |

**Deviation:** `Prospector Rover`'s first part is not at the top of its `link` tree. The implementer added a fallback
that reaches such parts through any attach reference from a placed part, with a warning.

**Found and fixed in review (not in the plan):**
- **Editor dV read 0 on every stage for a loaded stock craft.** `EditorStagingUI` auto-staged the file's
  unstaged parts. Kerbal X's heat shield (a decoupler the file leaves unstaged) got a new first stage that cut the
  pod off the rocket. A draft swapped in by a load now counts all its parts as staged by the file. Its density map
  also loads lazily, since `Start` order is undefined.
- **Harness:** `EditorLoadCraft` finds stock craft by bare name, the new `EditorDescribeStages`, and
  `EditorBuildTestCraft` uses `TryGet` with the cfg name `mk1pod_v2`. It used to look the dotted name up in `ByName`
  and never built.

**Unity compile:** checked twice. Once offline against the real Unity DLLs (the MCP was down for part of the
review), and once in the Editor after it was restarted. **Tests:** Data 692/692, Sim 1600/1600.
