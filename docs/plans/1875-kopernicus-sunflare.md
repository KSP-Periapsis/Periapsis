# 1875: Kopernicus sun flare, star start and the shadow manager's first call (on 1861, digest 16 to 4)

**Status:** on branch `1875-kopernicus-sunflare` (worktree `C:/tmp/p1875-kp`, base `1861-kopernicus-star`). Committed locally, not pushed, not merged. The three open Kopernicus errors of plan 1861 are gone from `modExceptions.total`; the digest total is 4, all four TweakScale coroutines (not this plan).

## Digest, measured with `-harness launch`

Same command as 1861 (modtest install, the 60-entry mod list, `PERIAPSIS_MODHOST_NATIVE=1`, `-mod-log info`, `--max-fps 30 --audio-driver Dummy --log-file`, fresh `-saves`, temporary `-content-settings`, TEMP and TMP under `C:/tmp/p1875-temp*`).

| run | `modExceptions.total` | Kopernicus in the total | altitude at end |
|---|---|---|---|
| 0, base (`1861-kopernicus-star`, c1b03540) | 16 | 12 (`KopernicusSunFlare.LateUpdate` x10, `ShadowMan.Utils.FixSunsCoronaRenderQueue` x1, `KopernicusStar.Start` x1) | 4,029.3126 m |
| 1 (brightness curve) | not a launch | the flare's first throw moved to `Renderer.get_enabled` | (crashed: `MissingMethodException` on `PhysicsGlobals.get_SolarInsolationAtHome`, the light shifter prefab; fixed in run 2) |
| 2 (start order, light shifter, prefab stub) | 15 | 11 | 4,029.3074 m |
| 3 (`MeshRenderer` map icon) | 5 | 1 | 4,029.3074 m |
| 4 (prefab is a component: `Attach` fixed) | 5 | 1 (`KopernicusStar.Start` InvalidOperation: `Last()` of no IVA sun) | 4,029.3074 m |
| **5, final** | **4** | **0** | **4,029.3074 m** |

Altitude: the base run ends at 4,029.3126 m and the final at 4,029.3074 m, 0.005 m lower, the same to a decimetre (the flight physics is not touched; the 1861 run 2 gave the same 4,029.3074 m). Final run groups (`harness-launch.json` in `C:/tmp/p1875-run5`): TweakScale `PrefabDryCostWriter`, `Waterfall.SanityCheck`, `FS.SanityCheck`, `KIAS.SanityCheck` (one each, not this plan).

**Not in the total, still open:** one `Kopernicus.Injector.Awake` warning, `Failed to load Body: Squad/Sun: Object reference not set` (a `System.Exception` from the Sun body's `PostApply`; the inner NRE's trace is not in the digest). It was in the base run too. It is a Kopernicus body-config failure on the star and may be worth its own plan.

## What each error was (measured, then fixed)

The mod's IL was read as operands only (a throwaway dumper over the public Kopernicus DLL, `System.Reflection.Metadata`; the method and member names come from the digest's "near" member and the operands). No decompiled source was read; the Kopernicus source was not fetched.

1. **`KopernicusSunFlare.LateUpdate` NRE (x10).** It is not `CheckAtmoDensity` (the brief's hypothesis): the NRE is thrown in `LateUpdate` itself, before the target loop reaches the atmosphere code. Two stand-in gaps:
   - `SunFlare.brightnessCurve` was null; `LateUpdate` calls `AnimationCurve.Evaluate` on it (the digest's "near `ScaledSpace::get_InverseScaleFactor`"). It now starts as a flat unit curve (`StockTypesLoadable.cs`) [H: the stock keys are not in the corpus we read].
   - The loop over `PlanetariumCamera.targets` takes a map object with a `SphereCollider` and then asks `GetComponent<MeshRenderer>().enabled`; the stand-in map object had a plain `Renderer`, so the lookup was null. The map object's renderer is now a `MeshRenderer` (`FlightComputers.cs`).
2. **`KopernicusStar.Start` IndexOutOfRange (x1).** `Start` takes the first `LightShifter` under `Sun.sun.scaledBody`. Kopernicus adds that light shifter in its injector pass (`LightShifterLoader`, `LightShifter.Prefab`, parented to the body's scaled-version object), which the host's spawn does not run. The host now parents the mod's own `LightShifter.Prefab` under the star's scaled body and names it after the star, once, only when the mod is loaded (`modhost/Runtime/KopernicusStarLight.cs`, called from `SpawnPSystem` inside the runtime's guard). The prefab getter is typed as the component (modsigs: `LightShifter get_Prefab()`). Its first attempt threw `MissingMethodException` on `PhysicsGlobals.get_SolarInsolationAtHome`, so the stub gained that member (`Aerodynamics.cs`, the solar constant as fallback [H]).
   - Its next throw was `Enumerable.Last` on `Resources.FindObjectsOfTypeAll<IVASun>()` in the flight scene (the stock game's in-flight-view sun, which the stand-in never had). `StockSystemPrefab.MakeStockIvaSun` makes one from the start, once.
3. **`ShadowMan.FixSunsCoronaRenderQueue` NRE (x1, first call).** The start order was wrong. `NativeModLoader.StartsIn` answered true for an "every scene" addon at every stage, so `ShadowMan` (`KSPAddon(EveryScene, once: false)`) started with the planetary system's spawn (`StartAddons(PSystemSpawn)`), before the main menu's `RuntimeUtility` (`KSPAddon(MainMenu, once: true)`) had created the Sun's star (`ApplyStarPatchSun` in its `Start`). Its delayed init ran four fixed frames later, saw the bodies, and `KopernicusStar.GetBrightest` returned null (no star list). An every-scene addon now starts with each scene, not with the spawn, which is no scene (`StartsIn`, plan 1875 comment). Measured: the throw is gone; the mechanism is read from the host's start code [P].

## Changes

- `modhost/Stubs/Assembly-CSharp/StockTypesLoadable.cs`: `SunFlare.brightnessCurve` a flat unit curve.
- `modhost/Stubs/Assembly-CSharp/FlightComputers.cs`: map object renderer is a `MeshRenderer`.
- `modhost/Stubs/Assembly-CSharp/Aerodynamics.cs`: `PhysicsGlobals.SolarInsolationAtHome`.
- `modhost/Runtime/NativeModLoader.cs`: `StartsIn`, an every-scene addon not at `PSystemSpawn`.
- `modhost/Runtime/KopernicusStarLight.cs` (new): `Attach` the star's light shifter.
- `modhost/Runtime/StockSystemPrefab.cs`: `MakeStockIvaSun`.
- `modhost/Runtime/NativeModuleProvider.cs`: `SpawnPSystem` calls both, inside the runtime guard.
- `modhost/Tests/KopernicusStarStartupTests.cs` (new, 7 tests): the brightness curve evaluates; the map object has a mesh renderer and a sphere collider; the stock IVA sun is made once and found by `Resources`; `Attach` parents and names the prefab under the star's scaled body, is idempotent, and does nothing without the type; every-scene addons start with each scene and not with the spawn.

## Tests

- `modhost/Tests` targeted (`KopernicusStarStartupTests`, `KopernicusStandInTests`): 71 pass, 0 fail (64 from 1861 plus the 7 new).
- Godot head `godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors (final build).
- Quick tier (see the Outcome line below).

## Open

1. The Sun body's `PostApply` failure (`Failed to load Body: Squad/Sun`, not in the total; the inner exception needs capturing in the digest).
2. TweakScale sanity coroutines (4), not this plan.

## Outcome

Quick tier with `PERIAPSIS_KSP_INSTALL="<Kerbal Space Program>"` set (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): three `Passed!` lines, zero failures: Data 1335, ModHost native 253, Sim 6192 (1 skipped). The Godot head builds with 0 warnings and 0 errors; the solution's quick-tier output has no warning lines.
