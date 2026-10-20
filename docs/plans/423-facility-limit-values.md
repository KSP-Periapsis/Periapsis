# 423-facility-limit-values.md - The limit figures of every building level, from the wiki (career step 03 follow-up)

**Status:** IMPLEMENTED (2026-10-20), branch `423-facility-limits`. Shared `sim/` plus the Godot head (Unity frozen, ADR-017). Follows plan 417, which built every limit mechanism with no figures.

## Goal

`FacilityLimitsTable.Default` held 75 rows with no value, so a career game limited nothing. The owner opened the wiki's building pages and approved them as a secondary source. Every figure they give is entered, labelled `[P]` with the page URL as the row's source, and plan 417's open items that the pages answer are settled.

## Sources

`[P]` https://wiki.kerbalspaceprogram.com/wiki/Launch_Pad, `/Vehicle_Assembly_Building`, `/Spaceplane_Hangar`, `/Kerbal_Space_Center` (the overview table). A row cites the page it was read from. A reading of the in-game tooltip would turn a row into `[OBS]`.

## Figures (level 1 / 2 / 3, "unl" = no limit)

| Building | Stat | Figures |
|---|---|---|
| VAB, SPH | max parts | 30 / 255 / unl |
| VAB, SPH | assigning actions to the basic groups | no / yes / yes |
| VAB, SPH | custom groups 1 to 10 | no / no / yes |
| Launch pad | mass t / height m / width m | 18, 140, unl / 20, 36, unl / 21.2, 39.6, unl |
| Runway | mass t / length m / height m / width m | 18, 140, unl / 20, 36, unl / 15, 28, unl / 15, 28, unl (the wiki's "width/height" is one figure, used for both) |
| Tracking station | patched conics | no / yes / yes |
| Research | science limit (dearest node) | 100 / 500 / unl |
| Research | surface samples on foot; resource transfer | no / yes / yes |
| Astronaut complex | crew; EVA; flags | 5, 12, unl; no / yes / yes; no / yes / yes |
| Mission control | active contracts; flight planning (manoeuvre nodes) | 2, 7, unl; no / yes / yes |
| Administration | strategies; commitment % | 1, 3, 5; 25, 60, 100 |

Not given by the wiki, so left unrecorded (`[none]`, the stat limits nothing): DSN power, the unowned-object class (the wiki says level 3 tracks unknown objects; the hook has no consumer), and the tracking station's own manoeuvre-node stat.

## Decisions on plan 417's open items

- **Manoeuvre nodes** are gated by mission control's flight planning (level 2+), not the tracking station. `ManeuverFacilityRefusal` now reads `MissionControl.FlightPlanning`. The tracking station gates patched conics (2+); unknown-object tracking (3) stays a hook.
- **Surface samples and resource transfer** are the research building's, level 2+ (the tag's building, over the dictionary's crossed refusal).
- **EVA and flags** are the astronaut complex's, level 2+. The wiki says unavailable at level 1; the original may allow EVA on the home body's surface or the pad at level 1. The notes do not say, so level 1 refuses EVA everywhere and the question stays an owner observation.
- **Action groups** need two flags, so the stat is split: `actionGroups` (assigning actions to the basic groups, level 2) and the new `customActionGroups` (groups 1 to 10, level 3). The basic groups' default actions always work and are not gated. The editor refuses the Action Groups mode below level 2 and a click on a custom group below level 3, with the reason.
- **Sizes:** the runway's limits are length by width/height, the pad's are height by width. The crawlerway follows the launch pad (the wiki's overview confirms it).
- **Prices:** the install's floats stay the base: 225,000 / 845,000 for the vessel assembly building at levels 2 and 3, exactly the overview's Normal-difficulty figures. The VAB page's 337,500 / 1,267,500 are those times 1.5, a funds-penalties setting above Normal, so the pages do not disagree. The upgrade price shown and charged is the base times the difficulty's funds-penalties multiplier (`GameDifficulty.FundsLossMultiplier`, plan 402; `FacilityLevels.UpgradeBasePrice` and `UpgradeCost`). Normal is 1.0 (the stored presets for Easy, Moderate and Hard have no reading, so they stand at Normal's values until observed).
- **Structure biomes by level** (VAB and SPH hex areas, main buildings, south complex, tanks, round tank, memorial, water tower): the biome system names facilities by their roster node and has no per-level availability, so it cannot express them. Follow-up, not built.

## File changes

`sim/Career/FacilityLimitsTable.cs` (figures, `unlimited` in a text overrides the default), `FacilityLimits.cs` (`customActionGroups`), `FacilityLevels.cs` (price multiplier), `sim/Presentation/DemoFreePlaySession.Facilities.cs` (nodes by mission control, custom groups), `godot/Scripts/Boot.cs`, `Editor/VesselEditor.cs`, `Ui/EditorActionGroupsPanel.cs`, `Boot/FacilitiesCheck.cs`, tests `Facilities417Tests`, docs 17, QUEUE, plan 417, project plan.

## Verification

`Facilities417Tests`: the default table (27 stats x 3 levels, every figure `[P]` with a wiki source, unrecorded stats `[none]`, each figure by building and level), the price times the multiplier (225,000 at 1.0, 337,500 at 1.5, 1,267,500 for level 3 at 1.5), nodes by mission control, the other fixture tests unchanged in meaning. The harness `facilities` scenario keeps its own labelled figures: the wiki's limits sit far above the craft it loads, so the over-limit refusals need figures the craft exceeds.
