# 305 - Atmosphere cosmetic leftovers

**Status:** DONE (2026-10-16). Godot measured; Unity C# compiled offline only, the Unity shader runtime was not seen (shaders reviewed by eye for syntax); the thin-air limb strength is for the owner's eye.

**Fixes:** the known-bugs entry "Atmosphere rendering: cosmetic leftovers from plan 240" (sun disc off its glow; thin-air body's faint limb; teal noon horizon; olive high sunset sky; stars faintly visible at noon; night side from orbit and looking down from inside the shell not captured; frame time in orbit not measured).

## Goal

Each leftover plan 240 listed is fixed in the shared rules (`AtmosphereRules`, `SunLightRules`, `BodyAtmosphereVisual`) and in both heads' shaders where the shader reads it, with a number for each, or is marked as needing the owner's eye or Unity.

## Per leftover

| Leftover | Cause | Fix | Check |
|---|---|---|---|
| Sun disc a few degrees off its glow | Unity draws the star at its display-scaled position; the shell's halo follows the light (the snapshot's sun direction). Godot draws the star at its true position, so it is not affected | `SunLightRules.SunDiscPosition(camera, towardsSun, distance)`; `BodyRenderer.UpdateBody` puts the star on the light's direction from the camera at its existing display distance, with a craft in view | rule test; Unity compiles. Not seen in Unity |
| Noon horizon leans teal | green wavelength 0.55 scatters almost as much as blue (G/B 0.945 at 3 degrees above the horizon, sun 70) | green wavelength 0.59 (the fallback triple 0.68 / 0.59 / 0.44) | G/B 0.78 (143 over 182), red 123: pale blue. Rule test; Godot picture |
| High sunset sky olive | the sun path took blue out and left green over red (60 degrees up away from a 4 degree sun: 19,23,12) | `OzoneAbsorptionGreen` 0.8: green-only extinction on the sun and view paths (a stand-in for the ozone layer), scaled by the body's density scale, in `AtmosphereScatter.Absorption`, the CPU twin, the Godot shell shader and Unity's `AtmosphereScatter.cginc` (carried in the unused `w` of `_InvWavelength4` / `_AtmoInvWavelength4`) | 19,16,12 and 30 degrees toward: 43,35,20; the low sun colour 255,63,3 (was 255,70,3, orange kept). Godot, sun 4 degrees, top third at 15 m: (0.072,0.087,0.046) before, (0.072,0.063,0.046) after; at 5 km: (0.050,0.079,0.078) before, (0.050,0.059,0.078) after |
| Thin-air body's limb faint | `MinDensityScale` 0.05 | floor 0.15 | limb peak (mean) 0.138 = 18 % of the home body's, now 0.33 = 44 %, still tinted (115,78,59 for the stock thin-air body) not white. Needs the owner's eye on the strength |
| Stars faintly visible at noon | `StarFadeStrength` 4: a clear sky 5 km up (zenith 0.196) left 22 % | strength 10 | noon, sun 70: 0 at 15 m, 2, 5 and 10 km (old 0, 0.003, 0.217, 0.502); 0.56 at 20 km (old 0.82); 0.96 at 40 km. Godot noon run: star exposure 0 at 15 m and 5 km, 0.56 at 20 km, 0.96 at 40 km |
| Night side from orbit, looking down from inside the shell not captured | no scenario | rule tests: night side straight at the planet and near the rim is exactly 0, the backlit rim dimmer than the side-lit one; looking down from 1, 5, 20 and 60 km is finite, in range, under 0.9 and above 0 (down 0.273 against the horizon 0.230 at 20 km: the air below is denser) | `AtmosphereRules305Tests`. Not captured as pictures (the `atmosphere` scenario's file belongs to plan 304) |
| Frame time in orbit | measured on the runway before the halo | Godot: the `atmosphere` runs here read GPU 4.7 to 5.4 ms (shadows off, pad); plan 283 measured the ascent to orbit at 3.9 ms mean with the halo in. Unity not measured | no new measurement |

## Not done

Unity runtime (disc against its glow, the new absorption in `Atmosphere.shader` and `BodyLOD.shader`'s haze, hue at noon and sunset, the thin-air limb), the two pictures above, Unity's frame time in orbit. The wavelength, absorption, floor and fade strength are project choices tuned on the CPU twin; the owner may want a different taste.

## Outcome (2026-10-16)

Targeted: 44 tests in `AtmosphereRules283Tests`, `AtmosphereRules305Tests`, `SunLightRulesTests` and `BodyAtmosphereVisualTests`. Unity scripts compile offline (C# 9, plugins built from this worktree). Godot `atmosphere` at sun 70 and 4: exit 0, no held value failed. See the table above for the numbers. Full-suite counts are in the final report.
