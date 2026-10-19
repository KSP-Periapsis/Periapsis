# 388-eva-flag-fixes.md - planted flag cloth, name and collider; EVA jump and walking speed

**Status:** DONE (2026-10-19). Godot head and shared `sim/`; Unity frozen (ADR-017). Branch `388-eva-flag-fixes`.

## Request (owner's bugs)

1. The planted flag shows only the flag image's opaque icon: the transparent parts were cut out. Draw the image over white cloth, as the original does; check craft decals and the space-centre pole.
2. The planted flag shows the text "Flag 1". Keep the name (tracking station, hover), draw nothing on the flag; a plaque only if the original has one at the base.
3. The flag's collider was about 1 m in each direction. Make it the pole plus a small base; the cloth does not collide.
4. Plan 358 scaled the jump by gravity (lower on weak bodies). Make it a fixed impulse.
5. Walking speed is a constant everywhere and across a save/reload: find why the owner ran very fast on the Mun, then slower after the space centre.

## Causes and fixes

1. `CrewFigureNodes.SetFlag` gave the cloth an alpha-scissor material, and decals copy the quad's own (cut-out) material. New `FlagLibrary.OverWhite` / `ClothTexture` blend the picture over opaque white; the planted flag uses `ClothTexture` with no transparency, and `DecalTexture` (craft decals and the pole's `Flag` meshes) returns the flattened texture, so all three show the image on white.
2. `FlagNodes` fell back to the vessel's name when the plaque was empty. Now only a real plaque text (the original's are all empty: 98 of 98, docs/31) is drawn, on a small sign at the pole's foot (height 0.45 m) within 40 m. The name stays on the vessel.
3. A flag has no model extents, so the session fell back to a bounding sphere with a 1 m floor (`VesselActivationRanges.CollisionRadius`). `DemoFreePlaySession.CollisionBoxesOf` gives a flag a pole box (0.1 m wide, 2.4 m tall) and a base plate (0.3 m wide, 0.06 m high) along its up, used by the vessel collision, the broad-phase reach and `PartBoxesOf`. A person walking at a flag stops 0.53 m from its foot (pole 0.05 + person 0.35 + the push-out), against 1.35 m before.
4. `EvaMotion.JumpSpeedMetresPerSecond(massKg)` = `JumpImpulseNewtonSeconds` / mass. The impulse is `MaxJumpForce (10) x 0.05 x 9.80665 x full-tank mass`, chosen so the home body is unchanged (4.9 m/s). [H]. Measured (`EvaFlagAndJump388Tests`): home body (9.81 m/s^2) peak 1.18 m, 1.00 s in the air; a 1.63 m/s^2 body peak 7.41 m, 6.08 s (6.3 times higher, 6.1 times longer).
5. Ground speed itself is the constant `EvaMotion.WalkSpeedMetresPerSecond` (2 m/s) in `StepGround`: nothing scales it by gravity, the body, or the save (measured 2.000 m/s on both bodies and after a control switch away and back). The inconsistency found is the standing test: `onGround` required the speed along the radial up to be <= 0.5 m/s, so walking up any slope steeper than about 14 degrees (2 m/s x sin 14 = 0.5) dropped the person into the free-flight step, which has no ground control and no friction: they glided at walk speed until gravity returned them (a long time on the Mun, immediately on the home body), then landed and walked again. The test now uses the speed along the ground normal. Measured on a 30 degree slope: 112 of 150 steps airborne on the home body and 141 of 150 on the weak body before; 0 of 150 after, speed 2.000 m/s on both. The slope-dependent glide, not an unsaved value, is what made speed depend on where they walked on the Mun and on the body's gravity. Not found: any value that differs after a reload (the sim step reads no per-game state for walking).

## Not done

- A run key and the cfg's run speed (`runSpeed 2.2`): Shift on the ground is the jetpack lift (plan 358), so there is no run input; the walk speed stays the plan 348 value (2 m/s) rather than the cfg's 0.8. Left for its own plan.
- Unity untouched.

## Evidence

Tests: `EvaFlagAndJump388Tests` (jump on two bodies, walking speed on two bodies and after a control switch, flag boxes and stopping distance, steep-slope walking on two bodies) and the updated `EvaControls358Tests` jump tests. Godot harness `-harness eva -site pad -eva-script ground` (all 11 checks pass; `eva-flag-close.png`: the Kerbal-logo flag on a white cloth, no text) and `-eva-script controls` (jump height within 20 % of the new formula).
