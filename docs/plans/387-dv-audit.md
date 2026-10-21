# 387 - Delta-v audit of the Munsplorer (editor 6,820 against a flown mission)

> **2026-10-21, plan 471:** the figures below are from before a seated person was weighed. The Munsplorer's one pilot (45 kg) takes the editor and HUD total to 6,769.1 m/s (editor and flight agree to 0.1); `DvAudit387Tests` expects 6,769.

**Status:** DONE (2026-10-19). Shared `sim/`, headless tests only; no sim change was needed. **Branch:** `387-dv-audit`

## Owner report

The stock `PT Series Munsplorer` shows 6,820 m/s, but after an efficient flight to a 100 km orbit 3,106 m/s remained (3,714 spent against a typical 3,300 to 3,450), and after the Mun landing only about 4 km of hop was left, no return.

## Method

`tests/Periapsis.Sim.Tests/DvAudit387Tests.cs`: sessions built by `FlightSessionBootstrap` from the install, flown headless at 50 Hz with the thrust axis steered by `SetPrimaryAttitude`. Per phase: engine dV as the integral of applied thrust over mass, the ideal, a gravity-loss estimate, an acceleration-residual drag estimate, the mass, the effective Isp (impulse over propellant mass lost, which is thrust over flow per engine), the HUD total before and after, and the tanks left.

## Findings (nothing in the chain is wrong)

1. **Editor 6,820 is right.** Rows 1,700.2 + 2,010.3 + 1,274.3 + 1,835.4. A vacuum burn of every stage from a 100 km orbit integrates to 6,816.5 (0.05 % under) and each stage matches its row (1,700.8, 2,010.3, 1,275.0, 1,830.5). Effective Isp read back from thrust over mass flow: 313.0 s (two Reliants at 310 plus the Swivel at 320), 320.0, 345.0, 345.0, the cfg values. No stranded propellant (only the pod's monopropellant is left), no drain over 12,000 s of rails warp, no physics-warp error (dV integral against observed speed gain within 0.4 % at warp 1 to 5).
2. **Atmosphere.** Pad pressure 0.989 atm at 76 m; thrust at the pad 584 kN (the cfg sea-level Isp 250/265 against 320/310 vacuum); mass flow is the vacuum flow, as in the cfg. The first stage's sea-level Isp shortfall costs the readout about 134 m/s (HUD total after the ascent is 134 below 6,820 minus the dV delivered). Drag residual 99 m/s for the whole ascent.
3. **Ascent cost.** Ideal steering (pitch programme, exponent 0.5 over 45 km): 3,207 m/s of engine dV to a 100 km circle (gravity 586, drag 99, the remainder steering and the apoapsis-cut lofting), 3,340 on the readout with the sea-level shortfall. That is inside the 3,300 to 3,450 reference. The owner's 3,714 is 374 higher, and the same 374 is exactly the propellant left in the core stage when it is separated after circularising (HUD 3,480 before the separation, 3,110 after: stage 5 plus stage 3 only, the owner's 3,106). A steeper gravity turn costs more: a prograde-hold flight that reached only apoapsis 98 km burned 3,580 m/s (the whole stage 8 to 6 fuel). So the 3,106 is reproduced by an ordinary imperfect ascent that stages away the core's remainder; it is not a loss in the sim.
4. **Mun.** Real transfer burn at the phased point: 846 m/s for an 841 ideal, and the craft reached the Mun's sphere after 21,900 s (impact, the aim was not corrected). Capture (equivalent 308 burn), deorbit 7, powered landing 709 against 580 ideal (the bot burned retrograde from orbit speed instead of a tuned suicide burn), ascent 325 + 286 = 611 against 640: the readout after landing (1,612 from a 3,480 start) was real, enough for the ascent and the return.
5. **Where a second 1,200 m/s can go.** Staging drops a decoupler's tank with whatever it still holds. In a first bot run a throttle-down near the burn target read as a flameout, pressed Space, and the stage-4 tank (2,000 kg, 1,274 m/s) went away full; the readout then fell from 3,110 to 1,835 for an 852 m/s burn. The same happens to a player who presses Space before the stack row's fuel bar is empty. The sim does what the stack says; no code path loses propellant on its own.

No fix was made: the audit found no divergence from the cfg or from the rocket equation, so the owner's numbers come from the flight (core remainder staged away, the sea-level first stage, an ascent about 10 % above the best profile, the Mun leg staged early). Open suggestion, not done here: warn when the Space press would drop a tank that still holds propellant (a UI plan).

## Tests (all in `DvAudit387Tests`, install-backed)

| Test | Asserts |
|---|---|
| `Munsplorer_vacuum_stage_burns_match_the_editor_and_the_rocket_equation` | per-stage integral equals the HUD total to 0.5 %, total 6,700 to 6,900 |
| `Munsplorer_physics_warp_burn_keeps_dv_and_mass_consistent` | observed speed gain within 1 % of the integral at warp 1 to 5 |
| `Munsplorer_long_warp_coast_drains_nothing` | 12,000 s of rails warp leave the mass unchanged |
| `Munsplorer_ascent_costs_what_the_rocket_equation_and_the_stage_rows_say` | orbit reached for 3,000 to 3,500 m/s, drag small, readout drop equals delta-v plus the sea-level shortfall |
| `Munsplorer_full_mission_audit` | ascent, transfer, capture, landing, ascent logged per phase, readout stays consistent |

## Phase table (engine dV from thrust over mass, m/s)

| Phase | Ideal | Engine dV | Readout drop | Effective Isp |
|---|---|---|---|---|
| Ascent + circularise (100 km) | about 3,100 | 3,207 | 3,340 | 270 to 320 |
| Transfer burn | 841 | 844 to 846 | 847 | 331 |
| Capture (burn equivalent) | 308 | 308 | 308 | 345 |
| Deorbit | 12 | 7 | 8 | 345 |
| Powered landing | 580 | 709 | 708 | 345 |
| Surface to Mun orbit | 640 | 611 | 612 | 345 |

Before and after are identical: nothing was changed.
