# Plan 2168: a TweakScale-scaled part is drawn and given its hull at its size in flight

Status: done on branch `2168-tweakscale-flight-model-scale`. Committed on the branch, not pushed, not merged.

## Problem

Owner, 2026-12-03 (all mods, native host): a scaled-up small solid booster looks right in the editor, but at launch it is drawn at its default size. The part
above it sits at the offset of the larger size, and the mass and thrust are the scaled ones.

## Cause

The editor draws a resized part with `clone.Scale *= SizeRatioOf(entry)` (`EditorScene.SizeRatioOf`, the `ScaleRatio` the module provider reports for the
part's saved module nodes). Flight never asked: `VesselNodes.InstancePart` copies a template keyed by part name, so every part of that name is drawn at the
stock size. The attach offset, mass and thrust come from the saved nodes (plans 1761, 1775, 2055), which is why only the picture was wrong. The same
name-keyed lookup is what the hull and the extent box come from (`SupportPointCache`, `MassBlocks`, `SolarPanelShade`, collision spheres: tables keyed by part name),
so the craft stood on the stock-size hull. A flight resumed from a save had no size at all: `FlightSave` reads the parts with no catalogue.

## Change

- `CraftAssemblyPart.ModelScale` (default 1): set in `CraftAssembly.Build` from `CraftModuleMass.ModelScale` (the provider's `ScaleRatio` for the part's kept
  module nodes, the editor's number). `RenderPartSnapshot.ModelScale` carries it to the head.
- `VesselNodes.Rebuild` scales the part's model clone by it once, when the node is built, before the rest poses are captured. The layout key includes the
  factor, so a stock and a scaled part of one name never share nodes. Nothing runs per frame.
- Hull and box: a rescaled part's extent key gets `sz=<ratio>` (`PartExtentKey.WithSize`, in `B9Key`). The session wraps its extent table and hull-point table in
  `ScaledPartTable<T>` (data layer), which answers a size key with the stock entry the plain lookup would take, scaled about the part origin, and keeps the result.
  All 14 table readers go through `PartExtentKey.TryGet`/`SupportPointCache.TryHullOf` and need no change. A B9 part switch keeps the size in its new key.
- Resume: `FlightResume.Apply` runs `CraftModuleMass.WithModelScales` over each loaded vessel's parts (saved module nodes, the game's catalogue) so a resumed
  or quickloaded flight gets the same factor and key. A docking merge (`DockingMagnet`) keeps the factor.
- Harness: `editor-part-mods -mods-tweakscale` now reports the drawn mesh box of the root in the editor and in flight, the root-to-next-part gap, the hull box,
  and does the same after applying the vessel's save text to the live session (`FlightResume.Apply`), with a picture of each.
- Tests: `ModelScaleTests` (6): build carries the ratio and size key, none without a provider, resume gives the factor, a stock factor leaves the list, the hull
  lookup returns the scaled hull (and the kept copy), the table keeps the most specific entry. They need the new members, so they cannot compile before the change.

## Outcome

Run: `editor-part-mods -mods-tweakscale`, the small solid booster (`solidBooster_sm_v2`) set to scale 2.5 (200 % of its stock 1.25), the read-only modded install, mods
`000_Harmony, 999_KSP-Recall, 999_Scale_Redist.dll, TweakScale, ModuleManager` (TweakScale only, not the full 60: ReStock would replace the booster's model),
native host, `-sun-elevation 80`. Sorted sides of the booster's mesh box, metres:

| | editor stock | editor scaled | flight (before) | flight (after) | resumed (before) | resumed (after) |
|---|---|---|---|---|---|---|
| booster box | 1.267, 1.267, 1.771 | 2.534, 2.534, 3.543 | 1.267, 1.267, 1.801 | 2.534, 2.534, 3.543 | 1.267, 1.267, 1.801 | 2.534, 2.534, 3.543 |
| booster centre to next part centre | | 2.008 | 2.080 | 2.008 | 2.080 | 2.008 |
| vessel hull box (42 / 38 points) | | | 1.267, 1.267, 3.173 | 2.534, 2.534, 3.972 | 1.267, 1.267, 3.173 | 2.534, 2.534, 3.972 |

The before column is the same build with the model scale and the size key switched off (temporary edits, reverted). Flight after equals the editor's box and gap,
the hull is as wide as the drawn part, the craft still lands on the pad (`launchedLanded` true), thrust unchanged (163.3 kN). The flight stock box is 0.03 m longer than the editor's (1.801 against 1.771, a visible mesh the editor does not draw; not traced, it is the same before and after). Pictures: `C:/tmp/2168-shots/` (`before-launched.png`, `after-launched.png`, `after-resumed.png`, `before-editor.png`, `after-editor.png`).

Tests: quick tier all green (Data 1395, ModHost.Native 669, Sim 6365; 0 failed); targeted (support points, resume, TweakScale, part switch, hull, model scale) green.
The ModHost TweakScale tests are install-tier on `PERIAPSIS_MOD_CORPUS` and were skipped. 0 build warnings (`--no-incremental`).

## Not done

- The booster's plume and lights hang under the part holder, not the scaled model, so a scaled engine's flame keeps its stock size and anchor offset.
- Drag cubes (aero) and `AftExtentBelowOrigin` are still the stock part's; only the extent box and hull points follow the size.
- A resumed flight still builds `EngineThrustFactor` as 1 (the save is read without a catalogue); not part of this plan.
