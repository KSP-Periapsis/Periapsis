# 494-ui-flight-batch.md - stage insertion line, variant dropdown, science still to gain, EVA from a floating hatch-down capsule, Recover vessel first

**Status:** DONE (2026-10-22). Branch `494-ui-flight-batch`.
**Fixes:** the known-bugs entries "Editor staging: dragging a whole stage highlights a stage instead of showing an insertion line", "Editor part window: variant/colour buttons take too much room; use a dropdown", "Science buttons should show how much science is still to gain", "Going on EVA from a capsule whose hatch faces down in the water shoves the capsule up out of the water" and "Flight pause menu: put 'Recover vessel' at the top when recovery is possible" (all five deleted from `known-bugs.md`).

## Staging insertion line

`StagingDropZone.Insertion` (set by `EditorStagingColumn` on every stage card) says where a dragged whole stage lands against that card. A stage dropped on a card takes the card's number and the stages between shift (`EditorAssemblyDraft.MoveStage`), and the column lists the highest stage first, so a stage from a higher number lands below the card (line on its bottom edge), from a lower one above it (top edge), on itself nowhere (no line). `EditorStagingColumn.InsertionSide` is that rule. While a stage is over a card the zone draws a 3 px accent line in the gap on that edge and does not glow; a part chip still glows the stage it joins. The line goes on drag end or when the pointer leaves. Flight staging cannot reorder stages, so nothing changed there. Check: `editor-staging` asserts the side for the four payload kinds, the line on the card the stage is over, no line for a part chip, and the line gone after the pointer leaves. Shot: `editor-staging-insertion-line.png`.

## Variant dropdown

The part window's variant section is one `OptionButton` (`VariantChoice`, the plan 441 size-filter pattern) showing the current variant; choosing one runs the same `EditorActionVariantPrefix` action as the buttons did (symmetry copies and fairing shells follow as before). `PartWindow.ChooseVariant` and `SelectedVariantName` are for the harness; `editor-variants` selects variants through the dropdown. Shot: `editor-variants-tank-white.png`.

## Science still to gain

`DemoFreePlaySession.ExperimentScienceRemaining(vessel, part, module)` is what a full result of the subject here and now would bank at full value through the ledger (`ScienceLedger.Preview` with transmit factor 1): base value times the situation multiplier, the archive's earned amount and the cap counted, the reward multiplier applied. 0 when the vessel already holds a result of the subject. Null (no badge) for sandbox, another ledger, no situation, or an experiment that cannot run in this situation. `ScienceRemainingBadge` formats it as ` · +5` (one decimal when there is a fraction): a middle dot and a plus, never a bracket, so it cannot be read as the hotkey, which `UiKit.WithHotkey` appends in brackets. Where it shows: the part window's run button (`Crew Report · +1.5`), the crew window's EVA report, surface sample and EVA science buttons (read again each refresh, so a new situation or biome updates them), the crew report's portrait menu entry, and the tooltip of the details' Report button. Tests: `ScienceRemaining494Tests` (badge format, sandbox none, full value equals the ledger preview, less after the archive earned some, 0 once held). Check: the `science` archive script asserts the badge in a science game. Shot: `science-crew-report-window.png`.

## EVA from a floating capsule

Cause (measured, not the guessed spawn overlap): going outside makes the capsule a non-controlled vessel. A craft that floated was not held, so the bubble stepped it as a loose piece, it "touched down" on the sea plane and `LandDebris` put it down with its lowest point on the water, 0.97 m up for a pod lying hatch-down (the same for either hatch exit). `SwitchControlTo` now holds a craft that is floating (`_inWater` with displaced volume) at its floating point and attitude, like a landed one; it reads as splashed (a held vessel over deep water) and keeps its depth. Limit: while held it does not bob or right itself; it floats where it was left. Test: `EvaHatchDownWater494Tests` (a pod splashed, rolled hatch-down, EVA with and without the ladder start: the capsule's centre moves 0.000 m over the next 4 s; before the change it rose 0.975 m).

## Recover vessel first

`PauseMenu` builds Recover vessel before Resume, still greyed with the reason as its tooltip while recovery is refused. `pause` asserts it is the first entry, then Resume. Shot: `pause-recover.png`.
