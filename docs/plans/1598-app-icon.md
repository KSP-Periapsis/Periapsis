# Plan 1598: Periapsis app icon

**Branch:** `1598-app-icon`. **Task doc:** `1598-app-icon-task.md`. Owner request 2026-11-09: replace the Godot icon with our own.

## Design
`godot/AppIcon/periapsis.svg` (hand-written, licence header as XML comments): a tilted elliptical orbit round a small planet at the focus, a bright marker at periapsis, on a dark rounded square (reads on light and dark taskbars). Flat shapes only; checked at 16, 32 and 256 px (the orbit ring and the two dots stay distinct at 32; at 16 it is a ring with a planet).

## Pipeline
`tools/app-icon/make-icons.gd` (run by `make-icons.ps1` / `make-icons.sh`, ADR-015, with `GODOT_BIN`) rasterises the SVG with Godot's own loader and writes `periapsis.png` (256) and `periapsis.ico` (PNG entries 16, 24, 32, 48, 64, 128, 256); an optional preview folder gets every size. Generated files are committed.

## Wiring
- `project.godot`: `config/icon` (window, taskbar and Linux), `config/windows_native_icon`, and `boot_splash` (image + dark background; it had none, so the default Godot logo showed).
- `export_presets.cfg`: Windows `application/icon` and `console_wrapper_icon` = the `.ico` with `modify_resources=true`; macOS `application/icon` = the PNG (the exporter builds the `.icns` itself, so no `.icns` is committed). Linux takes `config/icon`.

## Not verified
No exported build was made: the `.exe` icon (needs the Windows resource patch to work in the 4.7 exporter without rcedit), the macOS bundle and the Linux desktop icon are untested. Harness `-harness version` boots with the new project settings.
