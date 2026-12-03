# 1886: one complete MechJeb ascent, Kerbal X (native mod host)

Branch `1886-mechjeb-full-ascent`, from `1880-mechjeb-sim-links` (5c432402, which holds the plan 1872 `ManeuverNode.GetBurnVector` cutoff fix). Not pushed, not merged. No code change.

## Goal

Fly one full MechJeb ascent with the Kerbal X (the plan 1870/1872 scenario) and report circularisation start, cutoff, final apoapsis and periapsis.
Target: periapsis above 70 km, apoapsis 80 to 120 km.

## Setup

- Install `<modtest-install>` (read only). `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_QUALITY=0`,
  `PERIAPSIS_MODHOST_NATIVE_MODS` and `-mods` both the 60-entry list (GameData minus `Squad`, `SquadExpansion`, `ModuleManager.ConfigCache`,
  `ModuleManager.ConfigSHA`, `ModuleManager.Physics`, `ModuleManager.TechTree`, `Custom_FARAeroData.cfg`; includes `999_Scale_Redist.dll` and `ModuleManager.4.2.3.dll`).
- Launch: `-harness editor-part-mods -mods-parts 0 -mods-flight-computers 1 -mods-autopilot ascent -mod-log info`, `--max-fps 30`,
  `--audio-driver Dummy`, `--log-file`, fresh `-saves`, `-content-settings`, `-game-settings`, TEMP/TMP under `C:/tmp/p1886-*`.
- Build: `dotnet build godot/Periapsis.Godot.csproj` in the worktree: 0 warnings, 0 errors.
- The install has no `PartDatabase.cfg` (the harness logs "PartDatabase.cfg not loaded ... most parts will have no drag data"). Not changed here, as the install is read only.

## Run 1 (the only full run)

Wall clock 07:42 to 08:08 (26 minutes). The run ended by its own clock when the craft hit the ground, not by the 45-minute cap; exit 1 from the
scenario's own check (`no mod exception: 46; the ascent raised the apoapsis above the atmosphere`).

| Game UT (s) | Event (`[ascent-sample]`) | ap (m) | pe (m) | thrust | stage |
|---|---|---|---|---|---|
| 11694 | Lift-off sampling starts | 96 | -598,435 | 2392 kN | 6 |
| 11799 | Apoapsis reaches 80 km, throttle 0 (coast) | 80,000 | -439,109 | 0 | 3 |
| 11831 to 11931 | Coast, apoapsis holds 80.0 km | 80,04x | -438,8xx | 0 | 3 |
| **11933** | **Circularisation burn starts** (throttle 1.00, 1500 kN) | 80,079 | -440,182 | 1500 kN | 3 |
| 11934 | Attitude error jumps to 38 deg, rate 0.41 rad/s, pitch and yaw commands flip sign | 80,413 | -445,066 | 1500 kN | 3 |
| 11954 | | 125,476 | -499,178 | 1500 kN | 3 |
| 11960 | | 166,823 | -501,682 | 1500 kN | 3 |
| 11973 | | 393,978 | -415,969 | 1500 kN | 3 |
| **11984** | Apoapsis maximum in the run | **466,336** | -376,474 | | 3 to 1 |
| ~11975 to 11981 | Stage 3 burns dry, autostage drops it; stage 1 (250 kN) keeps throttle 1.00 | 460,505 | -376,474 | 250 kN | 1 |
| 11996 | | 147,264 | -385,172 | 241 kN | 1 |
| 12003 | Periapsis below ground, apoapsis falling | 15,303 | -511,322 | 229 kN | 1 |
| 12093 | Last sample: 116 m above ground, craft lost | 560 | -596,433 | 0 | 0 |

- **Circularisation start:** UT 11933 (the apoapsis at 11931 plus about 2 s, the same as plan 1872).
- **Cutoff:** none. The burn did not end on the remaining delta-v. Throttle stayed at 1.00 until the burning stage ran out (about 11975 to 11981).
- **Final apoapsis / periapsis:** 560 m / -596 km (the craft crashed; no closed orbit).
- **Heading:** 90 deg during the coast, 305 to 360 deg early in the burn (the attitude swung through 0), 28 to 36 deg on the descent.
- **Result against the target:** not met. Periapsis never went above 0 in the burn (it was -440 km at the start and -500 km at 11955). Apoapsis peaked at 466 km.
- `modExceptions` 46 to 48 across the run; no new mod exception class in the burn. `blankParts=0`.

## Analysis: why the burn overshoots

What the run shows (from the `ctl=[...]` fields of the burn samples, 11934 to 11960):

1. **The thrust torques the craft off its burn attitude.** At ignition the attitude error goes from about 1 deg to 38 deg in one sample and
   the body rate reaches 0.41 rad/s. The craft's centre of mass is off the thrust line, so 1500 kN gives a large torque.
2. **The attitude controller never recovers during the burn.** The error stays between 26 and 63 deg for the whole burn. The pitch and yaw
   commands flip between +1 and -1 each sample (a bang-bang limit cycle, as plan 1683 noted). `_actuation` and `_controlTorque` sit at the
   limit, and `wheelTorque` is at the 15,000 limit in each axis (`wheelTorque=(-15000,15000,15000)`).
3. **So the thrust is not along the node.** Orbital energy rises in the wrong direction: the apoapsis climbs from 80 km to 466 km, and the
   periapsis falls from -440 km to -500 km instead of rising. A burn along the node would raise the periapsis first.
4. **The remaining delta-v was never driven to zero.** The 1872 fix makes `GetBurnVector` the remaining burn (planned orbit against the
   current one). With the thrust misaimed, the current orbit never reaches the plan, so the 0.1 m/s cutoff never fires. The stall test
   (no progress for a second) and the 90 degree turn test also did not end the burn in this run. The burn ended only when the stage was dry.

**Not measured:** the remaining delta-v values over the burn. The run logs no `GetBurnVector` output and the `[ascent-sample]` lines do not
include the node's remaining burn. This was not added, because the attitude failure above already explains the overshoot and the owner
allowed at most one more rerun.

**Not identified:** why the attitude controller cannot hold under thrust (the torque from the thrust offset, the controller's rate limit
`_maxAlpha`, or the stand-in's wheel model). The controller's `OmegaTarget` reads `[NaN, 0, NaN]` on every burn sample; whether that
NaN is a cause or a side effect is not known.

## Speed

- The run runs at about 0.2 to 0.25 flight seconds per wall second with `PERIAPSIS_QUALITY=0` and `--max-fps 30`, so the 282 s from lift-off to circularisation took about 20 minutes.
- Not tested in this plan: `-physics-hz` (a pinned rate) and a lower frame rate. The run was not repeated, so no speed comparison exists.

## Not done

- No fix. The attitude cause above is not yet identified, so a change to the controller or the cutoff would be a guess.
- No second run (the owner's limit was one rerun, and the analysis did not justify one without a fix).
- The remaining delta-v trace over the burn is not measured (see Analysis).
- The 1870/1872/1880 claim that the cutoff fix ends the burn is not confirmed by this run: the burn did not end on the remaining delta-v.

## Next step

Find why the attitude controller saturates at ignition (log the thrust offset torque and the wheel torque from `CraftAssembly` against the burn
direction, and the `_maxAlpha` limit), and add a remaining delta-v trace to `[ascent-sample]` (`ManeuverNode.GetBurnVector` value per sample) so the
next run shows the cutoff directly.
