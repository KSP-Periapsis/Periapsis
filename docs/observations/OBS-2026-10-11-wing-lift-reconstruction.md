# OBS-2026-10-11 — Wing lift and drag of the `Aeris 4A` against airspeed and angle of attack

**Status:** complete — **⚠ reconstruction-sourced, read §0 before citing**
**Date of run:** 2026-10-11
**Observer:** the project owner ran the check and flew the take-off; Claude wrote the check and recorded the result
**Reference install:** **not the reference install.** Readings come from the owner's *decompiled reconstruction*
(Activity B, `unity-merged/ExportedProject`), in the Unity editor, Play Mode, flight scene. Version string not recorded.
**OS:** Windows 11

**Question id:** none in `QUEUE.md`; Periapsis known-bugs "Lifting-surface lift scale" (plans 049, 168)
**Cites / promotes into:** `09` "Lift scale `[H]` (plan 049)"; Periapsis `docs/plans/168-lift-scale-data-point.md`

---

## 0. Provenance

1. **The source is the decompiled reconstruction, not the shipped game.** Known decompiler-artefact bugs in that
   rebuild could in principle affect what was measured.
2. **Decompiled source was read to write the check.** At the owner's explicit direction in conversation
   (2026-10-11), Claude read the reconstruction's aerodynamics source to find where to take the readings, wrote an
   editor menu script there (`Assets/Editor/LiftSweepMenu.cs`), and copied the stock `Aeris 4A.craft` /
   `.loadmeta` from the reference install into the reconstruction's ship folders (it had none). The owner ran it
   and pasted the console text. **Only measured values enter this repo**; this record contains no code, names of
   internals, or description of how the forces are computed. Same kind of departure as `OBS-2026-10-03`, recorded
   as a third exception in the workshop `CLAUDE.md` (2026-10-11).
3. §4.1–4.3 are the forces the reconstruction would apply to the vessel at a set airspeed and attitude, evaluated
   for the vessel as it sat (no motion, one evaluation per case). §4.4 is a hand-flown take-off.

**Confidence ceiling: `[P]`.** Anything promoted from this record is `[P]` at most, until a shipped-game reading
(stock-UI lift readout or a lift-off speed) agrees.

## 1. Question

At sea-level-like air, how large are the lift and drag of a stock plane and of a single stock wing part at stated
airspeeds and angles of attack, and at what airspeed does the stock plane leave the runway?

## 2. Hypothesis

Exploratory. Periapsis's plan 168 data point (known-bugs "Lifting-surface lift scale") is the comparison: wing lift
23.1 / 41.6 / 54.1 kN at 100 / 160 / 256 m/s, AoA 7°, 500 m; lift-off only at 367 m/s.

**Falsifier for the Periapsis lift scale:** reconstruction wing lift differing from those values by more than a few
tens of percent, or a lift-off speed far below 367 m/s.

## 3. Procedure

1. Stock `Aeris 4A` (40 parts, 19,360 kg) launched to the runway, gear retracted, engines off, left to settle.
2. Menu **Tools > Lift Sweep > Run sweep**: for airspeed 100, 160, 256 m/s × AoA 0, 3, 7, 10°, the vessel's
   aerodynamic forces evaluated with the air at **500 m** on the home body, flow direction set relative to the
   cockpit's forward axis. Lift = component perpendicular to the flow in the plane's symmetry plane, positive up.
3. Same menu: one lone `wingConnector` and one lone `deltaWing`, 160 m/s, AoA 7°, same air, lifting-surface force
   only (no part-body drag).
4. Menu **Tools > Lift Sweep > Arm lift-off logger**, then a take-off: full throttle, engines started, brakes off,
   level roll, nose raised to ~10° from ~70–80 m/s; the logger records the first frame the vessel is not landed.

**Isolation:** the reconstruction as it stood, plus the one editor file and the copied craft. The sweep was run
twice; both runs agree to the last printed digit except rounding (density 1.0589 vs 1.0588; first run lacked 14
parts' drag, a script defect fixed before the second — §4 is the second run).

## 4. Results

### 4.1 Air and vessel

| Quantity | Value |
|---|---|
| Altitude | 500 m |
| Static pressure | 94.039 kPa |
| Temperature | 309.39 K (base curve 284.09 K + site offset 25.43 K) |
| Density | 1.0588 kg/m³ (1.1532 with the base temperature alone) |
| Speed of sound | 352.62 m/s |
| Vessel mass | 19,360 kg |
| Cockpit axis above horizon on the runway | 0.37° |

### 4.2 Whole vessel

"Wing-surface" = the 12 lifting parts (wings, control surfaces, winglets). "Body" = everything else on all 40 parts.
Lift = wing-surface lift + body lift; drag = wing-surface drag + body drag. Forces in N.

| Case | v m/s | AoA ° | Lift | Drag | Wing-surface lift | Wing-surface drag | Body lift | Body drag | Mach | q Pa |
|---|---|---|---|---|---|---|---|---|---|---|
| 1 | 100 | 0 | 29,175 | 31,054 | 29,208 | 1,475 | −33 | 29,579 | 0.2836 | 5,294.2 |
| 2 | 100 | 3 | 114,799 | 44,128 | 112,701 | 9,177 | 2,098 | 34,951 | 0.2836 | 5,294.2 |
| 3 | 100 | 7 | 233,697 | 75,388 | 222,206 | 33,338 | 11,491 | 42,049 | 0.2836 | 5,294.2 |
| 4 | 100 | 10 | 324,678 | 108,868 | 301,844 | 61,576 | 22,834 | 47,293 | 0.2836 | 5,294.2 |
| 5 | 160 | 0 | 53,111 | 68,936 | 53,195 | 3,604 | −85 | 65,332 | 0.4538 | 13,553.3 |
| 6 | 160 | 3 | 210,629 | 95,184 | 205,260 | 17,891 | 5,370 | 77,294 | 0.4538 | 13,553.3 |
| 7 | 160 | 7 | 434,116 | 155,708 | 404,699 | 62,606 | 29,417 | 93,102 | 0.4538 | 13,553.3 |
| 8 | 160 | 10 | 608,196 | 219,527 | 549,741 | 114,747 | 58,455 | 104,779 | 0.4538 | 13,553.3 |
| 9 | 256 | 0 | 71,612 | 172,132 | 71,828 | 10,893 | −216 | 161,240 | 0.7260 | 34,696.4 |
| 10 | 256 | 3 | 290,903 | 223,659 | 277,157 | 31,888 | 13,746 | 191,771 | 0.7260 | 34,696.4 |
| 11 | 256 | 7 | 621,762 | 329,068 | 546,454 | 96,939 | 75,308 | 232,129 | 0.7260 | 34,696.4 |
| 12 | 256 | 10 | 891,945 | 433,979 | 742,301 | 172,032 | 149,644 | 261,947 | 0.7260 | 34,696.4 |

Weight is 189.9 kN (19,360 kg × 9.81 m/s²): at 100 m/s the vessel carries its weight between AoA 3° and 7°.

### 4.3 Per surface, case 7 (160 m/s, AoA 7°), and single parts

| Part (cfg `name`) | Lift N | Drag N |
|---|---|---|
| `deltaWing` ×2 | 101,135 / 101,028 | 15,760 / 15,725 |
| `structuralWing` ×2 | 49,700 / 49,699 | 7,591 / 7,591 |
| `R8winglet` ×2 | 23,767 / 23,763 | 3,509 / 3,508 |
| `elevon2` ×2 | 15,173 / 15,157 | 2,365 / 2,360 |
| `StandardCtrlSrf` ×2 | 12,645 / 12,631 | 1,971 / 1,967 |
| `delta.small` (vertical) | 0 | 142 |
| `elevon3` (vertical) | 0 | 119 |

Single part alone, 160 m/s, AoA 7°, q 13,553.3 Pa, Mach 0.4538, lifting-surface force only:

| Part | Lift N | Drag N | Mass kg |
|---|---|---|---|
| `wingConnector` | 87,479 | 11,852 | 200 |
| `deltaWing` | 87,479 | 11,852 | 200 |

Mounted `deltaWing` (101,135 N) exceeds the lone part at the same nominal AoA (87,479 N), consistent with the
craft's wing-surface lift at AoA 0 (29,208 N at 100 m/s): the wings sit at a positive incidence to the cockpit axis.

### 4.4 Take-off

```
Lift-off: surface speed m/s 92.7078   altitude m 70.982   mass kg 19309.5584   pitch deg 9.5089
```

| Lift-off airspeed | Pitch at lift-off | Altitude | Mass |
|---|---|---|---|
| 92.7 m/s | 9.5° | 70.98 m (runway) | 19,310 kg |

One hand-flown run; depends on when and how hard the nose was raised.

## 5. Conclusion

- **Finding:** the reconstruction's `Aeris 4A` makes **222 / 405 / 546 kN** of wing-surface lift at 100 / 160 /
  256 m/s, AoA 7°, 500 m, and leaves the runway at **92.7 m/s** at 9.5° pitch. Periapsis's plan 168 point for the
  same cases is 23.1 / 41.6 / 54.1 kN and a 367 m/s lift-off: **ratios 9.6×, 9.7×, 10.1×**, nearly constant over
  speed. Periapsis's lift is about one order of magnitude low, uniformly; the speed dependence (falling with Mach)
  already matches.
- A single `deltaWing` or `wingConnector` at 160 m/s, AoA 7°: 87.5 kN lift, 11.9 kN drag.
- **Confidence for promotion:** `[P]` (ceiling, §0).
- **Spec action:** `09` "Lift scale" cites this record as the reference it asked for; the `[H]` there is now
  measured against, not settled — which scale constant produces the factor is Periapsis's to determine from
  shipped data, not from this record.

## 6. Follow-ups

- A shipped-game reading to lift the cap: a stock-UI lift readout on one `deltaWing` at a stated speed and AoA, or
  the `Aeris 4A` lift-off speed with the same take-off technique.
- The whole-vessel drag here (31 kN at 100 m/s, AoA 0) is a second reference for the known-bugs drag-scale entries
  (plan 126 `Mallard`).
