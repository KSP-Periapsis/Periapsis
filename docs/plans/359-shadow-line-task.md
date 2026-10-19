# 359 task: shadow line

Read `docs/plans/359-shadow-line.md`. Files: `godot/Scripts/SunLight.cs` (four splits always, atlas doubled for 2-cascade profiles), `godot/Scripts/BodyNodes.cs` (spheres do not cast), `godot/Scripts/BodyLookCheck.cs` and `Boot.cs` (`-look-heading`, `-look-real-sun`, `-shadow-distance`).

Run (temp `-saves -content-settings -game-settings`, `PERIAPSIS_GAME_SETTINGS` temp): `-harness bodylook -look-body 5 -look-heights 1500 -look-pitches 15 -shadow-level 1 -shadow-distance 5000` against `-shadow-level 0`; the largest row-mean difference must be under 1 level of 255. `-harness shadows -site pad -shadow-level 1|3`: High all pass, 2 m and 10 m ratio 0.38.

Open: the owner's land view facing the sun was not reproduced (plan, "Not reproduced").
