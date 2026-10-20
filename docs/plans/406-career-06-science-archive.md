# 406-career-06-science-archive.md - Science points, diminishing returns and the R&D archive (career step 06)

**Status:** DONE (2026-10-20). Godot head (Unity frozen, ADR-017); rules in `sim/`. **Branch:** `406-career-06`. Implements [`career/06-science-archive.md`](career/06-science-archive.md); the roadmap is [`career/README.md`](career/README.md). Builds on plan 405 (`IScienceLedger` and the events), 404 ([`docs/33`](../33-science-data.md)) and the hub's research building (plan 252). Career step 01 (game modes, `CareerState`, plan 402) is built in parallel and had not landed when this was written: this step touches none of its files and meets it through two small seams, `ScienceModeGate` (science enabled for this mode) and `IScienceBalance` (where the points live).

## Goal

Transmitting or recovering a result banks science points. A subject has a cap and a remaining value; repeating the same subject earns less each time until nothing is left, and a transmission (a fraction of the value) leaves the rest to recover. Science and career games keep a balance; sandbox earns and shows nothing. The research building opens an archive of every subject met with what was collected and what remains. The flight shows the balance, and the science dialog values a result by what the ledger would bank now. All of it saves and loads, and a revert puts the launch-time balance back.

## Problem

- Plan 405's ledger is a stub: it logs events and totals a face-value estimate with no cap and no progress.
- No state outlives a flight except what the vessels hold; there is no per-game science file and no node in the save.
- The research building is a "not implemented" notice.

## Solution

**The rule** (`ScienceLedger.Yield`, `[P]`, the step doc's own wording, rows in `ScienceTuning.Sources`; `docs/33` section 14). Subject cap `C = scienceCap x multiplier`. A datum of `m` Mits yields `multiplier x m / dataScale` (a full result `baseValue x multiplier`), times the way home (the body's recovery slot when recovered; `xmitDataScalar` plus a lab's boost, to at most 1, when transmitted), times `1 - earned / C`, never more than `C - earned`. `earned` grows by what was banked; the difficulty's reward multiplier scales the points and not `earned`. Lab-stored science is banked whole on recovery. Every input is read from the install; only the combination is the step doc's. **Finding from the data:** six experiments (the crew and EVA reports, the thermometer, barometer, magnetometer, EVA science) have `baseValue == scienceCap`, so one full result fills the subject and the repeats earn nothing; the goo (10 of 13), the surface sample (30 of 40) and the seismic scan (20 of 22) are the ones that diminish smoothly.

**Shared code** (`sim/Science/ScienceArchive.cs`, `ScienceEvent.Factor`, `sim/Presentation/ScienceArchiveModel.cs`).
- `ScienceLedger : IScienceLedger`: balance, `ScienceSubjectRecord`s (id, experiment, body, situation, biome, earned), `Enabled`, `RewardMultiplier`, a `Resolver` that the session wires to the experiment catalogue and body table, `Gained` and `Changed` events, `Preview` (what a datum would bank now), `MarkLaunch` / `RestoreLaunch`, and a config-node codec. It keeps the 405 stub as `Log` so existing readers of `StubLedger` are unchanged.
- `ScienceModeGate.Enabled(mode)`: science and career, not sandbox. `IScienceBalance`: a one-member interface the ledger can keep its balance behind (step 01's `CareerState.Science` fits it without the ledger knowing `CareerState`).
- Session: `ScienceLedger` defaults to the real one (events carry the transmit factor), `ScienceEnabled`, `ScienceBalance`, a "Science gained: +x" message per banking, the dialog's value line from the ledger (sandbox says so), `BuildScienceArchive(filter)`.
- Save: `PERIAPSIS_SCIENCE_LEDGER` at file scope in a save point (`World.ScienceArchive`, kept current by the session; `FlightResume` loads it) and in the game's `science.cfg`. `RecordLaunch` marks the launch; `RestoreLaunchClock` restores it (so both reverts do).
- Hub: `FacilityAction.ScienceArchive` for the research building, `HubClickKind.OpenScienceArchive`.

**Godot.** `ScienceArchiveWindow` (movable kit window: balance and totals, body / situation / experiment filters, a "still has science left" toggle, rows grouped by body and situation with a bar, the amounts and the remaining, the result text as a tooltip); `HubView.OpenScienceArchive` (a sandbox game gets a notice instead); `ScienceStore` (`science.cfg`, loaded at flight start, written at every change, like `MessageStore`); a SCIENCE row in the flight's status panel (not in sandbox).

## Not done on purpose

Reward multiplier from the difficulty (step 01 supplies `RewardMultiplier`; 1 here); `CareerState` as the balance's home (the `IScienceBalance` seam is in place; see Outcome); contract rewards in science (step 09); spending (step 07); the lab's science transmitted (still recovered only); an archive of result texts per subject beyond the tooltip; a debug cheat to add science (the ledger's `Add` is the hook).

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Science/ScienceArchive.cs` | New | The ledger, records, gate, balance seam, codec |
| `sim/Science/ScienceLedger.cs`, `ScienceTuning.cs` | Modify | `ScienceEvent.Factor`; the tuning rows |
| `sim/Presentation/ScienceArchiveModel.cs` | New | The archive model and filters |
| `sim/Presentation/DemoFreePlaySession.ScienceRun.cs`, `.Rename.cs`, `.Revert.cs`, `FlightResume.cs`, `sim/World/World.cs` | Modify | Real ledger, gate, revert, save node |
| `data/Scene/FacilitySelection.cs`, `sim/Presentation/HubFacilityRules.cs` | Modify | The research building's action |
| `godot/Scripts/Ui/ScienceArchiveWindow.cs`, `ScienceStore.cs`, `FlightReadouts.cs`, `Hud.cs`, `Hub/*`, `Boot.cs` | New / modify | Window, file, HUD row, hub click |
| `godot/Scripts/ScienceCheck.cs`, `Hub/HubCheck.cs` | Modify | Harness |
| tests | New | `Science406Tests` |
| `docs/33`, `docs/00-project-plan.md`, `docs/plans/career/README.md`, `godot/README.md` | Modify | Decode, checklist, step marked done |

## Verification

Unit (`Science406Tests`): a hand table on a made-up experiment (5, 2.5, 1.25, 0.625 of a cap of 10), a transmit at 0.3 then a recovery (1.5 then 4.25), a recovery slot above 1 held to the cap, the reward multiplier, preview equals banking, sandbox earns nothing and still logs, the balance never negative, a discovered subject with 0 earned, lab science banked whole, the balance behind the small interface, the file round trip with the launch mark, damaged text, revert, the archive filters and order. Install-backed: the real crew report transmitted three times (cap once, nothing after), the real goo recovered four times against the formula from the file's numbers, a goo transmitted then the vessel recovered, the dialog's line before and after earning, sandbox, the save text carrying the node, a resume into a fresh session, a revert. Harness: `science -science-script archive` (1600x900 and 1280x720) and `hub` (the window in the real hub).

## Outcome

- **Built as planned.** The ledger, the gate, the balance seam, the archive model and window, the hub action, the HUD row, the dialog line, `science.cfg` and the save-point node, revert.
- **A data finding changed what "identical crew reports" shows.** The crew report has `baseValue == scienceCap` (5 and 5), so with the step doc's formula one full report fills its subject (1.5 science on the pad, 5 x the 0.3 multiplier) and repeats earn 0; the diminishing sequence needs an experiment with room under its cap, the goo (10 of 13) for one. Both are tested from the file's numbers (`Install_identical_crew_reports...`, `Install_the_same_goo_recovered...`). If an owner observation shows the original gives a crew report a smaller repeat instead of nothing, the one function to change is `ScienceLedger.Yield`.
- **Not touched: step 01's files.** At the time of writing 01 (plan 402) had not landed, so `CareerState.Science` was not used: the ledger keeps its balance (or keeps it behind `IScienceBalance`), `science.cfg` holds it, and `ScienceModeGate` is the mode check. When 01 lands, wire `GameModeRules.HasScience` into the gate, give the ledger `UseBalance(careerState)` and the difficulty's science reward to `RewardMultiplier`, and fold `science.cfg` into `career.json` (the save-point node stays).
- **Save-point node and the file both.** The node makes a quickload or a resume put the points back with the vessel; the file is what the hub reads before any flight. A resume overwrites the ledger from the save, and the file follows at once.
- **Harness.** `science -science-script archive` passes at 1600x900 and 1280x720 (balance 2.4: 0.9 transmitted goo plus 1.5 recovered report; the archive lists both subjects, the experiment filter leaves one); the pad and eva scripts pass at 1280x720 in sandbox with balance 0; `hub` passes with the research window in the real hub.
- **Full run:** `dotnet test Periapsis.sln` prints two `Passed!` lines: Data 1327, Sim 3635 (with `PERIAPSIS_KSP_INSTALL` set; install-backed tests ran).
- **Tests:** `Science406Tests` (22: the hand tables, the formula's edges, sandbox, the seam, the file round trip and damaged text, revert, the archive filters, and the install-backed flights).
- **Owner observations still needed:** `docs/33` section 13 (the points curve and the subject cap; whether a revert restores earned science).
