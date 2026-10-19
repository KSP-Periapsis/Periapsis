# 383 task - VAB and SPH key lights with shadows

Read `docs/plans/383-editor-lighting.md`, `AGENTS.md` (temp roots for harness runs, targeted tests while working, full tests once), plans 318 and 299, `data/Scene/EditorLightRules.cs`, `godot/Scripts/Editor/EditorInterior.cs`.

## Blocks

1. `EditorLightRules`: `KeyLightIndices`, `KeyEnergy`, `ObliqueKey`, `ShadowProfile`, new constants; ambient 0.32, rig 0.2. Tests `EditorKeyLight383Tests`.
2. `EditorInterior`: the oblique key and the chosen lamp as key lights (no distance falloff), `ApplyShadows(level)`, `ReleaseShadows()`. `VesselEditor.ShadowQuality`, called on ready and enter, release on leave. `Boot.Hub` passes `Settings.Graphics.ShadowQuality`.
3. Harness `editor-light`: contrast metric, shadows-on versus off view, GPU time, key light checks.
4. Docs.

## Acceptance

- [x] Both halls: two key lights, the first casting at every level, the second at Medium and High; no other light casts.
- [x] The shadows change at least 1 % of the pixels of a view (VAB 14 to 33 %, SPH 18 to 47 % depending on the level); the craft's contrast is above 0.38.
- [x] Hall and craft luminance inside the stated bounds, at most 8 % blown out, `editor-light` passes at Low, Medium and High presets with temp files.
- [x] The viewport's positional atlas is restored when the editor is left.
- [x] Targeted tests pass; full `dotnet test`; `editor`, `editor-plane`, `editor-catalogue`, `hub`, `editor-gizmo` pass.

## Notes

- Never `==` on floats. Licence headers on new files. The pictures are not committed (install content).
- Run: `-harness editor-light -install <install> -saves <temp> -content-settings <temp> -game-settings <temp> -out <temp>` at `--resolution 1600x900`; a game-settings file `{"heads":{"godot":{"quality":"1","shadowQuality":"1","renderScale":"1","msaa":"0","vsync":"false"}}}` pins the preset.

## Report

| Check | VAB | SPH |
|---|---|---|
| contrast before / Medium / High | 0.319 / 0.403 / 0.425 | not measured before / 0.664 / 0.715 |
| hall mean (Medium) | 0.197 | 0.292 |
| craft mean (Medium) | 0.390 | 0.388 |
| shadow pixel fraction (Medium / High) | 0.33 / 0.14 | 0.47 / 0.18 |
| GPU ms Medium, shadows on / off | 9.91 / 9.53 | 6.39 / 6.32 |
