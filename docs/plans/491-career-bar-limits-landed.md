# 491-career-bar-limits-landed.md - career bar cells keep their width, editor limits join the summary pill, launch site counts as landed

**Status:** DONE (2026-10-22). Branch `491-career-bar-limits-landed`.
**Fixes:** the known-bugs entries "Career bar numbers jump sideways while the green reward text shows", "Editor facility-limits line is redundant and cluttered" and "Being on the launch site doesn't satisfy 'Landed at Kerbin'" (all three deleted from `known-bugs.md`).

## Career bar

Each cell (`CareerBar.Cell`) reserves the width of its caption plus the widest change that can show beside it, or of its widest value (and the reputation arrow), measured with the theme font: funds `+9,999,999`/`9,999,999`, science `+9,999.9`/`99,999.9`, reputation `+999`/`9,999`. The gain text that shows for a few seconds and fades no longer widens a cell, so nothing moves. Check: `CareerUiCheck` records the left edge of the three values before and during a gain (`valueXBeforeGain`, `valueXDuringGain`: 1456/1563/1675 both times at 1920x1080) and fails if any moves by half a pixel. Shot: `career-ui-hub-gain-1920x1080.png`.

## Editor limits in the summary pill

The separate limits pill under the tool strip is gone (with the summary strip and `StripWidth`). The craft summary pill (top left, plan 485) has the limits as a second line: `Parts 9/30 · 9.2/18 t · H 4.8/20.0 m · W 4.0/21.2 m` (a runway adds `L`). A figure is amber within 10 % of its limit and red over it (`LimitTone`, `EditorLimitsView`, `VesselEditor.LimitsLine`). The pill's tooltip keeps the full wording with the buildings and levels and the "over:" reasons. Sandbox and science show no second line. `FacilitiesCheck` and `CareerUiCheck` read the compact text and the tooltip. Shot: `career-ui-editor-limits-1920x1080.png`.

## Launch site is landed

`ContractSituationOf` reports the pad or runway deck as `PreLaunch`. `GoalMet` already took `PreLaunch` for a landed goal; the part test (`TestPlaceMet`) and the vessel build (`BuildMet`) did not. Both now use `ContractEngine.SituationMeets(actual, asked)`: a landed requirement accepts `Landed` and `PreLaunch`, an "at the launch site" requirement takes only `PreLaunch`. Tests in `Contracts421Tests`: the truth table of `SituationMeets`, and a landed test met on the pad while a launch-site test is not met landed elsewhere (message "needs: at the launch site, now landed"). The tracker UI was not touched.
