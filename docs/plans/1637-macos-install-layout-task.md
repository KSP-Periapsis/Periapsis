# Task 1637: macOS install layout

- [x] `InstallLayout` helper (data folder order: `KSP_x64_Data`, `KSP_Data`, `KSP.app/Contents/Resources/Data`; never the launcher's).
- [x] `InstallValidator`: `GameData` + `Physics.cfg` + resolved data folder.
- [x] Route every production reader of the data folder (data, sim, Godot head) and the test install discovery through it.
- [x] Unit tests over fake install trees in `TestTemp.Root` (Windows, macOS, missing data folder, launcher-only bundle).
- [x] Delete the known-bugs entry; README "macOS players" and the release-notes bullet updated.
- [x] Quick tier and targeted tests green; 0 build warnings.
