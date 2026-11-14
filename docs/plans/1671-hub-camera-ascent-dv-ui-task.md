# Task 1671: hub camera, editor Ascent delta-v, tracking station info width, station scanned-ore toggle

Plan: `1671-hub-camera-ascent-dv-ui.md`. Branch `1671-hub-camera-ascent-dv-ui`. Owner reports while playing (2026-11-14); fixes pre-approved.

- [x] Hub camera: only the camera body collides (`CameraClearance.ConstrainBody`, `CameraCollision` in the hub); unit tests; `-harness camera` sweep.
- [x] Editor readout: Ascent mode (vertical building default, hangar sea level), per-stage pressure from spent delta-v, tooltip; seven languages; tests; flown Kerbal X compared.
- [x] Tracking station: info column fills the panel for an unknown object; screenshot.
- [x] Tracking station: the scanned-ground rows ("Scanned Ore") left out of the top-right overlays panel.
- [x] Builds at 0 warnings, quick tier, targeted tests, harness runs (see the plan's Outcome).
