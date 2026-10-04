# OBS-2026-10-03 — Terrain altitude around the two launch-site elevation decals

**Status:** complete — **⚠ provenance exception, read before citing**
**Date of run:** 2026-10-03
**Observer:** Claude (AI assistant), at the project owner's explicit direction
**Reference install:** **not the reference install.** Readings come from the owner's *decompiled reconstruction*
(Activity B, `unity-merged/ExportedProject`, Unity 2019.4.18f1), running in the editor.
**OS:** Windows 11

**Question id:** Q-14-066
**Cites / promotes into:** `14` §7.14.6.1–§7.14.6.2 (decal projection and height combine); `17` §7.3

---

## 0. Provenance exception

This record departs from `11` §1 in two ways, and says so here so that nothing citing it can launder it.

1. **The source is the decompiled reconstruction, not the shipped game.** Known decompiler-artefact bugs in that
   rebuild could in principle affect terrain.
2. **The measurement used the reconstruction's own terrain-height function**, not a vessel resting on the ground.
   Finding that function meant reading decompiled source, which `CLAUDE.md` prohibits for Periapsis work.

The project owner waived both for this task on 2026-10-03 (the exception is recorded in the workshop
`CLAUDE.md`). Only measured *values* enter this record: no code, names or logic from the decompiled source. Each
row is the terrain altitude the running program reports at a given latitude and longitude, which is the same
external quantity a lander would read.

**Confidence ceiling: `[P]`.** Anything promoted from this record is `[P]` at most, until spot readings in the
shipped game agree with it. The pad and one runway end are enough; see §6.

## 1. Question

What is the terrain altitude above the home body's datum at known positions on and around the space centre and
the island airfield?

## 2. Hypothesis

Exploratory. The readings are meant to fix the decal scale, rotation and height formula (`14` §7.14.6.2).

**Falsifier for §7.14.6.1's "local heightfield" reading:** a single altitude at every point.

## 3. Procedure

1. Load the reconstruction in the editor, enter Play mode and wait for the space-centre scene.
2. A one-off editor menu command (`Assets/Editor/DecalHeightSampler.cs` in the reconstruction project, not in
   this repo) asks the home body for terrain altitude, with negative (sea-floor) values allowed, at each of 51
   requested points. Points are on rings around each decal centre (`17` §3.3): the space centre at 0, 2, 4, 6.5
   and 9.5 km in 8 directions (the 9.5 km ring in 4); the island at 0, 0.5, 1 and 1.7 km (the 1.7 km ring in 4).
   Metres per degree = 10,472.
3. The same command searched the loaded scene for runway-end and spawn markers, read each one's latitude and
   longitude, and sampled terrain there too (the `A-` rows).

Terrain is reported directly, so no lander height needs subtracting. A negative value is sea floor and is flagged
`sea`.

**Isolation:** stock content as shipped with the reconstruction; no add-ons.

## 4. Results

Full data: [`data/OBS-2026-10-03-launch-site-terrain-heights.csv`](data/OBS-2026-10-03-launch-site-terrain-heights.csv)
(columns `id, lat, lon, terrain_m, sea`). Summary:

**Anchors**

| Anchor | Latitude | Longitude | Terrain (m) |
|---|---|---|---|
| Launch-pad spawn | −0.097208 | −74.557676 | 64.785 |
| Runway marker `End09` | −0.048613 | −74.717653 | 64.785 |
| Runway marker `End27` | −0.050139 | −74.501810 | 62.299 |
| `End27` spawn point (off the runway's end) | −0.050234 | −74.492673 | 58.914 |
| Island airfield spawn point | −1.529275 | −71.885305 | 114.927 |
| Space-centre object origin (`17` §3.2 direction) | −0.096910 | −74.600388 | 64.785 |

No island runway-end markers were loaded in this scene.

**Space-centre rings (decal centre −0.29073, −74.60039)**

| Ring | N | NE | E | SE | S | SW | W | NW |
|---|---|---|---|---|---|---|---|---|
| 0 km | 64.781 | | | | | | | |
| 2 km | 64.785 | 64.785 | 62.834 | sea −19.7 | 5.5 | 70.0 | 62.5 | 64.785 |
| 4 km | 64.786 | sea −362.9 | sea −455.0 | sea −248.9 | sea −143.4 | 274.9 | 118.4 | 64.786 |
| 6.5 km | sea −328.5 | sea −740.0 | sea −696.8 | sea −649.7 | sea −275.8 | 236.1 | 242.7 | 133.3 |
| 9.5 km | sea −557.7 | | sea −799.3 | | sea −625.2 | | 206.6 | |

**Island rings (decal centre −1.51037, −71.91859)**

| Ring | N | NE | E | SE | S | SW | W | NW |
|---|---|---|---|---|---|---|---|---|
| 0 km | 111.949 | | | | | | | |
| 0.5 km | sea −130.5 | sea −4.0 | 107.2 | 119.9 | 239.9 | 115.0 | 103.9 | sea −19.3 |
| 1 km | sea −444.4 | sea −269.5 | 112.0 | 235.4 | 330.3 | 51.2 | 48.0 | sea −291.9 |
| 1.7 km | sea −617.1 | | 5.8 | | 523.7 | | sea −126.1 | |

## 5. Conclusion

- **Finding 1 — the space-centre plateau is flat at 64.785 m `[P]`.** The pad, `End09`, the space-centre
  origin and five ring points (2N, 2NE, 2NW, 4N, 4NW) agree to within 1 mm, and the decal centre reads 64.781.
  A plateau reaching 4 km north of the decal centre fits `+28 = 7500` as the decal **radius** (plateau about
  5.3 × 6.0 km). It does not fit the full-width reading (about 2.7 × 3.0 km).
- **Finding 2 — runway marker naming `[P]`.** `End09` is the **west** end (−74.7177°) and `End27` the east end
  (−74.5018°); each end is named for the heading of a take-off from it. The pad (−74.5577°) lies east of the
  space-centre origin (−74.6004°), which agrees with `17` §7.3's "+x is east" `[P]`.
- **Finding 3 — the byte doesn't map to height on its own.** Correlating measured height with decal byte 1
  under 4 rotations × mirror × 2 scales (`decalfit points`) peaks at r = 0.66 (space centre) and r = 0.36
  (island), with implausible slopes. Most off-plateau points are governed by the planet-wide terrain (sea floor
  to −800 m, hills to +275 m), so the model has to be *global terrain combined with the decal*, not the decal
  alone. That fit is not done here.
- **Confidence for promotion:** `[P]` at most (§0).
- **Spec action:** `14` §7.14.6.2 cites this record. The combined fit (global sampler + decal against these
  rows) is the next step for plan 066.

## 6. Follow-ups

- **Upgrade to `[C]`:** in the *shipped* game, land at the pad and at one runway end and read terrain altitude.
  Agreement with 64.785 m clears §0's ceiling for this whole record.
- **Combined fit:** terrain = f(global elevation, decal bytes, `+48`/`+64`/`+84`), fitted against the land rows
  of the CSV.
