# 2127: a vessel on the pad or the runway is offered in the space centre

**Status:** implemented (owner approved, 2026-12-01).

## Goal
Owner: "If there is a craft on the pad, in the original, you see an icon to recover or fly it, from the hub." A craft left on the
pad or the runway (the game was killed with a crew aboard, a flight left with the Space Centre button) stayed there with its crew
assigned and nothing in the hub dealt with it. Now the hub marks the site and offers Recover or Fly, and a launch onto an occupied
site asks first, from the editor as well as from the craft list.

## Diagnosis
- Plan 796 already refuses a launch onto an occupied site (`LaunchObstructionsAtSite`, `ClearLaunchSite`) and asks in
  `LaunchFromHub` with the install's own texts (`#autoLOC_253369` to `#autoLOC_253384`: title, line per vessel, "Clear the site and
  proceed (Recover X)", "Abort the launch"). That question came after the editor had closed and the loading screen had started, so
  Abort left the player in the hub with the editor gone.
- The tracking station has Recover and Fly (`TrackingStationRules.Recover/Fly`, `DemoFreePlaySession.RemoveVessel`,
  `SwitchControlTo`, `RecoveryPreview`, the summary window); the hub had nothing for a vessel on a site except the Resume flight
  button (plan 1608 keeps the pad click as the craft list).
- The install's localisation names only the "site not clear" question for a launch; the marker itself has no text in it. Our own
  wording is in `data/Strings` (`#PERI_hub_site_vessel_*`).

## Solution
- **Sim.** `DemoFreePlaySession.VesselsOnSite(site)` lists what stands on the pad or the runway (`LaunchSiteVessel`: index, name,
  crew count, whether controlled, the Recover and Fly refusals). It is the reading the launch refusal uses, so a marker is shown
  exactly when a launch there would be refused. A runway the body cannot give lists nothing (a launch there falls back to the pad,
  which is the pad marker's business). `NextPadSolarUniversalTime` (harness: the sun high).
- **Marker.** `HubSiteMarkers` (a canvas layer under the hub's windows): one glyph button per occupied site, placed over the
  site's drawn centre every frame; what stands where is re-read four times a second, not per frame. It hides while a window or the
  tracking station has the hub's clicks. A new map or flight toggle rule does not apply: this is a hub site marker, not a toggle.
- **Question.** A press opens a `ConfirmDialog` (now with an optional third answer): Recover, Fly, Leave it. The text is the tracking
  station's recover text (crew return, expected payout in a career game). Recover goes through `RemoveVessel(Recover)` (funds and
  science paid in a career game, crew back to available), saves, and shows the recovery summary window. Fly moves control to that
  vessel (`SwitchControlTo`) and enters its flight as the station's Fly does (`EnterFlightOfPrimary`).
- **Launch onto an occupied site.** The editor's Launch and the craft list's pick now ask before anything loads
  (`AskIfSiteBlocked`): Recover clears the site and the launch goes on; Abort changes nothing and the player stays in the editor
  (draft kept) or the craft list. The plan 796 question in `LaunchFromHub` stays as the safety net.
- **Decided, not copied.** The pad click keeps opening the craft list (plan 1608, the owner's decision); the marker is the way to
  the vessel. The original's launch question has two answers (recover and go on, or abort); "go to it" is the marker's Fly.

## File changes
| File | Change |
|---|---|
| `sim/Presentation/DemoFreePlaySession.SiteVessels.cs` | New: `LaunchSiteVessel`, `VesselsOnSite` |
| `sim/Presentation/DemoFreePlaySession.HubClock.cs` | `NextPadSolarUniversalTime` |
| `godot/Scripts/Hub/HubSiteMarkers.cs` | New: the markers |
| `godot/Scripts/Hub/HubController.cs` | owns the markers, `SiteVesselPressed` |
| `godot/Scripts/Hub/Boot.Hub.cs` | the question, Recover, Fly, the upfront site check for the editor and the craft list |
| `godot/Scripts/Ui/ConfirmDialog.cs` | optional third answer |
| `data/Strings/*.cfg` | `#PERI_hub_site_vessel_tip/title/fly_hint/leave` in all 7 languages |
| `tests/Periapsis.Sim.Tests/LaunchSiteVesselsTests.cs` | New |
| `godot/Scripts/Harness/Hub/HubCheck.cs`, `HubCheck.PadVessel.cs` | `-harness hub -pad-vessel` |

## Tests
- `LaunchSiteVesselsTests`: occupied site listed with crew and both actions; same reading as the launch refusal; a runway the body
  cannot give lists none; recover empties the site; career recovery pays the pad's 98 % and frees the crew; sandbox pays nothing and
  frees the crew; Fly changes nothing.
- `-harness hub -pad-vessel` (noon, sun high): marker over the pad, none over the runway; a click opens the question and not the
  craft list; Leave it changes nothing; Fly enters that flight; a launch from the craft list onto the occupied pad asks, Abort
  leaves everything, Recover launches; Recover from the marker removes the vessel, frees its crew, shows the summary and takes the
  marker away. `-no-site-markers` is the negative control (the check must fail at the marker).

## Not done
- A vessel on a surface-object pad (island runway, second pad, mobile pads) has no marker: the hub draws only the first pad and the
  runway. The launch question covers those sites.
