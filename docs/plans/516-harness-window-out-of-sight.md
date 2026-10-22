# Plan 516: harness windows out of the owner's sight

Owner report 2026-10-22: harness windows were still visible while the owner worked (plan 314's `bottom` mode keeps them restored on screen, under every other window, with a taskbar button).

## Decision

Minimising is out: plan 314 measured that a minimised window draws no sun shadows and ignores resizes. New Windows default `hidden` in `godot/Scripts/BackgroundWindow.cs`: `bottom` plus `SetWindowPos` (SWP_NOSIZE | SWP_NOACTIVATE) to -20000,-20000 and `WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE` (no taskbar button). Godot's own `WindowSetPosition` activates the window (plan 311), so the Win32 call is used. `Reapply` and the 0.25 s keeper put it back after any display change. macOS and Linux keep `minimize` (macOS clamps windows to the screen, Wayland ignores positions; ADR-015). `PERIAPSIS_BG_MODE=bottom` restores the old mode.

## Outcome

`-harness pad-idle`, low quality, 1280x720: `backgroundWindow` reports mode `hidden`, windowMode Windowed, visibleNow true, iconicNow false, toolWindowNow true, rect -20000,-20000, foregroundSamples 0 and topmostSamples 0 of 52. The PNG is a correct frame (HUD, pad, sky). Frame time mean 2.37 ms against 2.50 ms in `bottom` mode, max after warm-up 6.1 ms against 24.6 ms (noise): no throttling off-screen. Not measured on macOS or Linux.
