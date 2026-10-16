# 284-godot-emissive-at-rest.md — Parts glow orange and engines show white blobs at rest (Godot head)

**Reported by the owner, 2026-10-16:** some parts are orange, like the rocket's nose cones, as if heated. Reviewer's pad shot of Kerbal X
at throttle 0 (plan 282 head) also shows bright white blobs under the engine bells and an orange-glowing part in the core stack.

**Likely cause (to confirm with evidence):** plan 280's `PartMaterialRules` + `ModelBuilder.ApplySurface` apply the material's authored
`_EmissiveColor` (masked by `_Emissive`) as a constant emission. In the original game that colour is runtime state — driven by heat
(`ModuleColorChanger`/thermal glow) and engine throttle emissive curves (`FXModuleAnimateThrottle`, emissive animations) — and is black at
rest. Separately, engine models carry additive fx meshes (flame/glow objects) that the game shows only when the engine runs; now that
additive materials render (plan 280), they show at rest.

## Approach

1. Evidence: list the materials on Kerbal X parts with non-zero authored `_EmissiveColor` and the objects drawn additive; screenshot crops.
   Read how the Unity head handles each (does it ignore `_EmissiveColor`? hide engine fx objects? drive emission from heat/throttle?).
2. Shared rule (`data/Parts`): emission at rest is black; the emissive colour is applied only through the runtime drivers (plan 265 heat
   tint, engine throttle emissive/animate-throttle modules if the part config declares them); fx objects named by engine/FX modules are
   hidden unless running — match Unity's behaviour, reading the part config, not object-name guesses where a module names them.
3. Godot applies it; Unity unchanged unless it has the same bug (then fix there too and say so).
4. Harness: Kerbal X on the pad at throttle 0 — no part's emission > 0 and no additive fx object visible (numbers + crop screenshot);
   at full throttle the engine emissive/fx follow the throttle; heat scenario still passes (forced ratio shows tint).
5. Owner rule: targeted tests while working; full `dotnet test` + regression (`launch`, `heat`, `plumes`, `gearlights`, `mirror-parity`) once at the end.

## Outcome

Cause: every authored `_EmissiveColor` on Kerbal X is black (0,0,0,1; materials Cones, M1-3 Pod, engine2, Poodle_SingleBell, poodle_mapped, mediumDishAntenna). Godot's default emission operator ADDS the colour to the mask texture, so the black colour still drew the whole mask as glow (orange cones, white engine bells). Fix: `EmissionOperator = Multiply` in `ModelBuilder.MaterialFor` (colour x mask, as Unity). Unity already multiplies; unchanged. No additive materials exist on Kerbal X's parts (0 of the surfaces), so no fx objects needed hiding. Runtime drivers (heat/throttle emissive) do not exist in either head and are not added here. `heat` harness now reports emissiveMaterials 6, glowing 0.
