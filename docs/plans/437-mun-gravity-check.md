# 437 - Mun gravity and transfer-cost check (Munsplorer, original against ours)

**Status:** DONE (2026-10-20). Tests only, no sim or data change: nothing in the constants, the engine or the readout is wrong. **Branch:** `437-mun-check`

## Owner report

The stock `PT Series Munsplorer`, flown the same way in both games (dV left): 100 km home orbit 3,192 original / 3,154 ours; 100 km Mun orbit 2,105 / 1,870; landed 1,195 / 921. Transfer plus capture 1,087 original, 1,284 ours (+197); landing 910 against 949 (+39). Suspicion: the Mun's gravity, a stronger Terrier. Follow-ups: an EVA jump on the Mun (peak 8 m, landing at about 5 m/s) gives 1.56 to 1.6 m/s2, so surface gravity is right; physics warp (3x) was on only for the landing descent.

## Constants, ours (generated body config from the install) against the published figures

| Quantity | Ours | Published | |
|---|---|---|---|
| Kerbin mu | 3.5316002e12 | 3.5316e12 | match |
| Kerbin radius, SOI | 600,000 m, 84,159,288 m | 600,000 m, 84,159,286 m | match (2 m: g is a float32) |
| Kerbin sidereal day | 21,600 s | 21,600 s | match |
| Mun mu | 6.5138400e10 | 6.5138398e10 | match |
| Mun radius | 200,000 m | 200,000 m | match |
| Mun surface gravity | 0.166057 g = 1.6285 m/s2 | 1.63 m/s2 | match; EVA jump reads 1.56 to 1.6 |
| Mun SOI | 2,429,559 m | 2,429,559 m | match |
| Mun orbit | a 12,000,000 m, e 0, i 0 | same | match |
| Mun rotation | 138,984.4 s (synchronous) | 138,984.38 s | match |

All 16 orbiting bodies: mu equals g x g0 x r^2 and every SOI lies inside the parent's. Installed Terrier (`liquidEngine3_v2`): maxThrust 60 kN, vacuum Isp 345 s (sea level 85 s); plan 387 read both back from thrust over mass flow in the sim. The craft carries two of them; its mass comes from the part configs (38.0 t at the pad stack, plan 387 audited the stage rows against the editor's 6,820).

## Ideal cost with these constants (100 km Kerbin orbit to 100 km Mun orbit)

Transfer burn 841.7 m/s (Hohmann to the Mun's orbit radius); arrival speed relative to the Mun v_inf 362 m/s; capture to 100 km 286 m/s; total about 1,128. The sim's real burn (plan 387) spent 846 for the transfer and 308 for a 14 km capture.

## Burn execution

Transfer burn on the Prograde stability hold, 1x against 3x physics warp, stopped when the apoapsis reaches 11,400 km: 841.7 and 841.8 m/s (apoapsis 11,417 and 11,519 km: the 3x cut lands one coarser step late, about 1 m/s). Retrograde periapsis-lowering burn: 78.3 against 79.5 m/s, the same cause. So warp costs under 2 m/s per burn, nothing near the 39 m/s landing difference or the 197. The manoeuvre-node burn starts half its duration early, as the planner shows it.

## Conclusion

The sim reproduces the ideal transfer and capture, so the +197 is not a constant, engine or readout error. The original's 1,087 sits 41 below the ideal 1,128 for a circular-to-circular Hohmann leg, which a flight that arrives with a lower speed relative to the Mun (a lower-energy intercept, the capture burn at a lower periapsis) reaches; ours at 1,284 is 156 above it, which an overshooting transfer (apoapsis past the Mun's orbit), a late or off-prograde burn, or capturing from a high periapsis and then circularising produces. Gravity during the landing is right (EVA jump), and the 39 m/s landing difference is within one landing's variation (plan 387 measured 709 against 580 ideal for a bot).

Not reproducible without the owner's flights: send the two saves (or the manoeuvre node values and the Mun periapsis altitude of each) to compare the actual trajectories.

## Tests

| Test | Asserts |
|---|---|
| `BodyConstants437Tests.Home_body_and_moon_constants_match_the_published_figures` | table above, from the install |
| `BodyConstants437Tests.Every_body_mu_is_surface_gravity_times_radius_squared_and_every_soi_is_inside_its_parents` | all 16 bodies |
| `BodyConstants437Tests.The_ideal_transfer_and_capture_cost_from_a_100_km_orbit_is_about_1130` | 841 + 286 |
| `MunLeg437Tests.Transfer_burn_on_the_prograde_hold_costs_the_same_at_1x_and_3x_warp` | within 1 % |
| `MunLeg437Tests.Retrograde_burn_on_the_hold_costs_the_same_at_1x_and_3x_warp` | within 3 m/s |
