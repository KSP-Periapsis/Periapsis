# 373-lights.md - Part lights: lamps, gear lights, cabin glow and an active-light limit (Godot head)

**Status:** DONE (2026-10-19). Godot head only (Unity frozen, ADR-017); shared rules in `sim/Presentation` and `data/Parts`, `data/Settings`. **Branch:** `373-lights`.
**Fixes:** the `ModuleColorChanger` cabin, pod and docking-port light bullet of `known-bugs.md` ("Engine and heat glow: what plan 295 left out"): deleted, the heat-shield char half stays.
**Follows:** plans 121 (light state and EC), 124 and 265 (the model's light nodes, built off), 295 (emissive glow), 340 (the Lights button and U key), 345 (graphics presets), 353 (selection highlight).

## Request (owner)

1. The Lights button and U toggle the state and nothing lights up. Light parts should emit real Godot lights (Omni or Spot: colour, range, spot angle, at the light transform), cockpit and pod lights (their light animation or colour-changer emissive on windows and panels) and the landing gear's own lights should show, all driven by the light state, drawing EC per cfg and off at zero EC.
2. Light diffuser, glow and cone meshes drawn only when the light is on, and out of the hover and selection highlight (hovering a landing gear highlighted the diffuser area).
3. A graphics setting "Maximum active lights", a default per preset (Low 8, Medium 16, High 32); beyond it the nearest or brightest lights are real and the rest only show their glow, with hysteresis; every lit part still uses EC.

## Diagnosis: why nothing lit

Read from the 14 `ModuleLight` parts (`data/Parts`, the model tag 23, `docs/02` section 8.8.3) and the 30 light colour changers of the stock install:

| Cause | Evidence | Effect |
|---|---|---|
| **Lit energy was the stored one.** `ModelBuilder.AddLight` set the Godot light's energy from the stored intensity; eight of the fourteen lamp models store 0 (their lit value is the final key of the light clip's `m_Intensity` curve, 1.0: `ModelLights.LitIntensity`, plan 124) | `domeLight1`, `groundLight1`, `groundLight2`, `navLight1`, `spotLight3` (the `spotLight1` cfg), `stripLight1`, `spotLight1_v2`, `spotLight2_v2`: stored 0, lit 1.0 | Every one of those threw no light. Only the four gear lamps (stored 0.65 to 0.80) and the two older spotlights (2) did |
| **Two stock lamps could not be switched.** `EcConsumerData` left out a `ModuleLight` with no `resourceAmount` | `groundLight1`, `groundLight2` state no draw | They were not light parts at all |
| **Cabin, pod and docking-port lights had no switch.** `ModuleColorChanger` (`_EmissiveColor`, `defaultActionGroup = Light`, `animRate 0.8`, red/green/blue curves of a position 0..1) was not read; the sim kept state for `ModuleLight` parts only | 30 parts: the cockpits, the pods, the crew cabins, the docking ports (and the deprecated pods). A craft with a cockpit and no lamp answered the U key "no lights" | Windows and panels stayed black |
| **The lens glow was never driven.** The lamp models carry a `LightAnimation` clip that animates the lens's `_EmissiveColor` with the light | `spotLightMk1_v2`, the `Lights/` family; the gear models have no such clip (the cfg names `LandingGear...Spotlight`, the model holds only the deploy clip) | The lens stayed dark |
| **The flare quad was always drawn and always highlighted.** An additive `Flare` quad of each gear model (the four gear parts are the only stock lamp parts with an additive mesh) | Hover on the gear: the highlight overlay covered the flare quad and the lens | The owner's "diffuser area" |
| No limit on real lights | every lit lamp was a Godot light | Forty lamps cost forty lights (measured below) |

## Solution

**Shared rules (`data/`, `sim/`).**
- `ModuleLightSpec` now carries the diffuser name (`lightMeshRendererName`), the brighten and dim speeds (stock 2.5 full brightnesses a second) and the EC the config states. `ColorChangerSpec` (new, `data/Parts`) reads a light colour changer: the three curves, `animRate`, `useRate`; `ColourAt(position)` evaluates them (stock cockpit: black at 0, (1, 1, 0.7) at 1; 0.8 a second). A burn-colour changer (`_BurnColor`, the heat shields) is not a light.
- `EcConsumerData`: a `ModuleLight` is a light part whatever its draw (the two ground lights cost 0), and a colour-changer light is one with `ModuleType` `ModuleColorChanger` and a draw of 0. `IsLightPart` takes both; `SetLight` refuses "no power" only for a part that draws EC, `SwitchOffLightsWhenEmpty` leaves the zero-draw cabin lights on, and the part-window light action follows the same rule. EC draw is unchanged for a lamp: the config rate while it is on, real light or glow only alike (the limit is a drawing limit, not a power one).
- `PartGlowData.ParseLights` / `PartGlow.CreateForLight` / `GlowDriverKind.LightSwitch`: a lamp's own clip as a glow channel whose position is the light level (no lag of its own; the level is already faded).
- `ActiveLightSelector` (new, `sim/Presentation`): score `Energy * Range / (Range + Distance)`, so a brighter lamp beats a dimmer one at the same distance, a nearer one beats a farther one, and a short-ranged lamp matters sooner less than one that reaches a kilometre (`[H]`: the shape is chosen; the owner said "nearest or brightest"). **Hysteresis:** a lamp that is already real ranks with its score times `KeepFactor` 1.3, so another lamp takes its place only when it scores 30 % better; ties go to the lower index, so the choice never depends on a sort. `Fade` is the light's fade step.
- Settings: `GraphicsQualityProfile.MaxLights` (Low 8, Medium 16, High 32), `GodotGraphicsSettings.MaxActiveLights` (options 4, 8, 16, 32, 64, clamped; a preset writes its number and the player can change it after; a file written before the setting takes the stored preset's number, a game that never chose one keeps 32), a "Maximum active lights" row on the Graphics page under the shadow distance.

**Godot head.**
- `PartLightNodes` (rewritten). `PrepareTemplate` runs on every freshly built part template, flight and editor alike: each light node's energy becomes the lit one (`LitIntensity` through the `ModuleLight`'s clip), the additive meshes of a lamp part are marked `light_effect` and hidden, and a small lens (the `lightMeshRendererName` object, when its box is under half the part's: the navigation light's "renderer" is its whole body) is marked `light_lens`. `Capture` builds the presenter: a **level** that fades toward the switch at the config speed, the light nodes' energy and visibility, the flare (visible and fading with the level), the lens (the clip's `_EmissiveColor` through `PartGlowNodes.CaptureLight`, or, for a model with no such clip, the light's colour on the lens's emissive surfaces), and for a colour changer a material copy of every emissive surface of the part driven along the config's curves. A rebuild after staging keeps the level of a part that is still there (`Restore`).
- `VesselNodes.ChooseRealLights` runs after the parts are posed: the lit lamps become `LightCandidate`s (brightness now, range, distance from the camera), the selector picks the real ones up to `MaxActiveLights`, and the rest keep glow, lens and flare but lose their light node. `Boot` gives it the camera and the setting (and `ApplyQuality` follows a change at once).
- **Highlight and picking.** `PartHeatNodes` (the hover overlay), `VesselNodes.PartMeshes` (the cursor ray) and the editor's `EditorPartModels.Meshes` (the selection outline, the hover, rays) skip meshes marked `light_effect` or `light_lens`. The flare is also hidden in the editor and whenever the light is off.

**Decisions, and what was not done.**
- **The lens stays drawn.** The owner's wording lists "diffuser, glow and cone meshes" as drawn only when on. The stock models have, per lamp, a flare quad (additive, gear only) and a lens: a solid, always-visible glass whose emissive is what the clip lights. Hiding an opaque lens leaves a hole in the housing, so the lens is always drawn, **lit** only when on, and excluded from highlight and picking; the flare and any additive or cone-like effect mesh are drawn only while lit. No stock model has a cone mesh (the "Cone" meshes of the install are nose cones); a mod's effect mesh is taken by its additive material.
- The cockpit light of the original is in the model as a `Mk1Lights` clip (emissive colour and a "Point light" colour) that no cfg references; the cfg's colour changer is the working one, so the cabin glow follows that and no point light is added inside a cockpit.
- Other vessels' lights (`OtherVesselNodes`) are not driven; this plan is the controlled vessel's, as plan 340's button is.
- Blinking (`canBlink`) and the colour picker are not modelled.

## Check

All with temp saves and settings; normal quality; night (`-sun-elevation -15`) on the runway.

| Scenario | Reading |
|---|---|
| `gearlights`, `PERIAPSIS_LIGHTS_SCRIPT=aeris` (Aeris 4A) | Off: no light node visible, lens and cabin emission 0. 12 frames after the switch: 3 lamps at level 0.583 (energy 0.379 of 0.65), cabin at 0.187 (colour 0.46, 0.19, 0.02), the flares drawn. On: 3 gear lamps real (energy 0.65, range 600), lens (1, 0.98, 0.90), 1 cockpit surface and 5 docking-port surfaces at (1, 1, 0.7). Off again: all back to 0, the flares not drawn |
| `hover` | Part meshes 13, highlighted 11; the flare and the lens carry no overlay; a ray through the flare centre hits nothing (the flare is not a target), through the lens centre hits the leg; flare not drawn when off |
| `many` (48 lamps, 39 to 48 survive the drop onto the runway; every run is its own craft state) | The real lights equal the limit in every row (all lit lamps at 64, then 32, 16, 8, 4 exactly), the rest glow only (`lightNodesVisible` read off the nodes). A walk past the row at limit 8 (600 frames): 6 changes between real and glow, in 2 frames (the unit test holds the per-lamp bound: no lamp changes more than twice) |
| `gearlights` (plan 280, unchanged) | Passes with the same numbers (ground gain 1.40, 1.43, 1.43; the pictures wait for the fade) |
| `deploy` (plan 265) | Light nodes against `IsLightOn`: 4,200 samples, 0 mismatches (compared once the fade has settled) |
| `settings` | Each preset writes 8, 16, 32, the row shows it, the vessel has it; a picked number is stored with the preset kept |
| `partwindow`, `editor-fixes` | Pass |

**Cost** (48 lamps lit in front of the camera, 1152 x 648, the `many` script, three interleaved rounds per setting). GPU render time per frame, ms. The GPU sat on two clock plateaus about 2.5 times apart during the runs (the scene is capped by vertical sync, and other agents' Godot processes shared the GPU), so the medians below are the fast plateau's (the minimum of three rounds' medians); the other plateau gave the same order.

| Maximum active lights | lights off | 4 | 8 | 16 | 32 | 64 (all 44 real) |
|---|---|---|---|---|---|---|
| GPU ms, fast plateau | 1.62 | 1.83 | 1.90 | 2.11 | 2.47 | 2.77 |
| GPU ms, slow plateau (first run, 48 lamps) | 4.8 | 5.0 | 5.9 | 6.6 | 7.7 | 9.2 |

About 0.026 ms (fast) to 0.09 ms (slow) per real light here, so 32 real lights cost 0.85 ms of 2.8 (fast), and the High default is the look the owner asked for at a measurable price. Frame time is vertical-sync capped at 16.7 ms in every case, which is why it is not the reading. The glow of a lamp that is not real (lens emission and flare) costs nothing measurable: the 4-light row, with 40 lamps glowing, is 0.2 ms over the lights-off one.

Pictures (kept out of the repository: they show the install's content): `lights-aeris-off/on`, `lights-cockpit-off/on`, `lights-gear-off/on`, `lights-hover-before/after/off`, `lights-many-limit-64/32/16/8/4`, `settings-graphics-lights`.

## Tests

`Lights373Tests` (20, Sim): the cabin light is a light and a burn colour changer is not; the lamp draws 0.5 EC/s (the demo part's declared figure) and the cabin 0; an empty pool puts the lamp out and leaves the cabin on (and disables only the lamp's action); a cabin-only craft switches with the light key; a lamp with no draw key; the colour changer's curves against the config's keys; the census of the stock install (14 `ModuleLight` parts, two of them, the ground lights, stating no draw; 30 light colour changers; the gear lamp's diffuser `Lamp` and 0.01 EC/s; the cockpit's 0.8 a second and (1, 1, 0.7); a heat shield's `_BurnColor` is not a light); the selector: the limit, the nearest of equals, the brighter of two, a lamp that is off never chosen, fewer lamps than the limit, ties; a walk past 30 equal lamps changes each lamp at most twice; a camera wobbling 0.8 % of the distance between two equal lamps flips the held choice 0 times in 1000 steps and a memoryless choice 287 times. `MaxLights373Tests` (Data): the preset numbers, the preset writing and the player changing it, the file round trip, an old file taking the preset's number, clamping.

## Not done / open

- Real lights of other vessels, blinking, the light colour picker.
- The `many` craft loses a few lamps when it drops onto the runway at spawn (39 to 48 of 48 survived), so the lamp count differs between runs; every reading is within one run.
- Godot clustered lighting treats each real light as a spot or omni cone with range; the stock gear lamps' 600 to 1200 m range is the model's and was left (it is why the gear lamps outrank near lamps in the score).
