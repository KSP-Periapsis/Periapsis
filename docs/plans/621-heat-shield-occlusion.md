# Plan 621: parts behind a heat shield no longer glow

**Report (owner, 2026-10-24):** a tiny reaction wheel on top of a pod, at 2,500 m/s and 40 km, glows; things hidden by a heat shield still heat up.

## Diagnosis

Occlusion, the wake shadow (plan 576) and the exposed-area heating were all applied with the right flow direction. The cause was the wake leak of plan 578: a part wholly in a wake keeps `min(0.13 m2, its silhouette)`, an absolute area fitted to a packed chute. A small part (the 0.625 m reaction wheel, silhouette about 0.3 m2) therefore kept 0.13 m2, close to half of its silhouette, and the pod's shadow did almost nothing for it. Conduction from the shield was not the cause (the wheel's skin reached 0.80 of its limit from the flow area alone).

## Change

`WakeShadow.OtherLeakShare` (0.05, [P]): a part other than a chute keeps 5 % of its own silhouette (at most the old 0.13 m2) in a wake; the fitted absolute leak stays for chutes (`DemoFreePlaySession.Thermal.cs`). The heat tint already reads `ThermalReadouts.Ratio` (the part temperature over its limit), not the vessel's flux.

## Outcome

`ShieldShadow621Tests` (pod, wheel on top, shield below, 2,500 m/s from 40 km, 20 degrees below the horizon): wheel skin fraction of its limit 0.803 to 0.275 (exposed area at peak 0.130 to 0.015 m2) shield first; flown sideways (80 degrees AoA) the wheel reaches 0.54 and the pod 1.0. Stack (576) and pod (572) re-entry tests unchanged within their bounds (science module 0.366 to 0.297).
