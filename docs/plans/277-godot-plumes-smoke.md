# 277-godot-plumes-smoke.md — Engine plumes, smoke and RCS in the Godot head (Godot step 8, part A)

**Status:** DONE with one open difference (2026-10-16). Plume, smoke and RCS puff rules shared and called by both heads; Godot plumes per nozzle, smoke and RCS puffs; harness `plumes`, `smoke`, `rcs` pass. The Unity readings of the smoke and RCS puffs were not taken before the change (see Outcome), and the centre engine's plume on the pad differs between the heads (`known-bugs.md`).

## Goal

In the Godot head every firing nozzle shows its plume, changing with throttle and with atmospheric regime (the same altitudes as
Unity), plumes stop at the ground, launches leave smoke that respects time warp and pause, and RCS thrusters puff when they fire.
The regime and emission rules are shared, so both heads switch at the same altitudes. Part B (plan 278): atmosphere shell, sky,
starfield, shadows. Roadmap step 8.

## Problem

- Unity: `EngineExhaustEffect.cs` (375), `SmokeEffects.cs` (431), `RcsThrusterVisualizer.cs` (412). Behaviour rules from plans 241 and
  251–255 (per-nozzle plumes from thrust transforms, regime by ambient pressure, plume length vs throttle, ground clipping (255),
  smoke emission rate vs thrust and its warp/pause behaviour, RCS puff from per-thruster commanded force).
- Rules that should be shared: which transforms emit and in which direction, regime selection and blend from pressure, plume length/
  width/intensity from throttle and pressure, ground clip length from height above ground, smoke emission rate and particle lifetime
  in sim time, RCS puff intensity per thruster. The sim already supplies per-engine thrust, pressure and RCS force.
- The Godot head draws no effects.

## Solution

- **`sim/Presentation/ExhaustRules`** (and `SmokeRules`, `RcsPuffRules`): pure functions from snapshot values (thrust fraction, ambient
  pressure, height above ground along the plume axis, warp, paused, per-thruster force) to effect parameters (regime weights, length,
  width, intensity, emission rate, lifetime, puff intensity). Unity's three effects call them; looks unchanged.
- **Godot:** per-nozzle plume nodes (shader cone/billboard stack driven by the parameters; Godot `GPUParticles3D` for smoke with
  emission and speed scale from the rules, paused with the sim; RCS puffs as short particle bursts), placed on the thrust transforms
  through plan 264's model-space helper. Looks need not match Unity.

## Verification

- **Unit:** regime switch pressure thresholds against plan 241's stated values; length at throttle 0/0.5/1; ground clip length equals
  height above ground when shorter than the plume; emission rate 0 when paused, scaled by warp as plan 253 states.
- **Godot harness `plumes`:** Kerbal X launch to 30 km: per-nozzle plume count equals firing nozzles; regime switch altitude equals
  Unity's (Unity harness reading via MCP, temp roots) within one frame's altitude change; at the pad plume length ≤ height to the deck.
  `smoke`: particle count stops growing while paused. `rcs`: a translate key fires the expected thrusters' puffs. Frame time recorded.
  Screenshots viewed.
- **Regression:** `dotnet test`; Unity offline compile; Unity plume/smoke harness readings unchanged; Godot `launch`, `ascent`.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Frame cost of particles | Medium | Measure; cap counts in the rules |
| Thrust transform direction under reflection | High | Use plan 264's helper; check plume points away from the bell |

## Outcome

- **Shared rules** (new, with tests): `sim/Presentation/ExhaustRules` (plume style from the propellants, nozzle radius from the thrust one nozzle makes, the regime by ambient pressure with the one switch at
  0.3 atm, spread, diamonds, intensity, length by throttle, the bell exit from model vertices, the ground clip, the thrust-transform name and maximum thrust of the engine module), `SmokeRules` (puffs per
  second by style, throttle and air; the sim time smoke runs in under warp and pause; the carry that turns a rate into whole puffs; the cap of 4000; the launch cloud; the puff specs) and `RcsPuffRules`
  (the larger of translation and torque duty, the exhaust opposite the push, 0.3 s fade, 0.5 m length). Unity `EngineExhaustEffect`, `SmokeEffects` and `RcsThrusterVisualizer` call them (the nested
  `PlumeStyle` enum became the shared one). **Tests:** Data 965 (unchanged), Sim 2659 -> 2679 (+20, `ExhaustRulesTests`: nozzle radius 0.3 m at 200 kN, the regime at 0.29/0.30/0.31 atm, length 2.88/5.04/7.2 m at throttle 0/0.5/1
  for a 0.3 m nozzle, spread 1.08/1.08/3.5 and diamonds 1.5/0/0 at 1/0.3/0 atm, the ground clip, the bell exit on a hand-made vertex list, style from propellants, smoke rate 25/40/6.25/0, step 0 while paused
  and 0.064 s at 4x for 16 ms, the carry 2, 3 and 0 puffs, the launch cloud 40 puffs/s, RCS duty and direction). `dotnet test Periapsis.sln` printed both `Passed!` lines (965 and 2679).
- **Unity before and after** (Editor over MCP, temp saves root, Kerbal X on the pad, `PlaceAtAngleOfAttack` at fixed altitudes with the engines held on): plumes active at the pad **7 of 10** before and after;
  pressure and longest plume at 100/600/1100/2100/4100/7100/7600/10100/19600 m, before -> after: 0.98531 -> 0.98544 and 26.81 -> 26.82 m (the first differs by the placement, 1.3e-4 atm), 0.91425 -> 0.91426 / 26.34 -> 26.34,
  0.84743 -> 0.84744 / 25.89 -> 25.89, 0.72569 -> 0.72569 / 25.07 -> 25.07, 0.52459 -> 0.52459 / 23.71 -> 23.71, 0.30966 -> 0.30966 / 22.27 -> 22.27, 0.28211 -> 0.28212 / 22.08 -> 22.08, 0.17355 -> 0.17355 / 21.35 -> 21.35,
  0.02712 -> 0.02712 / 20.37 -> 20.37. The altitude where the pressure crosses 0.3 atm, interpolated between 5 m placements: **7270.97 m before, 7271.1 m after**. The count of plumes in the sweeps differed (5 before, 7 after)
  only through which engines were burning. The smoke puff count (427 before, 854 after) and the RCS puff set were **not** read comparably before the change (different seconds after ignition; no RCS reading);
  after: Kerbal 2 in a 100 km orbit, RCS on, translate right held: 44 puffs for 44 thrusters, all firing (the stability assist's torque duty fires every thruster at 0.10, the translation set is 16).
- **Godot** (`plumes`, `smoke`, `rcs`, 1600x900, every run exit 0):
  - `plumes`: Kerbal X flown to 30 km by the `ascent` script. Plume tubes drawn against the firing nozzles of the burning engines (counted from the parsed model): **0 differences in 5,542 frames**, 7 at most (7 expected).
    Regime switch: last Dense frame 7267.09 m at 0.300217 atm, first Bloom frame 7272.57 m at 0.299911 atm; interpolated **7270.98 m against Unity's 7270.97 m** (the Unity value lies inside the Godot bracket, which is one
    frame, 5.5 m, wide). Spread 1.08 down to 0.3 atm and 3.5 in vacuum, diamond strength 1.4988 at 0.99 atm to 0 at 0.3 atm. On the pad (192 frames, 1,344 plume samples with a collision surface below, radar altitude < 60 m):
    **0 plumes longer than the distance to it** (722 clipped; the six small ones 1.42 m at frame 3 against Unity's 1.26 to 1.43 m part-frame, the centre one 0.05 m against Unity's 4.5 m: the open difference below).
  - `smoke`: 875 puffs after 5 s of burn; **0 changes in 120 paused frames** (the count and the total emitted); 175 puffs emitted in 1 s at warp 1 and 700 at warp 4, **ratio 4.000**; about 1,400 puffs in steady state (cap 4000);
    the launch cloud probe (radar altitude forced to 4 m) raised 54 puffs. The pad itself raises none in Godot (`known-bugs.md`).
  - `rcs`: Kerbal 2 in orbit, 44 thrusters. For translate right and translate up the puffed set equals the session's duty set on **0 differences in 156 firing frames**; every translation thruster (16) has a puff; every streak
    runs against its thruster's push in the world (0 mismatches); the net push of the translation thrusters is **(1, 0, -0.006)** for right and **(0, 1, -0.006)** for up (perpendicular); 0.4 s after the release the thrusters with a puff
    are exactly the 44 the session still fires. No puff before RCS is switched on.
- **Frame time** (script time per harness frame): `launch`, 30 s, **before 9.26 ms mean / 11.7 ms p95 / 352 ms max, after 8.03 and 8.01 ms mean / 10.4 and 10.1 ms p95 / 122 and 378 ms max** (two runs; the sim result is
  identical: 3895.4942 m, 264.8431 m/s, UT 11730.7031, stage 6, 70 parts); the effects themselves cost **0.08 ms mean (0.9 max) for the plumes and 0.24 ms mean (4.0 max) for smoke and RCS puffs** in that run; `plumes` 6.54 ms
  mean, `smoke` 7.9 ms, `rcs` 13.9 ms. The baseline ascent was taken while the Unity Editor was loading (7.55 ms mean, 14.0 p95) and is not comparable to the quiet one after (4.66, 8.37).
- **Other Godot baselines** (before and after): `ascent` identical to the digit (13,120 frames, orbit 73,050 x 113,353 m held, 4 stage presses, UT 13964.6031); `launch` as above. Rerun and passing: `hub`, `partwindow`, `gimbal`,
  `pad-idle`, `selftest` (41 checks). Godot build 24 warnings before and after (all in `sim/`, none new); Unity offline compile (C# 9, real Unity DLLs, plugins synced) 0 errors, 0 warnings, and the Editor's own recompile
  produced a newer `Assembly-CSharp.dll`.
- **Screenshots** (viewed): `%TEMP%\p277\f-plumes\effects-plumes-pad.png` (seven plumes at the pad, soft cream cones), `-dense.png` (1.5 km: tight bright column, smoke puffs below), `-bloom.png` (7.7 km: long straight cone),
  `-vacuum.png` (29 km: wide fan); `f-smoke\effects-smoke-burn.png` (a thin grey trail below the vessel), `-paused.png`, `-cloud.png` (round grey puffs at the plume base, from the probe); `f-rcs\effects-rcs-right.png` (cyan streaks at the RCS blocks).
  The paused and cloud shots were looked at only for the trail and puffs being there.
- **Real saves and settings protected:** every Godot run was `-saves <temp> -content-settings <temp> -game-settings <temp>` under `%TEMP%\p277` (one folder per run). Unity: `PeriapsisHarness.UseSavesRoot(%TEMP%\p277\unity-saves)` was called
  before every `Launch`, in a session that had not entered flight yet; no `UseGame` was called; Unity's autosave wrote `persistent.sfs` into that temp root (game `sandbox`). The owner's `%LOCALAPPDATA%\Periapsis\Saves` has the
  modification time it had on 2026-10-08 after all runs. The shared derived cache (`%LOCALAPPDATA%\Periapsis\Cache`, terrain chunks and fingerprint) was written by the runs, as every run does; it is derived data, not a save or a setting.
- **Differences from the plan:** smoke is a CPU pool in one `MultiMesh`, not `GPUParticles3D` (the harness has to read a live count; the emission carry, cap and replace-oldest are the shared rule's); the RCS puff is a streak
  through the geometry like Unity's, not a particle burst; the Godot head has no pause, so the player's loop passes `paused: false` and the `smoke` scenario holds the session still to measure it.
- **Not done / not checked:** crash smoke; smoke lit by the sun (`SmokeNodes.SetLight` exists, nothing calls it); the Unity launch cloud on the pad (not measured; the Godot pad raises none); a comparable Unity smoke puff count and RCS
  puff set from before the change; the Unity plume and smoke images were not looked at (counts and lengths only); no player-driven (keyboard) run of the effects, only the harness; Linux and macOS (this head's effects use
  no platform code). **Open difference:** the centre engine's plume on the pad (`known-bugs.md`, measured in both heads).
- **Backlog:** `godot-atmosphere-sky-shadows` (part B, will be plan 278) added to `docs/plans/backlog/`; roadmap step 8 in `docs/plans/godot/README.md` updated.
