# 508 task - map body names, lines outside the focused system, closest zoom

Do (all in `sim/Presentation` and `godot/Scripts/Map`):
1. Body names beside the icon only while the disc is small; hover or focus names it past the disc's edge otherwise.
2. Fade the orbit lines outside the focused family (planets round the star, other systems' moons) to nothing while the camera is within 3 system extents, back in full from 6.
3. `MapBodyMinRadii` 1.05; `AimAtWaypoints` frames at 1.12 radii plus spread.

Acceptance: `-harness map -site orbit` reports no failures with the `plan508-*` sections; `OrbitLines269Tests` green; `dotnet build godot/Periapsis.Godot.csproj` and `sim/` for net8.0 and netstandard2.1 build.
