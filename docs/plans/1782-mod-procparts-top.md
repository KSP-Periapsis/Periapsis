# Plan 1782: Procedural Parts, the top end (the stock ends hidden, the cap drawn)

**Status:** done for the stock `ends`/`sides` hiding (branch `mod-procparts-7`, from `origin/experimental-native-modssupport` at `4c233dc4`, plan 1780).
Owner's request via the lead, 2026-11-18. Continues `1780-mod-procparts-looks.md` (its "top end not drawn from above" open item).

## Problem

From above, the resized tank's top showed the stock built `ends` object (a bolted ring with a dark hole) instead of the mod's cap. Plan 1780 left the cause open.

## Diagnosis (measured)

A diagnostic run (`-harness site -site pad`, resized craft, `PERIAPSIS_SITE_CLOSE=tank-high`, temporary logging, removed before commit) gave the order and the names:

1. **The names arrive after the part is built.** The first build logged the hidden set empty. Then `TakeChanges` reported `ends,sides`, and `ApplyModuleHidden` ran again with `hidden [ends,sides]`. Before this plan nothing ran it again: `VesselNodes.EnsureLayout` keys a layout by the part names alone, so a kept layout never re-applied a changed visibility (the in-place shrink path was the only other place). Cause 1, confirmed by the log.
2. **Name lookup missed the stock mesh.** After the names were applied, the head found the objects with `GodotClipTree.FindBelow`, which only walks nodes that carry `ModelNodeNameMeta`. The part's root meshes (`ModelBuilder.AddMeshes`) are meta-less `MeshInstance3D` nodes named after the object, so `ends` and `sides` were never found (`found=False`). Cause 2, confirmed by the tree dump (`ends meta=False`, `sides meta=False`).
3. Owners and Dirty were fine: no part was dropped for lacking an owner (`TakeChanges` logged the owner and names for the one part).
4. Duplicate names: the clone has one `ends` and one `sides`; the ModRender records are siblings under the holder, not under the clone.

## Changes

- `godot/Scripts/VesselNodes.cs`: `SettleVisibility(parts)` runs each `Update` after `EnsureLayout`. It compares each part with the snapshot its nodes were settled for (`_visibilityOf`, set in `EnsureLayout`; null for an adopted craft, which then gets one full pass) and applies `PartVisibility.ApplyIfChanged` only where `VisibilityChanged` says the rules differ. The shrink path uses the same `VisibilityChanged` predicate. Cost: one string/reference compare per part per frame, no Godot calls unless a part changed.
- `godot/Scripts/PartVisibility.cs`: `FindHiddenObject(clone, name)` = `FindBelow` then `FindMeshBelow` (a `MeshInstance3D` named so under the model). Used by `ApplyModuleHidden` for hiding and for restoring.
- No change in `modhost/` (the names were already right: `ends`, `sides`).

## Pictures

Harness: `-harness site -site pad -sun-elevation 80`, `PERIAPSIS_SITE_CLOSE=tank-high` (or `tank-top`), `PERIAPSIS_QUALITY=0`, `PERIAPSIS_HUD=off`, `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_MODHOST_NATIVE_MODS=ProceduralParts,ROUtils,KSPCommunityFixes,ModuleManager.4.2.3.dll`, `--resolution 1280x720`, `--max-fps 30`, `--audio-driver Dummy`. Install copy `C:\tmp\pp7-install`.

| Picture | What it shows |
|---|---|
| `C:\tmp\pp7-shots\resized-tank-top-fixed.png` | Resized tank straight above (`tank-top`), after the fix. The stock ring's offset rim and dark hole are gone; the centre is a grey closed cap. A flat white ring with sixteen bolt dots is still drawn on the top (source not identified, see known-bugs). |
| `C:\tmp\pp6-shots\top-view-resized.png` | Before (plan 1780): the stock ring and a dark hole with the deck visible through it. |
| `C:\tmp\pp7-shots\resized-tank-close-pad-fixed.png` | Resized tank from slightly above (`tank-high`), after the fix. The ring still reads as a ring with a grey inside. |
| `C:\tmp\pp7-shots\default-tank-close-pad-fixed.png` | Default tank from slightly above, after the fix. |
| `C:\tmp\pp7-shots\default-tank-top-fixed.png` | Default tank straight above, after the fix. |
| `C:\tmp\pp7-shots\kas-cable-1780-check.png` | KAS 1.12 cable (`-harness kas-cable`, plan 1773's recipe, `PERIAPSIS_SITE_CLOSE=cable`): the cable is a thin light-grey line between the winch and the port. |

## Outcome

- Done: the stock `ends` and `sides` of the built tank are hidden when a mod gives them its own meshes (measured: `visible=False` on both after the change; before, never applied). The straight-above picture changed from stock ring plus dark hole to a grey closed cap.
- Not done: the flat white ring with sixteen bolt dots is still drawn on the resized tank's top. Its source is not identified: it is not the stock `ends` node (hidden), and it may be a texture on the mod's ends record or another mesh. Recorded in `docs/plans/known-bugs.md`.
- KAS 1.12 cable (plan 1780's side-effect check): the picture renders and the cable is drawn [P]. Plan 1773 described it as a dark steel-blue line; this picture shows a thin light-grey line, so the colour looks lighter [P]. The harness JSON reports `renderObjects` 189, which does not match plan 1773's count of 1; not investigated, so this count is unexplained.
- No unit test for the head change: `godot/` has no test project; the change is verified by the harness pictures and the logged order above.
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`, with the install variables pointed at the copy): Data 1318 passed, ModHost Native 97 passed, Sim 6180 passed and 8 failed. The 8 Sim failures (B9PartSwitch673, ModCompatibilityDoc, ChuteWobble329) are install-backed tests that read the copy's extra mods. Without the install variables the Sim project passes: 6187 passed, 1 skipped, 0 failed. The failures come from the copy, not from this change.
- Warnings: `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
