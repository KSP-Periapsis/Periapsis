# 413 - Ascent drag and cost check, fine control of manoeuvre nodes

**Status:** DONE (2026-10-20), see Outcome. Shared `sim/` plus the Godot head (Unity frozen, no `unity/` edit). **Branch:** `413-ascent-node`

## Owner reports

1. The stock `PT Series Munsplorer` flown to a 100 km circle at full throttle with a near-optimal profile left 3,132 m/s of 6,820 (about 3,690 used) where 3,350 to 3,450 is usual. Holding TWR at about 1.6 until 10 km left 3,046 (about 3,774 used), less than full throttle, where in the original throttling to a moderate TWR low down saves dV or costs about the same. Suspects: drag too high, or gravity loss too high, thrust or Isp too low at low altitude or partial throttle.
2. A manoeuvre node's handle or slider should change the dV very little for a small drag and progressively more for a long one (cubic or exponential), with precise inputs where cheap.

## Part 1 - what was measured (plan 387 method, `AscentDrag413Tests`)

Munsplorer built by `FlightSessionBootstrap` from the install, flown headless at 50 Hz. Every step: engine dV (thrust over mass), gravity loss (g sin of the flight path while thrusting, and with the coast), drag (acceleration residual, and a by-hand value from the parts' `DragArea` times the `Physics.cfg` factors), steering (thrust against velocity), sea-level Isp (vacuum Isp for the propellant burned minus what the thrust gave), all per altitude band. The energy balance closes: engine dV - gravity (with the coast) - drag - steering equals the speed gained to 1 m/s in every run.

### Loss table (m/s; engine dV, readout drop = engine dV plus the sea-level Isp shortfall of stage 1)

| Profile | Engine dV | Gravity (thrusting) | Drag | Steering | Sea-level Isp | Readout drop | Apo / Peri km |
|---|---|---|---|---|---|---|---|
| 387 programme, full throttle | 3,282 | 582 | 176 | 295 (223 in the first 2 km, thrust vertical against a velocity that is still the ground's rotation) | 135 | 3,417 | 102 / 91 |
| Kick then surface-prograde hold, full throttle | 3,372 | 626 | 123 | 304 | 133 | 3,505 | 100 / 99 |
| 387 programme, throttled to q <= 18 kPa | 3,408 | 576 | 266 | 316 | 131 | 3,539 | 99 / 84 |
| 387 programme, TWR held 1.6 to 10 km | 3,462 | 583 | 289 | 339 | 135 | 3,598 | 99 / 85 |

Full-throttle bands (387 programme): 0-2 km 419 dV, drag 6; 2-5 km 286, 22; 5-10 km 372, 49; 10-20 km 549, 62; 20-30 km 283, 21; 30-45 km 629, 10; above 45 km 743, 5. Drag by hand (parts' summed drag area times q times the cfg multipliers) matches the sim's residual to a few percent from 5 km up (62 against 65 in the 10-20 km band).

### Drag against the cubes and the atmosphere, by hand

| Point | v m/s | Mach | rho kg/m3 | q Pa | Sum of drag areas m2 | F by hand N | F from the cubes N | F from the residual N |
|---|---|---|---|---|---|---|---|---|
| 2 km | 171 | 0.52 | 0.957 | 13,962 | 7.14 | 34,854 | 33,667 | 26,982 (attitude lag) |
| 5 km | 310 | 0.98 | 0.642 | 30,794 | 4.42 | 83,352 | 81,613 | 76,474 |
| 10 km | 512 | 1.73 | 0.289 | 37,799 | 3.79 | 88,199 | 86,142 | 83,709 |
| 20 km | 862 | 2.89 | 0.040 | 14,897 | 4.08 | 30,669 | 30,563 | 29,877 |
| 30 km | 1,025 | 3.28 | 0.0058 | 3,023 | 5.25 | 7,797 | 7,776 | 7,638 |

The chain is right: density from pressure and temperature as in `docs/16`, `0.5 rho v^2` with rho in kg/m3, `dragMultiplier x dragCubeMultiplier` = 0.8, the mach multiplier (0.5 subsonic) and the pseudo-Reynolds term (0.82 to 1) applied once, the part sums add up, no part is counted twice, occlusion reduces the covered faces (`min` of the two touching faces). The subsonic factor is the one the owner's lone-part readings fixed (`OBS-2026-10-11`); above Mach 1 the tip, tail and mach-multiplier curves are shipped data in an `[H]` composition with no reading to check it. Largest single item there: the exposed ring of each `Decoupler.1` under an engine or the heat shield (0.64 m2 of a 1.22 m2 top face) at tip factor up to 3.4, 47 of 86 kN at 10 km. Removing it altogether would save about 80 m/s, which is not the owner's gap.

### Throttle, thrust and Isp

`Munsplorer_thrust_and_flow_are_linear_in_throttle_at_low_altitude` (pad, 0.989 atm): 579.6 / 434.7 / 289.8 / 144.9 kN at throttle 1 / 0.75 / 0.5 / 0.25 (exactly proportional), mass flow 226.4 / 169.8 / 113.2 / 56.6 kg/s (proportional), effective Isp 261.1 s at every throttle (the pad mix of the two engine types at 250 and 265 s sea-level Isp against 320 and 310 vacuum). Pad thrust from the cfg by hand: 215 x 250/320 + 2 x 240 x 265/310 = 578 kN. Gravity is mu / r^2 = 9.81 at the pad. Nothing is wrong with the throttle-to-thrust and flow mapping, the pressure used for the sea-level Isp, or the gravity.

### Why holding TWR down low costs more here

Gravity loss is the same with the throttle held (583 against 582 over the burn; 749 against 734 with the coast): the hold does not raise it. Drag rises by 113 m/s (176 to 289) and steering by 44: at a lower speed the flight path lags the altitude-scheduled pitch, the angle of attack grows and the craft stays longer in the dense air (the burn to 10 km takes 66 s instead of 61). The owner's own throttled run costs more than the full throttle run by 86 in the same direction as these. A throttled climb pays when the thrust is already so high that drag at max q dominates, which this craft (TWR 1.58 at the pad, max q 38 kPa at 10 km, drag 5 % of the budget) is not.

## Part 2 - fine control of manoeuvre nodes

The handles of the Δv panel are spring-loaded throttles (`ManoeuvreEditing.DragRate`: pull x 2 x (1 + pull/150) m/s per second, integrated each frame): 5 px of pull wound on 10 m/s every second, so a short drag already moved the Δv by metres. Now:

- **Cubic drag law:** `rate = 600 x (|pull| / 150)^3`, signed. 10 px for a second is 0.18 m/s, 20 px 1.4, 50 px 22, 100 px 178, 150 px 600 (the old value at that pull). Each doubling of the pull is 8 times the rate.
- **Wheel:** one notch over a handle or a value field is 0.1 m/s on that axis (wheel up adds), Alt x 10 (Plan 416: Shift and Ctrl are the throttle keys, so the modifiers moved to Alt; finer values are typed in the field). A wheel over a handle or a field is accepted there, so it does not also zoom the map.
- **Typed values:** each axis readout is now an editable field; Enter applies the number (comma or point, "m/s" tolerated), Esc leaves the field, text that is not a number leaves the Δv alone; the flight keys are not read while a field has the keyboard (`Boot.DebugTyping`).
- The readout shows two decimals so a 0.01 step is visible.

Files: `sim/Presentation/ManoeuvreEditing.cs` (law, scroll step, parse, text), `godot/Scripts/Ui/DeltaVHandle.cs` (wheel event), `godot/Scripts/Ui/ManoeuvrePanel.cs` (fields, scroll, typed), `godot/Scripts/Boot.Debug.cs` (typing guard), `godot/Scripts/Map/ManoeuvreCheck.cs` (the pull value by hand 256.0, wheel and typed checks), tests `ManoeuvreEditing270Tests`.

## Tests

`AscentDrag413Tests` (install-backed: the loss table and the drag by hand are logged with `DVAUDIT_LOG`, the throttle linearity asserted); `ManoeuvreEditing270Tests` (cubic law values, oddness and monotonic growth, eight-fold per doubling, gained dV after one second at 10 to 150 px, convexity, wheel steps, parsing, two-decimal text).

## Outcome

No sim error found in drag, thrust, Isp, flow or gravity: no sim change for part 1. The best full-throttle ascent reads 3,417 (engine 3,282), a surface-prograde ascent 3,505, throttled profiles 3,540 to 3,600, against the owner's 3,690 and 3,774: the owner's flights sit 100 to 270 above what an ideal programme costs here, and throttling costs more here and in the owner's runs. The one place with no reading to check against is supersonic drag; an owner reading of a stock craft's drag at Mach 1.5 to 3 (and the `Decoupler.1` ring) would settle it.

**Not checked.** The Godot harness `manoeuvre` (Kerbal X, `-site orbit`, 1600x900) was started once with the changed wheel and typed-value steps but stopped at its first step in this worktree: the click on the orbit line did not open the path menu and the node was placed 474 s off (the dot 278 px from the point), before any panel step. Not compared against a clean `origin/main` run. So the panel's wheel events, the editable fields and the Boot typing guard are compiled and covered by the shared-rule tests, not exercised in Godot; the harness's by-hand values (256.0 m/s for 120 px over 50 frames, 1.09 for the three wheel notches, typed 500) are written but unrun.
