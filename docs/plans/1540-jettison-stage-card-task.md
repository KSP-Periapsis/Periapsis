# Plan 1540 task doc

- [x] `-harness staging` on stock: `65255421^` and `origin/main` both pass (8 cards, 8 after the first press, 7 after the second); no regression from 1534.
- [x] `StageStack.BuildStageStack`: `JettisonCount`, a row for it, an icon group of `DecouplerRadial`; the released piece (`JettisonOnly`) and a part that has let go (`JettisonedObjects`) give none.
- [x] Test: `MultiJettisonTests.Install_a_staged_jettison_only_part_gets_a_decoupler_like_stage_card_until_it_has_gone` (with `PERIAPSIS_KSP_INSTALL` and `PERIAPSIS_MOD_CORPUS` set).
- [x] Harness on the modded copy (pod, reactor in stage 1, tank, engine in stage 2): passes, 2 cards, tile counts match.
- [x] Bar: `StageStackRow.DeltaVFraction`, merged in `BuildFlightHudSnapshot`; `StageStackView` draws it; `StagingCheck` fails when a shown bar differs from the row's Δv fraction and reports `barValue`, `deltaVFraction`, `fuelFraction`.
- [x] Test: `StageFuelBarSnapshotTests.Bar_tracks_the_stage_delta_v_and_does_not_read_empty_while_delta_v_is_left`.
- [x] 1534 plan doc: the "no card" gap closed.
