# Plan 2065: the top-left panels with the Readouts mod switched off

**Status:** done on branch `2065-readouts-disable` (cut from `origin/experimental-native-modssupport` at `e3e14975`). Committed, not pushed.

## Problem (owner)

With the bundled Readouts mod off (Mods page, or `-bundled-disable Readouts`) and Kerbal Engineer on, two boxes sit in the top-left
corner of the flight: a **STAGE / Date / WARP** box and a **RADAR ALTITUDE / SEA LEVEL / Landed** box. The owner expected them to go with the
switch and expected only Kerbal Engineer's windows to show.

## Owners of the top-left panels (measured)

Harness `pad-idle`, `-sun-elevation 70`, `--max-fps 30`, the standard 60-entry native list (`modhost/README.md`), install `KSP-modtest`,
craft `p2062-craft/test.craft`. Owners are read from the `externalWindows` report field (plan 2063) and the layout code.

| Panel (as drawn) | Owner | Source | Switch off | Switch on |
|---|---|---|---|---|
| STAGE / Date / WARP box (top left) | **core HUD** | `godot/Scripts/Ui/FlightReadouts.cs` `_statusPanel` | stays | stays |
| RADAR ALTITUDE / SEA LEVEL / Landed box (left of centre) | **core HUD** | `FlightReadouts.cs` `_altitudePanel` | stays | stays |
| Hold column (SAS, RCS, BRK, GEAR, LGT, the holds) | core HUD | `FlightReadouts.cs` `_holdPanel` | stays | stays |
| Stage stack, warp bar, tool rail | core HUD | `StageStackView`, `TimeWarpBar`, `ToolRail` | stays | stays |
| APOAPSIS / PERIAPSIS / DELTA-V / LAT-LON box (right of centre) | **Readouts mod** | `mods/Readouts/Head/OrbitReadoutPanel.cs` | gone | drawn |
| Altitude (Terrain), Vertical/Horizontal Speed, Biome, Situation (top right) | **Kerbal Engineer** (SectionWindow) | the mod's DLL | drawn | drawn |
| Apoapsis Height, Periapsis Height, DeltaV (top centre) | **Kerbal Engineer** (SectionWindow) | the mod's DLL | drawn | drawn |
| FLIGHT ENGINEER (ORBT, SURF, ...) | **Kerbal Engineer** (DisplayStack) | the mod's DLL | drawn | drawn |
| Ascent Settings, Ascent Guidance, Orbit Info, Delta-V Stats | **MechJeb** | the mod's DLL; open because the install's `enabledFlight` is True (plan 2063) | drawn (standard list) | drawn (standard list) |

So the two boxes the owner named are **core** panels, not the Readouts mod's. Plan 2029 kept them in core on purpose (the status box carries
stage, UT, warp and the physics-rate marker of plan 1486; the altitude box is the core altitude readout). Plan 2056 A reached the same
ownership for the Kerbal Engineer boxes. Nothing belongs to the Readouts mod in the top-left corner.

## Measurements

Pictures (all in `C:\tmp\p2065-runs\`, not committed):

| Run | Folder | Window | Mods | Result |
|---|---|---|---|---|
| Before, off | `off/` | 1152x648 | standard | MechJeb windows cover the status and altitude boxes at the top left; no Readouts box |
| Before, on | `on/` | 1152x648 | standard | as off, plus the Readouts box right of centre, under the KER Altitude window |
| Before, off, KER only | `off-noMJ/` | 1152x648 | standard minus MechJeb | status and altitude boxes clear; no overlap |
| Before, off, KER only | `off-noMJ-720/` | 1280x720 | standard minus MechJeb | **KER Apoapsis window (x 412) covers the right end of the RADAR ALTITUDE box** (the "8 m" value is cut) |
| After, off, KER only | `after-off-noMJ-720/` | 1280x720 | standard minus MechJeb | the KER Apoapsis window moved right to x about 442; the altitude box reads in full |
| After, off | `after-off/` | 1152x648 | standard | the status and altitude boxes clear; MechJeb windows moved off them |
| After, on | `after-on/` | 1152x648 | standard | the Readouts box drawn at its place; MechJeb windows moved off the core boxes |

Why the 720 overlap happens: the core altitude box is placed left of the centre clear region (30 % of the width), so at 1280 it moves
right to about x 193 to 440. Kerbal Engineer's window has an absolute saved position (x 412), so the two meet at x 412 to 440. At 1152 they
do not meet.

## Change

Mechanism that already exists (plan 2036, `GuiRecorder.WindowSpot`): a mod window that is over a head panel (`ModReservedHud`) is moved to
the nearest place it does not cover, on every pass, until the player moves it. The head's flight panels were not registered with it, so
only the editor, the space centre and the stage stack were avoided.

1. `godot/Scripts/Ui/FlightReadouts.cs`: the status, altitude and hold panels call `ModReservedHud.Add`.
2. `godot/Scripts/Hud.cs`: the warp bar calls `ModReservedHud.Add`.

Deliberately not registered:
- The Readouts orbit box: registering it would move Kerbal Engineer's Altitude window in the **on** case at 1152 (the owner asked for no
  change with the readouts on). See open point 2.
- The tool rail: plan 2033 anchors a mod window to its rail button, so a rail rule would move the window away from its own button.
- The stage stack: already registered by `StageStackView` (plan 2036).

No core panel is removed. No Readouts panel is changed.

## Outcome

- **Status: done as far as the code can do it.** The top-left overlap with a Kerbal Engineer window is fixed (measured at 1280x720). The
  two boxes the owner named stay visible with the switch off: they are core, and removing them is a product decision (open point 1).
- Readouts off: no Readouts box (verified in `off/` and `after-off/`). Readouts on: the Readouts box is where it was; the
  Kerbal Engineer window over its top rows is unchanged (open point 2).
- MechJeb windows (not ours, not Kerbal Engineer) moved off the core boxes in the standard list, both settings. That is the same rule:
  a window the player has not moved is kept off the head's panels.

### Open points for the owner

1. **The STAGE / Date / WARP and RADAR ALTITUDE boxes with the Readouts switch off.** They are core and still draw (by design of plan 2029).
   If the owner wants them to go with the switch, that means core HUD hiding its status box (stage, UT, warp, the physics-rate marker) and
   altitude box when a bundled mod is off. Not done here: it changes the core flight HUD for every player, not one mod.
2. **Readouts on, 1152x648: the Kerbal Engineer Altitude (Terrain) window covers the top rows of the orbit box** (APOAPSIS, PERIAPSIS).
   This is a mod-over-mod overlap, and the readouts panel is not in the reserved list on purpose (see Change). A one-line registration of
   `OrbitReadoutPanel` would fix it, and would also move Kerbal Engineer's window in the on case.
3. **MechJeb's four windows open on launch** in the install's saved state (plan 2063). They are the largest cause of the top-left clutter in
   the standard list; this plan does not change why they open.

## Tests and builds

- `dotnet build Periapsis.sln --no-incremental` and `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors (see the report).
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): both `Passed!` lines (see the report).
- No unit test covers `ModReservedHud` registration (a head panel). The check is the harness pictures above.
