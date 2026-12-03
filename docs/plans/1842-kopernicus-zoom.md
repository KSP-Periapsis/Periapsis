# 1842: Kopernicus FixZooming and the next exception groups in `-harness launch`

**Status:** on branch `1842-kopernicus-zoom` (based on `1837-missing-members`). Committed, not pushed, not merged.

## Problem

Plan 1837 left `Kopernicus.RuntimeUtility.FixZooming` throwing `DivideByZeroException` about 9 times per launch. The plan's diagnosis was
that the divisor was the camera's `minDistance`, set from the body's `maxZoom`.

## Diagnosis (corrected)

The Kopernicus source (public, `src/Kopernicus/RuntimeUtility/RuntimeUtility.cs`, call sites only) shows that `minDistance` is never divided by:

- The first block (run once, guarded by `HighLogic.LoadedSceneHasPlanetarium && MapView.fetch && !_fixZoomingIsDone`) switches the map target
  through `PlanetariumCamera.fetch.targets`, using `targets[(IndexOf(target) + 1) % targets.Count]`. The `%` by `targets.Count` is the
  DivideByZeroException. Our stand-in left `targets` empty (World.cs: "the head does not mirror map objects here").
- The `minDistance` part sets `body.Get<Single>("maxZoom")` when `body.Has("maxZoom")`, else the literal 10. It has no division and reads no
  body radius, so a stand-in value derived from the radius would not match the original's call site.

The digest in run 1 agrees: the group's `near` field is `List<MapObject>::get_Count`.

## Fix

- `PlanetariumCamera.targets` (World.cs) is still a field, now filled with one `MapObject` per sim body: the bodies present when the camera is made,
  then `AddBodyTarget` for each body made later (called from `NativeWorld.Body`). It must stay a field: a property threw
  `MissingFieldException` (Kopernicus binds the field).
- `CelestialBody.MapObject` (FlightComputers.cs) is made on first use: a map object with this body as `celestialBody` and type `CelestialBody`,
  the same object on every call.
- `FindObjectsOfType(Type)` (AssetObjects.cs) returns an array of the requested type (Kopernicus's ShadowMan casts it to `Light[]`).
- Known-bugs entry "Kopernicus FixZooming" removed (deleted, not marked solved).

## Tests

`modhost/Tests/KopernicusStandInTests.cs`: `targets` holds one map object per sim body in the sim's order; `AddBodyTarget` adds a late body once;
`CelestialBody.MapObject` is one object per body; `FindObjectsOfType(typeof(Light))` casts to `Light[]`. Native host tests: 151 passed.

## Launch digest, before and after

Run: `-harness launch`, native host, `-mod-log info`, install `KSP-modtest`, the mod list of the brief, `--max-fps 30 --audio-driver Dummy`.
Totals are `modExceptions.total`. TweakScale, ReStock and TweakScaleCompanion groups are excluded from the table and make up the rest of the
total (before 155, after 154).

| group (mod, method, exception) | before (run 1) | after (run 4) |
|---|---|---|
| Kopernicus `RuntimeUtility.LateUpdate` / `FixZooming`, DivideByZero | 9 | 0 |
| Kopernicus `RuntimeUtility.LateUpdate` / `Force3DRendering`, TypeInitializationException (`Kopernicus.Templates` static constructor, null `Injector.StockSystemPrefab`) | 0 | 10 |
| Kopernicus `MainMenuFixer.Awake` / `Start`, TypeInitializationException | 2 | 2 |
| Kopernicus `RuntimeUtility.Awake`, InvalidProgramException | 1 | 1 |
| Kopernicus `RuntimeUtility.Start` (`RemoveUnselectableObjects`), TypeInitializationException | 1 | 1 |
| Kopernicus `ShadowMan.DelayedInit` / `FindSunlights`, InvalidCastException (`Object[]` to `Light[]`) | 1 | 0 |
| Kopernicus `ShadowMan.DelayedInit` / `SetShadows`, MissingMethodException | 0 | 1 |
| Kopernicus `ShadowMan.DelayedInit` / `SetupMainCameras`, NoMatchException | 2 | 2 |
| EVEManager `GlobalEVEManager.Awake`, ArgumentNullException (`Where` on a null source) | 3 | 3 |
| FerramAerospaceResearch `FARVesselAero.FixedUpdate`, NullReferenceException | 1 | 1 |
| **Total of the table** | **20** | **21** |
| **Whole `modExceptions.total`** | **175** | **175** |

The total did not fall. The FixZooming exceptions were replaced by the next failure in the same `RuntimeUtility.LateUpdate`, which is
the `Kopernicus.Templates` static constructor (10 in run 4). The ShadowMan cast was replaced by a `MissingMethodException` in `SetShadows`.
Both are reached only after the earlier step passes, so the count moves between groups rather than down.

Intermediate runs, not in the table: run 2 (`targets` as a property) gave `MissingFieldException` 10 times in FixZooming, because Kopernicus
binds the field; run 3 (field back, bodies hooked) gave the TypeInitializationException above.

Run 4 mod list: the brief's list with `NearFuturePropulsion` written twice (a typo in the launch command). Runs 1 to 3 used the list as given.

## Open, and why they stop here

1. **`Kopernicus.Templates` static constructor (10 + 2 + 1 + 1).** It reads `Injector.StockSystemPrefab.rootBody`, finds a body named by
   a Kopernicus literal, and takes its `scaledVersion`'s `MeshFilter.sharedMesh`. Our `PSystemManager.systemPrefab` is null (the host owns no
   prefab), and the sim has no bodies at the main menu, when this runs. Fixing it needs a decision: a placeholder body node that is not a sim
   body, or a deferred construction that Kopernicus does not allow. Not done.
2. **`ShadowMan.SetupMainCameras` (2).** Looks up a stock-named camera (the predicate is not visible from the stack). Naming the stand-in
   cameras is a design decision. Not done.
3. **`ShadowMan.SetShadows` (1).** A method missing from the stand-in; its signature needs the stub added with the call site's shape. Not done
   in this plan (time).
4. **EVE `GlobalEVEManager.Setup` (3).** The null source is inside EVE's own code; the stand-in member that returns it is not identified. Not done.
5. **`RuntimeUtility.Awake` InvalidProgramException (1)** and **FAR `HasModuleImplementingFast` (1).** Need the member whose stub signature
   differs from the IL, and the null part's source. Not done.

## Process notes

- The baseline run was started in the background, not in the foreground the brief asked for. The Godot process could not be stopped (the
  permission check refused it), so it ran to completion.
- Run 4's mod list had a duplicated `NearFuturePropulsion` entry (typed by hand).
