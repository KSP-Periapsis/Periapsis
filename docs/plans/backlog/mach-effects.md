# Mach and re-entry effects (aero FX)

**Requested:** owner, 2026-10-24 (missing feature).

## Goal

The streaks of condensation and shock around a craft flying fast in the atmosphere, as the original shows: pale
"mach" streaks wrapping the craft from about Mach 1 in thick air, turning into orange/red re-entry plasma as the
heating (shock temperature, convective flux) rises, drawn from the craft's leading surfaces in the flow direction and
fading with altitude and speed. Plan 070 left part glow and plasma visuals out of scope.

## Diagnosis so far

- The drivers already exist in sim: Mach, dynamic pressure, shock temperature and per-part convective flux (plans 070,
  578), and per-part exposure in the flow (DragOcclusion, plan 576's wake).
- The original's thresholds come from the install's `Physics.cfg` / aero FX settings where present (check for keys
  like the aeroFX density exponent); anything not in data is `[H]`.
- Cost must stay low on large craft (plan 391 rules): one shader effect per vessel (e.g. a flow-aligned shell or
  streak particles from the windward silhouette), not per part per frame.
- Part glow (incandescent skin from temperature) belongs here too, now that plan 578 gives a skin temperature.
