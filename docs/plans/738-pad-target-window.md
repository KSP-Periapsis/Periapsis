# 738 - Launch window to a target in orbit, from the pad

## Goal
With the vessel landed (on the launch pad or anywhere) and a vessel in orbit about the same body as the target, the flight HUD says when to launch to meet it. The point is "when to launch": the headline is a countdown to the best launch time, the plane offset and the phase are the detail. It is an approximation (owner, 2026-10-29).

## Where it shows
The target readout right of the navball (`TargetReadout`, plan 416), extended; no new panel. With launch lines the block reads:
```
TARGET  Pad Target
LAUNCH IN 3d 4h            (headline: "LAUNCH NOW", or "... (phase off 38°)" when no window in the horizon meets the phase)
plane -20°   N 4h 38m   S 1h 39m
phase -23°   need -31°
374.5 km
```
`plane` is the site's angle above (+) or below (-) the target's orbital plane now; `N` and `S` are the next windows where the site passes under the plane with the orbit heading north or south across it (an equatorial site and target read "in plane (0°)" and have no N/S). `phase` is the target's angle ahead of the site now (negative = behind), measured along the target's plane; `need` is the angle the ascent assumption below wants at launch. Landed, the relative speed and closest approach lines are dropped (they describe the ground's motion), the distance stays.

## Model (`sim/Orbit/PadRendezvous.cs`, pure)
- The target's plane is fixed (two-body, no precession). The site turns with the body about +Z: it is under the plane at the two times a sidereal day when `site . h = 0` (closed form in the site's azimuth); none if the site's latitude is beyond the plane's reach. If the site stays within 0.5 degree of the plane all day it counts as in plane and the launch time is the root of the phase error, found by a scan and bisection.
- **Ascent assumptions `[H]` (guesses, none from the install; `PadRendezvous.DefaultsFor`)**: the craft is launched at the plane window; the ascent to the target's altitude takes `0.4 x` the period of a circular orbit at the surface (clamped 120 to 1200 s; ~10 min on the home body); it flies a downrange angle of `0.5 x` the surface orbital rate times that time (72 degrees, a gravity turn averaging half of orbital speed); the body's turning during the ascent is ignored; insertion is at the target's altitude with the target's phase the only thing left to match. The target is propagated exactly (`TwoBody.StateFromElements`, any eccentricity below 0.95 with periapsis above the ground): the launch is on time when `u_target(t + T_ascent) = u_site(t) + downrange` (`u` the angle along the plane from its ascending node), and the phase error is the difference.
- A window meets the phase when its error is within 10 degrees `[H]` (a few minutes of chase). The best launch is the first window within 20 sidereal days (40 windows) that does; with none, the window with the smallest error, labelled "phase off". Windows are absolute times, so the countdown ticks every frame from one cached result.

## Presentation
- `DemoFreePlaySession.PadRendezvousNow` (partial `...PadRendezvous.cs`): computed only when landed with a vessel target about the same body; cached, recomputed about 4 times a second of wall clock and at once when the target changes (the compute is well under a millisecond). `FlightHudSnapshot.PadRendezvous` and `PadRendezvousUniversalTime`.
- `HudText.PadRendezvousLines` makes the three lines, `TargetReadoutLines` carries them, `TargetReadout` (Godot) shows them (headline in the chip size and `UiTheme.Gain`, the rest `UiKit.Text` captions) and widens/heightens itself; `Hud` re-places the column when it resizes.

## File changes
| File | Change |
|---|---|
| `sim/Orbit/PadRendezvous.cs` | new |
| `sim/Presentation/DemoFreePlaySession.PadRendezvous.cs` | new, the cached compute |
| `sim/Presentation/FlightHudSnapshot.cs`, `DemoFreePlaySession.cs` | the two snapshot fields |
| `sim/Presentation/HudText.cs` | `PadRendezvousLines`, longer `TargetReadoutLines` |
| `godot/Scripts/Ui/TargetMenu.cs`, `Hud.cs` | the lines, the size |
| `godot/Scripts/VesselsCheck.PadTarget.cs`, `VesselsCheck.cs`, `HarnessDefaults.cs` | `-harness padtarget` |
| `tests/Periapsis.Sim.Tests/PadRendezvous738Tests.cs` | new |

## Verification
Unit tests: an equatorial target from an equatorial site is in plane with no N/S windows; the in-plane launch time puts the craft at the target at insertion (checked with independent angles); an inclined target from an equatorial site has two windows half a sidereal day apart with the site on the plane at both; the windows repeat every sidereal day; the plane offset now equals the angle to the plane; a site beyond the plane's reach has no window; the phase now equals the difference of the propagated longitudes; a grazing target gives null. `-harness padtarget` (Kerbal X on the pad, a vessel on a 150 km, 20 degree orbit set as the target) at 1152x648 and 1600x900: the lines equal the shared text, the block is inside the screen, the countdown falls with the universal time.

## Not done / limits
Ascent numbers are guesses and do not know the craft (its thrust or Dv); a craft with a different ascent profile shifts the "need" angle. The plane is not precessed; the site's own offset from the pole region (>85 degrees) is not handled specially. A target on another body or in a hyperbolic orbit shows no lines.
