# 314-background-render.md — background harness windows render like foreground ones

**Status:** DONE (2026-10-16).

## Goal

Plan 311's background mode (no focus + minimised) must not change what is rendered. Plan 313 found a minimised window draws no sun shadows and ignores resizes (`shadows` passed only because `DisplayApplier` restores the window at start). Keep focus samples at 0 and make shadows, resizes and screenshots equal a `-foreground` run.

## Options measured (Windows 11, Vulkan, foreground window sampled every 0.2 s for the whole run)

| Option | Focus samples (of ~20-50) | Shadows / launch / pad-idle PNGs vs `-foreground` | Window state |
|---|---|---|---|
| `-foreground` | 17 of 20 (all but start-up) | reference | on top, active |
| (311) minimise | 2 (the engine opens the window before C# runs) | identical | `DisplayApplier` restores it in the first frame; a window left minimised is the plan 313 failure |
| (a1) bottom with `HWND_BOTTOM` only | 62 of 67 (the engine opens the window active; z-order alone does not deactivate it) | identical | restored, behind everything, but still the active window |
| (a2) bottom, after Godot's Minimized then Windowed | 7 of 72 | identical | `IsWindowVisible` false (Godot leaves the window hidden), rejected |
| **(a3) `ShowWindow(SW_MINIMIZE)` if active, `SW_SHOWNOACTIVATE`, `SetWindowPos(HWND_BOTTOM, NOACTIVATE)`** | **2 (start-up only)** | **identical** (max channel diff 0 on all 11 PNGs) | restored, visible, never minimised, last above the desktop |
| (b) SubViewport | not needed | | |

Shadow ratios (shadowed/lit, 2/10/50/200 m at 600 m and 100 m distance) are the same in all runs. `settings`: passes in every mode; its screenshots differ from `-foreground` by the same few hundred pixels (text timing) that two `-foreground` runs differ by. A resize (`WindowSetSize` 1000x600 while in `bottom` mode) reaches the window and the viewport (both 1000x600); a minimised window is not resized. Z-order seen from `EnumWindows`: in `bottom` the window is under every other visible window (Claude, Explorer, Discord, Settings: 7 above it) from the first frame of C# on; the only above-samples were the start-up ones.

## Change

`godot/Scripts/BackgroundWindow.cs`: new default mode `bottom` on Windows (`minimize` elsewhere, `offscreen` and `nofocus` kept for comparison, all via `PERIAPSIS_BG_MODE`). `Apply` sets `NoFocus` and calls `SendToBottom(release: true)` (P/Invoke into `user32`, guarded by `OperatingSystem.IsWindows()`, so Linux and macOS build and fall back to no-focus plus minimise, ADR-015). `Keep` (one line in `BootFlow._Ready`) adds a 0.5 s timer that re-applies only the z-order, never activation, in case the engine raises the window. `-foreground` and the owner's normal launch are untouched.
