# 311-godot-background-window.md — Godot harness windows run in the background

**Status:** DONE (2026-10-16).

## Goal

A Godot instance started by an agent must not steal focus from the owner's desktop.

## Change

`godot/Scripts/BackgroundWindow.cs`, called first in `BootFlow._Ready`. `-background` (implied by `-harness`, switched off by `-foreground`) sets `WindowFlags.NoFocus` and minimises the main window. `PERIAPSIS_BG_MODE=minimize|offscreen|nofocus` picks a mode for comparison. The owner's normal launch (no `-harness`, no `-background`) is untouched. No `project.godot` change: `display/window/size/no_focus` would apply to the owner's launch too, and measurement showed it is not needed.

## Measurements (Windows 11, Vulkan, `launch` 1800 frames, foreground window sampled every 0.2 s for 45 s)

| Mode | Periapsis had focus | Sim numbers | Screenshot vs foreground | Mean frame ms |
|---|---|---|---|---|
| foreground | 78 samples | reference | reference | 8.95 |
| nofocus + minimised | 0 | identical | max channel diff < 8 (exhaust noise) | 9.81 |
| nofocus only | 4 | identical | same | 11.99 |
| nofocus + off-screen position | 188 (focus stolen) | identical | same | 8.81 |

A minimised window still renders and screenshots are correct; `WindowSetPosition` after startup activates the window, so off-screen is not the default. `pad-idle` in background mode: PNG byte-identical to the foreground run. The engine opens its window before C# runs; one 0.2 s sample in 200 saw it in front, so a brief flash may remain; no `--position` override is needed.
