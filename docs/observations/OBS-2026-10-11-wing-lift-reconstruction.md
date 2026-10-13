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

**⚠ Read §4.8 before using any body-drag or body-lift value:** for 411 of 471 parts the reconstruction flies flat
drag-cube coefficients that the shipped game does not.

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

### 4.7 Intake drag, rocket body lift, drag-cube faces (follow-up, same day)

Fourth menu run (part detail): for each named part, its own force at the six cases of §4.6, split into body force and
lifting-surface force, and the part's drag-cube face values as the reconstruction holds them: face area (m²), drag
coefficient, depth (m) per face, then the weighted area and the area left after occlusion by neighbours. Faces are
part-local ±X, ±Y, ±Z; +Y is the part's "up". N unless stated. **Lifting-surface force was 0 for every part below**,
so all lift here is body lift.

**Intake, `shockConeIntake` on `Aeris 4A`** (both intakes agree to 0.4 N; one shown):

| Case | Mounted drag | Mounted lift | Lone drag | Lone lift |
|---|---|---|---|---|
| 100 / 0 | 299.7 | 0 | 2,862.9 | 0 |
| 100 / 7 | 424.4 | 187.2 | 2,968.8 | 185.6 |
| 160 / 0 | 627.0 | 0 | 6,282.1 | 0 |
| 160 / 7 | 895.1 | 479.3 | 6,508.8 | 475.3 |
| 256 / 0 | 1,297.9 | 0 | 15,150.3 | 0 |
| 256 / 7 | 1,905.5 | 1,227.1 | 15,656.1 | 1,216.7 |

Faces (one cube, weight 1): area ±X 0.7486, ±Y 1.213, ±Z 0.7486; drag +X/−X 0.6888, +Y 0.3, −Y 1.0, +Z 0.6903,
−Z 0.6872; depth ±X/±Z 0.7222, +Y 1.1832, −Y 0.1007. **Mounted, the −Y face's area after occlusion is 0** (lone:
1.213); every other face is unchanged. **Intakes closed** (on the craft, both toggled, state confirmed in the
readout; and on the lone part): **every value identical** to open, to 0.5 N.

**Rocket body lift, `GDLV3`, fairing closed** — lift (N); the ratio lift / q (m²) is the same at all three speeds:

| Part | 100 / 7 | 160 / 7 | 256 / 7 | lift / q, all three |
|---|---|---|---|---|
| `fairingSize2` | 6,484.5 | 16,600.3 | 42,496.6 | 1.2251 |
| `Rockomax64.BW` | 8,781.5 | 22,480.7 | 57,550.5 | 1.6591 |
| `engineLargeSkipper.v2` | 2,858.4 | 7,317.5 | 18,732.9 | 0.5400 |
| `solidBooster1-1` (2 of 4) | 3,500.7 | 8,961.9 | 22,942.4 | 0.6614 |
| `solidBooster1-1` (other 2) | 3,033.5 | 7,765.9 | 19,880.6 | 0.5731 |
| `pointyNoseConeB` (2 of 4) | 256.5 | 656.5 | 1,680.7 | 0.0485 |
| `pointyNoseConeB` (other 2) | 235.0 | 601.5 | 1,539.8 | 0.0444 |
| `asasmodule1-2` | 454.7 | 1,164.1 | 2,980.0 | 0.0859 |

(lift/q from the 160 m/s value; 100 and 256 m/s agree to ≤ 0.1 %.) At AoA 0 every one of these is below 60 N
(boosters ±9 / ±23 / ±58, nose cones ±1 / ±3 / ±7, others 0). The two booster/nose-cone pairs are the pairs in and
across the AoA plane. Body-lift multiplier 1 on every part listed.

**Drag** (AoA 0; 100 / 160 / 256 m/s): `fairingSize2` 11,760 / 26,319 / 68,463; `Rockomax64.BW` 4,064 / 8,994 /
22,333; `engineLargeSkipper.v2` 11,289 / 24,908 / 61,013; `solidBooster1-1` 5,413–5,425 / 11,969–11,997 /
29,607–29,678; `pointyNoseConeB` 2,831–2,832 / 6,363–6,366 / 16,841–16,850; `asasmodule1-2` 118 / 256 / 587.
AoA 7: `asasmodule1-2` 462 / 1,008 / 2,386.

**Faces as mounted on `GDLV3`** (area m²; drag coefficient 1.0 on every face unless given; "occl." = area after
occlusion):

| Part | ±X | ±Y | ±Z | occl. +Y | occl. −Y | depth ±X / ±Y / ±Z m |
|---|---|---|---|---|---|---|
| `fairingSize2` (closed) | 15.0437 | 5.0971 | 15.0437 | 3.8841 | 0.4538 | 2.7625 / 6.8513 / 2.7625 |
| `asasmodule1-2` | 1.2451 | 4.6433 | 1.2451 | 0 | 0 | 1.3447 / +0.5737 −0.5463 / 1.3447 |
| `Rockomax64.BW` | 19.96 | 4.934 | 18.69 | 0.2907 | 0.078 | 2.7 / 7.748 / 2.974 |
| `engineLargeSkipper.v2` | 6.053 | 4.856 | 6.062 | 0 | 4.856 | 2.703 / 2.629 / 2.7 |
| `solidBooster1-1` | 9.669 | 1.432 | 10.07 | 0.219 | 1.432 | 1.5 / 8.076 / 1.5 |
| `pointyNoseConeB` | 1.307 | 1.213 | 1.303 | 1.213 | 0 | 1.45 / 1.839 / 1.45 |

±X and ±Z are unoccluded on all of these. `asasmodule1-2` drag coefficients: ±X 0.7807, +Y 0.9184, −Y 0.959,
±Z 0.7746. Where a face's occluded area is 0, its drag coefficient after occlusion also reads 0 (`asasmodule1-2` ±Y,
engine +Y, nose cone −Y). Multi-cube parts: `Rockomax64.BW` has two cubes (`1` weight 1, `0` weight 0: ±X 18.69, ±Y
4.853, ±Z 18.69, depth ±Z 2.7); `engineLargeSkipper.v2` has five (`0` weight 1 as tabled; `1`, `2`, `Clean`,
`Fairing` weight 0 — `Clean` ±X 3.405, ±Y 4.853, ±Z 3.495; `Fairing` identical to `0`; `1` ±X 5.957, ±Y 2.51,
±Z 5.967; `2` ±X 4.883, +Y 1.958, −Y 1.957, ±Z 4.893).

**Lone `asasmodule1-2`** (nothing attached): drag 18,465 / 41,045 / 103,993 at AoA 0, 100 / 160 / 256 m/s; lift at
AoA 7 −211 / −540 / −1,383; faces as above, nothing occluded.

### 4.8 Which drag-cube coefficients the reconstruction flies (follow-up, 2026-10-12)

The reconstruction keeps its own `PartDatabase.cfg` beside its game data; it was **rewritten by the reconstruction
during these runs** (2026-10-11 21:41), and differs from the reference install's file. Compared cube by cube (a file
comparison; no game run needed), over the **471 part entries present in both** (34 only in the reference file, 3 only
in the reconstruction's):

| Group | Parts | Observable property |
|---|---|---|
| Identical to the reference file | **60** | 52 of them have a `DRAG_CUBE` block written in the part's own `.cfg`; the other 8 (`EnginePlate1p5/2/3/4`, `ServiceModule18`, `ServiceModule25`, `Size1to0ServiceModule`, `nuclearEngine`) do not |
| Every face coefficient flat at 1.0 | **402** | none has a `DRAG_CUBE` block in its `.cfg`, except `fuelLine` and `strutConnector` (whose cubes are flat too) |
| One flat value per cube, other than 1 | **9** | `GearLarge`, `GearMedium`, `GearSmall`, `SmallGearBay` (`Deployed` 2, `Retracted` 0.5), `parachuteSingle`, `radialDrogue`, `parachuteLarge`, `parachuteRadial`, `parachuteDrogue` (packed 1, semi-deployed 1.25, deployed 12 for `parachuteSingle`) |

So **411 of 471 parts fly flat coefficients in the reconstruction**. In every flat cube the six values are one number,
and that number is the cube's `dragModifier` from the part's `.cfg` (1 where none is given; e.g. `parachuteMk1.cfg`
gives 1.25 and 12 for its semi-deployed and deployed cubes). In the same cubes the **face areas equal the reference
file's** (359 of 402 to 0.1 %; the rest differ in cube count or area) and the **depths differ** (e.g.
`pointyNoseConeB` ±X 1.45 against 0.7222, +Y 1.839 against 1.616, −Y 1.839 against 0.2236). The 60 identical parts keep
the reference coefficients (`shockConeIntake` +Y 0.3, `asasmodule1-2` 0.78–0.96, as in §4.7).

As-loaded face coefficients (drag / depth m per face; reconstruction against reference file):

| Part | Face | Reconstruction | Reference file |
|---|---|---|---|
| `pointyNoseConeB` | +X / −X | 1 / 1.45, 1 / 1.45 | 0.7217 / 0.7222, 0.7198 / 0.7222 |
| | +Y / −Y | 1 / 1.839, 1 / 1.839 | 0.4498 / 1.616, 0.914 / 0.2236 |
| | +Z / −Z | 1 / 1.45, 1 / 1.45 | 0.6612 / 1.223, 0.7592 / 0.7222 |
| `fuelTank` | ±X, ±Z | 1 / 1.45 | 0.7695 / 0.7222 |
| | ±Y | 1 / 2.149 | 0.9103 / 0.177 |
| `MK1Fuselage` | ±X | 1 / 1.45 | 0.7714 / 0.7222 |
| | ±Y | 1 / 2.138 | 0.9716 / 0.1341 |
| | ±Z | 1 / 1.45 | 0.7688 / 0.7222 |
| `solidBooster1-1` | ±X | 1 / 1.5 | 0.7725–0.7726 / 0.7471 |
| | +Y / −Y | 1 / 8.076, 1 / 8.076 | 0.8568 / 7.126, 0.6525 / 1.235 |
| | ±Z | 1 / 1.5 | 0.794 / 0.7294, 0.7936 / 0.7294 |

Areas are equal in every row. The reference install's file is the shipped game's own output on the owner's machine
(dated 2026-08-05), so **the shipped game generated non-flat coefficients for these parts and the reconstruction
generates flat ones** `[P]`: the flattening is a reconstruction defect, not shipped behaviour.

**Consequence for §4.2–4.7.** Every body drag and body lift value in this record for a part in the flat group is the
reconstruction's force law applied to *flat* coefficients and different depths, not to the shipped cube. That
includes the `Aeris 4A` cockpit, engines, tanks and fuselage (§4.2 body columns, §4.5), the lone `MK1Fuselage` /
`fuelTank` (§4.5), and on `GDLV3` the boosters, nose cones, tank, engine, radial decouplers and the exposed payload
except `Decoupler.1` (§4.6, §4.7). On the `Aeris 4A` every body-drag part is in the flat group except the two
`shockConeIntake` (the gear bays are `other`). The fairing's cube is built at run time (it reads with an empty name in
§4.7), so the database entry does not decide it; its face coefficients read 1.0 as well. **Not affected:** lifting-surface forces (§4.2–4.4 wing columns, which use no cube), the take-off
only insofar as body drag is small at lift-off, and parts in the identical group (`shockConeIntake`, `asasmodule1-2`,
`probeCoreCube`, `Decoupler.1`, …). These body values remain correct as statements about the reconstruction and are
**not a reference for the shipped game** for flat-group parts.

**Body values superseded for the shipped game by** `OBS-2026-10-12-round3-reconstruction.md` §5 (same 12 cases,
shipped cubes). **Restored 2026-10-12:** the reconstruction's `PartDatabase.cfg` has since been replaced by the reference install's
file (old one kept as `PartDatabase.reconstruction-flat-2026-10-11.cfg.bak`); runs from `OBS-2026-10-12` on use the
shipped cubes. Values in this record were taken before that.

### 4.9 Lone parts with the loaded cube and with the reference cube (follow-up, 2026-10-12)

Menu run in the reconstruction: each lone part (nothing attached, flow along part +Y, 500 m air) evaluated twice — with
its cube as the reconstruction loaded it, then with the face values (area, coefficient, depth) replaced by the
reference install's `PartDatabase.cfg` entry, then restored. Drag N (lift N at AoA 7 in brackets).

| Part | Cube | 100 / 0 | 160 / 0 | 256 / 0 | 100 / 7 | 160 / 7 | 256 / 7 |
|---|---|---|---|---|---|---|---|
| `pointyNoseConeB` | loaded (flat) | 5,362 | 11,946 | 30,509 | 5,984 (425) | 13,333 (1,087) | 34,060 (2,784) |
| | reference | **2,833** | **6,191** | **14,730** | 3,073 (381) | 6,711 (976) | 15,942 (2,497) |
| `fuelTank` | loaded (flat) | 5,552 | 12,366 | 31,538 | 6,745 (956) | 15,026 (2,448) | 38,349 (6,268) |
| | reference | 4,841 | 10,739 | 27,033 | 5,450 (709) | 12,067 (1,816) | 30,181 (4,649) |
| `MK1Fuselage` | loaded (flat) | 5,552 | 12,366 | 31,539 | 6,746 (957) | 15,027 (2,450) | 38,353 (6,271) |
| | reference | 5,201 | 11,567 | 29,364 | 5,804 (697) | 12,881 (1,785) | 32,473 (4,570) |
| `solidBooster1-1` | loaded (flat) | 7,738 | 17,210 | 43,628 | 12,791 (4,523) | 28,476 (11,578) | 72,475 (29,639) |
| | reference | 4,363 | 9,583 | 23,417 | 7,559 (3,575) | 16,600 (9,152) | 40,474 (23,429) |
| `shockConeIntake` | loaded = reference | 2,863 | 6,282 | 15,151 | 2,969 (186) | 6,509 (475) | 15,656 (1,217) |
| `asasmodule1-2` | loaded = reference | 18,465 | 41,045 | 103,996 | 18,676 (−211) | 41,499 (−540) | 105,038 (−1,383) |

q 5,292.9 / 13,549.9 / 34,687.7 Pa, Mach 0.2836 / 0.4537 / 0.7259; temperature offset 25.50 K. The two
identical-group parts give the same values both ways (to ≤ 8 N, the reference file's rounder depths), so the
substitution itself changes nothing else. **For flat-group parts the reference cube gives 6 % (`MK1Fuselage`), 13 % (`fuelTank`),
44 % (`solidBooster1-1`) and 48 % (`pointyNoseConeB`) less drag nose-on, and 10–27 % less body lift at AoA 7.** The rows marked *reference* are the
best available estimate of the shipped game's lone-part forces `[P]`; the *loaded* rows (and §4.5's lone values,
which equal them) are the reconstruction defect of §4.8.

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
- Intake and rocket parts (§4.7): a mounted `shockConeIntake` makes 300 N at 100 m/s nose-on against 2,863 N alone;
  the only face that differs is its rear (−Y) face, fully occluded when mounted. The intake toggle changes nothing.
  Body lift on every rocket part measured is exactly proportional to q over Mach 0.28–0.73 (lift / q constant to
  ≤ 0.1 %), with a per-part constant.
- **Confidence for promotion:** `[P]` (ceiling, §0).
- **Spec action:** `09` "Lift scale" cites this record as the reference it asked for; the `[H]` there is now
  measured against, not settled — which scale constant produces the factor is Periapsis's to determine from
  shipped data, not from this record.

## 6. Follow-ups

- A shipped-game reading to lift the cap: a stock-UI lift readout on one `deltaWing` at a stated speed and AoA, or
  the `Aeris 4A` lift-off speed with the same take-off technique.
- The whole-vessel drag here (19.2 kN at 100 m/s, AoA 0) is a second reference for the known-bugs drag-scale entries
  (plan 126 `Mallard`).
