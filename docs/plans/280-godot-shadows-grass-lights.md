# 280-godot-shadows-grass-lights.md — Close shadows, grass between buildings, part lights (Godot head)

**Reported by the owner, 2026-10-16, testing the Godot head by hand:**

1. Buildings cast shadows, but the shadow is **culled at very close distance** (near the camera/craft it disappears).
2. **No grass between the buildings, only tarmac.** Unity draws the space-centre ground with grass areas between the paved areas.
3. **Landing-gear lights show black boxes** instead of lights.

## Approach

- **Shadows:** diagnose the Godot sun's shadow setup (`SunLight.cs`, settings `DisplayApplier`): directional shadow max distance,
  split distances, near plane, normal/depth bias, `shadow_blur`, and whether the facility meshes' shadow casting mode or the camera
  near plane (double-precision scene scale) clips them. Fix so shadows are present from 0 to the configured distance. The shadow
  distance setting from the settings window must drive it.
- **Grass:** Unity's facility ground materials blend grass and tarmac (the ground splat family, plan 262 noted `_TintColor`, `_Cutoff` and
  "the ground splat family"; `FacilityTreeBuild` guesses grass tiling). Find which material properties/textures Unity uses for the KSC
  ground (read `FacilityMaterialBuilder.cs` and the shader it maps to) and reproduce the blend in Godot (a `ShaderMaterial` for the splat
  family, textures from the install via the existing loaders). Move any rule (which properties form the blend, tiling scales) to
  `data/Scene` so both heads share it.
- **Gear lights:** the black boxes are probably the lamp/flare meshes rendered with an opaque material (Unity uses an additive or
  emissive shader for them). Map those materials (by shader name in the part's `.mu`) to an additive/emissive unshaded Godot material,
  and make sure the `ModuleLight` light nodes exist and point outward (plan 265 `PartLightNodes`; plan 278's mirror fix may affect their direction).

## Done when (harness + viewed screenshots, compared with Unity captures where the MCP is up; temp roots only)

- `shadows`: a building's shadow present on the ground at 2 m, 10 m, 50 m and 200 m from the camera (measured as darkened ground
  pixels in the shadow region vs lit), with the shadow distance setting respected.
- `grass`: the ground between the VAB and the pad shows grass texture (hue/texture statistics in a region that is grass in Unity's
  capture), tarmac remains on paved areas; Godot vs Unity capture from the same pose compared.
- `gearlights`: Aeris 4A at night with lights on: the lamp region is bright (not black), light cast onto the runway ahead.
- Regression: `site`, `terrain`, `hub`, `launch`, `wheels`, `mirror-parity`.

## Outcome (2026-10-16)

Cause and fix per symptom. Harness runs at 1600x900 against temp saves, content and settings files (`-saves`, `-content-settings`, `-game-settings`,
`PERIAPSIS_GAME_SETTINGS`); the owner's saves and settings were not touched. Unity comparison captures were taken in the Editor over MCP with `UseSavesRoot(<temp>)`
(a new game in a temp root; no existing game was launched).

1. **Shadows culled at a short distance.** The Godot sun never set a shadow distance, so the engine's default of 100 m held: a building 100 m or more from the camera
   had no shadow (the settings window's shadow-distance setting, 600 m by default, was a Unity-only setting). Measured with the new `shadows` scenario on the engine
   defaults: a cube's shadow darkens the same ground points to 0.377 (2 m from the camera), 0.376 (10 m), 0.382 (50 m) of their unshadowed luminance and to 1.000, no
   shadow at all, at 200 m. Fix: `SunLight.ShadowDistance` takes the shared `GraphicsSettings.ShadowDistanceMetres` (`Boot.Hub` applies it at start and on every settings
   change), four cascades (split ratios 0.05, 0.2, 0.5) with blended edges, and the Graphics page got a shadow-distance slider (the shared square-root spacing,
   applied when the handle is let go). After: 0.377 / 0.376 / 0.460 / 0.381 at 2 / 10 / 50 / 200 m at 600 m; at a 100 m setting 0.377 / 0.376 / 0.420 and 1.000 at 200 m
   (absent, the setting is respected). Nothing nearer than 2 m was missing in either state, so the near-camera reading of the report is the 100 m default, not a near
   plane. Screenshots viewed: `shadows-2m-limit600m.png` (the shadow edge, soft, beside the cube), `shadows-200m-limit600m.png` (the tower, tank and cube shadows).
2. **No grass, only tarmac.** Three causes, found in this order. (a) The blend masks are `DXT1Crunched` textures (9 of them, 4096 and 2048 square) and Godot has no loader,
   so every mask came back null; the material fell back to the near-grass texture alone, drawn triplanar and untinted, so the ground read as one grey. (b) The splat
   family had no shader at all (mask, tarmac, far grass, the three tilings, the cutoff, the far-blend distance and the three tints were ignored). (c) The launch pad ground
   mesh has six submeshes and four materials; the grass cells are the fifth and sixth, which fell to the flat grey fallback (Unity draws extra submeshes with the last
   material). Fixes: `data/Scene/CrunchDecoder` (a C# port of the zlib-licensed DXT1/DXT5 paths of `crn_decomp.h`; NOTICE has the licence) transcodes a crunched texture to
   its DXT chain (`FacilityTextureDecoder.Decode(..., expandCrunched: true)`, off for Unity, which hands the crunched bytes to the engine as before); the shared rule
   `data/Scene/GroundSplatRules` (properties, defaults, split and blend arithmetic) and `Scripts/GroundSplatShader.cs` draw the splat; the mesh builder bakes the site-plane
   coordinates into `CUSTOM0` and the second texture coordinate into `UV2`; the extra-submesh rule is in `FacilityTreeBuild.MaterialFor`. The transcoder is byte-exact
   against an independent reference decoder (an open-source texture decoder library, outside the repository) for the base level of all 9 masks (9 of 9 equal over 8,388,608
   or 2,097,152 bytes; the mip levels have no reference here, their mean luminance runs smoothly from 126.8 at 4096 to 186.0 at 1 x 1). `grass` scenario: green 55.7 %,
   grey 39.5 % of 113,760 ground pixels; 29 of 29 ground splat surfaces have their mask; 0 textures without a loader. Unity capture from a comparable pose
   (`CaptureGround`, 22 m up, 140 m east of the pad, looking west; band of the picture below 60 % of the height, the same classifier, the sky excluded from the
   denominator in both): green 56.9 %, grey 38.6 %. Screenshots viewed: `grass-pad.png` (Godot) and `ground-a.png` (Unity); the cell layout of tarmac strips and grass cells
   matches. The Godot grass is lighter than Unity's because the two heads light the ground differently (Godot has its constant ambient and the sun; the Unity shader a
   0.7 diffuse plus 0.3 floor): not measured further.
3. **Black boxes on the landing gear.** The gear's light flare (`Flare`, shader `KSP/Alpha/Translucent Additive`, family `Additive`) is a box-shaped additive glow on a black
   background. `ModelBuilder` ignored the material family and drew every surface opaque and lit, so the flare was an opaque black box (a close view 0.5 m in front of
   the lamp is black inside it, `gl0/gearlights-0-close.png`, no flare mesh was an additive material). Fix: the shared rule `data/Parts/PartMaterialRules` (family to cutout, blended,
   additive, unlit, depth mask, plus the emissive-mask colour; hand-value tests) and `ModelBuilder.ApplySurface` (additive: unshaded, additive blend, two-sided, no depth
   write, tint times the legacy particle gain of 2). The `ModuleLight` spot light nodes were already built and point along the lamp (plan 265, plan 278): no change.
   `gearlights` scenario (Aeris 4A on the runway, sun 15 degrees below the horizon, lights on): 3 of 3 flare meshes additive; per light, lamp luminance 0.365 / 0.313 /
   0.311 (0.253 off), flare 0.155 / 0.155 / 0.146 (a bright glow over the dark runway, 0.149 / 0.153 / 0.142 off: it shows with the lights off as in Unity, whose presenter
   only switches the lights), runway ahead of the lamp 1.50 / 1.44 / 1.44 times its unlit luminance. Unity capture of the same craft at the same sun with the lights on
   (`ground-gear2.png`): the same pools on the runway and no black boxes. Screenshots viewed: `gearlights-0-close.png` (lamp lens lit, no box), `gearlights-0-wide.png` (two
   pools of light), Unity `ground-gear1.png` and `ground-gear2.png`.

Also: `FlightSessionRequest.StartSunElevationDegrees` (harness-only, shared bootstrap) starts a fresh world when the sun rises through a chosen elevation (`-sun-elevation`);
the `gearlights` scenario uses -15. `SettingsCheck` now also sets the slider to its middle and holds the file and the sun to the hand value 1290 m
(50 + 4950 x 0.25 = 1287.5, rounded to 10 m).

Tests: `dotnet test Periapsis.sln` printed both result lines. Sim 2696 passed, 0 failed. Data 992 passed, 1 failed in the full run
(`TerrainBuildQueueTests.Prebake_RunsOnTheBackgroundThread_AndFillsTheCache`, a 20 s timing test, unrelated to this change; it passed on its own run with the new tests, 34 of 34).
New: `GroundSplatRulesTests` (14), `PartMaterialRulesTests`, `CrunchDecoderTests` (the install-backed one decodes the launch pad's masks and holds the first block of `mask` to the
reference decoder's bytes; a changed expected byte makes it fail, so it does run), all in the Data count.
Regression scenarios, exit code 0: `launch`, `terrain`, `hub`, `settings` (both phases), `wheels` (Aeris 4A, runway), `mirror-parity` (Aeris 4A, runway), `site -site runway`
with Aeris 4A (gear 0.029 m under the deck, inside the 0.1 limit). `site -site pad` exits 1 with the deck gap the README already records (0.1215 m, identical before and after).
`site -site runway` without a craft with wheels exits 1 (the probe craft has none; the lowest vertex is the part probe), as before.

Not run / not done: the Unity head was not changed (its shader and material builder already do all three; `unity/` compiled against the refreshed plugins was not rebuilt
here: no Unity source changed, `sync-plugins.ps1` ran). No frame-time measurement of shadows on (cascade cost at flight scale is still the backlog stub). The `shadows`
scenario uses a cube as the caster, not a facility mesh. The grass colour is not matched to Unity's lighting. Terrain does not receive sun shadows (stub). The shadow-distance
slider was exercised through the harness's own call (`ApplyShadowDistance`), not a real drag. Mips of the transcoded masks and the DXT5 path have no reference comparison
(every facility texture met here was DXT1; the path follows the reference's DXT5 code but ran on no file).
