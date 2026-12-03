# 1680: modhost breadth 3 (a mod's autopilot flies the craft through our controls; census and per-mod status)

Branch `1680-modhost-breadth-3` from `origin/experimental-native-modssupport` (ADR-020, experimental branch only), squashed onto it.
Task doc: `1680-modhost-breadth-3-task.md`. Follows plan 1663. Plan 1673 (the aerodynamics mod's forces) ran in parallel; nothing here touches it.

## Goal
Breadth, no performance work: the owner plays this branch with the corpus's mods. Rank what still throws or misses members by how visible it is to a
player, and fix the most visible: first the autopilot mod (MechJeb2) flying the craft through our controls, which until now drew its windows and readouts
but whose steering reached nothing.

## Sources
The modder API reference (the control state's members, the vessel's autopilot and fly-by-wire callbacks, their per-frame order), the mods' logs and the
harness's recorded windows and controller fields (reflection over the running mod's own objects, `NativeModuleProvider.DumpModuleItem`). No decompiled
source, no original or engine-vendor assembly opened.

## Design and findings
- **The fly-by-wire pass [C].** Nothing ever called a vessel's `OnFlyByWire` or `OnAutopilotUpdate`: the stand-in fields existed (plans 1642, 1648) so the mods
  bound, but their steering went nowhere. After its world tick the provider now builds a control state from the pilot's controls, runs those callbacks in
  that order (each guarded), and keeps the result when it differs from the pilot's (`AutopilotCommand`); the session applies it to its next step, before
  control authority (a craft without power or connection refuses an autopilot as it refuses the player), and the next pass starts from the pilot's own
  controls again, not the autopilot's (`_pilotControls`). `ModAutopilotTests` (fixture mod addon that pitches up and sets the throttle): 2/2.
- **Why the autopilot commanded nothing, in order [C, each from the harness's dump of its controller].** (1) its gains were NaN (`Math.Sign(NaN)` thrown 96
  times): the controlled part had no torque source, as `ModuleReactionWheel` was not a companion stand-in; (2) with torque, it still commanded 0: `vessel.MOI`
  was zero (now our scalar moment of inertia in t·m² on each axis [H: the sim keeps no tensor]); (3) its target was fixed in its frame: `obt_velocity`,
  `north` and `east` were never mirrored (now the inertial velocity and the local directions through the world map); (4) it never braked: it read no turn
  rate (`rb.angularVelocity` of the parts), and then the wrong sign of it.
- **Signs [C for pitch, yaw and the rate; P for roll].** Four runs of the attitude hold with each pitch/yaw sign choice, the rate as mapped: only pitch
  negated and yaw kept approached the target (75 to 51 degrees before overshooting); the others held at 92 or grew. With that choice the hold still
  overshot, commanding one direction throughout; negating the turn rate (an axial vector through the reflecting body-to-assembly map) closed the loop:
  the commands now reverse as it nears, and the error falls steadily (88 to 48 degrees in 20 s). Roll is passed with the same pattern, not measured (the
  orbit-normal hold does not roll).
- **It turns slowly [H].** The mod sizes its commands from torque over inertia; our scalar inertia on every axis and our rate-command controls (a control
  axis is a turn rate the sim holds, not a torque fraction) make it ask for little. A per-axis inertia from the sim would speed it; not done.
- **`Vector3d.ToString`** prints its components (the dump showed only the type name).
- **The alarm clock's folder** in the corpus is `TriggerTech`, not `KerbalAlarmClock` (the harness's mod list).
- **The orbit readout's first click** is lost in about half of the runs (seen before this plan: 2 of 6); the harness clicks once more and says so
  (`orbitInfoSecondClick`) [H: cause not found].

## Census and per-mod status
In the task doc's Runs. The DLLs that still miss members are not the visible ones: they are mods the layer deliberately does not run from their DLLs
(planet pack, visual mod, texture loader, the community fixes' Harmony patches) or optional integrations whose other mod is not in the corpus.

## Outcome (2026-11-15)
See the task doc's Runs.

## Not done
- The autopilot's ascent and landing guidance (staging through the stand-in, its throttle limits) not driven by a harness mode; only the attitude hold is measured.
- Roll sign measured; per-axis inertia.
- SCANsat's drop-downs with the pointer fix: still no harness mode drives them.
- The cause of the lost first click on an autopilot menu entry.
