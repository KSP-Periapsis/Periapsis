# 480-visual-fixes.md - Five owner-reported visual faults (2026-10-21)

**Status:** DONE (2026-10-22). Godot head and shared `sim/`/`data/` (Unity frozen, ADR-017). **Branch:** `480-visual-fixes`.
**Fixes:** known-bugs entries "Launch pad at facility level 1 draws its decals black", "Craft in the VAB/SPH has a blue tint from sky reflections", "Sun glint on water stays white at sunset", "Mission Control: contract icons drawn upside down" and "Debris crashing into the ground has no explosion" (all removed from `known-bugs.md`).

## 1. Sun glint (and everything the sun lights) stays white at sunset

The sun is one `DirectionalLight3D` whose colour was never set, so the sea's specular glint (and the terrain and the craft) stayed white while the disc and the sky went orange. `SunLight.Tint` now takes `AtmosphereRules.SunlightColour` (brightest channel 1: white above the air, orange near the horizon) each frame (`Boot.UpdateSky`, the hub's sky). The dimming at the horizon is the light's existing level (`SunVisibility`). Picture: `PERIAPSIS_ATMO_TOWARD_SUN=1 -harness atmosphere -site pad -sun-elevation 3` (the atmosphere scenario looking at the sun instead of away from it), `atmo-5km-down.png`.

## 2. Editor blue tint

The editor's environment kept the day sky as its reflection source (`ReflectedLightSource` default) and a pale blue ambient colour, so every shiny part picked up blue inside a hall lit by its own lamps. `EditorCamera.UseInteriorAmbient` now turns the reflection off, and `EditorLightRules.AmbientColour` is a neutral warm grey (0.70, 0.68, 0.64). The sky stays as the picture through the doors.

## 3. Mission Control icons upside down

`AgencyLogos` read the install's DDS logos with Godot's DDS loader and no flip; the install's DDS files hold the bottom row first (Unity's order, `TextureCache`), and a UI picture is top first. It now decompresses and flips them as the tech icons do. `PERIAPSIS_AGENCY_LOGO_DUMP=<folder>` writes each logo as the window draws it.

## 4. Explosions for destroyed pieces

- Sim: `DestructionEvent` (body, body-fixed place, mass, fuel, reach, primary) queued by `DemoFreePlaySession.RecordDestruction` for debris the ground destroys (unpacked and rails), parts the ground tears off a piece or the controlled craft, an overheated part, and the controlled craft's crash (`IsCrashed` set). `DrainDestructions()` hands them to the head.
- `ExplosionRules` (project choices, stated as such): scale = cube root of (mass + 3 x fuel) over 400 kg with a size floor, 0.35 to 5; fireball radius 3.5 m x scale; boom volume and pitch by scale; the clip is the install's `Squad/Sounds/sound_explosion_large` from scale 1.2 up, else `sound_explosion_debris1` or `2`. `Merge` joins destructions within 40 m over one body and caps a frame at 4 explosions, so a stage that breaks into forty parts is one large fireball.
- Godot: `DestructionEffects` (additive fire, a rising smoke puff using the install's `Squad/FX/smokepuff1.dds` read at run time, a short light) on the body's spin root at the wreck's place; `FlightSound.PlayExplosion` plays the boom (full level within 300 m, then 1/distance, nothing past 5 km). The controlled craft's own crash sound stays the flight sound's `sound_explosion_high`, so it gets the fire only.
- Harness: `PERIAPSIS_FX_EXPLODE="mass:fuel:reach:lateral;..."` with `-harness pad-idle` queues destructions beside the craft at two scenario seconds (through the same body-fixed conversion), with `PERIAPSIS_FX_SHOTS` for pictures.

## 5. Launch pad decals black at level 1

Reproduced with `PERIAPSIS_FACILITY_TIER=1` (a new harness override of the facility tier for a direct launch) and `-harness pad-idle` with `PERIAPSIS_FX_SHOTS` cameras: the tier-1 pad's three scorch decals (`bunker_dirtDecal` with `burn_marks`, `bunker_expDecal` and `explosionDecal1` with `launchDirt`, shader `KSP/Scenery/Decal/Multiply`) drew as solid black, hard-edged blobs. Those pictures are a near-black brown where the mark is strong and white or clear elsewhere, with the alpha as the strength; `DecalShader` multiplied the ground by the colour alone and ignored the alpha. The multiply decal now lerps the product toward none by the alpha (`mix(1, rgb, a)`), so the marks are soft and brown. `PERIAPSIS_FACILITY_CENSUS` now also lists every built material (shader, draw mode, tint, texture), and `PERIAPSIS_FACILITY_TEXDUMP` writes the alpha and the colour of a decal texture on their own.

## Outcome

See the pictures named in the merge report.
