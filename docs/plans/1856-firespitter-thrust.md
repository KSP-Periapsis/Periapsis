# Plan 1856: why the Firespitter wheel plane does not roll (engine probe, wheel contact)

Branch `1856-firespitter-thrust` from `1854-firespitter-wheels` (13da3135). Picks up the blocker of plan 1854: "the Firespitter propeller engine
produces no thrust at standstill in this harness run".

## Goal

Find which link gives no thrust (or no motion) on `tools/bench/firespitter-wheel-plane.craft` at full throttle after staging, fix the host cause if it
is one, and measure the 1854 wheel scripts.

## Done in this plan

| Item | Result |
|---|---|
| Per-part engine probe, `modhost/Runtime/NativeModuleProvider.EngineProbe.cs` | New. `PERIAPSIS_MODHOST_ENGINE_PROBE=<seconds>` (unset or 0: off, no cost) logs every 0.5 s of the first N seconds of steps, per Firespitter engine (`FSengine` and subclasses, read by reflection): `EngineIgnited`, `flameout`, `staged`, `requestedThrottle`, `maxThrottle`, `RPM`, `finalThrust`, `thrustPerTransform`, `thrustInfo`, `status`, `cause`, thrust transform count, each resource's `currentSupply`, the throttle the stand-in vessel holds, `atmDensity`, `TimeWarp.deltaTime`, whether the part is active, the part's own and the vessel pool's `LiquidFuel` and `IntakeAir`, the thrust direction (world and assembly), the body force the mod applied (before the host's filters), and the vessel's load the host hands the sim. With the probe on, each wheel part also logs its collider's brake and motor torque (N m), contact, rpm, spring, damper, travel, radius, the vessel's speed and `brakesEngaged`. Printed as `[modhost-native] probe t=...` lines in the godot log. |
| Hook | `NativeModuleProvider.Step` calls `ProbeEngines` after `CollectPartLoads`; `CollectPartLoads` records each body's force before its filters (`RecordEngineProbeForce`), only while the probe is on. |
| Unit tests, `modhost/Tests/EngineProbeTests.cs` | New (5 test methods, 13 cases): which modules are probed (FSengine and subclasses, not other classes), the probe window's parsing (off unless a positive finite number), reflection reads of base-class fields, and the invariant value text. |

No sim change is kept. The sim's wheel contact and the external-wheel path are unchanged by this plan (see the open cause below).

## What the probe shows (wheel-roll, 3 to 8 s, `-physics-hz 30`)

| Check | Value |
|---|---|
| Engine state | `EngineIgnited=True`, `flameout=False`, `staged=True`, `status=Running` from t=0 (the stage press fires `OnActive`) |
| Throttle the module reads | `requestedThrottle=1`, `throttle(vessel)=1` |
| Fuel and air | `LiquidFuel` pool 70 to 69.8 (the cockpit's), `IntakeAir` part 15/15; both supplies `currentSupply=1` |
| Spool-up | RPM +40 per s (`powerProduction`), `finalThrust=25`, `thrustInfo` 0.83 kN at 0.5 s, 4.2 kN at 2.5 s, 8.3 kN at 5 s (RPM/600 of 25 kN) |
| Direction | thrust is along the assembly nose (+Z) |
| Host hand-over | the mod's body force equals the vessel load the host returns (`bodyForceKn` = `vesselLoadAssemblyKn`/1000 to the 4th digit) |

So the engine is lit, fuelled, spools up and its force reaches the host; there is no gating bug in the stage, throttle, fuel or intake path. The
stock Firespitter rule takes 15 s to reach full RPM (`maxRPM` 600 at 40 per s), so thrust is small for the first seconds.

## The cause of no motion (open; not fixed here)

The plane does not move while the force is 1.6 to 8 kN. The contact log (`P1856` trace, a temporary sim print, not kept) shows:

- the two mains (`FSbiplaneGear`) carry 2 to 6 N each at full compression (0.055 m of travel), and the nose gear (`FSfighterLandingGear`) is not in contact;
- the hull points carry the whole craft weight (about 18 kN) and the craft rests on its belly.

The mains carry nothing because the stand-in hands the gear's file spring to the sim unchanged: `ExternalWheelDrive.SpringNPerMetre` is the
collider's `suspensionSpring.spring` = 0.1 (mains) and 1 (nose), and the external wheel path (`WithExternalWheels`) takes it as N/m. The stock wheel
rule is different: `WheelSuspension.SpringConstant` takes a dimensionless ratio (stock 24 to 144) times the rated load. With the hull resting on the
runway, the hull friction (μ 0.8 of the weight) holds the craft until the thrust exceeds about 13 kN, which is why the biplane (same gears) breaks loose
at about 9 s when the RPM reaches about 320 (13 kN).

An experiment with the stock spring and damper for the mod wheels (ratio 28, temporary, reverted) makes the mains carry the weight: the plane then
reaches 3.9 m/s and then lifts and hops (the nose gear off the runway, the body pitching up under the thrust). So the spring is one cause; the thrust
line (the engine at craft height 2.0 m, below the centre of mass) is a second one, not yet measured.

**The correct mapping of a Firespitter (Unity) WheelCollider spring to the sim's ratio is not known**, and the file value 0.1 cannot be used as N/m. This
is recorded as the open cause; a fix needs a measured reference (the stock Firespitter gear in the original game or the owner's observation of its
spring), not a guessed scale.

## Wheel scripts (1854), current branch build (no sim change)

Harness: `-harness physics-rate -rate-script <s> -site runway -craft tools/bench/firespitter-wheel-plane.craft -physics-hz 30 -mods
Firespitter,ModuleManager.4.2.3.dll,999_Scale_Redist.dll -install <modtest-install>`, `PERIAPSIS_MODHOST_NATIVE=1`, `--max-fps 30
--audio-driver Dummy`, `-mod-log info`, fresh saves and content settings under `C:/tmp/p1856-out`. (The 1854 document does not name the full mod
list; these are the three mods the owner named.)

| Script | Brake | Speed at start / end / max (m/s) | Distance in 10 s | Heading change | Note |
|---|---|---|---|---|---|
| wheel-hold | on | 0.52 / 0 / 1.17 | 0.53 m | -1.40 deg | The plane does not roll under thrust in these 10 s with or without the brake: the hold result says nothing about the brake |
| wheel-roll | off | 0.40 / 0 / 1.26 | 0.55 m | -1.37 deg | Same: the hull holds the plane through the first 10 s |
| wheel-steer | off, steer held, throttle cut at 10 m/s | 10.27 / 0 / 10.27 | 5.2 m | -0.38 deg | The 10 m/s is reached about 14.5 s after the throttle (the run is 24.5 s of sim time): the plane does break loose and roll; the steer gear is not grounded, so the steer has little effect |

Brake hold distance: not measurable yet (the plane does not roll at the brake's start). Roll speed and distance: 0.40 m/s to 0 and 0.55 m in 10 s
(before breakaway); the plane reaches 10 m/s after about 14.5 s. Heading change while steering: -0.38 deg in 10 s at 10 to 0 m/s with the nose gear off the
ground.

## Not done

- The mod wheel spring and the wheel contact (the cause above). The brake and steer fixes wait on it: the brake and steer have no effect while the
  plane rests on its hull.
- The thrust line against the centre of mass (the pitch-up seen with stiff mains).
- Wheel force readouts per gear in the physics-rate report.

## Verification

- `godot/` build: 0 warnings, 0 errors (`dotnet build godot/Periapsis.Godot.csproj`).
- Quick tier (`PERIAPSIS_KSP_INSTALL` set to the main install, `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): three `Passed!` lines,
  0 failed: Data 1335, ModHost.Native 200 (the 13 probe cases among them), Sim 6192 (1 skipped). 0 `warning CS` in the test build output.
- Harness runs: the probe and the three scripts above; run folders under `C:/tmp/p1856-out`, removed at the end.
