# 417-career-03-facilities.md - Facility levels, upgrades and the limits each level imposes (career step 03)

**Status:** IMPLEMENTED (2026-10-20), branch `417-career-03`; figures filled by plan 423 ([`423-facility-limit-values.md`](423-facility-limit-values.md)); where this text says no figure is recorded, plan 423 supersedes it. Shared `sim/` and `data/` plus the Godot head (Unity frozen, ADR-017). Step doc: [`career/03-facilities.md`](career/03-facilities.md); roadmap [`career/README.md`](career/README.md). Builds on plans 310 (the one global tier and the game folder), 402 (modes, difficulty, `CareerState`), 407 and 412 (tech tree, hub), 408 (Astronaut Complex), 415 (funds account), 252, 262, 275, 289 and 346 (facility models per level, the editor, the runway).

## Goal

In a career game each of the nine buildings has its own level (1 to 3), starts at 1, is drawn at that level in the hub and is upgraded for funds from a right click on it. The level decides what the game lets the player do: how many parts a craft may have, how heavy and how big it may be at the pad and at the runway, whether the map draws patched conics and places manoeuvre nodes, whether crew may go outside and plant flags, how many crew the complex holds, how dear a technology the research building lets be bought, and the hooks for contracts, strategies and the deep space network that later steps fill. Sandbox and science show every building at one level (the game's stored tier, the top by default) and limit nothing. The tier 1 and 2 runway launch, which stood off the strip, starts on the strip its level has.

## Sources (each number below carries one of these)

1. **The install `[C]`** (docs/17 section 5.4, found by reading the facility component's bytes in `sharedassets9.assets`, the component plans 262 and 346 already read the tier prefabs from).
   - Each of the nine buildings has exactly three levels, each with a price float and a tooltip text of stat tags. The price floats read from the install (level 1, 2, 3): Vehicle Assembly and Spaceplane Hangar 59,911 / 225,000 / 845,000; Launch Pad 8,865 / 50,000 / 282,000; Runway, Astronaut Complex and Mission Control 19,947 / 75,000 / 282,000; Tracking Station and Administration 39,964 / 150,000 / 563,000; Research and Development 120,356 / 451,000 / 1,690,000. They are read at run time, never baked in.
   - The tooltip tags name what each building's levels list, the same three levels over: assembly buildings `CraftParts`, `ActionGroups`; pad `CraftSizeHgtDiam`, `CraftMass`; runway `CraftSize`, `CraftMass`; tracking station `MapMode`, `DSNRange`, `UnownedObjects`, `ManeuverTool`; research `ScienceCost`, `EVASrfSample`, `FuelTransfer`; astronaut complex `CrewCount`, `EVA`, `EVAFlags`; mission control `ContractCount`, `FlightPlanning`; administration `StrategyCount`, `StrategyRange`. That is 25 stats, so 75 figures in all. The dictionary names each (`Max Parts Supported:`, `Max Vessel Weight:`, `Patched Conics visible in Map`, `Max DSN Power:`, `Kerbals can perform EVAs`, `Kerbals on EVA can place Flags`, `Max Active Contracts:`, `Max Active Strategies:`, `Research Science Limit:` and the rest), and holds the refusal texts of the original (`Not enough Funds to upgrade this facility`, `Facility is already fully upgraded`, the craft-limit conflicts, `Tracking Station Upgrade required for Flight Planning`).
   - Searches that found **no figure**: the facility component holds none (the bytes after each level's tooltip are a count, the constant 2 and prefab references; the count differs per building, 0 to 8, and is not decoded); the dictionary holds labels only; no cfg names a limit; a scan of every `.assets` file for the integer and float pairs a part-count or mass table would be found no table. So the numbers behind the stats are **not in the install**.
2. **Owner observations `[OBS]`, none recorded yet.** The 75 figures, the starting levels, and the questions below. `FacilityLimitsTable.Default` holds a row for each, with no value and the source `[none]`; a stat with no value is not limited. Nothing in this plan types a figure from memory.
3. **Project rules `[P]` and `[H]`**, each listed under "Owner observations" below.

## Findings

- The upgrade price of level `n` is the float stored with level `n` `[P]`: the level-1 float (8,865 for the pad and so on) is the building's base value (the original repairs and rebuilds from it) and is never charged; the level-2 and level-3 floats are the two upgrade prices, which rise at every building as upgrade prices do.
- The install names both a tracking-station stat `ManeuverTool` and a mission-control stat `FlightPlanning`, and the dictionary's two refusals are crossed with them (`Tracking Station Upgrade required for Flight Planning`, `Mission Control Upgrade required for Maneuver Tool`). The step doc and the owner's brief put manoeuvre nodes on the tracking station, so that is built; `FlightPlanning` is a hook with a flag and no consumer.
- The tag `EVASrfSample` is on the research building, the dictionary's refusal for off-world surface samples names the astronaut complex. The tag is built (research building); the owner observation says which.
- `ScienceCost` is labelled `Research Science Limit:`: a cap on what a technology may cost, built as such (`ScienceLimit`).
- The pad's marker moves with its level (y 24.84, 27.10, 29.70 m; x 447.31, 448.03, 447.36), and the site hangs off that marker, so a pad upgrade moves the whole site up by up to 4.9 m against the sim's pad position. The runway's two ends move too (End09 at x = -1153.1, -1184.6, -1303.0; End27 at 980.8, 1006.4, 1124.7), which is the tier 1 and 2 stand-off of known-bugs: the sim started a runway launch on the level-3 strip constants whatever the game's level.

## Solution

**Data (`data/Scene/FacilityCatalogue`).** `FacilityNode.Levels`: `FacilityLevelInfo(Cost, StatTags)` per level, read by `ReadLevels` from the component's aligned id string, the two counts and each level's float, three zeros and tooltip string, finding the next level by the same shape; null when the shape does not hold (a damaged component reads as "no levels", not as wrong prices). `StatKeys` lists the bracketed stat names.

**Rules (`sim/Career`).**
- `FacilityBuildings` (the nine roster names, 1 to 3, `LevelSourceOf`: the crawlerway and the flag pole follow the launch pad `[H]`), `FacilityLimitKeys` (the 20 limit keys, their labels and units), `FacilityLimits` (nullable record; `Lines(building)` words each stat, "not recorded" where it is not known), `FacilityLimitsTable` (the 75 rows, `Default` with no figures, `Parse(text, source)` for a figure file, `Current` for the running game), `FacilityPrices` (from the install).
- `FacilityLevels`: `Leveled` (career with a state), `LevelOf(building)` (career: `CareerState.FacilityLevels`; a game that has none reads the stored tier for every building, the migration; elsewhere the stored tier), `LimitsOf`, `NextLimitsOf`, `UpgradeCost`, `UpgradeRefusal`, `TryUpgrade` (funds `TrySpend` with the new reason `FundsReason.Facility`, immediate, saved), `SetLevel` (the cheat), `Changed`.
- `FacilityLimitRules`: `CraftLimitStats` (parts, launch mass with the tanks as filled, size where a head measured it) from a draft or a craft file; `Violations` and `LaunchRefusal` (parts against the editor's building; mass and size against the pad or the runway; every limit over is listed with the building and its level); `RefusesGrowth` (a placement is refused only when it makes the craft bigger than the limit, so a loaded craft over the limit can still be moved and shrunk); `PartLimitNote`.
- `CareerState.FacilityLevels` (`career.json` key `facilityLevels`); `ForNewGame` writes every building at level 1 in career.

**Session (`DemoFreePlaySession.Facilities.cs`).** `Facilities`; refusals `EvaFacilityRefusal`, `FlagFacilityRefusal`, `SurfaceSampleFacilityRefusal`, `ManeuverFacilityRefusal`, `PatchedConicsAllowed` and `PatchedConicsNote`, `ActionGroupsAllowed`, `EffectiveCrewCapacity` (the smaller of the level's and an explicit `CrewCapacity`), `TechOverResearchLimit`, `LaunchFacilityRefusal*`; hooks `ActiveContractLimit`, `ActiveStrategyLimit`, `DsnPower`; `UpgradeAllFacilities` (cheat). Gates in place: `GoEva`, `PlantFlag`, `TryAddManoeuvreNode` and `TryAddManoeuvreNodeAtUt`, `HireRefusal`, `ResearchNode` and the tech node detail (`ResearchResult.OverResearchLimit`). `OrbitLineQuery.NoPatchedConics` leaves out the patches after the current orbit and the planned ones.

**The runway at any level (the known-bugs fix).** `RunwaySiteMarkers` (the pad marker and the two end markers at the levels the buildings stand at, from `FacilitySiteSource.TryGetSpawnMarkerSiteOffset`), `RunwayStripRules.Resolve` (through `SpaceCentreSiteFrame.LocalToBodyFixed`, the drawn markers' own body-fixed places) and `SpawnOf` (the threshold raised by the spawn clearance, the nose along the strip levelled). `DemoFreePlaySession.RunwayMarkers` and `FlightStartRequest.RunwayMarkers`; `TrySpawnCraftAtSite` and the bootstrap use them when set. The head sets them only below level 3 on the pad or runway: at the top the measured strip (the constants) stays in use, so a level-3 game launches exactly as before.

**Godot.**
- `SpaceCentreNodes` is built from a level per roster node (`Func<string, int>`), and `Refresh(node)` frees one building and builds it again at its new level; `Reanchor(frame)` moves the site when the pad's marker moved; the collision world is never added to: `BeginCollisionRebuild` builds a fresh one, a node a frame, and swaps it in (`CollisionStale`, `CollisionRebuilt`; a change during the rebuild starts it again). `Boot.OnFacilityLevelChanged` ties them to `FacilityLevels.Changed`, holds a craft spawned on the pad until the new world is attached (the existing wait), reads the runway markers again and refreshes the open editors.
- Hub: every upgradable building is hovered and right-clicked in career (`FacilityPicker.ExtraTargets`, `RightClicked`); the hover line says "Level 2 of 3"; a right click opens `FacilityInfoPanel` (the level, what the level allows, what the next would, the install's price, an Upgrade button that is off and says why when the funds are short or the building is at the top; the words are `FacilityInfoModel`'s). Sandbox and science right-click shows the level and says nothing is limited.
- Editor: a limits line above the status line (the building and its level, the parts, mass and size against each recorded limit, red with the reasons when over); a placement past the part limit is a hard stop (`EditorPlacementController.GrowthGuard`: the draft is put back, the part dropped, the note says the limit and the level); Launch lists every limit the craft is over; custom action groups are refused below the level that allows them; the size is the box round the placed parts' meshes, clamp towers left out `[H]` (`EditorScene.CraftBounds`).
- Hub launch (craft picker) refuses over the parts and mass limits of a craft file (a file shows no size).
- Map: the caption names what the tracking station's level leaves out, the path menu's Add manoeuvre node is off with the reason, patched conics are not drawn.
- Debug window: "Upgrade all buildings" in a career game.
- `-facility-limits <file>` reads a figure file (`FacilityLimitsTable.Parse`) for a run; the harness uses its own fixture and writes it beside the report.

## Decisions

- **The limits live in one table with a source column and no figures yet.** A figure from an owner observation is a row (or a line in a figure file) citing the record; no code changes. Until then a career game has real levels, real prices, the drawn buildings and every mechanism, and nothing is limited: the limits line says "not recorded" for what is not known and never invents a number.
- **Sandbox and science keep plan 310's stored tier** (the original's top level by default) and no limit, upgrade or price; career alone has levels (`GameModeRules.HasFacilityLevels`). A career game made before this step has no stored levels and reads its stored tier for every building (3 unless the game said otherwise), so it looks as it did; its first upgrade writes the map.
- **Levels do not revert with a flight**, and a revert to launch launches what was launched before, with no new facility check.
- **A craft already over a limit is never locked out**: only a placement that grows it past the part limit is refused; a loaded file edits freely, and the launch check is where it is refused.
- **Buying is immediate** and the building is drawn at its new level at once (the one building, the pad's move re-anchors the site); the collision world follows in the background, and a craft launched in the meantime waits for it.
- **Facility damage** (the original's destroyed and repairable buildings; the difficulty option `indestructibleFacilities` is stored since plan 402) is not built. The levels are the part of the step that stands without it.

## Owner observations needed (all listed here and nowhere else)

Plan 423 (2026-10-20) filled `FacilityLimitsTable.Default` from the wiki as `[P]` and answered the old items 1 (figures, except DSN power and the unowned-object class), 3 (the prices: the install's floats are the Normal-difficulty prices, times the funds-penalties multiplier), 4 (nodes: mission control), 5 (surface samples: the research building) and 7 (the crawlerway follows the pad). What is left:

1. **Starting levels in career**: all nine at level 1 is `[H]`.
2. **EVA at level 1**: the wiki says unavailable; the original may allow EVA on the home body's surface or the pad at level 1. Level 1 refuses it everywhere until observed.
3. **DSN power and the unowned-object class** per tracking-station level (no figure in the wiki notes), and a reading of the in-game tooltips to turn any `[P]` row into `[OBS]`.
4. **What the craft limits count**: whether launch clamps count in the part count and the mass `[H]: they do`; whether the mass is the launch mass with the tanks as filled `[H]: it is`; how the size is measured (the box round the part meshes `[H]`, clamp towers left out) and the axes of "height and diameter" at the pad `[H]: height, and the larger horizontal extent`.
5. **The panel's layout** (hover and right click) is the owner's design here; the original's panel differs.
6. **What the undecoded per-level counts after each tooltip mean** (0 to 8 by building, the constant 2; the list is in docs/17 section 5.4).
7. **Structure biomes by level** (plan 423 follow-up): the biome system has no per-level availability.

## Not done on purpose

Facility damage, repair and rebuild; the size of a craft file picked in the hub (only the editor has the part models loaded, so the editor checks the size and the hub checks parts and mass); consumers for the hooks (contract and strategy counts, the deep space network, mission control's flight planning, tracked object class, resource transfer, science cost); Unity.

## File Changes Summary

| File | Change |
|---|---|
| `data/Scene/FacilityCatalogue.cs` | Modify: per-level price and tooltip tags |
| `sim/Career/FacilityLimits.cs`, `FacilityLimitsTable.cs`, `FacilityLevels.cs`, `FacilityLimitRules.cs` | New |
| `sim/Career/CareerState.cs`, `FundsAccount.cs`, `TechRules.cs` | Modify: levels map, funds reason, research limit result |
| `sim/Presentation/DemoFreePlaySession.Facilities.cs`, `FacilityInfoModel.cs`, `RunwayStripRules.cs` | New |
| `sim/Presentation/DemoFreePlaySession.cs`, `.Eva.cs`, `.CrewExperience.cs`, `.Tech.cs`, `.Site.cs`, `FlightSessionBootstrap.cs`, `OrbitLines.cs` | Modify: gates, runway strip, patched conics flag, densities |
| `godot/Scripts/SpaceCentreNodes.cs`, `Boot.cs`, `Hub/Boot.Hub.cs`, `Boot.Debug.cs` | Modify: levels per node, refresh, collision rebuild, facility events, launch helper, cheat |
| `godot/Scripts/Hub/FacilityPicker.cs`, `HubController.cs`, `HubView.cs` | Modify: right click, extra targets, level in the hover, info panel |
| `godot/Scripts/Ui/FacilityInfoPanel.cs`, `EditorTopBar.cs`, `DebugWindow.cs` | New / modify |
| `godot/Scripts/Editor/VesselEditor.cs`, `EditorPlacementController.cs`, `EditorPlacementController.Compound.cs`, `EditorScene.cs` | Modify: limits line, hard stop, launch refusal, action groups, craft bounds |
| `godot/Scripts/Map/MapView.cs`, `PathContextMenu.cs` | Modify: patched conics and node gates |
| `godot/Scripts/Boot/FacilitiesCheck.cs`, `BootFlow.cs` | New / modify: harness scenario `facilities` |
| tests | `Facilities417Tests` (Sim), `FacilityLevels417Tests` (Data) |
| `docs/17-ksc-facility-data.md`, `docs/plans/career/README.md`, `docs/plans/known-bugs.md`, `godot/README.md`, `docs/00-project-plan.md`, `docs/observations/QUEUE.md` | Modify |

## Verification

| Test | Expectation |
|---|---|
| Install levels | each of the 9 buildings has 3 levels with a rising price and the stat keys of the step doc, the same at every level; the connectors and the flag pole have none (corpus test, with the exact prices printed) |
| Limits table | 75 default rows and no figure; a figure text reads by building, level and key, reports bad lines, `unlimited` leaves a stat open |
| Levels by mode | sandbox and science: one level, no limit, no upgrade; a new career game: nine at 1; a career game with none stored reads the stored tier and writes its map on the first change; a missing building is level 1 |
| Upgrade | exactly the price goes through and one short takes nothing; level 3 is refused; no price and no account are refused with a reason; two upgrades reach the top; the funds change carries the new reason |
| Save | `career.json` round trip with the levels and the balance; a revert never moves a level |
| Limits | by level for each stat; a craft just inside and just outside each of parts, mass, height, width and length (pad and runway); every limit over is listed; unknown size is not asked; an upgrade lets a refused craft launch; growth is refused only past the limit |
| Gates | astronaut complex: EVA, flags (a crewed pod on the ground goes outside after the upgrade and plants a flag); tracking station: nodes (both entry points), patched conics, DSN hook; capacity against hiring; research limit; sandbox never gated |
| Panel | the info model per level and mode; hover line career only |
| Runway | the markers' strip at level 3 is the measured strip within 3 m and heading 90 degrees; each level's strip starts and ends at that level's markers (lengths 2,134, 2,191, 2,428 m); a launch from a level-1 session starts on the level-1 threshold exactly as the bootstrap path puts it |
| Map | without patched conics no patch line, marker or transfer line; the current orbit and planned node remain |
| Harness | `-harness facilities` at 1600x900 and 1280x720: every building at its own level in the hub (pictures at levels 1, 2, 3 and one building at 2), the right click, the panel with the funds short and with enough, the editor's limits line and refusals, the hard stop, the collision rebuilt, a runway launch at level 1 on the level-1 strip |

## Risk / Trade-offs

- The collision world is rebuilt a node a frame after an upgrade (extraction is the cost, tens to a few hundred milliseconds a node), so an upgrade done in the hub and then a launch from the pad can wait for it. The visual change is at once.
- Every limit is unrecorded, so a career game is not yet limited; the fixture used by the tests and the harness shows the enforcement and is labelled as the harness's own.
