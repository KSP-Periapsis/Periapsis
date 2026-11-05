# Task 1491: parachute visuals

Done in one pass (owner-approved, no delegation).

1. `AtmosphereRules.AmbientEnergy` / `NightAmbientShare`, `AtmosphereNodes.Update` writes the flight ambient from the sun level.
2. `AnimationCheck.ChuteLook.cs` (partial of `AnimationCheck`): `chute` with `PERIAPSIS_CHUTE_LOOK=1|descent`, pictures, luminance, scene census; `Harness.ChuteSeconds` follows the mode.
3. Test `AmbientEnergyTests`. Quick tier plus the harness runs of the plan.
4. Docs: plan, `docs/00-project-plan.md`, `known-bugs.md` (puffs not reproduced), `godot/README.md` chute row.
