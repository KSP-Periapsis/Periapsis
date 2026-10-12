# OBS-2026-10-12 — Main chute opening on a returning capsule (shipped game)

**Status:** complete (visual readings)
**Date of run:** 2026-10-12
**Observer:** the project owner flew it and read the values off the screen; Claude recorded them
**Reference install:** the shipped game (the reference install), not the reconstruction. Version string not recorded.
**OS:** Windows 11

**Question id:** Periapsis request 2026-10-12, item 2
**Cites / promotes into:** Periapsis known-bugs "Main chute full-open jolt" (plan 050 parachutes)

---

## 1. Question

How does the stock main chute open on a capsule returning from a 30 km periapsis: altitude and speed at semi-deploy
and at full deploy, peak g during full opening, time to settle, landing speed?

## 2. Hypothesis

Exploratory. Periapsis peaks at 29.7 g (140 m/s → 6 m/s in about 8 s).

## 3. Procedure

1. VAB: `mk1-3pod` (Mk1-3 Command Pod) with one `parachuteLarge` (Mk16-XL Parachute) on its top node; nothing else.
2. Cheat menu, Set Orbit: home body, semi-major axis 655,000 m, eccentricity 0.0382 (≈ 80 km × 30 km).
3. Retrograde hold; chute staged (armed) with default settings; descent to landing.
4. Readings taken visually from the flight display (altitude, speed, g-meter).

**Isolation:** stock game data.

## 4. Results

| Event | Altitude | Speed | Notes |
|---|---|---|---|
| Semi-deploy | 16,010 m | 471.9 m/s | |
| Full deploy | 863 m | 130 m/s | |
| Peak g during full opening | — | — | about **11.25 g** (g-meter needle) |
| Full deploy → speed stops falling | — | — | about **4 s** |
| Landing | — | **4.8 m/s** | vertical speed just before touchdown |

All values are read by eye from the screen during the flight; the owner notes small deviations are possible,
especially in peak g and the 4 s settle time.

## 5. Conclusion

- **Finding:** full deploy at 863 m / 130 m/s; peak ≈ 11.25 g; settles in ≈ 4 s; lands at 4.8 m/s.
- **Confidence for promotion:** `[P]` — shipped game, but single run and visual readings; a logged run would
  make the g peak and the settle time `[C]`.
- Against Periapsis (29.7 g; ~8 s from 140 m/s): the shipped peak is about 2.6× lower and settles about twice as fast.

## 6. Follow-ups

- A logged run (time, altitude, speed, g at ≥ 10 Hz) to firm up the peak and the settle time.
