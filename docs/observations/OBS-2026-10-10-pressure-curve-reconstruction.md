# OBS-2026-10-10 — Does the game's pressure function reproduce the stored pressure curve?

**Status:** complete — **⚠ reconstruction-sourced, read §0 before citing**
**Date of run:** 2026-10-10
**Observer:** the project owner ran the check; Claude wrote the check and recorded the result
**Reference install:** **not the reference install.** Readings come from the owner's *decompiled reconstruction*
(Activity B, `unity-merged/ExportedProject`), in the Unity editor, Play Mode. Version string not recorded.
**OS:** Windows 11

**Question id:** `Q-16-pressure-model`
**Cites / promotes into:** `16` §5.5 (stored pressure curve); `16` §6 Q4; plan 146

---

## 0. Provenance

1. **The source is the decompiled reconstruction, not the shipped game.** Known decompiler-artefact bugs in that
   rebuild could in principle affect this function.
2. **No decompiled source was read for this record.** Claude wrote the check from the public modding API names
   alone, put it in the reconstruction's `Assets/Editor` folder at the owner's explicit request (2026-10-10), and
   never opened anything else there. The owner ran it and pasted the console text, reproduced in §4. This is a
   narrower departure than `OBS-2026-10-03`, which involved reading source; it is still a use of the
   reconstruction, and the workshop `CLAUDE.md` records an exception for plan 066 only. The owner directed this one
   in conversation, and it is recorded as a second exception in the workshop `CLAUDE.md` (2026-10-10, plan 146).
3. The measurement is of a **function's output** (`GetPressure` at chosen altitudes), not of a vessel's readout.

**Confidence ceiling: `[P]`.** Anything promoted from this record is `[P]` at most, until the same check passes in
the shipped game (`analysis-tools/pressureprobe/`, either the runtime check or the flight log).

## 1. Question

Over each atmosphere body's altitude range, does the game's own pressure function return the values of the stored
pressure curve found in the body's data (`16` §5.5), or something computed differently?

## 2. Hypothesis

`[P]` from `16` §5.5: it returns the stored curve (cubic Hermite between keyframes), to within float rounding.

**Falsifier:** any body where the function's output departs from the stored curve by more than a fraction of a
percent at mid-range altitudes, or follows an isothermal or barometric profile instead (`atmopressurefit.py`
shows those differ from the stored curve by 3 % to several hundred percent).

## 3. Procedure

1. `analysis-tools/pressureprobe/Editor/PressureCurveCheckMenu.cs` placed in the reconstruction's `Assets/Editor`.
   It embeds the five stored curves (altitude m, pressure kPa, in/out tangents) from `curvescan-output.txt`.
2. Play Mode, then **Tools > Pressure Curve > Check**.
3. For each atmosphere body with a stored curve it calls `GetPressure(h)` at every stored keyframe altitude and
   at 199 evenly spaced altitudes below the atmosphere top (203–219 altitudes per body), evaluates the stored curve
   by cubic Hermite in `double`, and reports the worst relative error. Pass: ≤ 0.5 %.

**Isolation:** the reconstruction as it stood; no changes to it other than adding the one editor file.

## 4. Results

The console text as pasted. Each body appears twice (10 bodies checked for 5 distinct ones), the same numbers
both times; `FindObjectsOfTypeAll` returned two instances of each, probably the scene's and a second copy. The
duplicate is not an additional measurement.

```
Laythe: PASS  worst rel. error 0.0324 % at 49750 m (read 0.00025481 kPa, stored 0.000254727 kPa), 206 altitudes
Jool:   FAIL  worst rel. error 0.6216 % at 199000 m (read 3.2708E-06 kPa, stored 3.29126E-06 kPa), 205 altitudes
Duna:   PASS  worst rel. error 0.4627 % at 49750 m (read 9.46224E-07 kPa, stored 9.41866E-07 kPa), 203 altitudes
Kerbin: PASS  worst rel. error 0.0013 % at 69650 m (read 4.32681E-06 kPa, stored 4.32686E-06 kPa), 219 altitudes
Eve:    PASS  worst rel. error 0.0011 % at 89550 m (read 1.27781E-05 kPa, stored 1.27782E-05 kPa), 207 altitudes
10 atmosphere bodies checked: 8 PASS, 2 FAIL, 0 ERROR
```

| Body | Worst rel. error | At | Absolute error | Atmosphere top |
|---|---|---|---|---|
| `Kerbin` | 0.0013 % | 69,650 m | 5e-11 kPa | 70,000 m |
| `Eve` | 0.0011 % | 89,550 m | 1e-10 kPa | 90,000 m |
| `Laythe` | 0.0324 % | 49,750 m | 8e-8 kPa | 50,000 m |
| `Duna` | 0.4627 % | 49,750 m | 4.4e-9 kPa | 50,000 m |
| `Jool` | 0.6216 % | 199,000 m | 2.0e-8 kPa | 200,000 m |

**Reading the one FAIL.** `Jool` exceeds the 0.5 % threshold by 0.12 points, and the worst point of every body sits
in the last 1,000 m below the top, where pressure is 1e-6 to 1e-5 kPa against values of 5 to 100 kPa lower down.
The two largest errors are absolute 2.0e-8 kPa (`Jool`) and 4.4e-9 kPa (`Duna`), which are 2e-7 and 3e-7 of the
preceding keyframe's pressure (0.1 and 0.015 kPa). That is the size of single-precision rounding in a Hermite
evaluation whose terms cancel towards zero at the curve's end, `[H]` as the cause: the check evaluates in
`double`, the game's curve type in single precision. The FAIL is the threshold, not a profile difference.

## 5. Conclusion

- **Finding:** in the reconstruction, `GetPressure` returns the stored pressure curve on **5 of 5 bodies**: worst
  error 0.0013 %, 0.0011 % and 0.0324 % on `Kerbin`, `Eve`, `Laythe`, and ≤ 0.62 % on `Duna` and `Jool`, with every
  excess confined to the last 1,000 m below the top at an absolute error ≤ 2.1e-8 kPa. Neither an isothermal nor a
  barometric model comes anywhere near this (`16` §5.5). For `Jool` the stored curve starts at 10/3 of its scalar
  sea-level pressure (`16` §6 Q7); the check samples altitude 0 and flagged nothing there, so the function follows
  the curve, not the scalar, `[P]`.
- **Confidence for promotion:** `[P]` (ceiling, §0). Ready for `[C]` only after the same check passes in the
  shipped game.
- **Spec action:** `16` §5.5 cites this record; `Q-16-pressure-model` stays queued as the confirmation in the shipped
  game, now with a prediction that already agrees with one independent run.

## 6. Follow-ups

- Run `PressureCurveCheck` (runtime) or the `PressureProbe` flight log in the shipped game to lift the cap.
- The check's pass threshold for tail altitudes should be absolute, or relative to the local keyframe value; with a
  0.5 % relative threshold the single-precision tails of `Jool` and `Duna` read as near-misses. Not changed, so
  that this record matches the file as run.
- For Periapsis: the game's own evaluation is single-precision, Periapsis evaluates in `double`. The difference
  is about 3e-7 of the local keyframe value and is not a concern.
- 2026-10-12: the in-flight pressure readout in the reconstruction follows the stored curve on a climb and a fall
  (≤ 0.55 %, sign set by the direction of travel): `OBS-2026-10-12-single-chute-descent-reconstruction.md` §4.
