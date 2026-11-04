# 1474 - Install help on the mods page

Owner request (2026-11-04): the mods page can also give instructions on how to install mods.

## What the code does (the rule the text states)

- Mods are read from the **configured install's `GameData` folder** (`Path.Combine(installRoot, "GameData")`: `BootFlow.ModInfo`, `ConfigDatabase.ForInstall`). Periapsis has no folder of its own for them.
- A mod is a **top-level folder** there (`ModFolderReport.ScanMods`: every folder except `Squad` and `SquadExpansion`); it needs `.cfg` files (parts, patches), models and textures under it (`docs/42` section 2).
- **Patches are applied by Periapsis itself** (`PatchApplier`, `docs/40`); ModuleManager is not needed (its `.dll` only counts as "present" for a `:NEEDS` gate). Plugin `.dll` files are never run.
- The mod list is scanned and the config database built **once per process**, so a new mod needs a **restart** to show.
- A mod is **turned off** by unticking it (per game list, `mods.txt`) and restarting, or by deleting its folder.

## What changed

- `StartMenu.BuildModsHelp`: a folded "How to install a mod" section (`UiKit.CollapsibleSection`) under the Mods heading: three steps, a note on patches and plugins, a line on turning a mod off, then a read-only (selectable, copyable)
  `LineEdit` with the live GameData path and an "Open mods folder" button (`ExternalOpen`, stubbed in scripted runs). `ModMenuInfo` gained `GameDataPath`.
- While the section is open the list's height cap shrinks by its height (`ApplyModsSize`), so the page stays inside the window.
- Text: nine `#PERI_menu_mods_help_*` / `#PERI_menu_mods_open_folder*` keys in all seven languages.
- Harness `modlist` checks: folded at first, GameData path in a read-only field, five translated lines, the button exists and hands the path to `ExternalOpen` (nothing opened), page inside the window with the help open and folded (also with `-mod-filler 40`).
