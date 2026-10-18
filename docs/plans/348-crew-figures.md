# 348-crew-figures.md — The install's crew figures, skinned and animated, on EVA

**Status:** DONE (2026-10-18). Godot head (Unity frozen, ADR-017); the reader and the rules are in `data/` and `sim/`. **Branch:** `348-crew-figures`. Picks up the backlog stub `animated-crew`; the part of it that is still open moved to `crew-iva-portraits`.

## Goal

A person outside is the install's own crew figure instead of the project-authored capsule and sphere: the male or the female walking figure by the crew member's sex in the roster, drawn as a skinned mesh, standing on the ground where the sim puts their feet, and animated from the install's clips by what they are doing (standing, walking, running, turning, climbing a ladder, floating, with the jetpack, under a parachute, planting a flag). The figure is read from the install at run time (`sharedassets0.assets`); nothing of it is in the repository.

## Problem

- Plan 285 drew a person as four primitives (`CrewFigureRules.Person`): "the install's EVA models are not used". Plan 335 then gave the head skinned meshes for `.mu` parts (`SkinNodes`), and `docs/30` (draft 2) located and specified the figure: 28 prefabs in `sharedassets0.assets`, 831 of 831 skinned renderers parsed, 86 legacy clips per walking figure, and two open questions that matter to drawing it: the bind-pose matrix order (§9 q2) and which clip plays in which state (§9 q5).
- `analysis-tools/assetprobe` is research tooling: it parses all of this but is not a product reader, and the product must not reference it.
- Nothing in the sim says what a person is doing in a form a head can pick a clip by: speeds in the person's own frame, the ladder, the chute phase, the turn key and the jetpack keys were all local to `StepEva`.

## Solution

**Reader (`data/Scene`, shared, tested against the spec's numbers).**
- `CrewFigureReader.Read(dataDirectory, rootName)` opens `sharedassets0.assets`, finds the prefab root, and returns a `CrewFigureModel`: the node tree with meshes, materials and textures (through the existing `FacilityModelExtractor`, which gained `IncludeSkin`: each skinned renderer's mesh comes back with `MeshData.Skin`, built by `CrewFigureSkin` from the renderer's bone list, the mesh's stream-2 blend channels and its bind poses) and the clips of the root's `Animation` component in slot order.
- `FigureClipParser` parses the legacy `AnimationClip` (`docs/30` §5.1) into `FigureClip` / `FigureCurve` (position, rotation, scale keys with both tangents; cubic Hermite, an infinite slope holds). `FigureAnimator` plays them: node binding by path, loop or hold, per-clip speed, crossfades (the previous clip's pose, then the new one over it at the fade weight; rotations blended on the short arc), nodes no clip drives at their rest transform.
- **Bind-pose order (q2): row-major, translation in the last column.** Settled by the exact oracle the spec named, on all 124 bone pairs of the male figure (`docs/30` §3). The product's skin is therefore the same shape as a `.mu` skin and goes through `SkinNodes` unchanged.

**The clip table, `[H]` (q5), in one place.** `sim/Presentation/CrewAnimationRules.cs`:
- `CrewMotion` is what a person is doing, as far as drawing them needs: on the ground, on a ladder (and the climb speed), in water, the chute phase, speeds forward / right / up in their own frame, the turn key, whether a jetpack key is held with fuel, whether a flag was just planted. The session fills it at the end of each person step (`DemoFreePlaySession.CrewMotionOf(index)`; a person who is not the controlled one is still, on the ground when the world holds them there).
- `CrewClipTable` is the table: idle `idle` (with the figure's other idle clips as one-shot variants after 8 s standing), walk `wkC_forward` (0.15 to 1 m/s), run `wkC_run` (from 1 m/s; the sim's 2 m/s walk is this clip), backwards `wkC_backwards`, sideways `wkC_sideRight/Left`, turning on the spot `leftTurn` / `rightTurn`, ladder `ladder_grab` once then `ladder_up` / `ladder_down` / `ladder_idle`, water `swim_idle` / `swim_forward`, floating `suspended` (`jp_suspended` while a jetpack key is held), parachute `chute_accelerate` once then `chute_idle` (`chute_leftTurn` / `chute_rightTurn` with the turn key), flag `flag_plant` once. Playback rates are the person's ground speed over the speed the clip's planted foot slides at, measured from the clips (`wkC_forward` 0.64 m/s, `wkC_run` 1.62 m/s: the clips carry no root motion), clamped to 0.5 to 2. Crossfades 0.15 to 0.4 s by state.
- `CrewAnimationController` applies the table: a small deterministic state machine (one-shots with their length, the grab, the opening of a canopy, the fidget timer). A clip the figure lacks is skipped. 15 hand-value tests.

**Godot (`godot/Scripts`).**
- `CrewFigureActor`: builds the prefab's own tree as `Node3D`s (237 male, 242 female) in the model axes the part models use, so it sits under the vessel root like any part. A mesh bound to one bone (helmet, visor, jetpack, eyes, teeth: 39 of 42) hangs from that bone with the bind pose as its transform; the three bound to several (body, neck ring, head) go through `SkinNodes`, which was rewritten to skin in floats with no per-frame allocation (a person's body is skinned every frame; the rewrite takes the skin from 2.5 ms to 0.85 ms and serves the `.mu` parts too). Each frame: table, animator, pose to the nodes, skin. The figure's feet are placed at `CrewFigureRules.FeetBelowCentreMetres` (0.35 m, the sim's person radius) below the vessel's centre, from the lowest skinned vertex of the body at the idle pose (0.262 m below the prefab origin).
- `CrewFigureLibrary`: reads each prefab once, builds materials (main texture and colour; the Standard-shader visor in its transparent mode, so the face shows through) and textures through `FacilityTextures`, which gained `Prepare` (decode off the main thread). A flight with crew prefetches the prefabs and the drawn textures of the crew's sexes in the background: the male suit texture alone is a 2048 x 2048 block-compressed image decoded in software (3.2 s), the visor 1.5 s.
- What the figure wears is `[H]` (`CrewFigureVisibility`): its own jetpack stays; every pack variant under `model/` (parachute containers, storage packs, cargo pack), the headlamp flares, the collider proxy and the effect anchors are left out and never built, so their textures are never decoded.
- `VesselNodes` draws `CrewFigureActor` for a person part (`CrewFemale` and `CrewMotion` set by `Boot`, for the controlled person and, by vessel index, for every other person); the project-authored stand-in stays as the fallback only when the figure cannot be read, and for flags. Env switches for pictures: `PERIAPSIS_CREW_STANDIN=1`, `PERIAPSIS_CREW_FEMALE=1`, `PERIAPSIS_CREW_SHOW_ALL=1`.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `data/Scene/CrewFigureReader.cs`, `CrewFigureSkin.cs`, `FigureClip.cs`, `FigureAnimator.cs` | New | The product reader, clip parser, curves, animator |
| `data/Scene/FacilityModelExtractor.cs` | Modify | `IncludeSkin` |
| `sim/Presentation/CrewAnimationRules.cs` | New | `CrewMotion`, `CrewClipTable` (`[H]`), `CrewAnimationController` |
| `sim/Presentation/DemoFreePlaySession.Eva.cs`, `.Ladder.cs` | Modify | `CrewMotionOf`, the flag-plant window |
| `godot/Scripts/CrewFigureActor.cs`, `CrewFigureLibrary.cs` | New | The figure as nodes; the prefab, materials and prefetch |
| `godot/Scripts/SkinNodes.cs` | Modify | Float skinning, no per-frame allocation |
| `godot/Scripts/FacilityTextures.cs` | Modify | `Prepare` (off-thread decode) |
| `godot/Scripts/VesselNodes.cs`, `OtherVesselNodes.cs`, `Boot.cs` | Modify | Draw the figure; sex and motion providers; prefetch; the roster's sex |
| `godot/Scripts/EvaCheck.cs` | Modify | Close pictures and clip checks (`PERIAPSIS_EVA_CLOSE=1`) |
| `tests/Periapsis.Data.Tests/CrewFigure348Tests.cs`, `FigureAnimator348Tests.cs` | New | Against the spec's numbers; curves, parser, animator |
| `tests/Periapsis.Sim.Tests/CrewAnimationRules348Tests.cs`, `CrewMotion348Tests.cs`, `EvaLadder214Tests.cs` | New / modify | The table and the session's motion |
| `docs/30-crew-figure.md`, `docs/00-project-plan.md`, `godot/README.md`, `docs/plans/backlog/*` | Modify | q2 closed, measurements, `[H]` table, the remainder as a stub |

## Implementation Order

1. Reader and skin; bind-pose oracle; tests against the spec. 2. Clip parser, curves, animator. 3. Motion state and the table with tests. 4. The Godot figure, library, wiring; harness pictures. 5. Cost: the texture hitch (prefetch, no meshes for hidden nodes) and the skin. 6. Docs; regression; full test; merge.

## Verification

- `CrewFigure348Tests` (install-backed): 28 of 28 roots; 831 renderers; 242,982 vertex visits with 0 bad indices and 0 bad weight sums; bones 76 / 67 / 64 / 58; 237 / 242 nodes; 86 clips; wrap distributions; eight table rows; 8,151 of 8,157 path instances; the idle clip animates all 76 skin bones; the bind-pose oracle; the locomotion clips' speeds and their lack of root motion. 10 tests.
- `FigureAnimator348Tests` (no install): Hermite, clamp, stepped, unit quaternions, hand-built clip bytes, the animator's rest pose, loop, hold, speed, crossfade, short-arc rotation. 14 tests.
- `CrewAnimationRules348Tests` 15 and `CrewMotion348Tests` 7, plus the ladder case in `EvaLadder214Tests`.
- Harness `eva` with `PERIAPSIS_EVA_CLOSE=1`: ground (idle, walk, ladder climb), orbit (float, jetpack), chute (hanging), a female run: each step reads the clip the drawn figure plays and saves a picture.

## Outcome

(Numbers and pictures: see the task doc and the report. The pictures show install content and are not committed.)

- **Works:** the male and female figures drawn skinned on the ground and in the air, standing on their feet at the sim's ground; idle, run (the sim's walk), backwards, turn, ladder grab and climb, float, jetpack float and the hanging chute pose play from the install's clips with crossfades; the face shows through the visor.
- **Cost:** reading a prefab 0.5 to 0.9 s and decoding its suit textures about 5 s, off the main thread from the start of a flight with crew; building a figure about 80 ms once those are done; each frame 1.2 ms per figure (0.3 ms pose, 0.85 ms skin).
- **`docs/30` open questions:** q2 closed (row-major). q5 stays open as data: the table is `[H]`; the wrap flags did not decide it.
- **Tests (2026-10-18, after the rebase onto the main that held plans 341, 343 and 344):** `dotnet test Periapsis.sln` with `PERIAPSIS_KSP_INSTALL` set: Data 1141 of 1141, Sim 3117 of 3117 (no "no reference install" note). New: 10 + 14 Data, 15 + 7 + 1 Sim.
- **Regression scenarios, exit 0:** `selftest`, `launch`, `vessels` (orbit), `hub`, `turns` (orbit, `Aeris 4A`), `input`, `eva` with `-eva-script hatch`, `chute`, `collide` and `-site orbit`. `eva -eva-script ground` exits 1 on its `flag` step only (2.0 m, limit below 2.0), as it does with the stand-in figure.
- **Pictures** (scratchpad, install content, not committed): `eva-fig-idle`, `-walk` (the run clip, mid-stride), `-climb`, `-float`, `-jetpack`, `-chute`, and a run with `PERIAPSIS_CREW_FEMALE=1`. The face shows through the visor.

## Not done

- The in-cockpit figures and faces (non-legacy clips, CRC-32 bindings): no head draws an interior or a crew portrait yet. Stub: `docs/plans/backlog/crew-iva-portraits.md`.
- Which pack the figure wears is a choice (its own jetpack); the original's states that show the parachute container or the storage pack are not modelled. The suit variants (`kerbalEVA_SlimSuit*`, the vintage and future suits) are read by the same reader (the 28 roots all parse) but not offered: the roster has no suit choice.
- The `jp_*` clip family (the jetpack open on the ground), `openJetpack` / `closeJetpack`, jumping, the stand-up clips, the swim clips on the sea (the session never flags a person as in water) and the work animations (`controlPanel_*`, `rockSample`, `welding*`, `golfSwing`) are not chosen by any state.
- The figure's normal map, specular and rim terms are not mapped (as in the facility builder).
- The `eva` harness `flag` step reads 2.0 m against a limit below 2.0 on this head's main as well as with the stand-in figure (checked with `PERIAPSIS_CREW_STANDIN=1`); not caused by this plan and not diagnosed.
