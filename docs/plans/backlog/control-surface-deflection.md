# control-surface-deflection — control surfaces move on screen (both heads)

**Goal.** An aileron, elevon, rudder or flap turns about its hinge by the deflection the sim gives it, so a pilot sees the surface answer the stick and a wrong-way
surface (a sign or handedness slip) is visible at once.

**Diagnosis so far (2026-10-16, plan 278).**
- Neither head poses a control surface. The sim computes the command and the lift change (`sim/Aero/ControlSurfaces`, plans 112 and 176), and the snapshot carries no
  deflection angle per part; the Godot head (`PartPoseNodes`) poses gimbals, wheels and deploy clips only, and the Unity renderer has no control-surface code
  (`grep` for `ctrlSurf`, `ModuleControlSurface` in `unity/Assets/Periapsis/Scripts` finds only the harness).
- The owner's plan 278 report "ailerons deflect the wrong way" was not a deflection: the Godot head drew every part with a rotation about Y or Z the wrong way round (the
  craft's parts were not mirrored once, `GodotFrames.VesselPartTransform`), so the elevons hung at odd angles. That is fixed; there is still nothing that moves.
- What to build: a per-part deflection (radians, signed about the model's hinge) in `RenderPartSnapshot`, computed in the sim from the surface command and the surface's side
  (a mirror pair deflects in opposite senses for roll); a shared rule in `sim/Presentation/PartPoseRules` for the model-axis rotation about the hinge transform named in
  `ModuleControlSurface`; both heads pose it as they pose a wheel. A harness check must read the sense from the drawn nodes (as `turns` does for the craft): roll right
  raises the right aileron's trailing edge, and an independent oracle (the surface's own authored hinge axis) fixes which way is up.

**Done when.** Roll, pitch and yaw commands move the surfaces in both heads, in the sense a real aircraft's do, with a harness check on the drawn nodes that fails on a mirrored pair.
