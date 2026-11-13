# Plan 1637: accept the original game's macOS-edition install layout

**Fixes:** known-bugs "The macOS edition of the original game is not accepted as an install" (entry deleted).

**Problem.** Every reader joined `<install>/KSP_x64_Data` by hand. The macOS edition has no such folder: its player data
folder is `KSP.app/Contents/Resources/Data/` (owner's directory listing, 2026-11-13). The launcher bundle
`KSPLauncher.app` has a `Contents/Resources/Data` of its own, which is not the game's.

## Design

- One helper, `data/Content/InstallLayout.cs`. `ResolveDataDirectory(root)` tries, first existing wins:
  `KSP_x64_Data`, `KSP_Data` (the Linux player's other name, **[P]**, not seen on a real install by us),
  `KSP.app/Contents/Resources/Data`. The launcher bundle is never a candidate. `DataDirectoryOf`/`DataDirectory` fall back to
  `<root>/KSP_x64_Data` when nothing resolves, so a missing folder is reported by the reader as before.
  `InstallRootOfDataDirectory` maps a data folder back to its root (test install discovery).
- `InstallValidator.Validate`: an install is valid when it has `GameData`, `Physics.cfg` and a resolved data folder
  (new codes `MissingPhysicsConfig`, `MissingDataFolder`; `InstallValidationResult.DataDirectory`). The picker, boot routing and
  content-root resolver all use it.
- Call sites routed through the helper: `InstallAudioLoader`, `BodyElevationCatalog`, `FacilitySiteSource`, `GroundStationCatalogue`,
  `SurfaceObjectCatalogue`, `SurfaceObjectSource`, `BootstrapData`, `FlightSessionBootstrap`, and in the Godot head `BodyNodes`,
  `BootFlow` (5), `MenuScene`, `Boot` (3), `CrewFigureLibrary.DataDirectoryOf`, `VesselEditor`, `Boot.Hub`, `Hud`, `IvaView`,
  `MirrorParityCheck`, `IvaCheck`. Test discovery: `KspCorpus` (`Qualify`, root mapping, stock view) and `tests/Directory.Build.targets`.
  `SharedAssetBytes` and the texture catalogues take a data folder from their callers and needed no change.
  Install-tier test bodies that join `KSP_x64_Data` themselves are left: they run against the Windows reference install.

## Outcome

- `InstallLayoutTests` (8 tests): Windows, macOS (with the launcher bundle beside it), Linux name, Windows-over-macOS order,
  missing data folder, launcher-only bundle, missing `Physics.cfg`, root mapping. Fake-install fixtures in `ContentRootTests`,
  `BootRouting272Tests` and `HeadlessContentRootTests` now carry `Physics.cfg` and a data folder.
- Quick tier: Data 1,340 passed; Sim 6,074 passed, 1 skipped. Builds of `Periapsis.sln` and `godot/` with `--no-incremental`: 0 warnings.
- **[H]** That the macOS edition's `.assets`/`.resS` files have the same format and object layout as the Windows edition's is
  unverified: we have no Mac install. Only the folder layout is handled; README and release notes say so.
