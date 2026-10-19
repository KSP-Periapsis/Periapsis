# 369-jet-flameout.md - A jet flames out below 5 % of rated air thrust and relights by itself

**Status:** DONE (2026-10-19). Shared `sim/` plus the Godot head's resources panel (Unity frozen, not touched). **Owner decision** (after plan 368).
**Branch:** `369-jet-flameout`
**Evidence:** `tests/Periapsis.Sim.Tests/JetFlameout369Tests.cs`. The thresholds are `[H]` choices.

## The rule (one place: `sim/Resources/JetFlameout.cs`)

An air-breathing engine whose **air thrust** (`velCurve * atmCurve`, flow-capped, at full throttle, as a fraction of rated thrust: `JetThrust.AirScale`) falls **below 5 %** (`JetFlameout.FlameoutFraction`) flames out. It then produces **zero thrust**, burns **no propellant and draws no intake air**, and its **effects stop** (flame, shimmer, trail, sound). It is not a shutdown by the player: it **relights by itself** once the air thrust is back at **7 %** or more (`RelightFraction`; the gap is the hysteresis). Air starvation (empty intake buffer) still flames it out as before.

How each reader gets the one rule:

- State: `DemoFreePlaySession._jetFlamedOut` (part ids), updated each physics step by `StepJetFlameout` with `JetFlameout.Next(wasOut, AirScale)` at that step's air.
- Thrust and consumption: `ActiveEngines.BuildThruster(Groups)` stamps `JetEngineTerm.FlamedOut`; `JetThrust.EngineScale` returns 0 for it, and the physics already multiplies thrust and propellant flow (including the `IntakeAir` share of the mix) by the jet scale.
- Effects: the flamed-out ids are removed from the burning set, so `RenderPartSnapshot.EngineRunning` is false and the Godot head's plume, shimmer, trail, glow and sound (which reads it) stop with no head change; `FlightSoundDirector` plays the flame-out voice for an engine that stops with the throttle up.
- Readouts: the part window says `Engine: 0 / 130 kN [active] [Flamed out (thin air)]` and `Air thrust: flamed out (thin air)` (`PartEngineInfo.ThinAirFlameout`); the engine rows (`EngineReadouts`) read 0.
- Messages (plan 364): one `Flame-out: <vessel>` warning when the first jet flames out and one `Relit: <vessel>` when the last relights, only while the throttle is up (`MessageTexts.JetFlameout*`).
- Replaces plan 368's 1 % window-only label (`DemoFreePlaySession.JetFlameoutScale`, removed): the label is now the real state, at 5 %.

## Jet air readout instead of the intake buffer (coordinator follow-up)

A full intake buffer next to weak engines is misleading, so `IntakeAir` is **hidden** from the resources panel (`ResourceSummary.Build` skips it, which also keeps it out of the low-resource badge) and from the stage fuel bar (the mix names exclude it). The buffer stays in the sim (supply, draw, demand readouts and the intake part window are unchanged). In its place the resources panel shows one **JET AIR** row (`ResourceSummary.JetAir`, `ResourceRows.JetAirText`): the **lowest** air thrust across the lit jets as a percent of rated with a bar, `, n flamed out` when some are out, and `flamed out` when all are. The lowest was chosen over the average because it is the one that matters (the engine that is about to quit). Each jet's own part window keeps its `Air thrust: x % of rated` row.

## Alternators follow actual thrust (coordinator follow-up)

Firing a turbojet in orbit made electricity: `EngineThrustFractions` gave the alternator the *commanded* fraction (throttle x limit, or the spool output). A jet's fraction is now multiplied by its actual thrust multiplier of the step (`_jetThrustScale`: `JetThrust.EngineScale`, 0 when flamed out; 0 in vacuum because the `atmCurve` is 0 at zero density). Rocket engines with alternators (`ModuleAlternator` is on 25 engines, LV-N, Skipper, Mainsail, ...) are unchanged: their thrust follows the command in vacuum too, and they have no jet scale. Test `Alternator_follows_actual_jet_thrust_not_the_throttle`: Aeris at 150 km, 7.8 km/s, throttle 1 gives zero thrust and the same charge as throttle 0; the same flamed out at 40 km; at 5 km, 450 m/s the two alternators add between 1 and 10 EC/s.

## Measured (stock `Aeris 4A`, two turbofans, 700 m/s, full throttle, 250 m steps)

- Climbing: the engines flame out at **27.0 km**; thrust is under 1 N, nothing is in the burning set, the air demand reads 0, both part windows say flamed out, the summary has no `IntakeAir` row and `JetAir` is all flamed out.
- Descending: they stay out until **26.0 km** and relight there (thrust over 1 kN, burning again). One flame-out and one relight message.
- Side effect on plan 368's table: thrust now drops under drag at the flame-out (about 29.6 km), not at 36.6 km; `JetAltitude368Tests` allows 25 to 40 km.
- (Plan 368 saw the 1 % line at about 30 km; 5 % is lower, and the thrust there is about 2 kN of 260 kN rated.)

## Open question (intake air, for the owner's observation of the original)

Supply (`IntakeAir.K`, `UnitsPerSecond`) and draw (the engine's flow times its jet scale) both fall with the density, so the buffer stays full at every altitude (plan 368). Whether the original's intake air drains toward 0 before the flame-out is **not known**. Both rules are named and documented together in `IntakeAir` (remarks "The two rules to change together"), so an observation changes them there; the hidden buffer and the new row do not depend on them.

## Tests

`JetFlameout369Tests`: the rule and its hysteresis; the row text; the Aeris climb and descent above (install-backed, return early without one). `JetAltitude368Tests` now quotes `JetFlameout.FlameoutFraction`.

## Risk

| Concern | Impact | Mitigation |
|---|---|---|
| 5 % and 7 % are choices | Low | Two named constants |
| State lags one step (reads the last step's air) | Negligible | The air changes little in 1/60 s |
| The summary row hides a real resource | Low | Sim keeps it; the intake part window still shows it |
