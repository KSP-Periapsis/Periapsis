# 360 task — menu frame cap, Max frame rate, plane control layout

Read `AGENTS.md`, `docs/plans/how-to-implement-a-plan.md`, plans 269, 313, 345. Branch `360-menu-frame-cap`. Harness runs use temp `-saves`, `-content-settings`, `-game-settings`.

## Blocks

1. `FrameCapRules` and `GodotGraphicsSettings.MaxFps`, tests.
2. `FrameCap` (own limiter), `BootFlow._Process`, the Graphics page row; harness `boot -frame-cap` reads the menu rate.
3. `PlaneControlLayoutRules`, `DemoFreePlaySession.PrimaryIsPlane`, `FlightInput.SwapRollYaw`, the Controls page row, action names.
4. Harness: `input` (Kerbal X), `switches` (Aeris 4A).

## Acceptance

- [x] Menu fps with vsync off near 240 (231 read)
- [x] Harness runs without `-frame-cap` unchanged
- [x] Aeris 4A A rolls, Kerbal X A yaws
- [x] Full `dotnet test Periapsis.sln` green (see plan)
