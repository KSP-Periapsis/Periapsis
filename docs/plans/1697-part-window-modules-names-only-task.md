# Task 1697: part window Modules group holds the name list only

- [x] `PartWindowModel`: plugin module field rows have no section; `ModulesSection` documented as the name list only.
- [x] `PartWindow.InfoLabelOf` for the harness.
- [x] Test: `ScanCoverageTests` (scanner RADAR row not in the group).
- [x] Harness `partwindow` modules steps: readout visible while folded, name list hidden while folded.
- [x] Quick tier (Data 1,346/1,346, Sim 6,119/6,120), godot build 0 warnings, harness `partwindow` 0 failures.
- [ ] Squash-merge to main from a fresh worktree on origin/main; push.
- [ ] Merge origin/main into `experimental-native-modssupport` (keep the mod branch's external readouts and sliders visible); build sim and godot; push.
