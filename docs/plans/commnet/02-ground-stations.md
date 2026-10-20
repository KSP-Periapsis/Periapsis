# CommNet 02: ground stations and the home network

**Status:** DONE (2026-10-20), plan 425. The install holds the stations (the space centre and five dishes, `docs/17`); it holds no DSN power, so those are not recorded (`docs/38` section 4).

**Size:** M. **Depends on:** 01. **Ships:** the ground station set, with positions on the home body and their range.

## Goal

The home network exists: a set of ground stations on the surface (the space centre and a handful of remote sites) each with a range (the DSN power), a position that rotates with the body, and an optional range upgrade by tracking station level (step 08). Stations are nodes in the link graph (03).

## What exists to build on

The space centre geodetic position and body rotation (plans 261-263, `docs/17`), the placed surface objects decoded in `docs/17` section 13 (plan 346: 55 placed records on 15 bodies, including island and anomaly sites), body-fixed frames (`docs/23`), the tracking station.

## Data to decode

- **Does the install hold ground station data?** In the original the stations are defined in a CommNet network config (a `CommNetNetwork` node in settings with the DSN levels and the station list: latitude, longitude, altitude, name). Search `GameData` and the player files for the station names, the strings "DSN", "Ground Station", and for a settings node listing the three DSN powers. If found: decode it `[C]` with a census (station count, coordinates). If not found: the station **count, locations and DSN power are [VERIFY]** and the plan builds the table from the owner's observation (the original shows stations in the tracking station map as small icons; coordinates can be read off).
- The home space centre is a station by default (the "home" tracking station), and the extra stations are remote sites on the home body.

## New shared sim rules

- `GroundStation` (id, name, body, latitude, longitude, altitude, power by DSN level). `GroundStations.Position(station, time)` using the body's rotation to give the inertial position.
- DSN power per tracking station level (three levels) **[VERIFY: values come from the install's data or an owner observation; none are recorded yet]**.
- Stations are always "relay"-capable and "connected to home".
- The station's own horizon: the elevation mask (stations see a vessel above the local horizon: handled by occlusion, step 04).

## UI

None yet apart from the debug listing. Step 07 draws them.

## Save format

None. The station list is data; the DSN level comes from the facility level (career) or the option (sandbox, step 08).

## Verification

Unit: station inertial position at hand-picked times against the body's rotation (the same arithmetic the space centre uses), the home station coincides with the space centre site. Harness: log station positions over a full rotation, radius equals body radius plus altitude.

## Risks

If the stations are not in the install, the list is guesses until observed; a small list is better than a wrong long one.

## Owner observations needed

[VERIFY] Station list with latitude and longitude (from the original's map), the three DSN powers, whether the space centre is itself a station.
