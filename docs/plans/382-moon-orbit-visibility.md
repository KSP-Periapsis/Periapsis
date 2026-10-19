# Plan 382: moon orbit visibility, moon picking, map starfield

**Status:** DONE (2026-10-19). Godot head and shared `sim/Presentation` (Unity frozen). Branch `382-moon-orbit-visibility`.

## Requests (owner)

1. Map view and tracking station: moons' orbit lines are hidden until the camera is very close (even for the home system; Jool's Bop orbit cannot be seen whole). Replace the rule: a body's moons' orbits show when that body or one of its moons is focused, or when the orbit's apparent size on screen is above a small threshold; otherwise fade smoothly to faint lines. Planets' orbits always show.
2. (extra) Zoomed out, clicking a planet can pick one of its moons: moons must not be markers or click targets when they would overlap their parent; a click prefers the parent.
3. (extra) The map background is plain: a starfield, fixed to the inertial frame, subtle.

## The old rule (found)

`OrbitLines.IsBodyOrbitVisible` (plan 269, copied from the Unity head): moon orbits never at the System tier (camera over 15 focus radii), and beyond that only within `MoonOrbitFarthestMetres` = 1.2e8 m of camera distance at the SOI tier, and only for the focused body's moons. At Jool (radius 6e5 m) the System tier starts at 9e6 m, so Bop's orbit (1.3e8 m across) was never drawn.

## Changes

- `sim/Presentation/OrbitLines.cs`: `BodyOrbitAlpha` replaces the rule in `Sample`. Planet orbits (parent is the star): always in the map (flight views keep System tier only). A moon whose parent is the focus family (`FamilyBodyId`: the focused body, or the parent of a focused moon; a craft's dominant body) is full strength. Any other moon orbit by apparent radius in pixels (`ApparentOrbitPixels`, from the new query fields `PixelsPerRadian` and `FocusParentId`): not drawn under 3 px, a faint line (alpha 0.12) from 3 to 8 px, smoothstep to full at 25 px. `OrbitLine.Alpha` carries it. `IsMoonPickable` (family, or 20 px or more). The old `IsBodyOrbitVisible` and constant stay for the frozen Unity head, marked legacy.
- `godot/Scripts/Map/MapView.cs` (and station mode, which shares it): fills the query's pixel scale and focus parent; a moon under the pick threshold has no entry in `BodyScreen` (no click target); `FocusAt` lets an ancestor (a moon's planet, never the star) under the click win over the nearest marker; name labels only for orbits at full strength. `OrbitLineNodes` multiplies the line colour by `Alpha`.
- `godot/Scripts/AtmosphereShaders.cs`, `AtmosphereNodes.cs`: the shared starfield sky (already behind both flight and map; inertial because the sky uses the world direction and the map is not rotated with any body) gets denser stars with a steep brightness spread, bluish/warm tints and a faint patchy galactic band (at most about 4 % white). In the map the stars are always full strength (`MapViewActive`); in flight they keep fading with the sky brightness (`AtmosphereRules.StarExposure`), which is the right behaviour: above the air the stars are at full strength already. The install's skybox faces were not read: the sky stays procedural, as plan 283 decided.

## Verification

- Unit: `OrbitLines269Tests.Moon_orbit_strength_follows_apparent_size_and_focus_family`, the updated body orbit test.
- Harness `map` (new phase, `MapCheck.Orbits.cs`, 1600x900): before and after, from the home planet focus 0 of 2 moon orbits drawn before, 2 of 2 full after; Jool focused at 4e8 m: 0 of 5 before, 5 of 5 after (Bop's whole orbit on screen); system view from the star at 1.5e11 m: the home planet's moons are not pick targets (2 before, 0 after) and a double click on the home planet focuses it. Shots (scratchpad `out3/`, after; `outb/`, before): `orbits-home-focus.png`, `orbits-home-far.png`, `orbits-system.png`, `orbits-big-planet.png`. `atmosphere` (star check) and `tracking` pass.
- Perf note: drawing every moon orbit at system level cost the tracking scenario's 3 ms map update budget on a first try; the 3 px cutoff keeps it under (mean in the passing run is in `out5`).
