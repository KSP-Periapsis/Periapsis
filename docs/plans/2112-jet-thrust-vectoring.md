# Plan 2112: jet thrust vectoring and the F119's visuals

**Status:** done on branch `2112-jet-thrust-vectoring` (from `experimental-native-modssupport` at fc5f4908); not merged.

## Problem

Owner, 2026-11-30, in game:

1. "the nozzle doesn't swivel when steering" (B9's F119), and "J-404 should also use thrust vectoring animation? It does change from dry to wet, but it does not vector."
2. The F119's Dry/Wet switching changes thrust but "I can not see any visual changes": `ModuleB9AnimateEngineMultiMode` (`jet_engine_f119_throttle`) does not play,
   `ModuleB9AnimateThrottle` (`jet_engine_f119_heat`, engine Wet) does not glow, and the Wet afterburner effects may not show.
3. "the exit nozzle of the engine is square while we have a circle behind it" (a round, soft plume behind a square nozzle).

## Causes

Measured with `tests/Periapsis.Sim.Tests/JetGimbalTests.cs` and `-harness gimbal-sense` (Thunderbird, one stock J-404, on the runway; the modded copy with a Thunderbird whose engine
is swapped for the F119, `-mods B9AnimationModules,B9PartSwitch,B9_Aerospace,SmokeScreen`).

**Item 1, stock (a): the sim is fine.** A J-404 plane flown at 3 km / 200 m/s with the pitch stick held swings its nozzle to the 10 degree stop in 1.25 s (8 deg/s), with the
assist on or off, and the gimbal makes 56.9 kN m about the centre of mass (yaw stick: 10 degrees, same torque). Nothing in the control law skips a jet. The torque is real
(`ForceSnapshot.GimbalTorque`).

**Item 1, stock (b): the drawn nozzle did not follow its gimballed point on most frames.** The J-404's `Gimbal` transform draws nothing; its `Nozzle` mesh follows the child
`NozzlePoint` through `FXModuleConstrainPosition` (position only, as the config says: `matchRotation = false`, so the original's nozzle slides, 0.11 m at 10 degrees, and the plume
swings with the thrust transform). The head applied that constraint before the glow, and the glow's motion channels (the nozzle's three `FXModuleAnimateThrottle` clips) write the
nozzle's transform after it. In a run the node sat on its target only in a few frames: with the yaw held at 10 degrees the target was carried 0.109 m and the nozzle 0.000 m
(a pitch hold followed, by luck of the clip's write cadence). Fix: `VesselNodes.PosePart` applies the part's constraints after the glow. Also on `main` (the order is plan 295/732's).

**Item 1, F119 (sim): the nozzle's range was 0.** B9's `ModuleGimbal` has `gimbalRange = 0` and `gimbalRangeXP = 20` (pitch only: "extreme pitch authority", roll from several
engines). `EnginePartData.TryParseGimbal` read `gimbalRange` alone, so the cone was 0, the mount had no capacity and the command stayed 0 (measured: 0 degrees under full stick).
Now `GimbalSpec` has per-axis half-ranges (`gimbalRangeXP/XN` for pitch, `YP/YN` for yaw: the larger of a pair, else the uniform range; the same reading as the part window's range
text, plan 1514), `FlightControls.GimbalMount` carries them (`PitchCone`, `YawCone`; every stock engine is a uniform cone and unchanged), the capacity, the deflection angles, the
release limit and the stress pass use each axis's own range, and the pose clamps per axis. [H: the larger of XP/XN is a symmetric range; the original may swing only one way.] Also on `main`
for any config with those keys.

**Item 1, F119 (drawn):** its thrust transform draws nothing; the nozzle plates (`plate1_holder`, `plate2_holder`) follow `lookatfx_target1/2` by rotation (`FXModuleConstrainPosition`,
`matchRotation = true`). With the range fixed they turn with the target: 10.18 degrees at the stop, 0.000 degrees of error.

**Item 2, clips never found (host, branch only).** The native host read a part's animation clips only from `MODEL` nodes. The F119 names its model with the legacy `mesh = model.mu`
key (plan 1638 fixed the model objects for that key and left the clips out), so B9 Animation Modules logged `Cannot find animation named 'jet_engine_f119_throttle' on part ...`
(and `_heat`) and played nothing. `NativeModuleProvider.Clips` now falls back to the shared model path rule.

**Item 2, the mode (host, branch only).** The stand-in `MultiModeEngine` kept the config's first mode whatever our sim ran: a craft saved in Wet (or a player's switch) lit our Wet engine while
the host's Dry module was the running one, so Wet's heat clip, Wet's `power_wet` flame and its throttle clip belonged to a module that never ran. `VesselSnapshot.SecondaryModeParts`
(from the vessel's engine modes) now sets the stand-in's mode (`MultiModeEngine.PeriapsisSetMode`) before the ignition sync.

**Item 3, the round plume was our fallback (also on `main`).** The F119's effects are SmokeScreen's `MODEL_MULTI_SHURIKEN_PERSIST` entries. `EngineEffects.Resolve` counted only the original's
three particle kinds, saw "no particle entry" and fell back to the propellant style (`IntakeAir` gives the air-breathing orange cone with a round disc at the exit), drawn beside the
mod's own flame and smoke: the circle behind the 2D nozzle. `EngineEffects.IsParticleEntry` also accepts the SmokeScreen kinds, so the engine's declared exhaust (no flame style of ours:
the mod's code draws it) is all that shows.

## Changes

- `godot/Scripts/VesselNodes.cs`: constraints applied after the glow.
- `data/Parts/EnginePartData.cs`, `sim/Physics/FlightControls.cs`, `sim/Presentation/DemoFreePlaySession.cs`, `.Stress.cs`, `PartPoseRules.cs`: per-axis gimbal ranges.
- `sim/Presentation/EngineEffects.cs`: SmokeScreen's particle kinds count as declared particles.
- `modhost/Runtime/NativeModuleProvider.cs`, `modhost/Stubs/Assembly-CSharp/Engines.cs`, `sim/World/ExternalModules.cs`, `DemoFreePlaySession.ExternalModules.cs`: clips of a `mesh =` part, the stand-in's engine mode.
- `godot/Scripts/Harness/Flight/GimbalSenseCheck.cs`: reads an engine with no drawn bell through its constraints (position or rotation), a pitch-only nozzle's yaw phase is "not applicable";
  reports the nozzle node, target and the follow error, and a constraint trace.
- Tests: `JetGimbalTests` (J-404 under pitch and yaw sticks, assist on and off, torque; a pitch-only mount has no yaw capacity), `EnginePartDataTests.TryParseGimbal_per_direction_range...`,
  `EngineEffects357Tests.A_jet_whose_effects_are_a_mods_particle_kind_gets_no_plume_of_ours`, `modhost/Tests/B9JetEngineTests` (F119 clips found, the Wet heat clip and flame play, no exceptions).

## Outcome

- Stock J-404 (`gimbal-sense`, Thunderbird, runway): before, the yaw phase held the target 0.109 m out and the nozzle at 0.000 m, the pitch phase followed only when the clip happened not to write; after, `followErr` 0 in every
  traced frame, both phases pass (Kerbal X `gimbal-sense` still passes, 2 of 2). Sim: nozzle 10.00 degrees under the pitch stick (assist on and off), 10.00 under yaw, 56.9 kN m.
- The control law is unchanged for every stock engine (uniform cones), so `PlaneHandling355Tests`, `PlaneAssistEnvelopeTests`, `AssistHoldGuardTests`, `ControlHandover2083Tests`, the gimbal tests pass
  (105 of 105); the quick tier passes (Data 1392, Sim 6277, ModHost 570, 0 failed).
- F119 under the native host (`gimbal-sense`, modded copy): pitch command 7.8 degrees, 58.5 kN m of gimbal torque, yaw 0 (pitch only); both nozzle plates turn with their targets (10.18 degrees, error 0.000);
  no `Cannot find animation` and 0 mod exceptions. Wet: heat clip at 0.87 and throttle clip at 0.69 after 8 s at full throttle (Dry: heat 0.00); an orange afterburner flame in the direction of the swung nozzle
  in Wet, none in Dry; no round cone or disc.

## What still does not work

- The J-404's own nozzle only slides 0.11 m (position-only constraint, as in the config); the swing the player sees is mostly the plume.
- Whether the original swings the F119 one way only (XP) is not known; the range is symmetric here.
- The F119 heat clip glows through the host's clip state; its look beside the original was not compared.
