# 130-heating-lerp-from-config.md — The shock-temperature blend follows the shipped config

**Status:** DONE (2026-10-10). The recovery-temperature blend reads its Mach band and exponent from `Physics.cfg`.
**Branch:** `130-heating-lerp-from-config`
**Fixes:** known-bugs "Stock rocket loses radial batteries to ascent heating" (plans 128/129).

## Goal

The recovery temperature that drives part heating uses the blend `Physics.cfg` documents between its low-Mach and
high-Mach regimes, so an ordinary ascent no longer burns small exposed parts.

## Problem

Plan 129 measured a stock rocket's radial batteries crossing 1200 K at 38.4 km and Mach 3.3. The cause was plan 070's
[H] blend: linear over a hard-coded Mach 2–5 toward the shock temperature, giving 2,234 K against an 865 K stagnation
temperature.

`Physics.cfg` documents that blend with three keys, each with a comment:

| Key | Value | Comment |
|---|---|---|
| `newtonianMachTempLerpStartMach` | 2 | "The mach number at which to begin lerping … to the high-mach ones" |
| `newtonianMachTempLerpEndMach` | 5 | "by which only high-mach shock temperature and convective coefficient are used" |
| `newtonianMachTempLerpExponent` | 3 | "The exponent to the lerp value, powers >1 imply slow start fast finish" |

Plan 070 read the band's ends as an [H] choice and ignored the exponent.

## Solution

- `PhysicsConfig` reads the three keys (absent: 2 / 5 / 1, which is plan 070's blend).
- `PartThermalModel.RecoveryTemperature` takes them as optional arguments and raises the lerp fraction to the
  exponent. The session passes the config's values at both call sites (the thermal step and plan 119's canopy safe
  check).
- The low-Mach side stays the stagnation temperature [H]. The config's own low-Mach shock temperature
  (`newtonianTemperatureFactor` × speed) is not adopted. The convective coefficient is unchanged (070's
  `ConvectiveScale` × ρ × v, not the config's ρ^0.5 forms); recorded as the next step if heating needs more work.

## Outcome

- **Tests.** The corpus reads 2 / 5 / 3. At Mach 3.31 the cubic blend is ~1,100–1,350 K against ~2,230 K linear.
  Outside the band nothing changes. Plan 129's budget test now asserts the recovery temperature is under the battery
  limit; it asserted the opposite before.
  - `dotnet test`: Data 716, Sim 1977.
- **Live, stock Kerbal X**, `AscentToOrbitReport(80000, 80, 15)`: orbit 70.1 × 110.8 km, **no overheats** (before:
  both radial batteries destroyed at 38.4 km); hottest part 67 %.
- **Live, re-entry A/B**, the same setup on main and on this branch (Science Jr staged to its capsule, chute packed,
  70 km, retrograde):

  | Case | Main | Plan 130 |
  |---|---|---|
  | 2300 m/s, −3° | shield 1942 K, pod 408 K, ablator 37.6 % used | shield 1922 K, pod 383 K, 30.5 % used |
  | 3200 m/s, −10° | shield 2415 K, pod 350 K, 57 units used; barometer overheats | shield 2418 K, pod 340 K, 50 units used; barometer overheats |

  Re-entry above Mach 5 is unchanged; the tail through Mach 5–2 heats less. No survival outcome changed.
