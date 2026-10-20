# Plan 448: heat-shield char, Ion engine glow, editor thrust-centre marker at the nozzles

**Fixes:** "Engine and heat glow" bullet "The heat-shield char `ModuleColorChanger` ... is not driven and draws black" and the Ion engine
half of its next bullet (plan 295); "Godot editor thrust-centre marker sits at engine part origins, not nozzle transforms" (plan 309).
Removed from `known-bugs.md`. Godot head only (Unity is frozen).

## Heat-shield char

Install data (census, `ModuleAblator` + `ModuleColorChanger`): five parts (four stock shields and the 1.5 m Making History shield)
carry `useChar = True`, `charModuleName = shieldChar` and a colour changer with `moduleID = shieldChar`, `shaderProperty = _BurnColor`,
red/green/blue curves `key = 0 0 / key = 1 1` and an `alphaCurve` of `key = 0 0.8`. The three Making History pods name a char module they do not
carry, so they stay as they are. The fields `charAlpha`, `charMax` and `charMin` the task named are not in this install's configs.

- `data/Parts/CharSpec` reads the char colour changer of a part (the ablator names it, the colour changer carries the four curves).
- `sim/Presentation/PartChar.Multiplier` is the shared rule: the burn colour at the ablator fraction left, applied as `1 - alpha (1 - burn)`
  per channel. The curves have two keys and no tangents, so they run as a smoothstep between the keys (the same evaluation the light colour
  changers use). A full shield is untouched, a spent one draws at 0.2 of its brightness. **[H]**: the config gives the curves, not the input
  (position = ablator fraction left) and not how the shader mixes them; the direction (darker as it ablates) is the task's.
- `godot/Scripts/PartCharNodes` copies each lit surface material of a shield part and writes albedo x multiplier; `PartHeatNodes.Char`
  carries it through a rebuild of the vessel's nodes; `VesselNodes.AblatorFractions` (fed by `Boot` from `ThermalReadouts`) supplies the
  fraction. The editor has no provider, so a shield there stays clean.
- Harness: the `heat` scenario forces a falling ablator fraction beside its heat ratios and reports `charRows` (the multiplier and drawn
  albedo against the hand value at each step). Kerbal X (one `HeatShield2`): maxError 0 at all four steps, `charWithin` true.

## Ion engine glow

The `ionEngine` clip `colorAnimation` (throttle and engine state, `responseSpeed 0.5`) animates the base colour `_Color` of its glow plane, not
`_EmissiveColor`. `PartGlow.Target.DrivesBaseColor` marks such targets; `PartGlowNodes` gives the plane a copy of its material drawn unlit and
added to what is behind it (**[H]**: a glow plane is a glow, and black at rest must draw nothing) and writes the clip colour as its albedo.
The `glow` scenario's checks read the albedo for these slots, and its report is now wired into `Boot` (it was never written to the harness JSON).
Harness: `-harness glow -craft "Ion-Powered Space Probe" -site orbit`: position error 0, emission error 0 against the clip, no surface glowing
at rest, brightest 1.0 at full throttle, 0.87 at half, 0 after the cutoff.

## Editor thrust-centre marker

`PlumeNodes.ThrustOrigins` returns the origins, in the holder's frame, of the thrust transforms the part's variant shows (the nozzles plumes are
built on); `EditorScene.NozzleThrustCentre` converts them to the assembly frame and weights each engine's max thrust over its nozzles; `VesselEditor.RefreshCentres`
puts the marker there. A part whose model shows no thrust transform counts at its origin. The shared `CraftAssembly.ThrustCentre` and flight physics are
unchanged (the sim's own thrust anchor stays the part origin). Harness: `editor` passes with the marker where the nozzle rule says; on Kerbal X it moved
0.036 m from the part-origin mean (`cotNozzleOffsetMetres`).

## Tests

`CharSpec` and `PartChar` in `PartChar448Tests` (stock install: the five parts read, curves at 0, 0.5, 1; hand values), `PartGlow295Tests` still pass
with the base-colour targets.
