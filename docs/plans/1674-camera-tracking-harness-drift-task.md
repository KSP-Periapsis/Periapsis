# Task 1674: camera and tracking harness drift

- [x] Reproduce both failures on clean `origin/main` (camera: pad/runway drags 0, runway vessel count; tracking: pad-click timeout).
- [x] Find what takes the flight drag (navball mode chip under centre + 120 px) and move the start point to open sky with a blocker check.
- [x] Runway step expects the pad craft still in the world (2 vessels).
- [x] Tracking last step follows plan 1608 (pad click opens the craft list; Resume flight button resumes).
- [x] Both scenarios exit 0; Godot build 0 warnings; quick tier.
