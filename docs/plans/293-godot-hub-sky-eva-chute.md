# 293-godot-hub-sky-eva-chute.md - Hub sky and the EVA chute canopy in the Godot head

**Status:** DONE (2026-10-16)

**Fixes:** the known-bugs entry "Godot: the EVA parachute canopy is not drawn" and the "hub has no sky in Godot" half of "Unity sky reads ~10 levels brighter ...".

## Goal

(a) The Godot hub draws the atmosphere sky and sunlight over the space centre, from the same rules the flight uses (plan 283 `AtmosphereRules`), instead of black.
(b) A person outside with an open chute is drawn with a canopy (plan 285 left it out). (c) Look for why Unity's sky reads about 10 levels brighter and its sun light 88 degrees up against the site's 70 (read only).

## Design

- Hub: the hub has no vessel, so the flight's inputs (the craft's position from the body centre, the sun direction from the vessel's snapshot) are taken from the pad and the star's direction from the pad; `Boot.UpdateHubSky` feeds `AtmosphereNodes.Update` and sets the sun light level and star tint. The shell was already built per body; it was hidden for want of a sun direction.
- Canopy: the dome, its colours, the size by deploy fraction and the height over the person were constants inside Unity's `EvaChuteCanopy`. They move to `sim/Presentation/EvaChuteCanopyRules` (hand-value tests); Godot's `EvaChuteNodes` builds the mesh from them. Unity's file still carries its own copy of the numbers (Unity was not touched: nothing could be run there); switching it to the rules is a small follow-up.
- Nothing from the install.

## Harness

- `hub` gets a step: a view 15 m over the pad straight up; the middle band's mean must be within 0.10 of `AtmosphereNodes.ZenithBrightness` (the rule), blue over red, not black (held when the sun is 20 degrees or more up). `hub-sky.png`.
- `eva -eva-script chute -craft "Ships/VAB/Kerbal X.craft"`: out of the pod, the chute key, the descent; every frame with the chute open the canopy must be drawn at the radius and height `EvaChuteCanopyRules.Size` gives for the fraction it was drawn with. `eva-chute-semi.png`, `eva-chute-full.png`.

## Outcome (2026-10-16)

- **Hub sky:** sun 29.99 degrees up at the new game's UT. Looking straight up from 15 m: middle band mean 0.2068 (display, 0..1) against the rule's `ZenithBrightness` 0.1921 (0.015 apart, limit 0.10); top band (0.097, 0.184, 0.287), middle (0.105, 0.200, 0.316), blue over red; star exposure 0.23; 5 shells built. Before: black. `hub-sky.png` viewed (blue sky with faint stars). The hub's other steps are unchanged (`hub` exit 0).
- **EVA canopy:** `eva -eva-script chute` (Kerbal X, out of the pod, chute key): 660 frames with the canopy drawn over an 11 s descent, never hidden while open, largest radius 2.000 m (the rule's full radius), worst size difference against `EvaChuteCanopyRules.Size` 1.2e-7 (first run read 0.50: `Basis.Scaled` scales rows, not columns; fixed). `eva-chute-semi.png` and `eva-chute-full.png` viewed: striped canopy and lines above the person; the 6 m follow camera crops the top of the dome.
- **Shared:** `EvaChuteCanopyRules` + 2 tests. Unity's `EvaChuteCanopy` still has its own copy of the constants (not touched).
- **Sky difference vs Unity:** read over only; two suspects recorded in known-bugs (the light's direction source; additive shell over a non-black background in a Gamma project). Nothing run in Unity.
- **Tests:** Data 994 passed; Sim 2742 passed, 1 failed: `ControlFrame089Tests.Kinematic_fallback_rates_are_control_frame_rates_too` fails only when `PERIAPSIS_KSP_INSTALL` is set (its fixture then finds a physics config; passes with the variable empty); unrelated to this change, recorded in known-bugs. Regression harness on the Godot head: `launch`, `turns`, `input`, `hub` exit 0; `eva` `ground` and `hatch` exit 0.
- **Not run:** Unity (nothing changed there); a second sun elevation for the hub sky (the check is held at 20 degrees or more; it was measured at 30).
