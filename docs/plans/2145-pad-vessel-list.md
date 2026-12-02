# Plan 2145: vessels on the launch pad offered to fly

**Status:** done in branch `2145-pad-vessel-list` (uncommitted until the commit below).

## Problem

In the space-centre hub, clicking the launch pad (or the runway) with vessels already standing there opened the craft picker only.
A craft and a crew member on EVA on the pad could not be flown from the hub. The original game lists the vessels on the site
("Vessels on the Launch Pad") with Fly.

## Decision

- The site rule is `LaunchSiteOccupancy.IndicesOnSite` (pure, `sim/Presentation/LaunchSiteOccupancy.cs`): a vessel counts when it
  is landed on the site's body within `DemoFreePlaySession.LaunchSiteClearMetres` (100 m) of the site point. This is the same
  radius a launch refuses on (plan 796), so the list and the "launch site not clear" refusal agree. Flags, released clamps and
  space objects never count; a vessel flying over the site does not.
- `DemoFreePlaySession.VesselsOnSite(site)` feeds the rule from the session's own state (the controlled vessel's landed state
  comes from the session, as in `ObstructingIndices`). Each row carries `FlyRefusal` from `SwitchRefusal` (debris and stranded
  vessels are listed but cannot be flown).
- The hub's click (`OnHubClick`, `OpenCraftPicker` case): a non-empty pad or runway opens `VesselsOnSiteWindow`; an empty site
  opens the craft picker as before.
- Fly: `SwitchControlTo(index)` (the same switch the tracking station's Fly and the alarm Switch use), then the existing
  `EnterFlightOfPrimary`. No new session setup was needed, so none went into `FlightSessionBootstrap`.
- Recover: not included. The recover path exists only inside the tracking station's controller (confirm, recovery summary,
  autosave); reusing it from the hub window needs that controller, so the window offers Fly and Close, as the brief's fallback says.
  Follow-up if wanted.
- Strings: `#PERI_pvs_title`, `#PERI_pvs_sub`, `#PERI_pvs_fly`, `#PERI_pvs_close` in all seven tables.

## Outcome

- Unit tests: `LaunchSiteOccupancyTests` (6 tests, including the negative controls: flying over the site, beyond 100 m, another
  body, flag/clamp/space object, empty site).
- Harness: `-harness pad-vessels` (`godot/Scripts/Harness/Hub/PadVesselsCheck.cs`): Kerbal X on the pad from the hub, its first
  crew member outside, space centre, pad click lists both (Tamon Glenton, Kerbal X), Fly on the person makes the person the
  active vessel. Passed (`harness-pad-vessels.json`, `pad-vessels-list.png`, `pad-vessels-flight.png`). The click is
  `Boot.ClickFacility(LaunchPad)`, the hub's own facility-click path, not a synthetic pixel click.
- Quick tier: Data 1378 passed, Sim 6214 passed (1 skipped), 0 failed. Build: 0 warnings, 0 errors for `Periapsis.sln` and
  `godot/Periapsis.Godot.csproj` (`--no-incremental`).
