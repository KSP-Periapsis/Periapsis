# 1527 task (pre-approved by the owner 2026-11-07)

1. `sim/Presentation/NavballTextureGenerator.cs`: `GenerateGlyphField` (stroke font as a distance field), constants.
2. `godot/Scripts/Ui/NavballShader.cs`: the ball's shader (analytic anti-aliased lines, distance-field text, palette uniforms).
3. `NavballSharpMap` builds the glyph field and keeps the palette instead of the 2048 x 1024 map; `NavballView` swaps `ShaderMaterial` in for the sharp setting (`ShowsSharpMap` = the shader is on the ball).
4. `NavballSymbols`: 192 px symbols; the ball's marker sprites size themselves from `TextureSize` and filter anisotropically.
5. Harness look report: `shader` field. Tests: `NavballGlyphFieldTests`.
6. Docs: plan, project plan.
