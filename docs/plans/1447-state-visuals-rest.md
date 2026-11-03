# Plan 1447: the rest of state-driven visuals (F5 of plan 1387): RCS emissive, look-at constraints, animRate, clip-length deploy

**Branch:** `1447-state-visuals-rest`. **Task doc:** `1447-state-visuals-rest-task.md`. **Builds on:** plans 1403 (module animation state), 1440 (reactors, scalars), 1444 (model emitters), 1387 (F5).
**Provenance:** **[P]**, rules from the mods' published source read as text (owner permission; no binary opened), keys from the shipped configs of the modded copy:
- `ModuleRCSEmissive`: `NearFuturePropulsion/Source/RCSEmissive.cs`. Per thruster transform of the block's RCS module the first child mesh renderer's material gets `shaderColorParameter` (default `_EmissiveColor`) set from `redCurve`, `greenCurve`, `blueCurve`, `alphaCurve` at thrust over `thrusterPower`, every physics step, no smoothing.
- `ModuleAdvancedLookAtConstraint`: `DeployableEngines/Source/DeployableEngines/ModuleAdvancedLookAtConstraint.cs`. `CONSTRAINLOOKFX { rotatorsName, targetName, axisConstrained, axisScales }`; in `LateUpdate` the rotator's world rotation looks from its position to the target's, with the target's up as up.
- Colour animator `animRate`: `NearFutureSpacecraft/Source/NearFutureUtils/ModuleAdvancedColorChanger.cs`: the position moves toward its goal by `animRate` per second, linearly, stopping exactly on it.
- Deploy time: `ModuleDeployableEngine.cs` never reads the clip length; it plays at speed 1 over normalized time, so a full run takes the clip's length in seconds.

## 1. What was done

- **`ModuleRCSEmissive`** (`StateDriverModules.RcsEmissiveDefinition`): a `Scalar` glow driver with id `ModuleScalarIds.RcsThrust`. The session writes the part's RCS thrust fraction (the largest duty of its nozzles: `RcsThruster.PartInstanceId`, `DemoFreePlaySession.RefreshRcsScalars`) into `ModuleScalars`; the colour goes to the meshes below the objects named by the block's `thrusterTransformName` (new `ColourDriver.IncludeDescendants`; the head also matches a node by its authored name, because Godot renames a second sibling of the same name) as their emissive colour, with or without an emission mask. **[H]**: one value for the part, not one per nozzle; the shipped blocks give only `alphaCurve`, so the alpha is the grey brightness.
- **`ModuleAdvancedLookAtConstraint`**: registry hook `LookConstraints`, `PartLookNodes` (Godot): a node under the model clone processed after the head's update aims each rotator at its target. The maths is in the model's own axes (`LookAtRules.TryLookRotation`) and carried through the import frame, so the reflection does not mirror it. `axisConstrained`/`axisScales` are not read: no shipped part sets them. A part with a constraint is not flattened (plan 401).
- **animRate**: `GlowDriverSpec.AnimRate` from the animator's `animRate`; `PartGlow` moves a `Scalar` channel linearly at it (`PartGlow.MoveLinear`); 0 (key absent) follows the scalar at once as before.
- **Clip-length deploy time**: `DemoFreePlaySession.ClipLengthSeconds(partName, clip)` (set by `Boot` from the models the head has built); the shroud position runs over that length (`ModuleEngineDeploy.Step(..., fullRunSeconds)`), 4 s only when the model is not known. Read once per part name.
- Not done: `ModuleAdvancedColorChanger` (one part, `command-25-1`, needs its toggle), per-nozzle RCS emissive, the constrained look-at branch.

## 2. The RCS oddity of plan 1444 (puffs "missing" in a lit run)

Two causes, neither is lighting:
1. A block whose effects name a model of its own draws that model's particles in place of the cone (plan 1444), so it never has a cone puff; the harness counted only cones (`RcsPuffNodes.FiringThrusters`/`ActiveThrusters`), so the counter read 0 for those blocks. Fixed: a thruster with a live model emitter counts as puffed.
2. The `rcs` scenario translates right and then up. The one-nozzle hall block cannot push either way ("the session fired no translation thrusters"); a four-nozzle block can push up. With the quad block: 78 frames with firing thrusters, set mismatch 0.
The particles are unlit quads (additive or alpha mix), so the sun cannot hide them; on a sunlit planet they have less contrast. `-sun-elevation` does not put the sun over the orbit site's craft (all of -85, -45, 0, 85 left the craft in shadow), so no sun-high orbit picture could be taken.

## 3. Numbers (modded copy `ksp-nf`)

| Check | Result |
|---|---|
| parts with an unsupported module | **82 before, 64 after, of 928** (18 regained); module names 22 before, 20 after |
| look constraints | 11 of 11 parts (`ModuleAdvancedLookAtConstraint`), RCS emissive 7 of 7 parts |
| `glow` harness, pod + tank + `nflv-engine-ar1-1`, pad | 4 constraints found; rest pose within 0.002 degrees of the authored pose (the rule reproduces the authored aim); max aim error 1.24 degrees while the targets are moved sideways; rotators followed (turned 80 degrees); glow `failed: false` |
| `rcs` harness, quad block | 1 RCS emissive channel, position up to 0.92 while firing; 78 firing frames, puffs equal firing set |
| deploy with a 10 s clip (test) | held at 5 s (position 0.5), fires after 5.5 s; the default would have fired at 2.2 s |

Pictures (scratchpad of the session, sun not high: the pad shot is at elevation 60, the orbit shots are in shadow): `o5/glow-rest.png` (engine with its look-at links), `o14/effects-rcs-right.png` and `o14/effects-rcs-turn.png` (RCS block, lit nozzles).
