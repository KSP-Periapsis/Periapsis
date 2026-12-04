# Modded start-up log: no warnings or errors

**Goal (owner, 2026-12-03):** full mod support with no errors. A clean save with every mod of the standard modded list enabled,
loaded to the space centre and quit, should leave a log with no `WARNING`/`ERROR` lines our side can fix: each one is either a
host gap fixed in the native host (`modhost/`), a message of our own at the wrong level, or a line the original game prints
too (kept, and listed here as such).

Plans 2162 to 2164 worked through the owner's run of 2026-12-03 (build 96bc90a): our own lines at info level, FAR's
SaveUpgradePipeline, Kerbal Changelog's save, KSPTextureLoader's quit line, ReStock's doubled lines and the FuelTanksPlus patch
skips are gone (their Outcomes have the numbers).

## Kept on purpose (the original prints them too)

- `[Restock] No files found matching url ...` (11 lines): 7 old textures named by `Mk2Expansion/M2X.restockwhitelist` and 4
  `Squad/zDeprecated/...` folders named without the install's `_v1` suffix; none exist on disk (plan 2163).
- `B9TankSettings: The tank type LiquidFuel/LFO/Xenon already exists`: B9PartSwitch, Mk2Expansion and Near Future Construction
  define the same tank types (plan 2164).

## Open

| Line | Finding | Next |
|---|---|---|
| `[KSPTextureLoader] Failed to initialize DebugUIManager, skipping debug menu registration` | `DebugUIManager.Initialize` needs `DebugScreenSpawner.Instance` with the screens Debug, Database and Debugging and their children cloned as prefabs, then builds a window from `UIWindowArea`, TMP text and layout groups; an empty spawner still fails (plan 2162) | Owner: accept the line, or build the stock debug toolbar's hierarchy for a menu the host never draws |
| `[Kopernicus] No main menu object!` (2) | `MainMenuFixer` is a main-menu addon (`FindObjectOfType<MainMenu>` in `Awake` and `Start`); the host starts menu addons at load with no menu scene. A stand-in menu would run unseen menu scenery (plan 2162) | Owner (asked 2026-12-03): accept the line, or hold that addon back |
| `MuMech.GuiUtils.CopyCompactSkin()` NullReferenceException from `MechJebCore.OnGUI` (`LoadSkin`) | Seen in one of two space-centre runs on 2026-12-04 (61-mod list); a GUI skin member a stand-in leaves null | Find the null member |
| `[TweakScale] ERROR: Could not check the presense of TweakScale Companion ... No parameterless constructor defined` (`KSPe.Util.AddOnVersionChecker+Versioning`) | Every run, 2026-12-04; the host's activation of that type needs a constructor the original's runtime finds | Check how the original creates it |
| `Config block not loaded (not closed before end of file)` (4): `Firespitter/Parts/Command/FS_copterCockpit/part.cfg` line 1, `NearFutureLaunchVehicles/Localization/ja.cfg` line 748, `TweakScale/patches/020_ScaleExponents.cfg` line 748, `XenonHallThrusters/NFPropulsionXenonHETsWaterfall.cfg` line 171; and `Config block with no name skipped: TweakScale/patches/Squad/Science.cfg` line 60 | Our own config reader's warnings, 2026-12-04 | Check each file: a real unclosed brace (the original's reader would complain too: keep, list above) or a reader gap (fix) |
| Kopernicus exceptions seen with `-mod-log info`: `TextureInfo.isNormalMap` missing, `Material.SetMatrix` missing, "Unable to apply node" | Found by plan 2162's run, not in the owner's default-level log; not diagnosed | Missing stand-in members; check what each loader then skips |

## Done means

The same run (clean save, standard modded list, `-mod-log` default) leaves no warning or error our side can fix; anything kept
is listed above with the reason. One test or harness check per host fix.
