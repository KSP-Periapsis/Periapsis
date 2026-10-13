# 210-biomes-task.md

Read `docs/plans/210-biomes.md` for the design and `docs/14-planetary-scene-data.md` §7.22 (and §7.6, §7.13) for the
format. Rules: `AGENTS.md` (stay inside the repo, no body names in prose, C# 9 under `unity/Assets`, two `Passed!`
lines, sync plugins after `sim/`/`data/` changes).

Context to read: `data/Scene/SceneMapAsset.cs`, `data/Scene/BodyHeightMapCatalog.cs`, `data/Scene/BodyElevationSampler.cs`
(its `EquirectUv` note), `data/Geometry/Quadsphere.cs`, `data/Localization/LocalizationDictionary.cs`,
`sim/Bodies/SurfaceQuery.cs`, `sim/Presentation/DemoFreePlaySession.VesselList.cs`, `unity/.../FlightHud.cs`,
the LoadingScene phase that builds the elevation sampler, `PeriapsisHarness.cs`, `docs/TESTING.md`.

## Blocks

1. **Reader, binding, table** (`data/`). Exact-end layout check; PPtr binding from the body component; packed-RGB
   dictionary with first-wins. Corpus test with every acceptance number in the plan's Verification.
2. **Shared (u, v) and lookup.** One function used by both the elevation and the biome sampler; nearest texel; result
   with name, key (spaces removed) and display text. Unit tests per the plan.
3. **Session and presentation.** Build at load beside the elevation sampler; throttled current biome; HUD line and
   vessel-list column through the UI kit; harness `BiomeAt`, `CurrentBiome`, `BiomeCensus`. Positive compile check by
   calling a new harness method from `Unity_RunCommand`.

## Acceptance

- [x] 15 maps, 145 attributes, 66,060,288 of 66,060,288 texels resolved, 15 of 15 PPtr bindings, home-body first and
      last rows as the spec says, 145 of 145 display keys resolved.
- [x] Elevation and biome samplers agree on texel index (same and half resolution).
- [x] `dotnet test Periapsis.sln` prints two `Passed!` lines; counts reported.
- [x] Load time and memory before/after reported.
- [x] No commit.
