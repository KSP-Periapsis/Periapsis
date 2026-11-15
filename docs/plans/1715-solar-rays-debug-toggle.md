# Plan 1715: show the solar panels' shade rays from the debug window, and retake the 1703 pictures in daylight

**Follows:** plans 1703, 1707 and 1710 (the solar shade rays and their harness scenario `solar-shade`). GitHub issue KSP-Periapsis/Periapsis#9, "Solar panel occlusion logic too aggressive".

## Problem

1. The rays that decide a panel's shade were visible only in the harness (`solar-shade`). A player who sees a panel read less sun than expected had no way to see which part stops which ray.
2. The 1703 pictures (`shade-<case>.png`, the owner's screenshot set) were taken on the planet's night side. The scenario starts in orbit at a universal time where the craft is in the planet's shadow (`occluder body 5`, sun share 0.000 at the default start and at `-ut 12700`), so the pictures showed a dark craft and the rays of panels that make no power. Nothing in the scenario checked it, and the JSON said nothing about the sun.

## Design

- **One overlay, two users.** The drawing of plan 1703 moved out of `ShadeRayCheck` into `godot/Scripts/SolarRayOverlay.cs` (`Draw(fans, parts, com)`, `Clear()`, `AttachTo(root)`, `Drawn`). The colours, the ray width and the yellow cross are unchanged. The harness and the flight call the same method.
- **Debug window toggle** (`godot/Scripts/Ui/DebugWindow.cs`, Cheats page, after "No heating"): a checkbox "Show solar rays" with a tooltip, in the seven string files (`#PERI_cheat_solar_rays`, `#PERI_cheat_solar_rays_tip`). It is a display setting, not a cheat, and sits on the Cheats page as the owner asked. It is session-only (not saved to settings).
- **Flight drawing** (`godot/Scripts/Boot.Debug.cs`, `UpdateSolarRays`, called from the player's frame loop after the effects): while the flag is on it recomputes `PanelShadeRays` and redraws every 0.1 s of real time, under the craft's root. While off it checks one flag and clears the rays once if they were drawn. No ray is computed while off.
- **Daylight pictures** (`godot/Scripts/Harness/Flight/ShadeRayCheck.cs`):
  - Before the first case the scenario checks the sun share at the start. When the craft is in the planet's shadow or penumbra it warps the flight at the rails rate (200x, `Boot` steps with `_shadeRayCheck.Warp`) until the sun share is at least 0.999, then runs at 1x. If it is not in daylight after 8 s of harness time it fails.
  - At every reading the scenario fails when the craft is in shadow or in penumbra (`LastEcInShadow`, `LastEcSunShare`), so a dark picture cannot pass silently.
  - The camera stands on the sun's side of the craft (the direction is the scene light's `DirectionToSun`), so the face the sun lights is the one the picture shows; the HUD is hidden for the whole scenario (`_setHudVisible`).
  - The JSON adds, per case, `ecInShadow`, `sunShare`, `occluderBodyId`, `totalEcPerSecond`, and per panel `ecPerSecond` (`GetSolarPanelExposure`: the same product the EC step uses) beside `simShare`.

## Not in this plan

- The debug window's toggle is not saved to the settings file. A player who wants it on each start turns it on again.
- Antennas, legs and radiators are drawn as blockers the same way the harness already drew them; nothing new is decided about their shapes.
- The rays are drawn at 10 Hz in the flight, not every frame. Panels turn slowly, so the picture reads as live; the cost is a `PanelShadeRays` call ten times a second while the toggle is on.

## Outcome

- **The night cause, measured.** The `solar-shade` start (`-site orbit`, default universal time 11673) is in the planet's shadow: `occluderBodyId` 5, sun share 0.000 at all three readings of the 1703 run. A probe at `-ut 12700` was in shadow too, so a fixed start time was not the fix; the scenario now warps out of the shadow itself. Daylight at harness 2.2 s (sun share 1.000).
- **Pictures in daylight** (`-harness solar-shade -site orbit`, `harness-solar-shade.json`, every reading sun share 1.000, `ecInShadow` false):
  - Base craft `tools/shade/four-1x6-ra2.craft`: 12 of 12 readings 1.00, no failures. Per-panel EC/s: upper-right 1.151, 1.640, 0.878, 0.121 (total 3.44); overhead 1.576 each; far-side 1.326, 1.608, 1.326, 1.608.
  - Cover craft `tools/shade/four-1x6-ra2-cover.craft`: the scenario exits 1 by design. Panel 0 reads 0.78 (upper-right) and 0.44 (far-side), panel 2 reads 0.89 (upper-right), all blocked by `fuelTank_7`, as plans 1703, 1707 and 1710 recorded.
- **A fault found while taking the cover pictures.** The first cover pictures showed no red rays and no yellow cross, though the JSON named the tank as the blocker. The blocked rays lie behind the tank as seen from the sun's side, so the depth test hid them. The overlay material now has `NoDepthTest`, so the rays show through the part they meet (the flight toggle and the harness both use it).
- **Pictures** (`C:\Users\mariuse\AppData\Local\Temp\claude\6b4743c8f8b9adeb\478a72db-4a72-47e5-b07d-7e2f36b5bb76\scratchpad\`, copied at the end): `shade-upper-right.png`, `shade-overhead.png`, `shade-far-side.png` (base craft, every ray green, the four panels lit by the sun on the camera's side); `cover-shade-upper-right.png`, `cover-shade-far-side.png` (red rays and a yellow cross on `fuelTank_7`, the part that shades panel 0).
- **Quick tier and build:** see the task doc.

Not verified: the flight toggle was not clicked in a live flight (no run drove the debug window in a flight with panels; the drawing is the same `SolarRayOverlay` the harness verified, the wiring is compiled but not run); the issue #9 text was not read (no `gh` on this machine), so the three steps of the request are done, not a reply to the issue's own wording; the seven translations of the two new strings are not checked by a native speaker.
