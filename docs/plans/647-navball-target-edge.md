# 647: navball rim arrow for a target or manoeuvre behind the ball

**Owner request (2026-10-25):** a target's direction should be shown on the edge of the compass.

**Behaviour (as the original):** while the target marker or the manoeuvre marker is on the hidden back of the navball, a small
triangle sits on the bezel just outside the ball, in the marker's colour, at the screen angle of the marker's sideways part (the way
to turn to bring it into view). Hidden while the marker is on the visible face, with no target/node, or with markers suppressed.

**Change:** `NavballView.RimArrowAngle(Vec3 display)` (static, the maths; straight behind points up) and `DrawRimArrow` in the overlay.

**Checks:** `NavballCheck.CheckData` asserts the angle for face, +x, -x, +y, -y and straight-behind directions (`rimFitOk`);
the `targeting` harness scenario adds `targetBehindRimArrow` (finds a body target on the back, photographs `targeting-back.png`).

## Outcome

Run on the `targeting` scenario: target Eelol on the back, arrow at 2.09 rad (lower left), drawn on the lower-left rim in the target
tint; the other steps unchanged and passing.
