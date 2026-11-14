# Plan 1668: the transfer window's Stop button has a width, and the lit In/Out stops its transfer

**Branch:** `1668-transfer-stop-button`. Owner-reported gameplay bug, fix pre-approved: no approval stop.

## Problem

Owner (playing main): during a fuel transfer, clicking the lit In button again did not stop the flow, and there seemed to be no way to stop it; the Stop button was found later, "probably 5px wide".

## Diagnosis

`ResourceTransferWindow.RefreshActive` built the running row's Stop with `UiKit.ActionButton` and `SizeFlags.ShrinkEnd`. `ActionButton` sets `ClipText = true` and `TextOverrunBehavior = TrimEllipsis`, which let Godot take the button's minimum width to zero; with `ShrinkEnd` (no expand) the button got that minimum, so it was a few pixels wide beside the expanding label. Same cause as plan 1597's 6 px Subassembly stub. The Out/In buttons were plain buttons: no lit state, and a second press started the same transfer again.

Other `ActionButton` + `ShrinkEnd` uses (PathPicker, StartMenu x2, TrackingStationView x4, EditorActionGroupsPanel, EditorStagingColumn x2, KalWindow x2, SettingsGeneralPage, SettingsGraphicsPage, SettingsWindow, UpdateChannelPicker) all set an explicit `CustomMinimumSize` width, so none collapses; left unchanged.

## Change

- `UiKit.CompactActionButton` / `UiKit.FitToText`: an action button as wide as its text, no clipping or trimming, at the row's end, at least twice the button height wide.
- Stop uses it.
- Out and In are toggle buttons; `LightRunning` lights (pressed state, no signal) the button of the running transfer of the shown resource each refresh. `Start` with the pair already running stops it instead (original game behaviour).
- `-harness transfer`: Stop's width at least `2 x ActionButtonHeight` and at least its text; the running Out lit; Out pressed again stops it; In starts the reverse transfer lit; Stop ends it.

## Outcome

`-harness transfer` (Kerbal X, 1600x900): 17 of 17 steps pass; Stop 56 px wide (text 33 px; was a few pixels: the first run with only the clip fix gave 39 px), `transfer-resources-running.png` shows the lit Out and the Stop button. Godot build 0 warnings; quick tier Data 1342 passed, Sim 6089 passed (1 skipped).
