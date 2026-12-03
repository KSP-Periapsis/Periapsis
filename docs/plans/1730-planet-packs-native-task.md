# Plan 1730 task: planet packs and visual overlays through the native host

1. Restore the deleted readers (`git show 48752cdd^:mods/Kopernicus/Sim/*`, `mods/EVE/Sim/*`) into `modhost/Bodies/`, namespace `Periapsis.ModHost.Native.Bodies`, in their own engine-free project (`Periapsis.ModHost.Native.Bodies.csproj`, references `data/`). Done.
2. Add the generic registration seam to the core: `BodySystemSources.Register` and `BodyOverlays.Register` (`data/Scene/`); `Installed` = discovered + registered. Done.
3. Add `modhost/Runtime/NativeBodySources.cs` (`InstallIfEnabled` gated by `NativeModules.Enabled`, `Install` idempotent) and call it from `NativeModuleProvider.InstallIfEnabled` and `godot/Scripts/Boot/BootFlow.cs` before the menu preload. Done.
4. Exclude `Bodies\**` from the plugin host project (`modhost/Periapsis.ModHost.csproj`), which otherwise compiled the readers and failed (found by the solution build). Done.
5. Restore `PlanetPackTests` and `EveOverlayTests` into `modhost/Tests/` with the namespace and corpus helpers changed (`StockInstall.Root` reads `PERIAPSIS_KSP_INSTALL`; the mod corpus is `PERIAPSIS_MOD_CORPUS`); one fixture uses a local `DataConfigNode` alias (the game stub's global `ConfigNode`). Run with both variables set: 22 passed, 0 skipped. Done.
6. Compatibility notes: `Kopernicus` and `OPM` rows move from "Not loaded" to "Works with gaps" on the native layer (`sim/Docs/ModCompatibilityNotes.cs`). Done. `docs/43` is not regenerated (needs a mod copy, as in plan 1728).
7. Build `Periapsis.sln` and `godot/Periapsis.Godot.csproj` with `--no-incremental`: 0 warnings, 0 errors. Done.
8. Quick tier `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: see the Outcome numbers. Targeted: the 22 tests above.
9. Harness: `-harness bodylook -look-body Neidon` with `PERIAPSIS_MODHOST_NATIVE=1` against a temporary install copy (modded GameData + the reference `KSP_x64_Data`, `C:\tmp\p1730-install`, deleted afterwards); `--max-fps 30`, `--audio-driver Dummy`, temp saves. Outcome below.
10. Squash-merge into `experimental-native-modssupport` from a fresh worktree of `origin/experimental-native-modssupport`; push that branch only; remove the worktree and `C:\tmp` copies.

## Harness

`-harness bodylook -look-body 19` with `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_QUALITY=0`, `--max-fps 30`, `--audio-driver Dummy`, temp saves, against a temporary install (the owner's modded GameData copied to `C:\tmp\p1730-install` with the reference `KSP_x64_Data`). Id 19 is Thatmo (a moon of the pack's Neidon, the log names it); the picture is `look-19-2m.png`, `look-19-1000m.png`, `look-19-20000m.png`, the luminance means 0.61 to 0.65. The point is lit 35 degrees from the sub-solar point (the scenario's rule), so the sun is not overhead. The run's log:

| Log line (native layer on) | Value |
|---|---|
| planet pack | 32 bodies from the system node, 15 new (Nissee, Thatmo, Neidon, Plock, Sarnus, Urlum, Karen, Hale, Ovok, Slate, Tekto, Polta, Priax, Tal, Wal) |
| surfaces | 15 bodies, 12 with terrain (11 height maps), 15 biome maps, 15 colour maps, 2 rings, no terrain modifier left out |
| procedural terrain | 5 of 5 map-less bodies, 33 ms |
| biome maps | 15 of 15 bound, 86 ms, managed memory +189 MB |
| visual mod clouds | 9 cloud layers on 5 bodies (Eve 5, Kerbin 1, Duna 1, Jool 1, Laythe 1); night lights on 1 (Kerbin) |
| overlay read | 10,975 ms cold, on a worker |

Not pictured: a cloud shell over Eve from orbit and the night side of Kerbin. The log shows them drawn (`body 'Eve': 5 cloud layers`), the pictures were not taken.

## Outcome

- Bodies: the restored readers add the pack's 15 bodies to the catalogue and draw them with terrain, biome and colour maps when the native layer is on. Default build: unchanged (no source registered).
- Overlays: EVE's 9 cloud layers and Kerbin's night lights are read and attached by the Godot head.
- Tests: `PlanetPackTests` and `EveOverlayTests` 22 passed with the corpus set, 0 skipped. Quick tier: `Periapsis.Data.Tests` 1301 passed, `Periapsis.Sim.Tests` 6132 passed and 1 skipped, `Periapsis.ModHost.Native.Tests` 65 passed, 0 failed.
- Warnings: `dotnet build Periapsis.sln --no-incremental` 0 warnings, 0 errors; `godot/Periapsis.Godot.csproj` 0 warnings, 0 errors.
- Cost: the overlay read takes 11 s cold on a worker (the EVE textures); the body read 86 ms of biome maps; nothing runs on the main thread.
