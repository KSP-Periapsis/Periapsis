# 013 — Close-up Factor — Task

**Status: implemented.** Do not re-run these blocks. Next: `014-close-range-terrain-task.md`.

Read [`docs/plans/013-close-up-factor.md`](013-close-up-factor.md) first.

**Standing rules.** Zero `UnityEngine` in `sim/`. Stop before commit. `dotnet test Periapsis.sln`
after `sim/`; `unity/sync-plugins.ps1` before Play. Unity scripts are C# 9 (no file-scoped
namespaces, no `with` on structs, no raw string literals).

**Do not.** Touch Surface mode. Do not add a second camera or scene. Do not invent a second
Factor. Do not crank S5 instead of raising Factor. Do not implement two-pass depth unless
Editor verification of Block 4 shows the craft and the planet eating each other — and then
ask before doing it. Do not raise Factor when focus is a body. Do not bind `V` (already
camera-up). Do not build manoeuvre-node map UI. Floor is `1/6000`, not `1e-6`.

**Read first.** `docs/14-planetary-scene-data.md` §7.9, §7.12, §8 item 18;
`docs/15-celestial-body-data.md` §4 and §7; `docs/analysis-tools/assetprobe/Transform.cs` and
`scaledspacechain`; then `unity/Assets/Periapsis/Scripts/DisplayScale.cs`,
`SolarSystemCamera.cs` (especially `MinDistance`, scroll, `ApplyTransform`, near/far clip),
`BodyRenderer.cs` (`ComputeTier`, `UpdateBody`, `TryPlaceOnBody`),
`VesselDisplay.cs`, `DebugOverlay.cs`.

---

## Block 0 — Measure the original distant scale

**Files:** `docs/14-planetary-scene-data.md` (item 18), optionally `docs/analysis-tools/assetprobe/`
if the existing `scaledspacechain` / Transform parse cannot print `m_LocalScale`.
`docs/00-project-plan.md` item 26 once the table exists.

### Build

For every `m_Layer == 10` body GameObject §7.12 already located (16, not the star):

- Read `Transform.m_LocalScale` (`14` §7.9; parser already in `assetprobe/Transform.cs`).
- Divide a sensible magnitude (if the three components agree, use X) by that body's
  `15` §4 radius.
- Same object: `|m_LocalPosition|` versus that body's SMA from `15` §7.

One table. One sentence: linear constant or not; positions match or not.

**Done.** Table and write-up are `14` §7.16. Law is `displayR = colliderR × scale
= R / 6000`. Floor default for Block 1 is **not** auto-set: `1/6000` vs `1e-6` is
the open decision in 013 Locked #3. Do not pick it in this block.

### Accept

- Table in `14` §7.16; item 18 closed.
- No Unity Factor write in this block.

---

## Block 1 — Pure policy + tests

**Files:** `sim/Presentation/CloseUpFactor.cs` (new),
`tests/Periapsis.Sim.Tests/CloseUpFactorTests.cs` (new)

### Build

A static (or small stateless) type. No Unity types. Inputs: orbit metres, whether focus is
a craft, and the knobs (floor, ceiling, band near, band far). Output: Factor.

- Floor default `1.0 / 6000.0` (locked, `14` §7.16). Ceiling default `1`.
- Band: near ≈ 10–50 m (ceiling); far ≈ `2 × nearbyBodyRadiusMetres` (floor).
  Log-lerp between. Nearby radius is an input. If radius ≤ 0, far end is a
  large constant (do not use a 2 km fossil).
- Body focus, or orbit metres at/above the far end → floor.
- Craft focus at/below the near end → ceiling.
- Never outside `[floor, ceiling]`. Monotonic in orbit metres inside the band.

### Tests

- Close craft → ceiling.
- Craft at `orbitMetres ≥ 2 R` → floor `1/6000`.
- Body focus at 10 m → floor.
- Mid-band value strictly between floor and ceiling.
- Smaller orbit metres → larger or equal Factor.
- Clamp holds if someone passes 0 or negative orbit metres (treat as near end).

### Accept

`dotnet test` green. No Unity compile involved yet.

---

## Block 2 — Camera stores metres and writes Factor

**File:** `unity/Assets/Periapsis/Scripts/SolarSystemCamera.cs`

### Build

- Add `orbitMetres` (double). On first Awake, seed it from the existing default display
  `distance` via `distance / WorldScale.Factor` so the first frame matches today's view.
- Scroll and keyboard zoom multiply `orbitMetres`, then clamp to a metre-space min
  (craft: ~5 m; body: just outside the surface radius) and a large max (today's
  `1e6` display units at floor Factor is `1e12` m — keep a sane cap, e.g. 1e12).
- At the start of `LateUpdate` (after input): `WorldScale.Factor = CloseUpFactor.Compute(...)`.
  Then `distance = (float)(orbitMetres * WorldScale.Factor)`.
- Far clip: `max(cameraFarClipPlane, 2.2 × nearbyBodyRadiusMetres × Factor)`. Nearby
  body is `LodFocusBodyId`'s equatorial radius. If unknown, keep today's far clip.
- Near clip: keep the craft-focus formula, now meaningful because Factor has risen.
- `MinDistance` in display units becomes the derived value of the metre floor. Do not
  leave a `5e-8` fossil in display space.

Public `distance` stays as the **display** value so `BodyRenderer.ComputeTier` and
`VesselDisplay` keep working. Ratios are invariant under a uniform Factor.

### Accept

`sync-plugins.ps1`. Focus craft, scroll in: Factor rises toward 1, display
`distance` stays a comfortable handful of units. Scroll out past ~2 R: Factor
is `1/6000`, planet is a ~100-unit disc.

---

## Block 2b — `M` lerp

**File:** `unity/Assets/Periapsis/Scripts/SolarSystemCamera.cs`

### Build

- Bind `M` (plan 010 reserved this for map). Do not touch `V`.
- If `orbitMetres` is in the craft-scale half of the band: save it, lerp to
  `k × nearbyRadius` (k ≈ 2–3) over ~0.4–0.8 s.
- If already in the planet-scale half: lerp back to the saved value, or ~20 m
  on the focused craft.
- Scroll or keyboard zoom cancels the lerp and takes over `orbitMetres`.
- Overlay: `flight` near Factor 1, `map` near `1/6000`. No manoeuvre-node UI.

### Accept

`M` from the pad goes to a planet disc; `M` again returns to the craft. Smooth,
no pop. `V` still cycles camera-up.

---

## Block 3 — Span cull + overlay

**Files:** `unity/Assets/Periapsis/Scripts/BodyRenderer.cs`,
`unity/Assets/Periapsis/Scripts/DebugOverlay.cs`

### Build

- After a body's display position is known, if it is not the attractor
  (`LodFocusBodyId`) and `displayPos.magnitude` exceeds a named span budget (use the
  current far clip, or a slightly tighter Inspector constant), deactivate that body
  GameObject. Reactivate when it fits again.
- Overlay camera-distance: print `orbitMetres` (or km/m with the same unit picker the
  overlay already uses). Do not compute `distance / Factor` — that races the write.

### Accept

On the pad at close-up: home body visible, outer planets gone. Zoom out: they return.
Overlay distance agrees with “I am 20 m from the rocket,” not 28 million km.

---

## Block 4 — Editor verification (you cannot skip this)

This is a visual plan. `dotnet test` cannot see a black mesh.

1. System view, body focus: unchanged from `main`.
2. Pad craft, scroll in: painted mesh, not black; planet is a horizon, not a marble.
3. Scroll out: system returns, no pop that looks like a teleport.
4. Launch, chase at tens of metres: readable; land (012) still parks on the dirt.
5. Tab to a body, scroll in: Factor stays at the floor; quadsphere path unchanged.
6. `G` Surface mode still works.

If (2) shows the craft and the dirt z-fighting, stop and report — do not silently add
a second camera.

### Accept

All six. `dotnet test` still green.

---

## Notes

- `WorldScale.Factor` has one writer: the camera, once per frame. Do not set it from
  `BodyRenderer` or the overlay.
- Landed attach and the pad already recompute from Factor every frame. Leave them.
- S5 (`VesselDisplay.DisplayScaleUniform`) needs no edit. True scale will exceed its
  floor when Factor is high; the `Max` already prefers truth.
- Execution order: camera −100, bodies −10. Do not invert that.
- C# 9 in `unity/Assets/**/*.cs`. The new sim type may use modern C#.
