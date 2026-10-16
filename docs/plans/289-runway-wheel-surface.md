# 289 - Runway wheels report `terrain` after ~700-780 m

**Status:** DONE (2026-10-16)

## Goal

On a full-throttle take-off roll the wheel contact surface stays the runway slab for the whole strip, in both heads
(known-bugs: "Runway roll: wheels report `terrain` as their surface after ~700-780 m").

## Diagnosis plan

1. Baseline: Godot `contacts` runway roll, per-second wheel sources and the height of the reported slab above the terrain.
2. Rule out the geometry: does the slab cover the strip (sources by section), is the terrain above the slab (flatten radius 2500/5000 m)?
3. Rule out the lead ray / ground filter preference (`PreferredGroundProbe`, 0.15 m tolerance).
4. Check the reported hit's reuse: `BoundedPlaneGroundProbe` honours a hit only within `SiteSurfacePatchRadiusMetres` (2 m) of the reported point.

## Done when

- A test shows the patch follows the wheel's travel between reports.
- Godot `contacts` runway: no wheel reports `terrain` while on the strip; strip length reported.
- Terrain, site and pad contact scenarios unchanged; `dotnet test Periapsis.sln` green.

## Outcome

**Cause.** Not geometry and not the preference rule. The slab is 0.95 m above the contact terrain along the whole strip (0.950 to 0.971 m,
every second of the roll) and the colliders cover every section (End09, Section4..1, End27). The sim's wheel probe extends the
site hit the presentation layer reported as a plane, but only within a fixed 2 m of the reported point (`SiteSurfacePatchRadiusMetres`),
sized for driving (25 m/s x 0.04 s). The hit is a step or frame old when it is used; at 130 m/s that is 5 m, outside the patch, so
the paving was dropped and the wheel fell through to the terrain. Measured baseline: Section4 until 657 m (t = 16 s, 130 m/s class),
`terrain,terrain,terrain` from 781 m (t = 17 s) on, up to the end of the 22 s run (1,604 m).

**Fix.** `DemoFreePlaySession.SitePatchRadiusMetres(speed, hitAge, step)` = 2 m + speed x (age + step); used by the wheel probes
(`SiteSurfaceProbes`) and the surface-source diagnostic. Stationary and driving behaviour is unchanged (the radius is 2 m at rest).
The terrain flatten needed no change (the strip lies inside the 2,500 m inner radius), and the 0.15 m preference rule is untouched.

**Numbers (Godot, Aeris 4A, End09, full throttle).** Before: first terrain wheel at 781 m, terrain for every later second.
After: 25 s roll, 1,440 roll steps, sources go End09 -> Section4 -> Section3 -> Section2 -> Section1 -> End27 with the roll to 2,288 m
at 256 m/s; the only 14 steps with a terrain wheel start at 2,634 m, past the 2,427.8 m strip and its 2,481 m last all-paving step,
where the craft has left the slab. Terrain, site (runway, Aeris) and pad contacts scenarios unchanged.

Harness: `contacts` on the runway now rolls 25 s (was 20) and reports `rollSteps`, `rollStepsWithTerrainWheel`, `firstTerrainStep`,
`lastAllPavingAlongMetres`, `runwayLengthMetres` and `siteAboveTerrainMetres` per second.

Unity: no Unity code changed; it runs the same sim (`DemoFreePlaySession`) through the synced plugins, so the fix applies there after
`unity/sync-plugins.ps1`. The Unity roll was not re-measured.
