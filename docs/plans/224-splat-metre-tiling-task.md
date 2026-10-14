# 224 task — splat tiles per metre

Read `docs/plans/224-splat-metre-tiling.md` first. Unity scripts are C# 9 (see `AGENTS.md`). Do not commit.

## Context files

- `unity/Assets/Periapsis/Shaders/GroundSplat.shader` (two lit passes sample `i.uv * _Tiling` etc.)
- `unity/Assets/Periapsis/Scripts/SpaceCenter/SpaceCenterController.cs` (`_siteRoot`, `LateUpdate`, `FitWorldScale`, site destruction)
- `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` (style of existing `string`-returning report methods, e.g. `DescribeSiteSurfaces`)
- `docs/TESTING.md`

## Block 1 — harness report (milestone 1)

- [x] `PeriapsisHarness.GroundTexelDensityReport()` as described in plan §Solution 3. Uses mesh `uv`, triangles
      and `TransformPoint` per submesh; texels/m = sqrt(UV area / world area) × tiling × texture width; world area
      must be divided by `WorldScale.Factor`² (world units are not metres). Planar figure for splat = `_Tiling` × width.
      Skip unreadable meshes and say how many were skipped. Format numbers with `ToString("F1", CultureInfo.InvariantCulture)`.
- [x] One line in `docs/TESTING.md`.

## Block 2 — site frame + shader (milestone 2)

- [x] `SpaceCenterController`: subscribe to `Camera.onPreCull` (enable/disable pairing), set global matrix
      `_PeriapsisSiteWorldToLocal` = `_siteRoot.worldToLocalMatrix` when the site root exists; identity otherwise /
      on destroy.
- [x] `GroundSplat.shader`: declare `float4x4 _PeriapsisSiteWorldToLocal;` in both lit passes; vertex stage outputs
      a `float2` site-plane coordinate (`mul(matrix, worldPos).xz`); fragment samples tarmac / near / far at that
      coordinate times their tiling. Mask stays on UV1. Update the Properties comment on the tiling scalars and add
      a short header note citing plan 224 and the [P] label.

## Acceptance

- [x] Unity compiles, 0 console errors.
- [x] Report the files changed. Leave everything uncommitted.
