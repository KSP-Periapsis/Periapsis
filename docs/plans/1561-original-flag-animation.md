# 1561-original-flag-animation.md - the install's own planted flag, with its deployment animation

**Status:** DONE (2026-11-07). Godot head and shared `data/` and `sim/`. Branch `1561-original-flag-animation`.

## Request (owner, 2026-11-07)

"See if you can find and implement the original flag with its deployment animation." A flag planted on EVA drew the project-authored stand-in (a cuboid pole and two cloth quads, plan 285) with no animation.

## Where the pieces are (measured on the reference install, 2026-11-07)

| Piece | Where | Read by |
|---|---|---|
| The flag prefab | `sharedassets0.assets`, the root object named `flag` (path id 3475 on this install), the prefab of `GameData/Squad/Parts/Prebuilt/flag.cfg` (the config names no model) | `FlagModelReader` (new) over the existing `SerializedFile`, `SceneHierarchy` and `FacilityModelExtractor` (skin and animation on) |
| Pole | `mesh_poleA`, `mesh_poleB`, `mesh_thingyA/B/C`, `mesh_topA/B` (8 meshes, 4 textures, `Legacy Shaders/Specular`) | `FacilityTreeBuild` (the space centre's builder) |
| Cloth | `mesh_flag`, skinned, 252 vertices, 24 bones; shader `Parallax Specular (Alpha)`; `flag.cfg`'s `FlagDecal` names it as `textureQuadName` | `FlagLibrary.PaintDecals` with the player's picture |
| Deployment clip | the legacy `Animation` component on the object `model`: one clip `flag_plant`, 10.375 s, 102 curves on 34 objects (all bound), plays on its own, plays once | `FacilityNodeAnimation` and `FacilityAnimator` (the space centre's pole clips) |
| Visibility delay | `flag.cfg`, `FlagSite` module, `deployVisibilityDelay = 1` | `FlagSiteData` (new) through the part catalogue |
| Colliders | `flagpolecollider` capsule, radius 0.1 m, height 1.0 m, enabled; `flagcollider` box on the cloth, **disabled** | `FlagModelReaderTests`; `DemoFreePlaySession` pole box |
| The person's planting clip | the crew prefab's `flag_plant` clip (7.4583 s, docs/30), already played by plan 348's `CrewAnimationController` while `PlantingFlag` | unchanged; the harness now checks it plays |

`docs/00-project-plan.md` section 9 listed "flag-plant animation clip" among the "documented extraction gaps with nothing to restore from". That was wrong: it was never searched for in the object tables of the player files by name. Corrected there, in place.

Not missing: nothing. Every piece was found and is read by an existing reader.

## Solution

**data/**
- `Scene/FlagModelReader`: finds the root object `flag` whose animation holds a clip `flag_plant` (the install has other objects called `flag` that hang from a parent) and returns its extraction, the clip and the owner of the animation.
- `Parts/FlagSiteData`: `deployVisibilityDelay` and the cloth object name from the `flag` part of the catalogue.

**sim/**
- `DemoFreePlaySession.FlagPlantAgeSeconds(vesselIndex)`: universal time since the flag planted this session; null for any other flag (loaded from a save, planted before), which already stands.
- The flag's collision box is the install's pole collider (radius 0.1 m, height 1.0 m), no base plate; it was 0.05 m wide and 2.4 m tall plus a plate (plan 388), taller than the pole now drawn.

**godot/**
- `FlagFigures`: reads the prefab and decodes its textures on a background thread at flight start; builds one `OriginalFlagFigure` per planted flag with `FacilityTreeBuild`, lifted so the pole's lowest point (end pose) is at the vessel's origin; the deployment clip is played once (`FacilityAnimator`).
- `FlagNodes`: draws the original; from the planting age it seeks the clip (a new flag starts at 0, a standing one at its last pose); hidden until `deployVisibilityDelay`; the stand-in is drawn only until the prefab is read (or if the install has no such prefab) and then replaced.
- `FacilityAnimator.Settled`: a clip that plays once and has reached its last key is no longer written or re-skinned (a flag stands for ever; the space centre's one-shot pole clip stops costing too).
- The player's picture goes on the cloth the way the space centre's pole takes it (`FlagLibrary.PaintDecals`, flattened over white, plan 388), shown from both sides.
- Harness: `-harness eva -eva-script flag` (below).

## Choices

- The flag clip starts at the moment of planting, the person's clip at the same moment (7.46 s against 10.38 s). The original may start the flag's clip at a point of the person's own clip; the data does not say [H].
- The plaque sign (plan 350, 388) is kept, at the foot, only for a plaque with text.
- The primary-vessel path (`VesselNodes`, a flag the player has switched to) still draws the stand-in: not reached by the planting flow; left for a plan that wants it.

## Verification (harness `-harness eva -site pad -eva-script flag -sun-elevation 85`, Crater Crawler, `PERIAPSIS_HUD=off`)

Every step ok in the last run:
- `flagImage`: the cloth's material holds the agency flag's picture (1 of 1 cloth meshes); plaque text kept.
- `flagDeployLive`: clip `flag_plant`, 10.375 s, 34 driven objects, 0 unbound curves; at 0.5 s of session age the clip stood at 0.52 s and the flag was not yet drawn (delay 1 s).
- `flagDeploy`: 24 of 34 driven objects differ between the first and last pose; pole height 0.112 m at the start, 1.012 m from the middle on; cloth span 0.622 to 0.878 m; advancing half the length gives 5.188 s, past the end 10.375 s and the pose settles equal to the last pose.
- `flagStands`: the pole's lowest point 0.002 m from the flag's origin, 1.012 m tall, 0.011 m lean over its length, 1.06 m from the person (planted 1 m ahead).
- `figurePlantClip`: the person plays `flag_plant`.
- `flagDrawn`: after the deployment the flag is drawn, the clip settled, the plaque sign visible.
- One picture: `eva-flag-original.png` (sun 85 degrees up). The harness also writes its own `harness-eva.png`.

Tests: `FlagModelReaderTests` (install: 102 curves, 10.375 s, all curve paths bound, 24-bone skinned cloth, the enabled capsule and the disabled box, delay 1 s, cloth `mesh_flag`), `Flags350Tests.FlagSiteData_...`, `EvaFlagAndJump388Tests` (plant age; the pole collider).

## Not done

- A flag placed by the original's own planting flow in the middle of the person's clip (the data has no link between the two clips).
- Flag decals on the person's suit (plan 350).
