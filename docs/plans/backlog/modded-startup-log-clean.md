# Modded start-up log: no warnings or errors

**Goal (owner, 2026-12-03):** full mod support with no errors. A clean save with every mod of the standard modded list enabled,
loaded to the space centre and quit, should leave a log with no `WARNING`/`ERROR` lines our side can fix: each one is either a
host gap fixed in the native host (`modhost/`), a message of our own at the wrong level, or a line the original game prints
too (kept, and listed here as such).

## Baseline (owner's run, 2026-12-03, build 96bc90a, sandbox, all mods)

The batch of plans 2151 to 2161 removed the KSPBurst crash, the ShadowMan duplicate, `PQS.relativeTargetPosition` and the
TweakScale `StandardPartScaler` error (an older build's log had about 370 error and stack lines; this one has one exception).
What is left, roughly easiest first. Every item is a guess at the cause until checked:

| # | Line | Likely cause | Guess at size |
|---|---|---|---|
| 1 | `[Periapsis] site flatten registered for '<site>'` (6 lines) | Our own diagnostic printed as a warning | Trivial: log at info |
| 2 | `<dll>: not loaded: it needs <mod>, which is not installed` (Waterfall, TestFlightCore, KSPe.UI, BurstPQS, KerbalKonstructs, RemoteTech) and `<x>.zRetooled.dll: not loaded: an assembly named ... is already loaded` | Correct behaviour, reported as a warning; check what level the original's assembly loader uses for an unmet `KSPAssemblyDependency` and match it | Trivial |
| 3 | `KerbalChangelog.ChangelogSettings.Save` -> `UrlDir.UrlFile.SaveConfigs` -> `ConfigNode.Save("")`: "The value cannot be an empty string (path)" on quit | The host's `UrlFile` has no full path for a file loaded from the database (`modhost/Stubs/Assembly-CSharp/Loader.cs:357`); already in `known-bugs.md` | Small |
| 4 | `[FAR]: Could not find SaveUpgradePipeline` | Missing stand-in type the mod looks up by reflection | Small |
| 5 | `[KSPTextureLoader] Failed to initialize DebugUIManager, skipping debug menu registration` | Missing stand-in for the original's debug-menu manager | Small |
| 6 | `[KSPTextureLoader] TextureLoader was destroyed! This should never happen.` | The host destroys a `DontDestroyOnLoad` object, probably at shutdown or a scene change; check when | Small to medium |
| 7 | `[Kopernicus] No main menu object!` (2) | Kopernicus looks for the main-menu scene's object; the host has no main-menu scene. Decide whether to provide the object or accept the line | Small, needs a look |
| 8 | `[Restock] No files found matching url Squad/...` (about 20, stock textures and `Squad/zDeprecated/...` folders) | ReStock's blacklist asks the game database for stock files the host's `UrlDir` does not list (textures not in the database, or the deprecated folders skipped). In the original these exist, so the line does not appear | Medium: find which urls the host omits |
| 9 | `B9TankSettings: The tank type LiquidFuel/LFO/Xenon already exists` | Either B9PartSwitch's tank-type load runs twice in the host, or two mods define the same type (then the original prints it too); check against the patched config | Small, needs a look |
| 10 | `Patch skipped: FuelTanksPlus/.../FuelSwitch_FS.cfg ... ReferenceUnresolved #$../RESOURCE[Oxidizer]/maxAmount$` and 7 like it | Our patch engine does not resolve a `#$../NODE[name]/value$` reference from inside a nested node; check whether the tanks lose their fuel-switch setups | Medium: patch engine |

## Done means

The same run (clean save, standard modded list, `-mod-log` default) leaves no warning or error our side can fix; anything kept
is listed in this plan's Outcome with the reason (the original prints it too). One test or harness check per host fix.
