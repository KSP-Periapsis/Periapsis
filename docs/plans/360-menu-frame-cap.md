# 360-menu-frame-cap.md — Godot: menu frame cap, Max frame rate setting, plane control layout

**Status:** DONE (2026-10-19).

## Goal

With vertical sync off the main menu ran at about 1500 fps. Static screens are now held to 240 fps, gameplay gets a "Max frame rate" setting, and planes swap roll and yaw on A/D and Q/E (owner item added to this plan).

## Solution

- **`data/Settings/FrameCapRules`**: `StaticScreenFps = 240`; `MaxFpsOptions` Off (0), 30, 60, 120, 144, 240; `Effective(vsync, maxFps, staticScreen)`: 0 with vsync on (the display holds the rate), 240 on a static screen, else the player's choice.
- **`GodotGraphicsSettings.MaxFps`** (key `maxFps`, default Off) and the Graphics page row "Max frame rate" under "Vertical sync".
- **`godot/Scripts/Settings/FrameCap`**: `BootFlow._Process` decides static (the picker, the menu, a boot without a flight, a paused flight or hub) or gameplay (hub, editor, flight) and holds the frame. `Engine.MaxFps` sleeps in whole timer ticks on Windows and overshot (a 240 cap read 105 fps), so the cap is our own: sleep for most of the remaining frame time, spin for the last 2.5 ms. `Engine.MaxFps` stays 0.
- **Harness unaffected:** the cap runs only for a normal launch (no `-harness`), or a flow scenario given `-frame-cap` (the `boot` scenario then sets vsync off, reads the menu's rate and the hub's cap). Every other harness run keeps its options and timings.
- **Plane control layout.** Setting "Plane control layout" on the Controls page: Never / Planes only (default) / Always (`PlaneControlLayoutRules`, stored in the Godot head's section). The swap is of actions: in the plane layout the keys bound to the yaw actions roll and the keys bound to the roll actions yaw, so rebinding follows and the action list names both meanings ("Yaw left (planes: roll left)"). A craft is a **plane** (`PlaneControlLayoutRules.IsPlane`, `DemoFreePlaySession.PrimaryIsPlane`) when its vessel type (plan 344) is Plane (always wins), or it has an air-breathing jet engine (an engine whose propellants include intake air: turbojets and turbofans) and no powered wheels (a part with `ModuleWheelMotor`; unpowered landing gear does not count). Rockets, rovers (also with a jet) and everything else keep A/D yaw and Q/E roll. It is read every frame: a type change, a vessel switch and a decoupled jet change the layout at once.

## File Changes Summary

| File | Change |
|------|--------|
| `data/Settings/FrameCapRules.cs`, `PlaneControlLayoutRules.cs` | New: the shared rules |
| `data/Settings/GodotGraphicsSettings.cs`, `InputActionCatalog.cs` | `MaxFps`, `PlaneControlLayout`; action names |
| `sim/Presentation/DemoFreePlaySession.PlaneType.cs` | New: jet, powered-wheel and plane detection |
| `godot/Scripts/Settings/FrameCap.cs`, `Boot/BootFlow.cs`, `Boot/BootCheck.cs` | The cap and its check |
| `godot/Scripts/Ui/SettingsGraphicsPage.cs`, `SettingsControlsPage.cs`, `FlightInput.cs`, `Boot.Vessels.cs` | Rows and the swap |
| `godot/Scripts/Hub/CameraInputCheck.Keys.cs`, `.Switches.cs` | Kerbal X and Aeris 4A key checks |
| `tests/Periapsis.Data.Tests/GraphicsRulesTests.cs` | Hand-value tests |

## Outcome

- **Menu rate** (`-harness boot -frame-cap`, vsync off, temp saves and settings): uncapped 494 to 672 fps; with the engine's own 240 cap 105 fps (overshoot); with the own limiter 231 fps (cap 240); the hub reads no cap (setting Off).
- **Plane layout:** `input` (Kerbal X: A yaws left, roll 0) and `switches` (Aeris 4A: A rolls left with yaw 0, Q yaws left with roll 0) pass. The rover-with-jet case is covered by the rule's hand-value tests (`PlaneLayout_IsPlane`), not flown.
- **Tests:** `dotnet test Periapsis.sln` with `PERIAPSIS_KSP_INSTALL` set: Data 1229 passed, Sim 3237 passed, 0 failed. New: `FrameCapRules`, `MaxFps` round trip, `PlaneControlLayoutRules` hand values.
