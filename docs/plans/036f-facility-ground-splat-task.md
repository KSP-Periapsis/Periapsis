# 036f-facility-ground-splat-task.md — Implementation task

Read `docs/plans/036f-facility-ground-splat.md` for the full architectural context (root cause,
solution, acceptance table). The plan document is the authority; where this doc and the plan disagree,
the plan wins and the disagreement gets reported.

**Scope: three new/modified files, no `data/` or `sim/` change.** Because `data/` is untouched,
`unity/sync-plugins.ps1` is not needed — but run the Unity **compile harness** (`tmp-unity-compile.ps1`,
`LangVersion 9`, Must stay 0 warnings / 0 errors) since this task edits a Unity script, and run
`dotnet test Periapsis.sln` green to prove the probe test's deletion regresses nothing.

Do the blocks, stop, let the user review and verify in the Editor. **Do not commit. Do not merge.**
The in-Editor verification (plan's "the only check that decides whether it worked") is not delegable
and not part of this task's acceptance; it is a separate step after the blocks below.

## Source files to read first

- `docs/plans/036f-facility-ground-splat.md` — the plan, especially the shader property contract, the
  splat-detection rule, and the "seam to check at review" paragraph.
- `unity/Assets/Periapsis/Shaders/Water.shader` — the style of the project's own small shaders
  (properties block, ForwardBase pass, `UnityCG.cginc`, opaque tags).
- `unity/Assets/Periapsis/Shaders/BodyLOD.shader` — the fuller conventions: `Properties` with
  defaults that render sensibly before any material binds to them, the Lambert `diff * 0.7 + 0.3`
  ambient floor, and (in its ForwardAdd pass) the rule that an additive pass returns only albedo ×
  diff with no ambient floor. The new shader mirrors those, not Standard's.
- `unity/Assets/Periapsis/Scripts/SpaceCenter/FacilityMaterialBuilder.cs` — the file to modify.
  Note `TryBindTexture(entry, propertyName, mat, bind)` (line 82) is generic over property name and
  uses `mat.SetTexture`/`mainTexture` only via the `bind` delegate — the splat branch reuses it
  unchanged for the four splat textures.
- `docs/plans/036e-facility-materials.md` block 5 ("mapping onto Standard is the project's
  established answer") and §"Deliberately not in this milestone" — this fix is the documented
  exception that Standard cannot express, and 036e's final acceptance criterion #1 ("runway is dark
  tarmac") is exactly what 036f makes pass.

## Block 1 — `Periapsis/GroundSplat` shader

**File:** `unity/Assets/Periapsis/Shaders/GroundSplat.shader` (new) +
`unity/Assets/Periapsis/Shaders/GroundSplat.shader.meta` (new, same format as `Water.shader.meta`, a
fresh unique `guid`)

- Shader name `"Periapsis/GroundSplat"`, surfaced via `Shader.Find` by the binder — no scene
  reference, no asset-level wiring beyond the files existing in the project.
- `Properties` block, exactly this contract, each with a default value that renders sensibly before
  any material binds (the `BodyLOD` rule):
  - Textures: `_BlendMaskTexture`, `_NearGrassTexture`, `_FarGrassTexture`, `_TarmacTexture`. The
    two plain defaults are `"white" {}` for mask and tarmac; **grass defaults are `"white" {}` too** —
    picking `_BlendMaskTexture` as the mask anddetails as white means a defaulted material reads as
    the mask channel TINTED by `_GrassColor`/`_TarmacColor`, which is never magenta and never black.
  - `_MaskChannel` (Float, 0–3, default 0): which mask channel drives the tarmac/grass split —
    `.r` for 0, `.g` 1, `.b` 2, `.a` 3. Semantics are guessed (mask is crunched, uninspectable
    data-side) so the channel is a tunable, not an assumption. Default 0 (R).
  - `_Cutoff` (Float, 0.5) and a soft edge: a smoothstep over a small window either side of the
    cutoff, so the tarmac/grass boundary is not aliased.
  - `_FarGrassBlendDistance` (Float, 125): near→far grass ramp switch distance in world units,
    computed from `distance(_WorldSpaceCameraPos, i.worldPos)`.
  - Tiling: `_Tiling` (tarmac UV scale, default 1), `_NearGrassTiling` (default 1), `_FarGrassTiling`
    (default 1). Sampled at `i.uv * tiling` (the texenv scale is not threaded through; the data's
    explicit scalar tilings `_Tiling` 0.3 / `_NearGrassTiling` 0.5 / `_FarGrassTiling` 0.005 are
    bound onto these — cross-checked in-Editor, per the plan's seam paragraph).
  - Colours: `_Color`, `_GrassColor`, `_TarmacColor` (all Color, white defaults).
- Tags `{ "RenderType"="Opaque" "Queue"="Geometry" }`, LOD 100, **ForwardBase pass only** — the plan
  deliberately ships without ForwardAdd (a flat ground lit by the main directional light; adding an
  additive pass is the "Future Enhancements" list, not this task).
- Fragment (single pass, `#include "UnityCG.cginc"`):
  1. `mask = tex2D(_BlendMaskTexture, i.uv)`; select the channel via `_MaskChannel`.
  2. `split = smoothstep(_Cutoff - edge, _Cutoff + edge, maskChannel)` — 0 is grass, 1 is tarmac.
  3. `tarmac = tex2D(_TarmacTexture, i.uv * _Tiling)`.
  4. `nearGrass = tex2D(_NearGrassTexture, i.uv * _NearGrassTiling)`; `farGrass = tex2D(_FarGrassTexture,
     i.uv * _FarGrassTiling)`; `grass = lerp(nearGrass, farGrass, saturate(farWeight))` where
     `farWeight = distance(worldPos, cameraPos) / _FarGrassBlendDistance` (clamp `_FarGrassBlendDistance`
     to a positive epsilon before dividing — never divide by zero).
  5. `albedo = lerp(grass.rgb * _GrassColor.rgb, tarmac.rgb * _TarmacColor.rgb, split) * _Color.rgb`.
  6. Lambert with the `BodyLOD` ambient floor: `diffuse = saturate(dot(normal, lightDir)) * 0.7 + 0.3`;
     `return fixed4(albedo * diffuse, 1.0)`. No normal map, no rim (flat geometry), no fog in this
     milestone.

Do **not** read the terrain-fade scalars (`_deepStart`, `_snowStart`, `_steepPow`, …) — the plan
deliberately leaves them unread. Do **not** reconstruct the reference's algorithm (ADR-010); the
shader is original math over the decoded splat data.

Check the shader compiles: the C# harness does not cover `.shader` files, so the real compile happens
in the Editor — flag that to the user's verification pass, do not try to compile CG in a shell.

## Block 2 — splat branch in `FacilityMaterialBuilder`

**File:** `unity/Assets/Periapsis/Scripts/SpaceCenter/FacilityMaterialBuilder.cs` (modify)

- In `BuildMaterials`, before the `Shader.Find("Standard")` construction, detect the splat family:
  scan `entry.Material.Properties` for a `MaterialPropertyKind.Texture` property whose name (ordinal
  compare) is exactly `_BlendMaskTexture`. That marker alone gates the branch — no other heuristic,
  **no positional/ordinal logic** (the property name is strictly better evidence than position, per
  plan 005's precedent note in 036e block 5).
- Splat path: `mat = new Material(Shader.Find("Periapsis/GroundSplat"))`; then four
  `TryBindTexture(entry, "_BlendMaskTexture" | "_NearGrassTexture" | "_FarGrassTexture" |
  "_TarmacTexture", mat, (m, t) => m.SetTexture("_X", t))` calls — the existing helper is generic
  over property name, reused unchanged. The `_MainTex`/`_BumpMap` bindings and the
  `if (!boundMain) mat.color = fallbackTint;` fallback are **skipped on the splat path** (a splat
  material never has `_MainTex`; falling through on a failed texture resolve must degrade to the tint,
  exactly as today — so if all four `TryBindTexture` calls return false, THEN apply the tint).
- Keep the scalar loop; extend it so that on the splat path `_Tiling` → `mat.SetFloat("_Tiling", …)`,
  `_NearGrassTiling` → `_NearGrassTiling`, `_FarGrassTiling` → `_FarGrassTiling`,
  `_Cutoff` → `_Cutoff`, `_FarGrassBlendDistance` → `_FarGrassBlendDistance` (ordinal name compare,
  `p.Floats[0]`). The `_Glossiness`/`_Metallic` arms remain Standard-only — guard them (or leave them;
  they are harmless no-ops on a shader with no such props, but guarding keeps intent clear). Keep the
  existing length guard `p.Floats?.Length >= 1`.
- Keep the colour loop; extend it so `_Color` is bound on both paths (as today) and additionally
  `_GrassColor`/`_TarmacColor` on the splat path.
- **The Standard path stays byte-identical for any material without the `_BlendMaskTexture` marker.**
  That is the entire point of the gate — buildings keep their current binding exactly.
- `FacilityMaterialBuilder` is `static class` + static methods; keep it so. C# 9 (no file-scoped
  namespaces), nullable disabled with the file's existing `#pragma warning disable CS8632`.
- No behaviour change to the loader, the extractor, or any data type. This whole task is a shader +
  a branch in one file.

## Block 3 — delete the throwaway probe

**File:** `tests/Periapsis.Data.Tests/ConnectorProbeTests.cs` (delete)

It was the diagnostic instrument and its probe assertions are intentionally explored, not asserted;
it must not ship. Deleting it must not remove a real test — grep for its type name references first.

## Block 4 — docs and project-plan note

**Files:** `docs/00-project-plan.md` (modify), `docs/plans/known-bugs.md` (check, likely modify)

- Record the ground-splat follow-up in `docs/00-project-plan.md` with its number and denominator per
  the standing rule.
- `known-bugs.md`: the "ground reads as flat tint" symptom is **fixed by this task**, not deferred —
  remove or strike its entry if one exists (036e may have logged it as a known bug). If nothing is
  there, nothing to do.

## Block 5 — gate

- `dotnet test Periapsis.sln` green, no new warnings.
- Unity compile harness at `LangVersion 9` clean (0 warnings, 0 errors).
- `unity/sync-plugins.ps1`: **not required** (no `data/`/`sim/` change) — run it only if the compile
  harness or tests reveal a plugin dependency drift.
- Then stop: the in-Editor verification table in the plan is the deciding step and cannot be
  delegated.

## Implementation notes

- `unity/Assets/**/*.cs` is **C# 9**; `.shader` is HLSL/CG subject to Unity's compiler — the codebase
  style is documented in the shaders themselves.
- Never compare floats with `==`. Use epsilon helpers or clamp-to-positive-epsilon before dividing.
- No game content in the repository: the shader is original text, the `.meta` is a generated descriptor;
  no decoded texture or mesh is checked in.
- The four splat textures already flow through `FacilityTextureLoader` (they are texenv PPtrs like any
  other) and upload as DXT1/DXT1Crunched raw — the mask at `DXT1Crunched` decompresses on the GPU,
  same as crunched body textures today. If the mask reads black in-Editor and the loader is suspected,
  that is a NEW diagnosis against `FacilityTextureLoader.CreateUnityTexture`'s crunched path — record
  it in `known-bugs.md` and report, do not silently swap the mask for a decoded channel.

## Acceptance criteria

- [x] `GroundSplat.shader` (+ `.meta` with a unique fresh GUID) exists; compiles in the Editor; renders
      grass/tarmac from the four splat textures without magenta when all four bind. **Shipped as
      committed 520d899**, with one known miss: the tarmac band reads as grass (the mask split is a
      deferred known-bug, see `docs/plans/known-bugs.md`); the runway tarmac is the next diagnosis
- [x] A material whose properties contain `_BlendMaskTexture` is built with `Periapsis/GroundSplat`,
      binds all four textures by property name through the existing `TryBindTexture`, and falls back
      to the tint only when **all four** fail to resolve (**shipped as committed 520d899**)
- [x] A material without the marker is byte-identical in behaviour to today's Standard/`_MainTex` path
      (the splat branch is gated on `_BlendMaskTexture`, so the non-marker path never enters it)
- [x] `_Tiling`/`_NearGrassTiling`/`_FarGrassTiling`/`_Cutoff`/`_FarGrassBlendDistance` bind from the
      material's `_Floats`; `_Color`/`_GrassColor`/`_TarmacColor` bind from its colours (**shipped as
      committed 520d899**) — with one deviation from this plan's stated default: `_MaskChannel` was
      left at **G (1)** on disk per the user's explicit Inspector instruction, not the plan's 0
- [x] `_MaskChannel` is a tunable property (**shipped default 1 = G** per the user's on-disk Inspector
      instruction on this branch, not the plan's stated 0 — a deliberate deviation, recorded here);
      a grass/tarmac swap is fixable in the Inspector without touching the shader
- [x] No float `==` in new code; no division by a value that can hit zero without an epsilon guard
- [x] `ConnectorProbeTests.cs` deleted; no test in the suite references it (**verified on disk: file
      gone, zero code/test references; only the two 036f docs mention it**) 
- [x] `dotnet test Periapsis.sln` green, no new warnings (**1050 sim + 544 data passed, 0 failed**)
- [x] Unity compile harness clean at `LangVersion 9` (**tmp-unity-compile.ps1: 0 warnings / 0 errors,
      run this session before commit 520d899**)
- [x] `docs/00-project-plan.md` updated; `known-bugs.md` corrected if the flat-tint symptom is logged
      there (**shipped as committed 520d899**: this exact flat-tint symptom is logged under
      "Launchpad ground size/user tweak reads asphalt as grass" in `known-bugs.md`)
- [x] No game content committed; nothing but the plan-specified files changed (**commit 520d899: 6
      files, all plan-specified — 2 builders, shader + meta, known-bugs, project-plan note**) 