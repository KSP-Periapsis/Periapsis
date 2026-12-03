# 1897: MechJeb's circularisation node was 1186 m/s where the orbit needs 933 m/s (stand-in TrueAnomalyAtT)

Branch `1897-mechjeb-circularise`, from `1894-mechjeb-ascent-after-gimbal` (fcf7a163). Not pushed, not merged.

## Goal

Plan 1894's full ascent reached orbit (periapsis 79.9 km) but apoapsis went to 236 km, target 80 to 120 km. The planned circularisation
node was 1186 m/s, and vis-viva on the pre-burn orbit needs about 930 m/s. Find the wrong input MechJeb reads, fix it, and confirm with one
full ascent that ends with a closed orbit, apoapsis and periapsis inside the target.

## Cause: a modhost stand-in, not core sim

MechJeb's circularisation (`MuMech.OrbitalManeuverCalculator.DeltaVToCircularize(Orbit, UT)`, read from the DLL's IL) does this:

1. `OrbitExtensions.RightHandedStateVectorsAtUT(o, UT)`: `obt = o.getObtAtUT(UT)` (the time since periapsis), then
   `tA = o.TrueAnomalyAtT(obt)`, then `o.GetOrbitalStateVectorsAtTrueAnomaly(tA, UT, ...)`.
2. `Simple.DeltaVToCircularize(mu, r, v)` on that state.

`Orbit.TrueAnomalyAtT(T)` takes T as the time since periapsis (the value `getObtAtUT` returns). The stand-in
(`modhost/Stubs/Assembly-CSharp/FlightComputers.cs`) instead computed the mean anomaly as `meanAnomalyAtEpoch + n * (T - epoch)`, so it read T as
a UT. The state MechJeb took was therefore a point somewhere else on the orbit, set by the epoch. The circularisation delta-v on this orbit is
a function of that point: it is -1413 m/s at periapsis and +933 m/s at apoapsis, so a point off the apoapsis gives a wrong burn. The live run's
node (1186 m/s) is one such point; its exact value depends on the epoch.

Only the modhost stand-in is wrong. `sim/` computes the HUD's apsides from `TwoBody.ElementsFromState`, which the live run agrees with (the
sim's apoapsis 236 km matches the stand-in's). The core sim needs no change and nothing needs porting to `main`.

## Probe (the numbers)

`modhost/Tests/MechJebCircularise1897Tests.cs`, the ascent's apoapsis state (80 km altitude, periapsis -456.4 km, Kerbin mu 3.5316e12,
radius 600 km), UT 0 with the epoch at that UT:

| Quantity | Value |
|---|---|
| Stand-in `a`, `e`, `ApR`, `PeR` | 411,807 m, 0.651259, 680,000 m, 143,614 m (`ApA` 80,000 m, `PeA` -456,386 m) |
| Stand-in position and speed at the UT | r 680,000 m, v 1,345.81 m/s (hand vis-viva 1,345.81) |
| Vis-viva burn at apoapsis (circular 2,278.93 minus 1,345.81) | **933.12 m/s** |
| MechJeb `DeltaVToCircularize` before the fix (epoch 0) | **1,413.36 m/s**, the periapsis point (RightHanded state r 143,614 m, v 6,372.28 m/s) |
| `TrueAnomalyAtT(getObtAtUT(UT))` before the fix | 2 pi (periapsis), should be pi (apoapsis) |

## Fix

`modhost/Stubs/Assembly-CSharp/FlightComputers.cs`, `Orbit.TrueAnomalyAtT(T)`: the mean anomaly is `n * T` (wrapped to 2 pi), not
`meanAnomalyAtEpoch + n * (T - epoch)`. A doc comment records the argument's meaning.

## Tests

- `The_true_anomaly_at_a_time_since_periapsis_is_the_one_at_that_time` (no install): at the apoapsis, `TrueAnomalyAtT(getObtAtUT(UT))` is pi
  within 1e-6 and the position is `ApR` within 1 m, with the epoch at 11,906 s.
- `MechJeb_circularise_at_the_ascent_apoapsis_is_the_vis_viva_burn` (`ModCorpusFact`, installs MechJeb2 through the loader): MechJeb's own
  `DeltaVToCircularize` on that state is 933.12 m/s within 0.5 m/s.
- Quick tier: `dotnet test modhost/Tests/Periapsis.ModHost.Native.Tests.csproj --filter "Tier!=Install&Tier!=Slow"`: 293 passed, 1 skipped.
  `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"` (with `PERIAPSIS_KSP_INSTALL`): Data 1335 passed, ModHost 293 passed
  (1 skipped), Sim 6194 passed (1 skipped).
- Build: `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.

## Full ascent after the fix

Run: `-harness editor-part-mods -mods-parts 0 -mods-flight-computers 1 -mods-autopilot ascent -mod-log info`, the 62-entry list of plan
1894, `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_QUALITY=0`, `--max-fps 30 --audio-driver Dummy`, `-install` = KSP-modtest (read only), fresh
`-saves C:/tmp/p1897-saves-1`, `-content-settings C:/tmp/p1897-cs-1.cfg`, `-out C:/tmp/p1897-run1`, `--log-file C:/tmp/p1897-run1/godot.log`.
Started 10:48, still running at 11:05 when this was written (its sample span runs to UT 13494). Every number is from the `[ascent-sample]`
lines of that log.

| Quantity (game time, `[ascent-sample]`) | Plan 1894 (before) | This run (after the TrueAnomalyAtT fix) |
|---|---|---|
| Ascent cutoff (stage 3) | UT 11797, ap 80001 m | UT 11819, ap 80034 m, pe -390 km, thrust 0 |
| Circularisation node, first reading | 1186.00 m/s (ignition 11907, `remainingDv` 1148.66) | **929.07 m/s** (ignition 11933, `remainingDv` 929.07) |
| Burn (1500 kN, stage 3) | 11907 to 11942 | 11933 to 11958 (thrust 1148 kN at 11958, 0 at 11960) |
| Periapsis reaches 80 km | 79947 m at UT 11942 (after overshoot) | 79944 m at UT 11957 |
| Apoapsis during the burn | 80007 m at 11934, then 236 km | 80070 m at 11954, 80078 m at 11955, **96711 m at 11957**, 165925 m at 11958 |
| Settled orbit (final, UT 11960 to 12087) | pe 79947 m, **ap 236317 m** | pe 79944 m, **ap 176397 m** (steady from 11960) |

Target (pe above 70 km, ap 80 to 120 km): periapsis met in both runs; **apoapsis not met** (176 km here, 236 km before).

Attitude error through the burn stayed low (about 0.01 to 0.2 degrees, `err` in the samples); no staging in the burn.

### What the fix did, and what it did not

- The node is now 929 m/s, against 933 m/s from vis-viva on the same orbit (the probe). Before the fix it was 1186 m/s. The planned burn is right.
- The burn still overshoots: MechJeb's executor cut the thrust when the stand-in's `remainingDv` reached zero (256.71 m/s at about UT 11951,
  on a roughly 50 m/s-per-2-s slope), and by then the orbit was already at pe 80 km and ap 96 km at UT 11957. A 2 to 3 s overrun at
  1500 kN is about 80 m/s, and at the periapsis side of a 80 km apoapsis that moves the apoapsis by about 100 km.
- Cause (not fixed here, [H]): `ManeuverNode.GetBurnVector` (`modhost/Stubs/Assembly-CSharp/World.cs`, plan 1872) takes the remaining burn as
  the planned orbit's velocity minus the current orbit's velocity, both at the same time. Over a 25 s burn the two orbits are not at the same
  point, so the difference overstates what is left by tens of metres a second near the cut. A fix would compare the two velocities at the
  same point of the orbit (the planned orbit at the vessel's own true anomaly), or cut on the orbit's apoapsis against the target. This is a
  new plan, not a one-line change, and it is not verified.

The run was not stopped by hand at this writing: a stop command was refused by the permission check, so the harness process (started
10:48) keeps running until its own end.

## Not done

- The acceptance (ap 80 to 120 km) is not met: the settled apoapsis is 176 km after the burn overshoots (see the run section). The node's
  size is fixed; the cut is the open problem and needs its own plan.
- The sample span was not finished (UT 13494); the run was not stopped by hand (see the run section).
- The before-fix full-ascent number (ap 236 km) is from plan 1894 and is not re-measured here; the probe's before/after values above are the
  evidence for the cause.
- The MechJeb source was not cloned: AGENTS.md forbids reading outside the repository. The formula was read from the DLL's IL instead.
