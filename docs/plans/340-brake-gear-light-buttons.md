# 340-brake-gear-light-buttons.md - brake, gear and light buttons in the hold-mode column

**Status:** DONE (2026-10-18). Godot head only (Unity frozen, ADR-017); shared state in `sim/`. Branch `340-brake-gear-light-buttons`.

## Request

An indicator for the brakes that is also a button, and the same for the landing gear and the lights, next to the SAS and RCS buttons (plan 327), in the same style: lit = on, a click does what the key does, and the indicator follows the actual state however it was changed.

## Design

- **Brake.** B stays a *held* brake, as the original and the existing input code have it (`FlightInput`: `Brake = Held("flight.brake")`). The button is the latched half: a click keeps the brake on until the next click (`DemoFreePlaySession.BrakeLatched`, `ToggleBrakeLatch`); the brake is applied while the key is down OR the latch is set (`BrakesApplied`; `FlightInput` ORs the latch into `FlightControls.Brake`). Lit = applied, so a held B lights it too.
- **Gear.** The G key and the button both run `ExecuteAction(ActionToggleGear)`. Lit = `GearDown` (every leg and gear down or going down, the rule G itself uses); a craft with no legs shows the button disabled. Read from the vessel deploy states, so an action or a refused toggle shows correctly.
- **Lights.** New action `flight.lights` (U, craft only; U is also the EVA flag key, the two never apply together) and `ToggleAllLights` (any light on switches all off, else all on; a refusal such as an empty battery is shown as a flight message). Lit = `LightsOn` (any light on); disabled when the craft has none.
- **HUD.** `FlightHudSnapshot` gains `BrakesOn`, `GearDown`, `LightsOn`. `FlightReadouts` adds a row BRK / GEAR / LGT under SAS / RCS, same `UiKit.IconButton` and `ButtonLook` (Active / Dim / Disabled).

## Check

- `-harness switches` (new, `Hub/CameraInputCheck.Switches.cs`): Aeris 4A (gear): G up, G down, a gear change made outside the key, a click on the gear button; B held, B released, a click latching the brake, a second click releasing. Crater Crawler (lights): U on, U off, one light switched by an action, clicks. Disabled buttons on the craft without gear or lights. Screenshots `switches-*.png`. Passed.
- `FlightKeyConflicts286Tests.Plan_340_lights_key_...`.

## Not changed

- The `input` scenario fails its camera-distance checks on main (the camera sits 599998 m from its target, 720000 m expected); none of its SAS/RCS checks fail. Plan 338 owns the camera.

- **Debug window focus (owner, same plan).** Its number fields kept the keyboard after use. Enter in a field and a click outside the field now release focus (`DebugWindow.Field`, `_Input`); its buttons and the part-window slider already take no focus (`FocusMode.None`), and the tool rail panels have no focusable controls, so flight keys work whenever no field is being edited. Not harness-checked (deploy-debug still reports "the craft must rest on the surface", unrelated).
