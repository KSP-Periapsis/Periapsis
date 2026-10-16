# 301 - Plume pressure per nozzle, and the centre plume on the pad
**Status:** DONE (2026-10-16). One Unity change (the plume ground ray ignores trigger volumes) was compile-checked but not run in the Editor.

Two `known-bugs.md` entries from plans 241 and 277, both deleted by this plan: "Engine plumes: one pressure for all plumes" and "Godot: the centre
engine's plume is clipped to its two-radius stub on the pad for about a second; Unity's runs 4.5 m". Branch `301-plume-pressure-pad-clip`.
**Fixes:** both entries above.

## (a) One pressure for all plumes: measured, no change

Each plume reads `PrimaryAmbientPressureAtm`, the pressure at the vessel's reference point. The session now offers
`PrimaryAmbientPressureAtmAbove(metres)` (the same atmosphere sample at the radius plus an offset along the radial), and the Godot `plumes` scenario
reads it for every visible nozzle at its own bell exit height every frame, beside the vessel value, and reruns the shared `ExhaustRules.Evaluate`
with it. Kerbal X flown to 30 km, 16,291 nozzle samples: the pressure differs by **0.14 % at most**, the plume length by **0.029 % at most**, and the
regime (dense or bloom, switching at 0.3 atm) differs on **3 samples** (a nozzle one frame either side of the 7,271 m switch while its neighbour has
crossed). The nozzles of a stack stand a few metres apart (the exits are 6.5 to 7.9 m below the centre of mass) and the air changes 1 % over about 60 m, so
the gap is far inside the owner's 10 % rule for any craft this game builds. **The entry's reasoning does not hold as a defect, so no plume was changed**
and the entry is deleted. The harness keeps the measurement and fails the run if a nozzle's own pressure ever changes a length by more than 10 %.

## (b) The centre engine on the pad

The Godot centre plume was 0.05 m (the two-radius stub) at plan 277 because its ray hit `col_box_PadFXReceiver`, the pad's trigger box 2.4 cm under
the deck marker, which `FacilityCollisionWorldBuilder` built as a solid plane. **Plan 294 removed trigger boxes from the collision world, which fixed
this**; at this plan's start Godot already read 4.91 m. No Godot code change was needed; what this plan adds is the measurement that holds it.

Godot `plumes`, Kerbal X on the pad, the widest nozzle (radius 1.121 m), seconds after ignition: 0.0 s 4.91 m (radar 13.72 m, ground distance 4.91),
0.2 s 5.10, 0.4 s 5.66, 0.6 s 6.58, 0.8 s 7.83, 1.0 s 9.49, 1.2 s 11.47, 1.4 s 13.82, 1.6 s 16.52, 1.8 s 19.60, 2.0 s 23.03 (the craft rising). The
scenario fails when the first length is not within 10 % of **Unity's 4.6 m** (the 4.5 to 4.7 m `Physics.RaycastAll` readings of the centre engine in
plan 277's Unity run, hitting `col_model_launchpad_ground_collider_v46`); **4.91 m is 6.7 % over**. The earlier 0.4 m height difference guessed in the
entry was not the cause.

**The six small engines differ the other way, and that is Unity's.** Unity's ray reads 1.26 to 1.43 m for them because `Physics.RaycastAll` returns
trigger colliders by default and stops at `PadFXReceiver`; Godot reads 6.29 m to the deck (the same rays hit the deck, as the centre one does). A plume
is cut at the ground, and a trigger volume is not ground (Unity's own craft pass through it, plan 294), so `EngineExhaustEffect.GroundDistanceMetres`
now passes `QueryTriggerInteraction.Ignore`. Expected in Unity: the six small plumes run about 6.3 m instead of 1.3 m on the pad, the centre one
unchanged (its ray starts inside the box, which reports no hit). **Not run in Unity**: the Editor is on the main checkout; the offline C# 9 compile
(plugins built from this worktree into a temp folder) gave 0 errors.

The launch cloud still does not rise on the pad in Godot: it needs the radar altitude (13.7 m) under 1.5 plume lengths (7.4 m for 4.9 m), the shared
rule on inputs now within 10 % of Unity's, so Unity should not raise one either; not measured in Unity.

## Tests

`dotnet test Periapsis.sln` printed both `Passed!` lines: Data 1000, Sim 2795 (no test added: the sim API is read by the harness only). Godot `plumes` exit 0, 0 fails, 5,5xx frames. Not run: Unity Editor, Godot `smoke`/`rcs`.
