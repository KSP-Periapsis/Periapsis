# OBS-2026-10-07 — Which battery charges first when batteries are split across stages

**Status:** complete  
**Date of run:** 2026-10-07 (local)  
**Observer:** owner  
**Reference install:** the owner's reference install (version not recorded)  
**OS:** Windows  

**Question id:** none (raised during plan 076 review)  
**Cites / promotes into:** docs/09 §1.6 (`ElectricCharge` flow mode); plan 076 Block B design decision

---

## 1. Question

With electric charge split across batteries in different stages, which batteries does solar charging fill first?

## 2. Hypothesis

The owner expected all stores to fill (and drain) equally.

**Falsifier:** any battery filling before the others.

## 3. Procedure

1. Build a craft with 5 batteries of 1000 EC each, separated by decouplers so they fall in different stages, and
   a couple of solar panels.
2. Drain the batteries, then let the panels charge in sunlight.
3. Watch which battery's amount rises first.

**Isolation:** stock install.

## 4. Results

| Trial | Input | Measurement | Notes |
|---|---|---|---|
| 1 | 5 × 1000 EC batteries across stages, panels charging | The battery in the stage that is ejected first fills first | Owner's account; amounts not recorded |

## 5. Conclusion

- **Finding:** charging follows stage priority: the soonest-dropped stage fills first. This contradicts the
  equal-fill hypothesis and agrees with the resource definition's `STAGE_PRIORITY_FLOW` for `ElectricCharge`
  (docs/09 §1.6).
- **Confidence for promotion:** `[P]` (single trial, amounts not recorded). Drain order was not observed in this run.
- **Spec action:** design decision in plan 076. The project draws in stage-priority order (soonest-dropped
  first) but charges in the **reverse** order (longest-kept first), so charge is not wasted on parts about to be
  dropped. This is a deliberate improvement on the original, not a replication.

## 6. Follow-ups

- Optional: confirm drain order the same way (expected: soonest-dropped first).
