# 1926: Kopernicus's StarLightSwitcher (HomeStar) in the MechJeb ascent

Branch `1926-kopernicus-homestar`, from `origin/experimental-native-modssupport` (4460dc45, plan 1921). Committed locally, not pushed.

## Result

- **The StarLightSwitcher lambda is fixed.** The ascent run logs `StarLightSwitcher: Set active star => Sun` three times (one per GUI-ready event), and the check reports 0 mod exceptions, an empty `exceptionGroups`, and `passed: true`. Plan 1921 left this site open with 3 exceptions per run.
- **Ascent still closes.** Apoapsis 80,092.96 m, periapsis 79,392.09 m (plan 1921: 80,112.6 m and 79,417.9 m; the 10 % match rule holds).
- **Cause, with the measurement behind it:** the stand-in's listed Sun (`FlightGlobals.Bodies[0]`, `localBodies` in the stand-in) keeps the spawn's scaled body. Kopernicus's loader replaces the prefab tree's Sun with its own clone and puts the `StarComponent` (and its light shifter) on that clone's scaled body. `StarLightSwitcher.HomeStar` reads the component from the listed Sun's scaled body, found none, and threw.
- **Fix (stand-in, `KopernicusStarLight.AdoptLoaderSun`):** after the loader's addons start and before the post-spawn fixes run, the listed Sun takes the loader's scaled body when that body holds a star component, the star component is bound to the listed Sun (as its own `Start` would bind it), and the light shifter is attached if the body has none.
- **Two more sites appeared behind the first one and are fixed too:** `StarComponent.SetAsActive` read a null `CelestialBody` (the component's `Start` had bound none before the swap), then read the null stock singleton `GalaxyCubeControl.Instance`. Both are reached only once the lambda gets past `HomeStar`, so they were not visible in plan 1921.

## Step 1: what the lambda sees (`PERIAPSIS_STAR_DIAG=1`, run 1)

`KopernicusStarDiagnostics` (new, gated by `PERIAPSIS_STAR_DIAG=1`, off otherwise) subscribes to `onLevelWasLoadedGUIReady` before the scene addons start, so each line is the state the lambda reads. Object identity is `RuntimeHelpers.GetHashCode`, one number per object in a run. Run 1 (before any fix; stopped by the agent at UT ~12,000 once the picture was clear, because the machine was loaded):

| Fact (run 1, GUI-ready) | Value |
|---|---|
| `localBodies[index 0]` (`FlightGlobals.Bodies`, 32 bodies) | the spawn's Sun (the object our `world.Body("Sun")` made), scaled body with `Transform, ScaledSpaceFader, Transform, LightShifter` (ours), **no `StarComponent`** |
| prefab tree root's `celestialBody` | a different object: the loader's Sun clone (`Kopernicus` replaced it in `PSystemBody.celestialBody`, `Body.Apply`) |
| `KopernicusStar.Stars[0].sun` | the **listed** Sun (the spawn's), not the loader's clone |
| `Kopernicus star 'Sun' before Start ... the spawn's star is the same body` | `False` |

The loader's clone, read in run 2 (its scaled body, after the fix's adoption): `Transform, MeshFilter, MeshRenderer, SharedSunShaderController, ScaledSun, StarComponent, Transform, LightShifter`. So the star component is on the loader's scaled body, not the listed one.

The fault in run 1 is the lambda's `HomeStar`-then-`SetAsActive` on the null component: `StarLightSwitcher.<Start>b__2_1` at IL 5 (`fault site`, `PERIAPSIS_FAULT_SITES=1`).

Read from the IL (`docs/analysis-tools/modil`, no decompiled source):
- `HomeStar` = `PSystemManager.localBodies.First(b => b.flightGlobalsIndex == 0).scaledBody.GetComponent<StarComponent>()`.
- `StarComponent.Start` binds its `CelestialBody` to `localBodies.FirstOrDefault(b => b.scaledBody == this.gameObject)`; `SetAsActive` reads that binding (`CelestialBody.bodyName`), then sets `KopernicusStar.Current` when the star's `sun` is that body, then calls `GalaxyCubeControl.Instance.sunRef = Current`.

## The three runs after the first fix (each stopped by the agent, or run to the end)

| Run | Code | What it showed |
|---|---|---|
| run 2 (adoption only) | the listed Sun takes the loader's scaled body | `HomeStar` no longer null. New site: `StarComponent.SetAsActive` IL 12, `CelestialBody.bodyName` on a null binding. The component's `Start` had run before the swap and bound no body (no `StarLightSwitcher.Start() =>` line). Stopped at UT ~11,700. |
| run 3 (adoption + re-binding) | the adoption binds the star component to the listed Sun | `bound 1`, `Set active star => Sun`. New site: `SetAsActive` IL 334, `GalaxyCubeControl.Instance` (null; the stock singleton exists from the loading screen on). Stopped at UT 11,714. |
| run 4 (final) | run 3 + `StockSystemPrefab.MakeStockGalaxyCube` | `Set active star => Sun` three times, **0 fault sites**, `modExceptions` 0, `passed: true`. Run to UT 12,400. |

Run 4's harness file is `<runs>/run4/out/harness-editor-part-mods.json`; the log is `<runs>/run4/out/godot.log`.

## Changes

1. **`modhost/Runtime/KopernicusStarLight.cs`:** `StarComponentTypeName` (a data literal, the mod's full name) and `AdoptLoaderSun(loaderSun, listedSun, assemblies)`. It swaps `listedSun.scaledBody` for the loader's scaled body when that body holds the star component, binds each star component under it to the listed Sun (through the `CelestialBody` setter, the binding its `Start` makes), attaches the light shifter if the body has none, and logs what it did (including the refusals: no loader body, or no star component).
2. **`modhost/Runtime/NativeModuleProvider.cs` (`SpawnPSystem`):** the adoption runs after `StartNow(spawned)` and before `OnPSystemReady.Fire()` (which runs Kopernicus's post-spawn fixes). `KopernicusStarDiagnostics.Subscribe()` runs before the addons start and `Describe("spawn end")` at the end, both only with `PERIAPSIS_STAR_DIAG=1`.
3. **`modhost/Runtime/StockSystemPrefab.cs`:** `MakeStockGalaxyCube()`, the stock singleton (`GalaxyCubeControl.Instance`), made once and kept across scene changes (`DontDestroyOnLoad`, as the stock cameras are, plan 1921). Called beside `MakeStockIvaSun` in `SpawnPSystem`.
4. **`modhost/Runtime/KopernicusStarDiagnostics.cs` (new):** the gated diagnostic of step 1. Licence header included.
5. **Tests:** `KopernicusStarHookTests` (three facts: adoption swaps the scaled body and binds the component; no star component means no swap; no loader body means nothing), `KopernicusStarStartupTests` (`Galaxy_cube_control_is_made_once_and_is_the_static_instance`), and the test stand-ins `Kopernicus.RuntimeUtility.StarComponent` (with a `CelestialBody` property) in `KopernicusStarStandIns.cs`.

## Stand-in choices (not from the original)

- **[H] The listed Sun takes the loader's scaled body; the list is not replaced by the loader's bodies.** The original's list holds the bodies the loader made (the spawn instantiates them). Replacing our list entries with the loader's clones would strand the sim's mirrored state on the listed bodies (`MirrorBodies` runs before the spawn, and `Planetarium.Sun` and `Home` point at the listed objects). The swap keeps those objects and gives the one piece Kopernicus reads, the scaled body, to the loader's version. Measured effect: the lambda's sites are gone and the ascent closes. Not verified: the Sun's colour map (plan 1798's `PeriapsisMainTexture` on the listed body's scaled fader) is not on the loader's scaled body. No visual check was run.
- **The orphaned scaled body** of the listed Sun (the spawn's own `ScaledBody`, with its fader) stays in the scene, unreferenced by the body. Its light shifter (attached at spawn, before the loader) goes with it.

## Open

- **The Sun's scaled-space colour map** (above). A visual check on the Sun in the map or the flight view would settle it; the ascent does not show the Sun's colour.
- **The stock galaxy-cube singleton** is a plain object with no stock content. It exists so the star's `SetAsActive` has a target; the sky it would draw is not present in the host. Plan 1921's ShadowMan and this one are both stand-ins for the loading screen's objects.

## Verification

- Targeted: `dotnet test modhost/Tests/Periapsis.ModHost.Native.Tests.csproj --filter "FullyQualifiedName~KopernicusStar"`, 15 of 15 passed (the three adoption facts, the galaxy-cube fact, and the plan 1884 and 1875 facts).
- Harness: run 4, `-harness editor-part-mods -mods-flight-computers -mods-autopilot ascent -ascent-until 12400`, the plan 1891 mod list, `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_MODHOST_NATIVE_MODS` with the same list, `PERIAPSIS_FAULT_SITES=1`, `PERIAPSIS_STAR_DIAG=1`, `PERIAPSIS_HARNESS_STALL_S=600`, install `<install>` (read only), fresh `-saves` and `-content-settings` in `<runs>/run4`, `--max-fps 30 --audio-driver Dummy`. Result: 0 mod exceptions, no fault site, apsides as above.
- The runs were in one folder, deleted at the end of the task; no copy of the install was made.
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"` with `PERIAPSIS_KSP_INSTALL` set to the reference install): `Periapsis.ModHost.Native.Tests` 342 passed, 7 skipped (of 349); `Periapsis.Data.Tests` 1335 passed (of 1335); `Periapsis.Sim.Tests` 6207 passed, 1 skipped (of 6208). Three `Passed!` lines. The quick tier ran before the last change, which only made one test stand-in property nullable; the targeted star tests were re-run after it (15 of 15).
- Builds with `--no-incremental`, 0 warnings and 0 errors: `modhost/Runtime/Periapsis.ModHost.Native.csproj`, `godot/Periapsis.Godot.csproj`, `modhost/Tests/Periapsis.ModHost.Native.Tests.csproj`, `sim/Periapsis.Sim.csproj`. (The test project had one new CS8618 on the stand-in's property, fixed by making it nullable.)
- No personal paths in the committed files (`<install>`, `<runs>` in this doc).
