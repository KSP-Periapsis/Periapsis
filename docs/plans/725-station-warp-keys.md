# 725 Tracking station: warp keys

**Fixes:** owner report 2026-10-28 (the warp keys do nothing in the tracking station), plus the extra item "the home planet's name label sits in the middle of the planet when zoomed in close" (station).

## Cause
Warp keys were read only by `FlightInput` (`Edge("flight.warp_*")`), which runs in the flight frame. The station frame (`Boot.RunTrackingFrame`) steps the hub's clock (`StepHubClock`) and the bar's own buttons call `RequestHubWarp`, but nothing polled the keys, so `.` `,` `/` did nothing there. (The warp bar already showed the rate.)

## Change
`PollStationWarpKeys` (`godot/Scripts/Tracking/Boot.Tracking.cs`): each station frame reads the same bound actions (`flight.warp_faster`, `_alt`, `warp_slower`, `warp_reset`, `_alt`; Alt = physics ladder) with edge detection and asks `FlightInputRules.NextWarp` for the next rate, applied through `RequestHubWarp`, the bar's own path (same ladder, same session clamp, refused-rate label). With no active vessel the session clamp allows the full ladder.

## Harness
`-harness tracking` (`TrackingCheck`): after the bar's 100x/1000x checks it holds the faster key (`.`) and checks the rate is the first on-rails rate and the bar label shows it, then `/` and checks 1x. It also sweeps the zoom in 70 notches with the home body focused and with a vessel focused, recording disc size and the name the body's marker carries; the check fails if a name is shown with the disc's edge off screen or the centre behind the camera (name over the middle).

## Label (plan 705 rule in the station)
The station already goes through `MapCameraRules.HoverNameAllowed` (`MapView.Station.PlaceBodyName`). The sweep (1152x648; disc up to 534 px, both focus modes) never showed a name over the disc: not reproduced, so no code change; the sweep stays as the guard. If the owner still sees it, a screenshot with the window size is needed.
