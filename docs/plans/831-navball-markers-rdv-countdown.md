# 831 Navball markers and the rendezvous launch countdown

**Fixes:** known-bugs "Navball markers have no hover text" (hover and colours part) and "Rendezvous launch countdown says launch now with a minute left".

## Outcome

- **Countdown label.** `PadRendezvous.ScanInPlane` inserted a window at "now" whenever the phase error was inside the 10 degree meets-phase tolerance, so the label read LAUNCH NOW from about 68 s out (10 degrees at the 160 km relative rate). It now does so only within `NowToleranceRadians` (0.5 degrees, about 3 s). `Plan831_now_comes_only_within_seconds_of_the_crossing` checks 90 s, 59 s, 5 s, 0 s, -5 s.
- **Launch time.** The ascent model's average angular speed was 0.5 of the surface orbital rate (72 degrees of downrange); the owner's flights need 13 degrees more (-29 shown, about -16 right). `AscentRateFraction` is 0.59 `[P]` (about 85 degrees).
- **Navball.** Target and anti-target share the magenta tint (anti-target fell through to the manoeuvre blue), the target glyph is a circled dot, radial is cyan. Every marker on the ball has hover text (`NavballView.MarkerTooltipAt`), the hold buttons' hover text is rebuilt each frame (it was cleared to empty after an SAS-unavailable spell), and prograde/retrograde name the frame ("Prograde (target)", `HudText.NavMarkerName`). `-harness navball` checks the held marker's tooltip and the buttons' text (not run: no double-precision Godot binary on the machine of this branch).
- **Hold target.** Not reproduced by `TargetHoldTests` (held nose within 0.001 degrees at 200 m and 20 km); the remainder stays in known-bugs.
