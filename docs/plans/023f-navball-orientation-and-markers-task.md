# 023f — Task: Navball orientation, marker frame, and marker symbols

Read `docs/plans/023f-navball-orientation-and-markers.md` and
`docs/plans/023-flight-hud-and-orbital-ops.md` first. Process:
`docs/plans/how-to-implement-a-plan.md`. **Stop before committing.**

**Unity scripts are C# 9** — `with` on structs, file-scoped namespaces, `global using` and raw
strings are illegal under `unity/Assets/`. This part touches **no `sim/` code**, so do **not** run
`sync-plugins.ps1`; `NavReference.ToFrameLocal` is already in the shipped plugin.

**This part is three bug fixes in one instrument, and none of them is testable headlessly.** Your
acceptance bar is the plan's in-Editor table, which the *user* runs. Do not report a visual check as
verified, and do not write a test that pretends to cover one.

## Context files to read first

| File | Why |
|------|-----|
| `unity/Assets/Periapsis/Scripts/Navball.cs` | The whole part. Read `ballLocalCorrectionEulerDegrees`' doc comment (two prior attempts recorded), `RotateBallFromAttitude`, `PlaceMarker`, `CreateMarker`, `BuildMarkers`, `SimToUnityDir`, and the `viewportRect` size note |
| `sim/Presentation/NavReference.cs` | `ToFrameLocal` — the conversion that exists for this and went unused. Note that every `NavReferenceFrame` vector is **inertial**, including `Right`/`Up`/`Forward` |
| `sim/Presentation/FlightHudSnapshot.cs` | `VesselForwardInFrame` / `VesselUpInFrame` are already frame-local; its doc comment explains why they are a vector pair and not a quaternion |
| `docs/plans/023a-navball-and-flight-hud.md` | What shipped, and where your corrections go |

## Block 1 — Ball orientation

**File:** `unity/Assets/Periapsis/Scripts/Navball.cs`

- Settle `ballLocalCorrectionEulerDegrees` so that **both** attitudes in the plan's table are right
  with one value: nose at zenith → sky fills the disc and the horizon is a ring near the rim; nose
  on the horizon → the horizon runs across the middle. A value that satisfies only one is the fault
  you are fixing, not a fix.
- The current `(-90, 0, 0)` is one 90° pitch away by diagnosis, not by measurement. Try the
  candidates, look at both attitudes, and **report what you actually saw for each** — including if
  no single value works.
- If the painted cardinal markings come out **mirrored**, stop: that is the sim→Unity axis
  conversion or the handedness of the `LookRotation` basis, not the euler. Report it as a separate
  finding rather than tuning the euler around a mirrored ball. Do not "fix" it by negating an axis
  in `SimToUnityDir` — that function is shared with `PartVesselRenderer` / `PlaceholderRenderer` and
  changing it would move every rendered vessel.
- Keep the remap a serialised field. Update its doc comment with what this attempt found, in the
  same voice as the two attempts already recorded there — including the pad/level pinning argument,
  so the next person does not re-tune it in one attitude.

**Acceptance:** the first five rows of the plan's table. User-run.

## Block 2 — Marker placement

**File:** same

- Convert each marker direction to frame-local with `NavReference.ToFrameLocal`, against the
  frame's own `Right` / `Up` / `Forward`. Then `SimToUnityDir`, then rotate by the **same
  `Inverse(vesselInFrame)` the ball uses**.
- **Do NOT apply `ballLocalCorrectionEulerDegrees` to markers, and do NOT parent them under
  `_ballTransform`.** That is the trap in this part and the plan's Risk table rates it High: the
  euler is a *mesh* remap for the install's ball asset, and project-authored markers have no such
  quirk. Parenting is the obvious shortcut, it silently applies the fudge, and it puts every marker
  90° off the painted feature it belongs beside — where both are wrong together and the pad view
  looks plausible. Markers stay children of `_ballAnchor`.
- Hoist `Inverse(vesselInFrame)` so the ball and the markers cannot drift apart: one computation,
  two consumers. Do not recompute it per marker.
- **Do this step with the existing sphere primitives still in place** and confirm the markers now
  track the craft's rotation and sit beside the right painted features. A frame error is far cheaper
  to see as a moving bead than after symbol geometry has been layered over it.

**Acceptance:** the two marker rows of the plan's table. User-run.

## Block 3 — Symbol quads

**File:** same

- Replace the primitives with flat quads, billboarded to face the navball's overlay camera, seated
  at about `1.01 × ballRadius` so the ball occludes the far side. Keep unlit, shadows off, colliders
  stripped — as `CreateMarker` already does.
- Symbol textures are **generated procedurally in code** into small `Texture2D`s. Never load an
  install icon (`docs/10` §4). Use the plan's symbol table verbatim: circle outline, diagonal cross,
  solid triangle apex up, solid triangle apex down, solid diamond, diamond outline. Keep 023a's
  existing tints.
- Draw them cleanly at the size they are actually shown — anti-alias the edges rather than shipping
  a stair-stepped circle. Build each texture once and share it; do not allocate per frame.
- Occlusion must be real depth testing against the ball, not a manual dot-product hide, unless the
  ball's own material makes that impossible — if it does, say so and what you did instead.

**Acceptance:** the pair/occlusion and symbol-legibility rows. User-run — and the legibility row is
a question for the user, so **ask it** in your report rather than answering it yourself.

## Block 4 — Nose reticle

**File:** same

- Delete the vessel-forward marker (`_vesselForwardMarker` and its `CreateMarker` / `PlaceMarker`
  wiring). The ball is counter-rotated so the nose is always dead centre; the marker carried no
  information.
- Add a static project-authored crosshair in **screen** space over the ball's centre. Derive the
  centre from `viewportRect` and its size note (ball diameter is `0.74 × viewportRect.height` of
  screen height), not from a hardcoded pixel offset. `BuildOptionalGauge` already shows how this
  file builds a canvas — follow it; do not add a second canvas if that one can carry it.
- It must not move, and no marker may sit under it.
- Set `showDirectionMarkers` default to true. Keep the field.

## Block 5 — Docs

**Files:** `docs/plans/023a-navball-and-flight-hud.md`,
`docs/plans/023-flight-hud-and-orbital-ops.md`

- 023a: record all three faults as corrections **in place**, each with the reason the earlier
  reasoning failed. The "the dots are clutter, hide them" misdiagnosis is the important one — the
  markers were in the wrong frame, and reading a rendering defect as a taste preference is the
  mistake worth leaving on the record. Do not rewrite 023a's history; amend at the point each claim
  was made.
- Umbrella: add 023f to the Parts table as a correction to 023a and a blocker for 023b, and note it
  in the 2026-09-03 update paragraph.

## Implementation notes

- Orientation first, markers second, symbols third. Each step's check is meaningless until the
  previous one is right.
- Frames and parenting are where this project's Unity defects live — see the process document's
  seam table, which already lists both "overlay arrows parented to the scene root rather than the
  vessel root" and a framework-default parenting fault. This part is the same shape.
- Do not hand-edit `.unity` files. If something is needed from `SceneBuilder`, report it.
- Do not touch `sim/`. If a fix seems to need a sim change, stop and report why — it probably means
  the frame conversion is being done in the wrong place.

## Done when

- [ ] Blocks 1–5 complete
- [ ] One remap value satisfies **both** the pad and the level-flight view, or you have reported
      that none does and what you saw
- [ ] Markers demonstrably track craft rotation (Block 2 confirmed before Block 3 layered over it)
- [ ] `ballLocalCorrectionEulerDegrees` doc comment updated with this attempt's evidence
- [ ] No `sim/` change; no `sync-plugins.ps1` run
- [ ] Unity compiles clean, no new warnings
- [ ] In-Editor rows reported as **not-run**, with the symbol-legibility question asked of the user
- [ ] Stop before commit
