# Plan 1770: KAS cable polish (the stray line, the part models drawn twice, the cost at rest)

**Status:** done on branch `mod-kas-10` (owner's request, 2026-11-18, follows `1765`). Squashed onto `experimental-native-modssupport`; see the hand-back for the hash.

## Goal

The picture of plan 1765 (`kas9-shots/kas-cable.png`) had four problems: a second straight line ran from the winch out past the cable's end; the
KAS parts looked like plain grey boxes and a black cylinder; a rope at rest was rebuilt every step; the cable's material was not carried. This plan
finds each cause in the stand-ins and the render channel and fixes it generically (no mod name in the core, ADR-019).

## Diagnosis

Render objects before the fix, `-harness kas-cable -mods KAS -site pad` (four, each a mesh; no line renderer):

| owner | renderer | vertices | active | what it is |
|---|---|---|---|---|
| `KAS_W1_101` | `/model/KAS_05winch_radial/model` | 383 | yes | the winch's own part model, drawn again by the channel |
| `KAS_W1_101` | `/model/KAS_05winch_radial/head` | 306 | yes | the winch's own part model (the head), drawn again |
| `KAS_JS1_201` | `/model/CPort_Radial/model` | 356 | no | the port's own part model (not drawn: inactive) |
| `KAS_W1_101` | `/model/attachNode-bottom/Cylinder` | 70 | yes | the cable: KAS's own `GameObject.CreatePrimitive` cylinder |

- **The stray line was the cable itself, wrongly placed.** KAS places its cylinder in world space and then parents it under the winch's
  `attachNode-bottom`. The stand-in's `Transform.SetParent(p, worldPositionStays)` ignored the flag and kept the *local* values, so the cylinder
  moved: its centre sat on the port (4.2 m out, world (-0.3,-1.0,-4.0)) and its length was 8.7 m (twice the cable), so the far half ran past the
  winch on the other side (its ends at the winch's attach (1.2,0,0) and at (-1.7,-1.9,-7.9)). One straight line through the winch, as the picture showed.
- **The "grey boxes" and the "black cylinder" are not primitives.** The grey boxes are the two probe cores (the stock `probeCoreCube` models, drawn by
  the head from their own models); the black cylinder at the port is the port's `KAS_JS1` model. The channel's extra black copies were the winch's
  own `model` and `head` renderers (the first two rows above), drawn on top of the head's copy of the same model. A part's own model is the head's to draw.
- **The rest cost.** The rope's objects changed every tick: the tolerance was 1 mm, absolute, for any length. While the rope was swinging (2 s to about
  6.5 s after the link) it changed every tick, which is real motion and must rebuild.
- **The material.** The cable's material is `KSP/Bumped Specular` with `_Color` white (1,1,1) and main texture `KAS/Textures/ProceduralSteelCable`.
  The stand-in's texture carries the name only (size 0x0, no pixels). The install has `GameData/KAS/Textures/ProceduralSteelCable.dds`, which the
  stand-in does not decode.

## What was built

- **Reparenting keeps the world transform** (`modhost/Stubs/UnityEngine.CoreModule/Objects.cs`): `SetParent(p)`, the `parent` property and
  `SetParent(p, true)` keep the world position, rotation and scale (the engine's default); `SetParent(p, false)` keeps the local values, as before.
  This is the generic fix for the stray line: any mod that places an object and then parents it is affected, and the cable is one of them.
- **Only mod-made meshes are drawn** (`GameObject.PeriapsisModMade`, set by `GameObject.CreatePrimitive`; `NativeModuleProvider.RenderObjects`):
  a mesh object is listed only when it, or an object between it and its part, was made by a mod's code. A part's own model renderers are not listed.
  Lines are listed as before (no part model carries a line renderer).
- **Tolerance scales with the object** (`NativeModuleProvider.NumbersWithin`): `max(1 mm, 2.5e-4 × the object's length)`. A 4 m rope keeps 1 mm;
  a 50 m rope tolerates 12.5 mm. Motion beyond that still rebuilds (the picture follows the physics).
- **Harness** (`godot/Scripts/Harness/Flight/KasCableCheck.cs`): `PERIAPSIS_KAS_SHOT_SECONDS` sets the picture's time (default 4 s); every whole second
  after the link the log gives the provider's recomputes in that second and the head's builds.
- **Tests**: no new fact. The quick tier passes (below); the reparenting change is covered by the existing stand-in and mod tests.

## Outcome

- **The stray line is gone.** Render objects 4 → 1 (the cable). The cable's axis is 4.29 m long (the rope 4.2 m) and runs from the winch to the
  port. Pictures: `C:\tmp\kas10-shots\kas-cable-before.png` (a second straight line from the winch out to the left edge, the winch's model drawn twice) and
  `C:\tmp\kas10-shots\kas-cable-after.png` (one straight cable from the winch to the port's black model; no stray line; the winch and port
  models drawn once). The intermediate picture after the reparent fix alone is `kas-cable-after-stray-fix.png`.
- **The parts are drawn from their models.** The grey boxes are the stock probe cores and the black cylinder is the `KAS_JS1` model; the channel
  draws neither (the winch's duplicate `model` and `head` copies were the black parts, now gone).
- **Rest cost.** Recomputes per second (the physics runs at 30 Hz):
  - while the rope swings, 2 s to 6.5 s after the link: 20, 30, 30, 23 per second (one per tick, the rope really moves);
  - at rest, 7 s to 20 s (the 20 s run, `PERIAPSIS_KAS_SHOT_SECONDS=20`): **0 per second**; the head's builds stay at 103 from 7 s to 20 s.
  Before the fix the same second rebuilt 30 times and the head built 30 meshes.
- **Material.** The colour is carried (`_Color` white, the material's colour is the object's colour). The texture is not drawn: the stand-in keeps
  the name without pixels (see Not done).
- **Tests** (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`, the quick tier): `Data.Tests` 1313 passed; `Sim.Tests` 6186 passed,
  1 skipped (as before); `ModHost.Native.Tests` 83 passed; 0 failed.
- **Warnings:** `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors (it builds the modhost and sim projects too).

## Not done / gaps

- **The cable's texture** (`KAS/Textures/ProceduralSteelCable`): the stand-in's texture has no pixels and the `.dds` in the install is not decoded
  [H: the DDS decoder is not written]. The cable is drawn in the material colour (white). Needed: a DDS decoder in the stand-in's texture loader.
- **`Transform.TransformPoint` and `position` use the parent's own scale**, not the product of all ancestors' scales as the engine does [P]. No effect in
  this scene (every scale is 1); a scene with a scaled grandparent would be off. Left as it is: changing it touches every stand-in transform.
- **The moving rope rebuilds once a tick** (30 per second at the 30 Hz physics rate). It is not throttled; it is the motion itself.
- Only the controlled vessel's objects are drawn (as in 1765).
