# 552 - Crew window report button shows its science value

Owner report 2026-10-23: the Report button in the crew window lacks the "how much research" number.

Plan 494 gave the part window's science actions and the EVA buttons a badge (`ScienceRemainingBadge`); the crew detail's own Report button (plan 438's short label) was left with "Report"/"Review". Change: `DemoFreePlaySession.CrewReportButtonLabel` builds "Report · N" (same `CrewReportScienceRemaining`, so the same subject, situation, biome and recovered/transmitted reduction as the part window); "Review" for a held result. `CrewPanel` uses it; the tooltip keeps its detail line.

Owner decision (same day): science values are always positive, so the shared badge drops the plus sign everywhere (` · 1.5`, was ` · +1.5`). Career funds/reputation deltas keep their signs.

## Outcome

Label is "Report · 1.5" style on the crew window, part window and EVA buttons from the one formatter. Sim test `Install_the_crew_window_report_label_carries_the_science_value_plan_552`; the 494 tests updated for the unsigned text.
