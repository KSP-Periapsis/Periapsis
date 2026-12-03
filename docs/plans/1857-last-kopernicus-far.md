# 1857: last Kopernicus and FAR digest items on the 1851 integration

**Status:** on branch `1857-last-kopernicus-far` (worktree `C:/tmp/p1857-kp`, removed after the run). Committed locally, not pushed, not merged.
Base: `1851-kopernicus-far` (`e71635d7`).

## Digest, measured with `-harness launch`

Command: the brief's (modtest install, the 60-entry mod list, `PERIAPSIS_MODHOST_NATIVE=1`, `-mod-log info`, `--max-fps 30 --audio-driver Dummy --log-file`, fresh `-saves`, temporary `-content-settings`, TEMP and TMP in the run folder). Runs in `C:/tmp/p1857-run1` to `run3`.

| run | state | `modExceptions.total` | altitude at 30 s |
|---|---|---|---|
| 1851 final | before this plan | **21** | 4,029.3 m |
| 1857 run 1 (FAR loaded on first claim, MapNode/Orbit/PQS stand-ins) | | 19 | 4,029.3 m |
| 1857 run 2 (loaded follows the root, Sun, KSC, SetIcon, PSystem name) | | 18 | 4,029.3 m |
| 1857 run 3 (final: `OrbitDriver.Renderer`, `solarRotationPeriod` as Boolean, `PSystem.systemTimeScale`, Sun star placeholder) | final | **18** | **4,029.31 m** (`altitudeEndMetres` 4029.3074; stage 6, the same as before) |

The altitude is the same in every run: the changes touch no flight physics.

Final digest (run 3), by count:

| n | group |
|---|---|
| 10 | Kopernicus `RuntimeUtility.LateUpdate` / `ApplyOrbitVisibility`, TypeLoadException `OrbitRendererBase/DrawIcons` (the nested enum is missing from the stand-in) |
| 2 | engine coroutine `ShadowMan.DelayedInit` / `Utils.FixSunsCoronaRenderQueue`, NullReferenceException near `Sun::sun` (the placeholder star is set, so the null is another member the fix reads) |
| 1 | Kopernicus `RuntimeUtility.Start` / `ApplyStarPatchSun`, MissingFieldException (`PSystem.systemScale`, and `SunFlare.Instance` in the log) |
| 1 | engine tick / `RuntimeUtility.PatchStarReferences`, NullReferenceException near `Component::get_gameObject` (not yet traced) |
| 4 | TweakScale and TweakScaleCompanion sanity-check coroutines, NullReferenceException (not in this plan) |

Gone from the digest this plan: FAR `FARVesselAero.FixedUpdate` NRE (`HasModuleImplementingFast`, 1 a launch); `RuntimeUtility.FixFlags` KSC NRE (1 a launch); `Orbit.Init()` MissingMethodException (1); `KSPTextureLoader` `DebugScreenSpawner` TypeLoadException (1); `PQSMod_MaterialSetDirection.target` MissingFieldException (1, the `target` field is added); `MapObject.uiNode` MissingFieldException (10, the field is added; the next failure, `MapNode.SetIcon`, is also added).

## What was fixed, and why

- **FAR NRE (`HasModuleImplementingFast`).** `NativeWorld.VesselFor` set `loaded = true` before the claimed vessel had a part, and FAR's `FixedUpdate` ran in that window with `vessel.rootPart` null. The rule is now: a host-claimed vessel (`Vessel.PeriapsisLoadFollowsRoot`) is loaded exactly while it has a root part. `PeriapsisRefreshRoot` (every part add and remove in the host calls it) sets the load state. A claimed vessel that loses its last part is unloaded again. A first run that only changed the first claim still showed the NRE once: the log had FAR running on a vessel with no root after parts were removed, so the rule follows the root for every change, not only the first add. The modules' activation (`RefreshVesselModuleActivation`) already reacts to a load change, so no other code changes. Readers of `loaded` and `rootPart` in the host were checked: `NativeModuleProvider` (ground probe, diagnostics) and `Autopilot` (`rootPart?.transform`) are null-safe; the activation code runs on the load change as before.
- **Stand-ins added** (each a plain field or no-op, with its IL signature checked by `docs/analysis-tools/modsigs`): `MapObject.uiNode` (type `KSP.UI.Screens.Mapview.MapNode`, set to a stand-in marker so the icon patch has an object to write to), `MapNode.SetIcon(Sprite, Material)` (no-op), `Orbit.Init()` (no-op), `PQSMod_MaterialSetDirection.target` and `valueName`, `DebugScreenSpawner` (static `Instance`, `screen`, `screenPrefab`, `debugScreens`) and `DebugScreen`, `OrbitDriver.Renderer` (`OrbitRendererBase`), `AtmosphereFromGround.sunLight`, `PSystem.systemName` and `systemTimeScale`, `CelestialBody.solarRotationPeriod` (a **Boolean** in the IL, not a period; the first version as a double was wrong, and a run showed MissingFieldException on it).
- **KSC city.** `NativeWorld.EnsureKscCity`: the home body's terrain gets a child named `KSC` carrying a stand-in `PQSCity`. The `FixFlags` NRE is gone from the digest.
- **Sun.** `Sun.Instance` is now made with a placeholder star at the first read (a mod's coroutine reads it before the host's bodies exist), and `NativeWorld.EnsureSunInstance` sets the host's star when the bodies are mirrored. The `FixSunsCoronaRenderQueue` NRE is still there (2 a launch): the placeholder star is set, so the null is another member the fix reads. Not traced further.

## Tests

`modhost/Tests/KopernicusStandInTests.cs` gains eight (class now 37, all passing): `MapObject.uiNode` is a settable map node and never null; `Sun.Instance` is made once for the star and takes the host's star; the home body's terrain gets one `KSC` city child and other bodies none; `Orbit.Init` keeps the orbit; `PQSMod_MaterialSetDirection` keeps its target and value name; `DebugScreenSpawner.Instance` starts null and holds its screens; a claimed vessel is not loaded before its root part, is loaded once it has one, and is unloaded again when it loses it; `MapNode.SetIcon` takes its arguments without drawing.

Native tests (`modhost/Tests/Periapsis.ModHost.Native.Tests.csproj`, quick tier, after the final change): **Passed 220, Failed 0** (212 before this plan, plus the new ones).

## Open (not fixed here)

1. **`RuntimeUtility.ApplyOrbitVisibility` (10 a run):** `OrbitRendererBase/DrawIcons` is a nested enum in the IL and missing from the stand-in (TypeLoadException). Add it (values from the IL), then see the next member.
2. **`ShadowMan.Utils.FixSunsCoronaRenderQueue` (2 a launch):** the NRE is near `Sun::sun`, but the placeholder star is set; the null is another member the fix reads (possibly `SunFlare.Instance`, which the log also names as missing). Trace the IL member references in `Kopernicus.dll` for `Sun` and `SunFlare`.
3. **`RuntimeUtility.ApplyStarPatchSun` (1 a launch):** `PSystem.systemScale` missing (a double, the IL names it). Add it.
4. **`RuntimeUtility.PatchStarReferences` (1 a launch):** NRE near `Component::get_gameObject`, a null component; not traced.
5. TweakScale and TweakScaleCompanion sanity coroutines: NRE, not in this plan.

## Process notes

- The public Kopernicus source could not be fetched (the GitHub raw paths returned 404 and `gh` is not installed), so call sites came from the IL signatures and the log's stack lines only.
- The CelestialBody and OrbitDriver field types were checked against `modsigs` output; one (`solarRotationPeriod`) had to be corrected from double to Boolean after a run.
