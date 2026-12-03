# Near Future Propulsion port: the mod's own curve builds (main branch)

**Found by:** plan 1624 (experimental branch `experimental-native-modssupport`, the native mod DLL layer). **Belongs on:** `main` (`mods/NearFuture/Sim/EngineSettingBehaviours.cs`).

## Goal
Make the port of Near Future Propulsion's `VariableISPEngine` build its two curves the way the mod's published source (MIT) builds them, so the port and the
mod's DLL (run through the layer) give the same thrust between keys and in the air.

## Diagnosis
Our curve evaluator is **not** the cause. Plan 1624's `StandInApiTests.The_stand_in_curve_and_ours_agree_on_the_same_keys` evaluates the same keys with the
layer's stand-in `FloatCurve` and with `sim/Curves/HermiteCurve`: 1,206 samples over 6 key sets (tangent-less keys and explicit zero tangents), all equal within
float rounding. No change to `HermiteCurve` is needed.

1. **Isp-thrust curve (the 4.3 % at 25 % efficiency, plan 1621).** The mod's `Utils.GetValue(node, "IspThrustCurve", ...)` splits each `key = time value`
   and calls `FloatCurve.Add(time, value, 0, 0)`: explicit **zero** tangents [C: the mod's source, `Source/Utils.cs` on its `dev` branch]. The port reads the
   keys with `CurveNode.Parse` as tangent-less config keys, so `HermiteCurve` infers a central-difference tangent at the middle key. At Isp 5000 on
   `vasimr-125` (keys 4000/22.65, 6000/14.70, 8000/9.18): zero tangents give **18.675 kN** (the DLL), inferred tangents **19.5169 kN** (the port).
   Fix: build the port's keys as `Keyframe.Explicit(time, value, 0, 0)`.
2. **Atmosphere curve (the stand-in's 190 N against our 303 N at 0.99 atm, plan 1622).** The mod's `ChangeIspAndThrust` rebuilds the engine's
   `atmosphereCurve` with three tangent-less keys: `(0, Isp(t))`, `(1, saved.Evaluate(1))`, `(4, saved.Evaluate(4))`, where `saved` is the part config's
   original curve [C: the mod's source, `VariableIspEngine.cs`]. The port only replaces the vacuum Isp and keeps the config's keys `(0, 1, 2)`. Different
   key times give a different sea-level end. Fix: rebuild the curve with those three keys. [P] that this closes the whole thrust gap: the remaining
   question is the engine's own auto tangent for keys added without tangents, which no public reference gives in formula form [H]; our rule (central
   difference, flat ends) is what both the stand-in and `HermiteCurve` use.

## Acceptance
`NearFuturePropulsionFromDllTests` (experimental branch): thrust and argon flow within 0.1 % at 4 of 4 settings (now 3 of 4); `NearFuturePropulsionFlightTests`:
the stand-in's `finalThrust` within 10 % of our applied thrust at the pad.
