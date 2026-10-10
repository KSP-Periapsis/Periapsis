# 145-rcs-nozzle-arms.md — RCS arms from the nozzle transforms

**Status:** DONE (2026-10-10). Arms are measured to each nozzle, not the part origin. This changes almost nothing on
the stock `Super-Heavy Lander`; its translate roll is the layout's.
**Branch:** `145-rcs-nozzle-arms`
**Narrows:** known-bugs "RCS nozzle geometry approximations" (the part-origin arm).

## Change

- `RcsEntry` carries `ModelScale` and a nullable `Positions` list, parallel to `Directions`. Each position is the
  nozzle transform's model-frame position through the full `.mu` transform chain (position, rotation, scale), times
  `ModelScale`. That is `rescaleFactor`, 1.25 when absent, the same convention the Unity part loader applies to the
  model root. `ResolveDirections` fills it.
- `BuildRcsThrusters` arm = part position + part orientation × nozzle position. With no positions it falls back to
  the part origin.

## Outcome

- **Data.** `linearRcs` resolves one nozzle at (0.000, 0.348, 0.079) m from the part origin.
- **Coupled torque, sim.** Super-Heavy Lander right-translate net torque is (12.5, −31.1, −1286.1) N·m, against
  (12, −20, −1286) with part-origin arms. Hand Σ r × F still equals `coupledTorque`.
- **Tests.** `dotnet test`: Data 724, Sim 2013. No test moved.
- **Live, 100 km orbit, 5 s:**
  - right: 1.33 m/s right, 0.118 rad/s roll, unchanged from plan 144;
  - pitch: the rate reaches 0.785 rad/s, with a 0.08 m/s residual.
- **Reading.** The ~0.12 rad/s roll on a lateral translate is not the arm approximation. It comes from the duty the
  translation law gives the ports of this layout [H].
