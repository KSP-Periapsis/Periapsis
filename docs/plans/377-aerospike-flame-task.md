# 377 task - Aerospike plume, booster flame and smoke, one plume per active bell

Read `docs/plans/377-aerospike-flame.md` first. Branch `377-aerospike-flame`. Done in one pass, no delegation (owner's brief: one agent, worktree). Godot head; Unity is frozen.

- [x] `sim/Presentation/AerospikeRules`: `TryMeasure`, `ShapeAt`, `RadiusFactor`, `LengthMetres`, `Colours`, `Relaxation`
- [x] `PlumeNodes`: ring plume (width = ring, start = lip, no neighbour cap), `ActiveNozzles` (hidden objects, same bell), `RingPlume`
- [x] Plume shader: `ring_shape` silhouette uniforms, tighter core for ring plumes
- [x] Booster flame (`SolidIntensity`, colours) and smoke (`SolidPuffRate`, spec, `Growth` in `SmokeNodes`), launch cloud basis kept
- [x] Harness: `PERIAPSIS_AEROSPIKE=1` gallery, variant census, `nozzleCounts`, Poodle variant fail check
- [x] `Aerospike377Tests`; `ExhaustRulesTests` booster rate
- [x] Pictures: aerospike (pad, 10 km, vacuum; 30 % and 100 %) before and after; boosters on the pad and in the air before and after
- [x] `dotnet test Periapsis.sln` once at the end with `PERIAPSIS_KSP_INSTALL` set; `sim`, `data` and `godot` build
