# 444-commnet-dsn.md - The deep space network's values and the wiki's CommNet rules

**Status:** IMPLEMENTED (2026-10-20), branch `444-commnet-dsn`. Shared `sim/` plus one Godot input change (Unity frozen, ADR-017). Owner pre-approved the plan and asked for it overnight; the one source is the wiki's CommNet page notes the owner opened (secondary source, every figure `[P]`, https://wiki.kerbalspaceprogram.com/wiki/CommNet). Builds on plans 425, 428 and 429 (the network was off by default because the DSN powers were not recorded). Record: [`docs/38`](../38-communication-network.md) section 9; roadmap [`commnet/README.md`](commnet/README.md).

## Goal

Finish CommNet with the values the earlier plans lacked: the three DSN powers, the wiki's range, combination, signal and relay rules, the difficulty presets and the signal-loss control rules, with sim tests on the wiki's worked example.

## What changed

- **DSN power** by tracking station level: 2 Gm, 50 Gm, 250 Gm (`FacilityLimitsTable` rows, source `[P] <url>`; the DSN modifier still scales them; a limits file still overrides).
- **Combination** (`AntennaCombination`): the set's exponent is the power-weighted mean over the combinable antennas (was: the strongest member's); the default exponent for a config that states none is 0.75 (was 1). Antenna powers, combinability and exponents are read from the install's part configs at run time (the 88-88 dish states power 1e11, combinable, no exponent).
- **Own link versus relay**: `VesselAntennaSummary.Own` combines direct and relay antennas for the vessel's own link (`BestCombinedMetres`, which `BuildCommNodes` uses); what it relays for others stays the relay group alone.
- **Signal**: the shipped curve is `(3 - 2x) x^2` (`strengthCurve` 1 `[P]`); a path multiplies its hops (unchanged); range `sqrt(Pa x Pb)` (unchanged, checked).
- **Presets** (`DifficultyPresets`): network on for Normal, Moderate and Hard, off for Easy; range modifier 1, 0.8, 0.65; occlusion vacuum 0.9, 1, 1 and atmosphere 0.75, 0.85, 1; require signal and plasma blackout off, DSN modifier 1, extra stations on. `ForMode` (a session without a difficulty, a stored game without one) keeps the network off, and a stored `difficulty` without the `commNet` object reads as off, so existing games play as before.
- **Signal loss** (`ControlRules`): partial control (an uncrewed vessel without a connection, "require signal" off) is the stability assist's lock and a throttle of zero or full (`ControlAction.ThrottleFullOrCut`, `PartialThrottle`; a throttle left where it was holds), with no manoeuvre nodes; none (require signal on) is nothing; a crewed vessel without a connection and without a pilot aboard cannot create or delete nodes (`NodeRefusal`, `ManeuverControlRefusal`, `RemoveSelectedManoeuvre`). Staging, translation and the other action groups under partial control are not in the wiki: kept refused `[H]`. The Godot flight input passes the full-throttle and cut keys in partial control and says why the up and down keys do nothing.

## Not done

The science transmit bonus (up to +40 % at full signal, the curve is not given `[H]`), the extra stations' power when disabled (the wiki calls it circumstantial), plasma blackout (as before).

## Verification

`CommNetDsn444Tests` (the worked example: two 88-88 dishes 1.68e11, the level 3 range 2.05e11 m, the signal at 73.4 Gm 0.707, through the solver as well; the install's 88-88 cfg read at run time; combination by count and with mixed exponents; own link versus relay; the curve table; a two-hop product; the preset block by name; a session given each preset's difficulty). Existing CommNet, facility and difficulty tests updated where a figure moved (the linear hand-solved geometry now selects the linear curve by name). Full `dotnet test Periapsis.Sim` with `PERIAPSIS_KSP_INSTALL` set, `sim/` built for net8.0 and netstandard2.1, `godot/` built.
