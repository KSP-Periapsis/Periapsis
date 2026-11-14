# Plan 1656 task

Give the thrust its moment about the live centre of mass in the attitude path (`PoweredPhysics.StepWithThrusterAttitude`), so an engine
whose line misses the centre of mass turns the craft; reproduce with the owner's craft from stock parts first.

Verify: `OffsetThrustTorqueTests` (fails before, passes after), quick tier (two `Passed!` lines), the gimbal, attitude, flight and
1618 stress tests, `PERIAPSIS_ASYM_PHASE=offset-thrust -harness asymmetric-physics -site orbit` before and after, plain
`-harness asymmetric-physics -site orbit`, `--no-incremental` builds of the sln and godot with 0 warnings.

## Outcome

- `OffsetThrustTorqueTests`: before 0.00000 rad/s², after 0.99893 rad/s² against r x F / I = 0.99893 (arm 0.2917 m, I 17,521 kg m²);
  symmetric control 0.00000. `AsymmetricCraft281Tests`' tilted-engine case now measures the first three ticks (the craft turns under
  its own off-centre thrust, and after 40 ticks the push had swung to 2.68 m/s toward the right).
- `PERIAPSIS_ASYM_PHASE=offset-thrust -harness asymmetric-physics -site orbit` (960x540, low quality, temp saves): after, the rate
  climbs 0.033, 0.266, 0.499, 0.766, 0.999 … 7.29 rad/s from 1.0 to 6.8 s, measured 0.9976 rad/s² against 0.99893 (pass); before
  (same build with the moment left out), 0 rad/s at every sample (fail).
- Quick tier: Data 1,342 passed; Sim 6,075 passed, the one failure being the 281 test above (fixed here). Targeted (gimbal, attitude,
  stress, flight, plane, debris, 281, this plan): 850 passed, 3 skipped. `--no-incremental` builds: 0 warnings.

Not verified: plain `-harness asymmetric-physics -site orbit` fails its thrust and RCS checks (nothing sampled) on the branch and,
identically, with the fix taken out, so it was already failing before this plan; not investigated here.
