# 519 - A revert asks first, and cancels the flight's career changes outright

**Branch:** `519-revert-confirm-and-log`. Owner reports 2026-10-22.

## Problem

1. Revert to launch or to the building (flight report and pause menu) acted at once. Owner decision: ask first, with a dialog naming what is lost, as the original does.
2. After crew died and the flight was reverted, the reputation log held the crew-loss line and a separate "Reverted" `+15` line. Owner decision: a revert cancels the flight's changes outright; neither the penalty nor a refund appears in the list of changes, or as a toast; the career reads as at launch.

## Change

- `sim/Career/ReputationAccount`: `MarkLaunch` also snapshots the reputation log and the newest message id (`CareerState.LaunchReputationLog`, `LaunchMessageId`, saved with the flight). `RestoreLaunch` puts the value and the log back silently (no `Revert` entry, no event). `ClearLaunchMark` drops the snapshots.
- `MessageLog.LastId`, `DeleteAfter(id)`; `DemoFreePlaySession.ContractsLaunchRestore` deletes the messages posted since the launch and empties the queued career toasts before restoring. Funds, science and contracts already restored from their marks and have no change list.
- `RevertRule.ConfirmTitle/ConfirmText` (what is lost), `Boot.Vessels.AskRevert` shows a `ConfirmDialog` (UiKit style) before all four revert entry points; Cancel changes nothing.
- Harness: `PauseCheck` and `VesselsCheck` press the confirm (and check Cancel once).

## Outcome

- New test `Plan519_a_revert_after_a_crew_death_leaves_no_log_line_message_or_toast_and_the_values_as_at_launch` (crew death, revert: reputation, funds, log, messages, toasts equal launch; twice from the same mark). Targeted sim tests: 158 passed. `godot` builds.
- `-harness pause` passed with the confirm and a Cancel step (screenshot `pause-revert-confirm.png`).
- Limitation: a revert to launch deletes every message posted since the launch (not only career ones): the flight is cancelled, so is its story.
