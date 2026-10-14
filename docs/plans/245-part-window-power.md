# 245-part-window-power.md — Generation and draw lines in the part window

**Status:** DONE (2026-10-14). One item of `backlog/electric-charge-part-two` ("part-window generation/draw lines").
Still open there: per-part lines for constant draws (probe cores, lights), which the EC step pools into one vessel
total; the lab; core heat for drills.

## What changed

- `SolarPanelExposure` gains `EcPerSecond`: the panel's output now, `chargeRate × sun fraction`, the same product the
  EC step uses (`ElectricalSystem`). The part window's sun line reads `Sun: 71%, 0.25 EC/s`.
- `DemoFreePlaySession.GetElectricDrawMax(vessel, part)`: the most a reaction wheel (full torque) or a rover drive
  motor (full drive) can draw, from the EC snapshot's `VariableConsumers` / `DriveMotors`. The part window shows
  `Reaction wheel: up to 0.45 EC/s` / `Drive motor: up to … EC/s`.
- Harness: `DescribePartPower()` lists both per primary-vessel part.

## Verification (2026-10-14)

| Check | Result |
|---|---|
| Panel output against the part's rating (stock lifter on the pad, sun 45°) | Sunlit panel 71% → 0.248 EC/s = its 0.35 EC/s rating × 0.71; the panel facing away 0% → 0 |
| Reaction-wheel line | Command pod: up to 0.45 EC/s |
| Tests | Data 817/817, Sim 2,389/2,389; Unity compiles |

Not checked: a drive-motor line on a rover; the part window itself was not opened by hand (the same accessors feed it).
