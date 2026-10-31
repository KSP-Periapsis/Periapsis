# Plan 802: anti-lock wheel brakes

Owner design choice, 2026-10-31 (improves on the original; closes backlog stub `wheel-brake-abs`). Braking a plane on the runway locked the wheels: a braked wheel's whole grip went along the track, none was left to hold sideways, so a craft with any sideways speed slid on and swung round.

## Change

- `GroundContactDynamics.SaturateBrake`: a braked wheel's longitudinal cap is lowered to `AntiLockGripShare` (0.95) of its grip, and to the share of the friction circle left after the sideways demand (that demand counts for at most `AntiLockLateralShare` = 0.6 of the grip, so the brake always keeps at least 0.8). It only lowers the cap, so the brake setting and the player's input stay the upper bound (a weak brake behaves the same with or without it).
- This wheel model has no spin state (a braked wheel is a planted contact), so "slip near the friction peak" is the friction-circle share above, not a slip-ratio controller. Stateless, O(1) per braked wheel, nothing added to per-part per-frame work.
- `ContactElement.AntiLock` (default true) per element; `DriveCommand.AntiLockOff` and `DemoFreePlaySession.AntiLockBrakes` (default true) switch it off for measurement only. Legs and unbraked wheels are untouched.

## Numbers (`WheelBrakeAbsTests`)

| Case (60 m/s) | Locked | Anti-lock |
|---|---|---|
| Rig, 19 t plane, straight | 385 m | 401 m (+4 %) |
| Rig, 3 degree crab | 319 m, heading change 136 degrees | 411 m, heading change 7.6 degrees |
| Aeris 4A on the runway (session) | 1,642 m, heading change 0.04 degrees | 1,728 m (+5 %), 0.00 degrees |

The first anti-lock try gave the sideways demand all the circle and stopped in 799 m in the crab case; the bounded share fixed that.
