# Plan 650: distributable build (export presets, double-precision templates, build scripts)

**Branch:** `650-distributable-build`

## Problem

Owner, 2026-10-25: a runnable build of the Godot head a player starts without the editor. Nothing had been exported; the head needs the double-precision engine, so the export
template must come from the same source (stock templates are single-precision). The install folder is chosen in game (`PathPicker`, plan 272), so the build needs no install
argument and carries no install content.

## Design

- `godot/export_presets.cfg`: presets `Windows Desktop`, `Linux`, `macOS` (ADR-015). Release only; the .NET build is self-contained; no embedded pck; no symbols; `*.md` and the
  NuGet folders excluded.
- `godot/build-export-templates.ps1` / `.sh`: build `template_release` with `precision=double`, the .NET module and the same toolchain flags as `build-engine`, from the engine
  source tree it made, and copy the result to `<work dir>/export-templates/` (`windows_release_x86_64.exe`, `linux_release.x86_64`, `macos.zip` as a lipo-joined universal bundle).
- `godot/build-export.ps1` / `.sh`: refuse a `GODOT_BIN` that is not a `double` build, refuse an `OutDir` inside the repository or not empty, install the template under the
  editor's template folder `4.7.2.stable.mono.double` (the name the double build asks for; no stock template is overwritten; the debug slot gets the release file, the export only
  checks it exists), run `--headless --export-release`, then check: the C# build produced `Periapsis.Godot.dll` (the engine exits 0 when the project build fails), print its
  version (plan 641's calendar version, made from git by the export's own project build), delete the `.pdb` files (build paths), fail on install file types, and warn when any
  file holds the user name, machine name or repository path.
- `build-engine.ps1` / `.sh` set `PathMap` before building the assemblies, so `GodotSharp.dll` (shipped in the build) carries `/godot-src/...` instead of the building machine's
  folder in its debug directory.
- `BootFlow` logs `screen: install-folder picker` / `screen: start menu` when it shows them (the start check reads the log).

## Outcome (Windows, 2026-10-25)

- Template built with `build-export-templates.ps1` from the existing engine tree (14 min, 16 cores). Export with `build-export.ps1`: 158 MB (74.9 MB exe, 48 KB pck, the
  self-contained .NET runtime and the five head assemblies), version printed `2026.10.25.14 (ac771b3-dirty)` (dirty: the branch's own edits).
- Start check (`Periapsis.exe --audio-driver Dummy -- -saves <temp> -content-settings <temp> -game-settings <temp>`): with no settings the log reads the version line then
  `screen: install-folder picker`; with a content settings file naming the install, `screen: start menu` and the start-menu picture (`PERIAPSIS_MENU_SHOT`) shows the menu with the
  version label bottom left. Both exit 0 after `--quit-after`.
- No install file types in the build; no user name, machine name or repository path in any `.dll`, `.exe`, `.json`, `.cfg` or `.pck` (checked by the script; the first run found the
  user name in `GodotSharp.dll`'s debug directory, fixed by the `PathMap` above and a rebuilt `GodotSharp` package).
- Not exercised: Linux and macOS (templates, export, presets are written, not run: the machine is Windows; the macOS preset is unsigned and not notarised, and its template recipe
  and the file name `macos.zip` are from Godot's documentation); a flight from the exported build (only the picker and the menu); the Windows window icon and version resource
  (`application/modify_resources=false`, no rcedit).
- Gotcha found: under a long repository path the self-contained publish fails with MSB3030 "could not copy ... because it was not found" (Windows MAX_PATH in
  `godot/.nuget-packages`); the script warns above 90 characters. Use a short checkout path (a junction works; a `subst` drive root breaks plan 641's git call, `"W:\"`).
