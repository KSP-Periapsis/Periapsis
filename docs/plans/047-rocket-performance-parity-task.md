# 047 task — rocket performance parity

Plan: `047-rocket-performance-parity.md`. Branch: `047-rocket-performance-parity`.
Stop before committing. C# 9 in `unity/Assets/**`. No float `==`.

## Block 1 — headless can fly an install craft
- [x] `tools/Headless`: when `--craft` is given with an install root, load parts + resource densities
      from the install instead of requiring `--parts`.
      Loads `GameData/*.cfg` via `PartCatalogue.FromDirectory`, converts part masses t→kg,
      loads resource densities via `ResourceDefinitionConfig.DensitiesFromDirectory`.
- [x] Fly `launch.craft` straight up, full throttle; record burn time, fuel left per resource at
      flameout, pad thrust, speed/altitude at flameout, apoapsis.

**Flight results (headless, `--surface --physics --atmosphere --no-handoff --burn-seconds 120`, dt 0.1):**
Caveat: this run uses the demo solar system and synthetic aero (`Cd=0.2 A=0.001`), so drag is ~0 and the
atmosphere reports no pressure (vacuum Isp throughout). It verifies the propellant mix only — not drag,
not Isp(p).

| Metric | Reference | Periapsis headless |
|---|---|---|
| Wet / final mass | 6.84 t / 2.84 t | 6840 kg / 2840 kg |
| Burn time | ~58 s | 58–60 s (both propellants 0 at flameout) |
| Speed / altitude at flameout | ~1950 m/s, ~45 km | 2202 m/s, 56 km — ≈ drag-free ideal, **not** a parity result |

## Block 2 — propellant mix
- [x] `SimpleThruster`: list of (propellant, mass fraction); single-name ctor = one-entry mix.
- [x] Unit ratio → mass fraction uses resource densities.
- [x] `ResourceInventory`: mix-aware "burn time available" and "drain mix" helpers.
- [x] `PoweredPhysics`: all three step paths drain every propellant; t_fire = min over propellants.
- [x] `DemoEngineModule.TryCreateStockThruster`, `ActiveEngines.BuildThruster`/`CombineGroups`/
      `LiveGroups`/stage status, `BurnEstimate`, `DemoFreePlaySession` fuel-out checks: use the mix.
- [x] Tests: `PropellantMixTests` (ratio→mass fraction, joint depletion, one-empty starves, single-propellant unchanged).
- [x] Review fixes: `HasDrainablePropellant` requires *every* propellant; `DemoFreePlaySession` passes densities when building `_thruster`; combined thrusters use ṁ-weighted Isp.

## Block 3 — Isp vs pressure
- [x] Thruster carries both Isp endpoints (vacuum + sea-level); fixed mass flow; thrust = Isp(p)·g0·ṁ.
- [x] Powered steps evaluate at the ambient pressure (atm) from the existing atmosphere sample; vacuum = current behaviour.
- [x] Tests: `Isp_FollowsPressure_WithFixedMassFlow` at p = 0, 0.5, 1. Not yet verified in a real-atmosphere flight.

## Block 4 — re-fly
- [x] Re-flown in the Editor (flight-log.csv, 2025-09-25): ignition UT 9.3 → flameout UT 67.7 = **58.4 s** burn;
      thrust **168.5 kN at pad → 208.9 kN at 20.9 km** (Isp(p) working); flameout at 20.9 km, 831 m/s surface
      (reference ~45 km, ~1950 m/s). Residual gap is **drag**: 25 kN at 150 m/s/1 km, 117 kN at 330 m/s/5.7 km,
      ~95 kN at 800 m/s/20 km — about half the thrust for most of the burn. Implied CdA ≈ 2–4 m² for a 1.25 m
      stack. Out of scope here → plan 048.

## Block 5 — editor readout
- [x] `e.Mass` confirmed in tonnes; `ThrustHUD.MassFromEntries` now converts to kg (×1000).
- [x] Headline sea-level TWR, vacuum alongside; Δv SL and vac shown.

## Block 6 — wrap up
- [x] `dotnet test Periapsis.sln` green (1172/1172 sim tests; 1 Data test fails identically on `main`); `powershell -File unity/sync-plugins.ps1` done.
- [x] Update `docs/00-project-plan.md` with the numbers. Stop — do not commit.
