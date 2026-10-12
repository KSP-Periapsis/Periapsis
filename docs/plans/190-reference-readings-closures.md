# 190-reference-readings-closures.md — What OBS-2026-10-12 settles

**Status:** DONE (2026-10-12). Docs only.
**Branch:** `190-reference-readings-closures`
**Fixes:** known-bugs "Lift stall angle", "RCS nozzle geometry approximations", and the face-sign lead of "Chute landing
speed too high".
**Evidence:** `docs/observations/OBS-2026-10-12-reference-readings-reconstruction.md` (`[P]` ceiling, reconstruction
with the shipped `PartDatabase.cfg`). That file reached `main` inside plan 189's squash commit `799516e`: a
`git add -A` picked it up from the working tree. It is the researcher's record, not plan 189's work.

## Settled

- **Stall angle (item 4).** A lone `deltaWing` at 160 m/s rises monotonically to its peak at **AoA 30°** (286,947 N),
  then falls (248,557 N at 35°). The whole `Aeris 4A` also peaks at 30°. That is the shipped `Default` curve's peak at
  sin α = 0.5, which Periapsis evaluates. The 15–20° recollection does not hold for a lone wing.
- **RCS push axis (item 8).** `RCSBlock.v2`: all 9 nozzles push along their own local −Y. `vernierEngine`: its one
  nozzle's +Y is part −X and it pushes part +X, which is −Y of the nozzle again. `mk1-3pod`: all 8 nozzles push in
  ±X / ±Z, none along the pod axis, so there is no fore/aft RCS (Periapsis measured 0.0007 m/s, plan 157). The −Y rule
  Periapsis applies to every nozzle (plan 148) matches all three. Not run live: a vessel carrying a `vernierEngine`.
- **Chute end faces (item 3b).** Lone deployed `parachuteSingle`: drag/q 336.44 m² with +Y or −Y leading (≤ 0.006 %
  apart). Which Y face meets the flow does not change the canopy's drag, so `docs/09` Q5a is not the lever for the
  landing speed. Q5a itself (the general pair-sign question) stays open. The chute entry now waits on a landing
  reading (item 3a).

## Taken up by later plans

- Item 1 (jet flow cap, atmCurve input = density / 1.225) → plan 191.
- Item 6 (terrain altitudes at five points) → plan 192.
