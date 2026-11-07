# Task 1547

- [x] Harness script `-eva-script rescue` (`EvaCheck.Rescue.cs`): stranded cabin or `PERIAPSIS_EVA_RESCUE=pod`, ladder start on, camera turned, angles at exit / 1.5 s / after letting go.
- [x] Reproduced: 150/56 deg (cabin) and 40/44 deg (pod) on the ladder; 0.2 deg after letting go.
- [x] `EvaCameraBeforeLadder` (default true): `GoEva` skips the ladder start when a camera direction is known; the `ladder` script turns it off.
- [x] Install-tier test for both settings; 494, 520, 632, 741 tests green.
- [x] Harness after the fix: both sources 0.01 deg at the exit, 0.25 deg at 1.5 s.
