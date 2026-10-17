# 329 - Craft on the pad deck, chute wobble, far and crisp shadows

**Status:** DONE (2026-10-17). Items 1 and 2 are measured and bounded rather than fixed (below); item 3 is fixed. Branch `329-pad-chute-shadows`.

## 1. Craft sunk into the pad deck (Godot head)

Added instruments, no sim change. `site` (and the new `padDeck` of `hub`) now report the **lowest visible non-clamp vertex** against the first drawn surface under it (`lowestNonClampAboveDeckMetres`); the old "lowest vertex" read hidden meshes and
the stretched launch-clamp trusses (2.09 m under the deck for Kerbal X), which is what plan 294 saw. `PERIAPSIS_SITE_CLOSE=bell` is a deck-level close shot of the bells.

| Case (tier 3 unless noted) | Lowest non-clamp vertex above the drawn surface under it |
|---|---|
| Kerbal X, Kerbal 2, Ariane 5, Learstar A1, Z-MAP, Science Jr, Ion probe | 0.119 to 0.119 (the install marker is 0.1208 over the deck) |
| 12 further VAB craft (GDLV3, Kerbal 1, Orbiter One, AeroEquus, Dynawing ...) | 0.02 to 0.20, none under the deck |
| Space Station Core | -0.04 (a docking port, 4 cm) |
| Super-Heavy Lander (legs, LV-909 v2 with a variant bell) | -0.084 |
| Hub launch of Kerbal X, tier 1 / 2 / 3 | +0.167 / +0.230 / +0.184 (above the decal, bars, grate) |

A fresh spawn of an ordinary rocket does not sit in the deck. The one craft that does is the legged lander: the contact solver rests its hull boxes (drag cubes) on the marker plane, and the Terrier v2's cube is about 0.2 m
shorter than the bell it draws with that variant. Not fixed: a mesh-measured rest height was tried (head measures the drawn reach, `SetMeasuredPadRestClearance` in the sim) and made Kerbal 1 and GDLV3 worse (0.139 to -0.011), because
the rest is decided by the hull and wheel contact path, not the pad hold alone; it was removed. Open follow-up: per-variant drag cubes for the hull (needs the variant to cube-label mapping).

## 2. Wobble when the chute opens

`ChuteWobble329Tests` drops a Mk1 pod + Mk16 from 2.5 km, stages at once and records the angular rate. Aligned deploys (pod axis within 25 degrees of the flow, the re-entry case) swing once and settle: 10 degrees at 150 m/s peaks at
0.61 rad/s and is under 0.1 rad/s after 0.9 s; 25 degrees peaks at 1.9 rad/s, settles in 1.3 s; exact alignment 0.002 rad/s. Broadside flow (pod on its side, or 60 m/s across) peaks at 7.8 to 9.3 rad/s and rings 3 to 9 s; the Mk1-3 pod
with the Mk16-XL peaks at 4.8 rad/s.

Ruled out as the cause (each measured): stability assist (off: same peaks), the cube blend at phase changes (continuous), the application point (the part origin, CoM-relative, as the code documents), a per-part `angularDrag`
(the sim ignores the key; the vessel mean is 2.2 against the implied 1: peaks down 8 %), rotational drag at the chute's lever arm (under 1 %). The broadside peak is the canopy cube's side faces (plan 200: X 72.79 m2 at Cd 7.57) acting at
a 0.9 m lever on an inertia of about 300 kg m2. With no reference angular rate to hold it to, the sim is unchanged; the aligned cases are asserted, the broadside ones logged.

## 3. Shadows

`SunLight`: the cascade splits were fractions of the maximum distance (0.05/0.2/0.5), so at 5 km the first cascade covered 250 m and a rover's shadow was mush. Now the near cascades are fixed in metres, about 40 m, 200 m and 2 km (two cascades:
60 m), the last takes the rest; the fade starts at 90 % of the distance (Godot default 80 %); the blur is 1.0 for hard and soft. `GraphicsSettings`: maximum 50 km (was 5 km), default 3 km (was 600 m). The harness `shadows` scenario
adds a 20 km pass and camera distances 1.5, 6 and 15 km (cube scaled with the distance).

## Verification

- `shadows`: 21 of 21 cases pass (3 km, 100 m and 20 km settings; shadow present at 15 km under 20 km, absent beyond the setting). A 10 m close shot is identical at 3 km and at 20 km (crisp).
- `hub -shadows on`: building shadows across the whole space centre (`hub-overview.png`).
- Tests: Data settings (80), `ChuteWobble329Tests` (6), full suite once at the end (task doc).
