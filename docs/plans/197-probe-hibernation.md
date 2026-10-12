# 197-probe-hibernation.md — Probe cores can hibernate

**Status:** DONE (2026-10-12). Hibernate / wake / hibernate-in-warp on the 17 eligible command parts; asleep draw = rate × multiplier, no control.
**Branch:** `197-probe-hibernation`
**From backlog:** `electric-charge-part-two` (probe hibernation).

## Goal

An uncrewed command part that supports it can be put to sleep from its part window. Asleep it draws a small fraction
of its charge and gives no control, so a probe can wait out a long night or a long coast. With "hibernate in warp" on,
it sleeps by itself whenever time is warped.

## Census (`HibernationCensus197Tests`, all of `GameData`: 35 parts with `ModuleCommand`)

- `hasHibernation = True` on 17 parts, absent on 18, never `False`. Every crewed part lacks it.
- `hibernationMultiplier` on 9 of the 17: 0.001 ×2 (`probeCoreSphere*`), 0.00125 (`probeStackLarge`), 0.002 ×2
  (`HECS2_ProbeCore`, `MpoProbe`), 0.004 (`probeStackSmall`), 0.2 (`mk2DroneCore`), 0.25 ×2 (`roverBody*`). Absent on 8
  (`MtmStage`, `probeCoreCube`, `probeCoreHex*`, `probeCoreOcto*`, `probeCoreOcto2*`).
- Normal draw: the nested `RESOURCE ElectricCharge rate` (0.020 to 0.08 /s on these parts).
- Stock craft (65 blocks): `hibernation` False ×64, True ×1; `hibernateOnWarp` False ×65.

## Rules

1. **Eligible:** `hasHibernation = True`.
2. **Draw while hibernating:** `rate × hibernationMultiplier`. When the key is absent, 0.001 `[H]`: the low end of the
   probe values; no key in the data gives it.
3. **Control:** a hibernating part provides no control authority; the vessel's control comes from its other
   command parts (the existing control-loss rule then applies if none is left).
4. **Hibernate in warp:** with `hibernateOnWarp` set, the part counts as hibernating while the session warps (rails
   or physics warp above 1×) and wakes at 1×.
5. **State:** both flags from the craft's `ModuleCommand` block; part-window actions "Hibernate" / "Wake" and
   "Hibernate in warp: on/off"; flight save and craft writer round-trip both.
6. **Readout:** part window line and harness `DescribeHibernation()`.

## Verification

- Unit: draw asleep = rate × multiplier for a part with the key (`probeStackSmall`: 0.05 × 0.004 = 0.0002 /s), and
  × 0.001 without it (`probeCoreOcto`: 0.020 × 0.001). Awake draw is unchanged. A lone hibernating probe gives no
  control. Warp hibernation turns on and off with the warp rate. Save round-trip.
- Live: a probe in orbit, at warp, with and without hibernation: the pool drain rate matches the rule.

## Outcome

- Unit: `Hibernation197Tests` (11). Suite: Data 754, Sim 2191.
- Live, `ComSat Lx` (one `probeCoreOcto_v2`) in a 100 km circular orbit: awake draw 0.020000 EC/s. Asleep (`SetHibernation(true)`)
  0.000020 EC/s (× 0.001, the `[H]` default; this part has no `hibernationMultiplier`). Control authority false. On the
  pad the launch clamp's power hides both (control stays, pool full).
- Found live: the control-loss message read "No power — no control" with a full pool. Now "Hibernating — no control"
  when every command part aboard is asleep (`ControlLossMessage`). Not pinned by a test.
- Not checked live: hibernate-in-warp (unit-tested).
