# Plan 645: a braking buggy's front springs draw as extending

**Fixes:** the owner's report of 2026-10-24 (no known-bugs entry existed): "If you drive the Bug-E Buggy rover forward, then brake, the forward wheels suspension extend instead of being pushed in."

## Diagnosis

Two readings were possible: the sim's load transfer is wrong, or only the drawn strut has a sign flip. Measured both.

**Sim (correct).** `BrakingLoadTransfer645Tests`: the stock Bug-E Buggy on level ground at home, cruising at 9.9 m/s, then full brake for 0.5 s.
Front pair compression 0.086 m -> 0.188 m (load 2.3 kN -> 5.0 kN per wheel), rear pair 0.043 m -> 0.000 m (airborne from 0.2 s). Load goes to the leading wheels, as it should.

**Drawn strut (wrong).** `-harness wheels -craft "Bug-E Buggy.craft" -site runway` now reports `strutSlope`: for every wheel, the strut's drawn offset from its part along minus the sim's ground axis against the sim's compression, over the run. It was **-1.0 for all 13 wheel parts** (the strut moved out of the hull as the spring compressed), and the gear gap read -0.179 m (the lowest wheel vertex 0.18 m under the runway, 2 x the 0.09 m compression of the heaviest wheel). The head moved the strut along model -Y by the compression, but the model's rest pose is the extended one (compression 0), so a compressing spring lifts the wheel along +Y.

## Change

- `godot/Scripts/PartPoseNodes.cs`: the generic strut direction is model +Y (the deploy-stroke case already compressed back along the stroke and is unchanged).
- `godot/Scripts/PartStateCheck.cs` (`wheels` scenario): `strutSlope`/`strutWithin`, a failure when a strut that compressed more than a millimetre was drawn moving the other way. The report no longer throws on a non-finite number (NaN radius, no wheel mesh) and writes it as a literal.

## Outcome

Bug-E Buggy: `strutSlope` +1.0 on all 13 parts, gear gap -0.179 m -> +0.001 m. Aeris 4A (gear on a stroke): slope -0.087 -> +0.087, gap -0.037 -> -0.031 m.
The Unity head has the same -Y rule; it is frozen (ADR-017) and not touched.
