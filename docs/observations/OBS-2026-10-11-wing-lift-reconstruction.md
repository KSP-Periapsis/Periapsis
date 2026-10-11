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
twice; lift agrees to rounding. The second run added drag for 14 parts that in fact contribute none (see the
correction under §4.2); §4.2 gives the corrected values.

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
| 1 | 100 | 0 | 29,175 | 19,217 | 29,208 | 1,475 | −33 | 17,741 | 0.2836 | 5,294.2 |
| 2 | 100 | 3 | 114,799 | 32,290 | 112,701 | 9,177 | 2,098 | 23,113 | 0.2836 | 5,294.2 |
| 3 | 100 | 7 | 233,697 | 63,550 | 222,206 | 33,338 | 11,491 | 30,211 | 0.2836 | 5,294.2 |
| 4 | 100 | 10 | 324,678 | 97,031 | 301,844 | 61,576 | 22,834 | 35,455 | 0.2836 | 5,294.2 |
| 5 | 160 | 0 | 53,111 | 42,821 | 53,195 | 3,604 | −85 | 39,217 | 0.4538 | 13,553.3 |
| 6 | 160 | 3 | 210,629 | 69,069 | 205,260 | 17,891 | 5,370 | 51,178 | 0.4538 | 13,553.3 |
| 7 | 160 | 7 | 434,116 | 129,593 | 404,699 | 62,606 | 29,417 | 66,986 | 0.4538 | 13,553.3 |
| 8 | 160 | 10 | 608,196 | 193,411 | 549,741 | 114,747 | 58,455 | 78,664 | 0.4538 | 13,553.3 |
| 9 | 256 | 0 | 71,612 | 108,154 | 71,828 | 10,893 | −216 | 97,262 | 0.7260 | 34,696.4 |
| 10 | 256 | 3 | 290,903 | 159,681 | 277,157 | 31,888 | 13,746 | 127,793 | 0.7260 | 34,696.4 |
| 11 | 256 | 7 | 621,762 | 265,090 | 546,454 | 96,939 | 75,308 | 168,151 | 0.7260 | 34,696.4 |
| 12 | 256 | 10 | 891,945 | 370,001 | 742,301 | 172,032 | 149,644 | 197,969 | 0.7260 | 34,696.4 |

**Correction (2026-10-11, same day).** An earlier version of this table, and the reply sent from it, gave drag and
body drag 11.8 / 26.1 / 64.0 kN higher at 100 / 160 / 256 m/s. The check counted 14 parts that have no drag cubes
(the 12 lifting parts and 2 `fuelLine`) with a fallback drag value; the follow-up breakdown (§4.5) found those
parts contribute **no** body drag in the reconstruction. The first of the two runs, which skipped them, had it
right (case 1 drag 19,210 N). Lift columns are unaffected.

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

### 4.5 Body force per part (follow-up, same day)

Second menu run, same craft and air (density 1.0586 kg/m³ this run; the craft re-settled, so values differ from §4.2
in the fourth significant figure). "Body" = all aerodynamic force outside the lifting-surface force. N.

| Case | Body drag total | Body lift total | Body drag on the 12 lifting parts |
|---|---|---|---|
| 100 m/s, AoA 0 | 17,738 | −33 | 0 |
| 256 m/s, AoA 0 | 97,242 | −216 | 0 |
| 100 m/s, AoA 7 | 30,206 | 11,489 | 0 |
| 256 m/s, AoA 7 | 168,116 | 75,295 | 0 |

**The 12 lifting parts and the 2 `fuelLine` parts have no drag cubes and contribute no body drag or body lift**
in any case; their only aerodynamic force is the lifting-surface force of §4.2 / §4.3.

Top 10 parts by body drag (drag N / lift N):

| # | 100 m/s, AoA 0 | 256 m/s, AoA 0 | 100 m/s, AoA 7 | 256 m/s, AoA 7 |
|---|---|---|---|---|
| 1 | `Mark1Cockpit` 3,047 / 0 | `Mark1Cockpit` 18,002 / 0 | `Mark1Cockpit` 4,439 / 1,124 | `Mark1Cockpit` 25,943 / 7,365 |
| 2 | `turboFanEngine` 3,029 / 0 | `turboFanEngine` 16,379 / 0 | `turboFanEngine` 4,311 / 1,211 | `turboFanEngine` 23,705 / 7,939 |
| 3 | `turboFanEngine` 3,028 / 0 | `turboFanEngine` 16,371 / 0 | `turboFanEngine` 4,310 / 1,208 | `turboFanEngine` 23,698 / 7,918 |
| 4 | `toroidalAerospike` 2,427 / 0 | `toroidalAerospike` 13,118 / 0 | `fuelTank.long` 3,232 / 2,261 | `fuelTank.long` 18,203 / 14,815 |
| 5 | `fuelTank.long` 812 / 0 | `fuelTank.long` 4,392 / 0 | `toroidalAerospike` 2,742 / 313 | `toroidalAerospike` 14,918 / 2,049 |
| 6 | `MK1Fuselage` 668 / 0 | `MK1Fuselage` 3,611 / 0 | `MK1Fuselage` 1,897 / 1,159 | `MK1Fuselage` 10,628 / 7,597 |
| 7 | `fuelTank` 415 / 0 | `RCSBlock.v2` 2,288 / −98 | `fuelTank` 1,647 / 1,149 | `fuelTank` 9,276 / 7,531 |
| 8 | `fuelTank` 415 / 0 | `RCSBlock.v2` 2,288 / −98 | `fuelTank` 1,647 / 1,150 | `fuelTank` 9,276 / 7,539 |
| 9 | `RCSBlock.v2` 402 / −15 | `fuelTank` 2,246 / 0 | `dockingPortLateral` 1,031 / 685 | `dockingPortLateral` 5,797 / 4,492 |
| 10 | `RCSBlock.v2` 402 / −15 | `fuelTank` 2,243 / 0 | `advSasModule` 602 / 244 | `advSasModule` 3,417 / 1,596 |

Body lift below 0.3 N in magnitude at AoA 0 is shown as 0.

**Lone part**, nothing attached (unoccluded), flow along the long axis, 160 m/s, q 13,550.6 Pa, Mach 0.4537:

| Part | AoA 0 drag | AoA 7 drag | AoA 7 body lift |
|---|---|---|---|
| `MK1Fuselage` | 12,367 | 15,028 | 2,450 |
| `fuelTank` | 12,366 | 15,026 | 2,449 |

Mounted in the craft, the same `MK1Fuselage` makes 668 N at 100 m/s, AoA 0 (q 5,293 Pa); alone at that q it would make
about 4,830 N (scaled by q only), so neighbours shield it to roughly 14 %.

### 4.6 Fairing (follow-up, same day)

Stock `GDLV3` (27 parts; a closed `fairingSize2` shell over a payload), standing on the pad, engines off, same menu
as §4.5 but listing every part and including lifting-surface force (it has none). Air at 500 m, density 1.0585–1.0587
kg/m³. AoA is measured from the control part's axis, which stands 0.05° from vertical. Forces in N.

**Totals, closed vs deployed** (deployed = shell jettisoned on the pad, same 27 parts, mass 75,874 → 75,325 kg):

| Case | Closed drag | Closed lift | Deployed drag | Deployed lift |
|---|---|---|---|---|
| 100 m/s, AoA 0 | 61,352 | −1 | 66,396 | −1 |
| 160 m/s, AoA 0 | 136,353 | −3 | 147,689 | −2 |
| 256 m/s, AoA 0 | 344,662 | −6 | 374,585 | −6 |
| 100 m/s, AoA 7 | 113,192 | 32,946 | 114,081 | 28,822 |
| 160 m/s, AoA 7 | 251,908 | 84,341 | 253,982 | 73,785 |
| 256 m/s, AoA 7 | 640,433 | 215,914 | 646,598 | 188,889 |

**Closed: 11 parts are shielded** and carry 0 N in every case: the payload (`probeCoreOcto.v2`, `fuelTank.long`,
`batteryBankMini`, `dockingPort3`, `Decoupler.1`, 2 × `adapterSmallMiniShort`) and the 4 `strutConnector`.

**Fairing part's own force** (drag / lift):

| Case | Closed | Deployed |
|---|---|---|
| 100 m/s, AoA 0 | 11,764 / 0 | 9,401 / 0 |
| 160 m/s, AoA 0 | 26,327 / 0 | 21,114 / 0 |
| 256 m/s, AoA 0 | 68,487 / 0 | 55,712 / 0 |
| 100 m/s, AoA 7 | 19,302 / 6,476 | 9,898 / −79 |
| 160 m/s, AoA 7 | 43,131 / 16,578 | 22,222 / −203 |
| 256 m/s, AoA 7 | 111,501 / 42,439 | 58,534 / −519 |

**Payload parts once exposed** (drag / lift):

| Part | 100, AoA 0 | 160, AoA 0 | 256, AoA 0 | 100, AoA 7 | 160, AoA 7 | 256, AoA 7 |
|---|---|---|---|---|---|---|
| `fuelTank.long` | 2,701 / 0 | 6,044 / 0 | 15,719 / 0 | 5,106 / 2,115 | 11,406 / 5,414 | 29,446 / 13,859 |
| `adapterSmallMiniShort` | 1,963 / 0 | 4,418 / 0 | 11,757 / 0 | 2,038 / −59 | 4,585 / −150 | 12,182 / −384 |
| `adapterSmallMiniShort` | 1,760 / 0 | 3,882 / 0 | 9,510 / 0 | 1,836 / 83 | 4,054 / 213 | 9,952 / 545 |
| `dockingPort3` | 718 / 0 | 1,615 / 0 | 4,287 / 0 | 807 / 37 | 1,813 / 95 | 4,794 / 244 |
| `probeCoreOcto.v2` | 237 / 0 | 524 / 0 | 1,283 / 0 | 370 / 125 | 820 / 319 | 2,041 / 818 |
| `batteryBankMini` | 22 / 0 | 49 / 0 | 120 / 0 | 89 / 62 | 197 / 158 | 499 / 405 |
| `Decoupler.1` | 14 / 0 | 31 / 0 | 69 / 0 | 57 / 70 | 124 / 179 | 285 / 457 |
| `strutConnector` ×4 | 0 | 0 | 0 | 0 | 0 | 0 |
| **payload sum** | 7,414 | 16,563 | 42,745 | 10,303 | 22,999 | 59,199 |

(`strutConnector` has no drag cubes and contributes nothing either way, as the lifting parts in §4.5.)

**Other parts, closed, 160 m/s** (drag; lift at AoA 7 in brackets): `engineLargeSkipper.v2` 24,907 (7,315 at AoA 7);
`solidBooster1-1` ×4 11,985–11,999 (7,732–8,937); `Rockomax64.BW` 8,977 (22,410); `pointyNoseConeB` ×4
6,365–6,367 (600–655); `radialDecoupler` ×4 611–620 (242–267); `asasmodule1-2` 257 (1,162). These change by less than
0.1 % when the fairing is deployed, except `asasmodule1-2` (257 → 256).

**Lone fairing**, `fairingSize2` base with a closed shell and nothing inside or attached (shell profile taken from
`GDLV3` and closed to a point; in the editor 0.726 t, 6.8 m tall, 2.6 m wide), standing on the pad:

| Case | Drag | Lift |
|---|---|---|
| 100 m/s, AoA 0 | 21,793 | 0 |
| 160 m/s, AoA 0 | 48,570 | 0 |
| 256 m/s, AoA 0 | 124,220 | 0 |
| 100 m/s, AoA 7 | 22,201 | −269 |
| 160 m/s, AoA 7 | 49,479 | −689 |
| 256 m/s, AoA 7 | 126,547 | −1,764 |

Its open bottom face is exposed here; on `GDLV3` it is attached. **Anomaly, unexplained:** the flight scene reported
the lone fairing's vessel mass as 4,551 kg against the editor's 726 kg; forces do not depend on mass.

## 5. Conclusion

- **Finding:** the reconstruction's `Aeris 4A` makes **222 / 405 / 546 kN** of wing-surface lift at 100 / 160 /
  256 m/s, AoA 7°, 500 m, and leaves the runway at **92.7 m/s** at 9.5° pitch. Periapsis's plan 168 point for the
  same cases is 23.1 / 41.6 / 54.1 kN and a 367 m/s lift-off: **ratios 9.6×, 9.7×, 10.1×**, nearly constant over
  speed. Periapsis's lift is about one order of magnitude low, uniformly; the speed dependence (falling with Mach)
  already matches.
- A single `deltaWing` or `wingConnector` at 160 m/s, AoA 7°: 87.5 kN lift, 11.9 kN drag.
- Lifting parts carry no body drag of their own (§4.5). A lone `MK1Fuselage` or `fuelTank` nose-on at 160 m/s:
  12.37 kN drag at AoA 0, 15.03 kN at AoA 7 (2.45 kN body lift).
- Fairing (§4.6): closed, the payload is fully shielded (0 N); deploying the shell raises `GDLV3` drag 8.2–8.7 %
  at AoA 0 and drops lift at AoA 7 by 12.5 %. The closed fairing part carries 19 % of the vehicle's drag at AoA 0
  and nearly all of its own lift; open, its lift goes to about zero.
- **Confidence for promotion:** `[P]` (ceiling, §0).
- **Spec action:** `09` "Lift scale" cites this record as the reference it asked for; the `[H]` there is now
  measured against, not settled — which scale constant produces the factor is Periapsis's to determine from
  shipped data, not from this record.

## 6. Follow-ups

- A shipped-game reading to lift the cap: a stock-UI lift readout on one `deltaWing` at a stated speed and AoA, or
  the `Aeris 4A` lift-off speed with the same take-off technique.
- The whole-vessel drag here (19.2 kN at 100 m/s, AoA 0) is a second reference for the known-bugs drag-scale entries
  (plan 126 `Mallard`).
