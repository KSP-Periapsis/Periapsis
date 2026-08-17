# 010-interactive-flight.md — Fly in the one FreePlay scene

## Goal

Orbit, change orbit, and (later in this plan) lift off from a standstill — in the **same**
FreePlay scene that already shows the solar system. The craft lives on the same linear display
scale as the planets. Zoom out far enough and crafts vanish, because a full-system view is about
bodies, not clutter. Zoom in on the focused craft and you can see it, fly it, burn.

No second world. No `F`-key universe. Walking / Surface (`G`) is out of scope.

## Decisions already taken

- **One scene.** Camera at the origin. Future (not this plan): rotate the drawn world so the
  sun *looks* fixed while the planet appears to go around it. Do not do that here.
- **Craft visibility.** Same idea as plan-003 body exaggeration: the *active* (focused) craft
  gets a screen-size floor; passive crafts smaller; both may disappear when zoomed out to the
  full system.
- **Time.** `timeScale = 15120` was orbit-test scaffolding. Default is **1** (one sim second
  per real second). Physics warp is opt-in and **capped at 5×** so burns stay flyable. Rails-only
  cinematic warp is a later thing.
- **64-bit sim.** Authoritative positions stay float64. That does **not** replace a display
  scale. See § Why 64-bit does not draw the craft.
- **Focus.** `Tab` cycles **bodies and crafts**. Focus can be cleared and regained. **No burn
  without a focused craft.**
- **Keys.** Use the original game’s **default flight bindings** for everything this plan
  actually implements. A key-to-action map is a functional convention (like WASD), not a
  trademark, copyrightable UI, or copied asset — we match the *bindings*, we do not copy
  screens, icons, or names. `G` is landing-gear there and Surface-mode here; Surface stays
  on `G` this plan (gear is not in scope). Unused original keys (`T` stability, `R`
  translation jets, `M` map, `V` camera mode, …) are reserved, not bound.
- **Depth buffers / “reversed-Z”.** Implementation detail: if the near craft and the far planet
  flicker or eat each other, draw them in two passes on the **same** camera. Not a second scene.

## Why 64-bit does not draw the craft

The sim already stores every position in 64-bit metres. That is why orbits do not melt over a
long burn, and why this plan does **not** invent a second physics.

Unity’s transforms are 32-bit. The engine only ever sees
`float32(world64 − camera_origin64)`, optionally × `Factor`. 64-bit stops at that door.

So:

- **64-bit** = the truth (sim).
- **`Factor = 1e-6`** = shrink AU-sized leftovers so 32-bit can hold the *whole system*.
- **Exaggeration** = draw a body or craft *larger than true × Factor* so it is a visible disc
  when you are far away. Plan 003 already does this for planets.
- **Close-up of a 2 m part** = the part must be about a metre in Unity or you cannot see the
  model. At a frozen `1e-6` that part is `0.000002` units — a dust speck, regardless of how
  accurate the 64-bit sim is.

Exaggeration answers “find the ship next to the planet.” Close-up scale answers “see the
actual part and fly it.” They are different sections.

---

## Sections

Each section is a deliverable. **Depends on** means “do not start until that section is in.”
**Independent of** means it can ship, branch, or test alone.

### S1 — Sim: player can burn (no Unity)

**Done when:** a unit test, with no Unity, sets throttle, steps, and SMA rises. Inventory
drains. `Step` with no controls is still today’s rails path.

**Contains.** `FlightControls` (throttle 0–1, kinematic attitude, stage pulse). Throttle
fraction on `FlightSession.AdvancePowered` (keep the old boolean wrapper so Headless still
builds). Optional aim override on the thruster. `World` can replace inventory. 
`DemoFreePlaySession` owns a `FlightSession` + `demo.engine` thruster; powered step writes a
rails snapshot back for the adapter.

**Depends on:** nothing.

**Independent of:** every Unity section. This is the whole burn, headlessly.

---

### S2 — Time is 1; physics warp ≤ 5×

**Done when:** FreePlay default `timeScale` is `1` (SceneBuilder + host). A key raises/lowers
warp in `{1, 2, 3, 4, 5}` while on physics; 1 is the rest state. No more 15120.

**Contains.** Kill the orbit-test 15120. Wire warp to the existing `TimeWarp` / host multiplier,
clamped at 5 when the primary is in physics (or whenever this session is in “fly” rather than
rails-cinematic). Overlay shows the rate.

**Depends on:** nothing to *set default to 1*. Warp-while-burning is only meaningful after S1.

**Independent of:** display scale, exaggeration, close-up, keys other than the warp pair.

**Note (the old “D”).** “Should time run at 1 while looking at the craft?” — yes, always,
unless the player has engaged warp. There is no special “pilot clock.”

---

### S3 — Tab = bodies and crafts; no burn without focus

**Done when:** `Tab` / `Shift+Tab` (or `[` `]`) walk a single list: each body, then each
craft. A further step (or a dedicated clear) drops focus. Throttle input is ignored unless
focus is a craft.

**Contains.** Focus model: `body id | vessel index | none`. Camera origin follows the focused
thing (none → keep last origin or the sun — pick one and document it; recommend last body, not
the vessel, so a clear does not leave you vessel-centred). Burn commands no-op when focus is
not a craft.

**Depends on:** S1 for a burn to refuse. The cycle itself does not.

**Independent of:** Factor, exaggeration, close-up, warp.

---

### S4 — Craft sits on the same Factor as bodies

**Done when:** the part / placeholder is posed and scaled with `DisplayScale.SimToDisplay`.
A 2 m craft at `Factor = 1e-6` is a speck. The house-next-to-a-marble leftover is gone.

**Contains.** `PartVesselRenderer` and `PlaceholderRenderer` use the same Factor + Y↔Z as
bodies. `loadRealParts` may come on. This is the test-load correction.

**Depends on:** nothing.

**Independent of:** S1–S3. You can do this before any burn exists.

---

### S5 — Craft exaggeration (find the ship)

**Done when:** the focused craft has a minimum screen size (plan-003 style); unfocused crafts
are smaller; at full-system zoom all crafts are hidden. Planets unchanged.

**Contains.** A vessel-size function next to `ComputeExaggeratedRadius` (or a dedicated
shader path on the part material): floor by camera distance, cap by a max multiplier, 0
(cull) at System tier. Active > passive. True scale when the camera is close enough that
exaggeration would be smaller than truth — knowing that “truth × 1e-6” is still a speck
(S6 is what makes the *model* readable).

**Depends on:** S4 (the craft must be in the scale).

**Independent of:** S1–S3, S6. Mid-zoom “there is a ship near that planet” does not need a
burn or a close-up Factor change.

---

### S6 — Close-up so the part is actually a part

**Done when:** with a craft focused and the camera pulled in, the visible model is the real
mesh at a human-readable size, and it stays in proportion to the nearby body. Other planets
are not drawn (so their AU offsets never enter 32-bit). Zoom out and S5/S4 take over again.

**Contains.** When focus is a craft and the sim-metre zoom distance is in the “near vessel”
band, raise `Factor` from `1e-6` toward a value that makes a 2 m mesh ~1 display unit, and
cull bodies outside the local span. When zoom distance leaves that band, Factor returns to
`1e-6` and the system bodies return. One camera. If the near mesh and the far globe fight
in depth, two draw passes on that camera — not a second scene.

**Depends on:** S4. Happier after S5 (mid-zoom is not a hole) but not blocked by it.

**Independent of:** S1 (you can inspect a coasting craft). Independent of S2–S3.

**Not in this section.** Rotating the sky so the sun looks fixed (#1). That is a later
presentation trick on top of “camera at origin.”

---

### S7 — Keys and a fly overlay

**Done when:** a focused craft can be flown from the keyboard using the original game’s
default flight keys; overlay shows UT, throttle, warp, altitude, speed, mode, stage, fuel.
Unfocused: no burn. Focus can still be cycled.

**Map — in scope (match the original defaults).** Pitch is aircraft-stick: `W` is nose
*down*, `S` is nose *up*.

| Key | Action |
|---|---|
| W / S | Pitch down / up |
| A / D | Yaw left / right |
| Q / E | Roll left / right |
| Left Shift / Left Ctrl | Throttle up / down |
| Z | Full throttle |
| X | Cut throttle |
| Space | Stage |
| . / , | Warp up / down (1…5; physics cap from S2) |
| / | Warp = 1 |
| Tab / Shift+Tab | Cycle focus (bodies, then crafts; original map-focus keys) |
| [ / ] | Cycle crafts only (original vessel-switch keys) |
| Backspace | Clear focus (original “reset map focus”) |
| Right-drag / scroll | Camera orbit / zoom (already present) |
| G | Surface mode (ours; original uses this for gear — not implemented) |

**Reserved, not bound this plan:** `T` (stability hold), `F` (momentary invert), `R` +
`H N I K J L` (translation jets), `M` (map), `V` (camera mode), `C` (IVA), `U` lights,
`B` brakes, Caps Lock precision, action groups `1`–`0`.

**Strip** the current debug camera binds that collide (WASD-look, Q/E-zoom, `0` as the
only follow-vessel key — `]` / Tab replace that).

**Depends on:** S1 (there is something to drive), S3 (focus gate). Overlay numbers from S2.

**Independent of:** S4–S6 for a first “burn and watch the orbit line move.” *Readable* flying
wants S6.

---

### S9 — Craft orbit line: thin, live, not just a closed ellipse

**Why.** `OrbitLineRenderer` already samples `vessel.Elements` every frame, so in
theory a burn or SOI change would move the line. In practice it will not survive
flying:

- **Too thick.** Width is `LineRenderer` *world* width × `cameraDistance / 100`
  (capped at 3000). At the default system camera (~2500) a vessel line is ~56
  display units across. The tooltip says “pixels”; the shader (`OrbitLine`) is
  only a tint. Body lines are even fatter. This is independent of flying and
  should be fixed regardless.
- **Burns.** `SampleOrbit` calls `TwoBody.Period`, which **throws** if `a ≤ 0`.
  After an escape burn the line dies. `loop = true` always closes the path, so
  a hyperbola is drawn as a fake oval. During a continuous burn the path is not
  Keplerian; after coast, S1’s rails snapshot is the new ellipse — but only if
  this renderer still runs.
- **SOI / cost.** One Keplerian about the *current* `DominantBodyId`, walked as a
  **full closed period** (128 two-body states every frame per vessel) even past
  the SOI sphere, then looped. That is the heavy part. After a real SOI change
  the sim re-elementises; this renderer does not clip and can leave a leftover
  loop around the old body.

**Done when:**

1. Orbit lines are a thin, roughly constant *screen* width (Inspector pixels,
   not world-metres-that-grow-with-zoom). Focused craft slightly brighter;
   others dimmer; still hidden at full-system zoom if S5 hides crafts.
2. After a rails or physics burn, the line matches the new elements next frame
   (ellipse if bound, open hyperbola if escaping — no `Period` throw, no forced
   loop).
3. The line is drawn **forward from the craft only**, and **stops at the first
   SOI crossing** (leave the current sphere, or enter a child’s). At most
   **one** SOI change is represented. If the path after that change would leave
   the *new* SOI as well (fly-by / immediate re-exit), **do not compute it** —
   cut the line there and return. No chain of patches, no second leftover loop.
4. Cost stays bounded: one forward pass, hard sample cap, **abort the loop**
   when a stop hits. This runs every frame; a full closed 128-point period that
   ignores SOI is what we delete.

**Cache (planets and crafts).** Not computed twice by two systems — only this
renderer draws them (`BodyRenderer` does not). They **are** rebuilt every
`LateUpdate`: 128× `StateFromElements` + a new `Vector3[]` per visible path.
That Kepler walk is the expensive part. The *shape* in parent-relative space
is fixed until the elements change.

- **Planets:** elements never change. Cache parent-relative samples once (or
  when the catalogue is rebuilt). Each frame only apply `DisplayScale` / origin.
- **Crafts:** same cache. **Invalidate only on a burn** (throttle > 0, or any
  impulsive Δv — elements are moving) **and on an SOI change** (new dominant
  body, new elements). While coasting, reuse the cached polyline; each frame
  is display projection only. While burning, resample (or resample every N
  frames if a full walk every physics step is still too much).
- If the drawn arc is “from the craft forward to SOI,” cache the full
  parent-relative path (ellipse, or ellipse clipped at SOI / one patch).
  Advancing the *start* along that cached polyline as the craft coasts is
  cheap; do not re-Kepler that.

**Contains.** `OrbitLineRenderer.UpdateVesselOrbits` / `SampleOrbit`. Sample by
true anomaly (or hyperbola parameter) from the *current* anomaly forward — not
`ut + Period * i` around the whole ellipse. Each sample: still inside the
current SOI? First crossing → optionally one new-body Keplerian from that
state; if *that* walk would cross SOI again, break with no further samples.
Use existing `SphereOfInfluence` — do not re-derive. Width: N pixels, capped.

**Depends on:** (1) nothing. (2) S1, so physics burns actually change
`World` elements. (3)–(4) S1 for live `DominantBodyId`.

**Independent of:** S4–S8 for the thickness fix. Hyperbola / SOI clip wants S1.
S6’s Factor change is already handled if sampling stays on `DisplayScale`.

**Not in this section.** Manoeuvre-node ghost orbits. Multi-patch “tour”
previews (home → moon → home → sun). Those are a later HUD/map brief and are
too heavy for a per-frame line.

---

### S8 — Lift off from a standstill (optional last)

**Done when:** a focused craft can start landed / parked (radial-out, v ≈ 0) and a burn
raises it. Headless already has `--surface --physics`; this is that path on the session,
not a new physics.

**Depends on:** S1, S3, S7. S4–S6 if you want to *see* it.

**Independent of:** S5 if you accept a speck or a marker.

**Not in this section.** Landing, ground collision, walking.

---

## Suggested order

```
S1  sim burn            ──┐
S2  time = 1, warp ≤ 5  ──┤  can overlap; S2 default-to-1 needs no S1
S4  craft on Factor     ──┤  can overlap all of the above
S9a orbit line thin     ──┘  thickness only — can start now
                          │
S3  Tab + focus gate    ←─┤  cycle alone; gate needs S1
S5  craft exaggeration  ←── S4
S6  close-up Factor     ←── S4   (S5 recommended first so mid-zoom is not empty)
S7  keys + overlay      ←── S1, S3, S2
S9b orbit live/hyperbola/SOI  ←── S1
S8  lift off            ←── S1, S3, S7
```

Do not start S6 and S7 in the same breath if you want a safe review: S6 can break the
system view; S7 can ship a correct burn against today’s camera. S9a (thin lines) is
the one visual fix that does not wait on flying.

## File map (by section)

| Section | Files (expected) |
|---|---|
| S1 | `sim/Physics/FlightControls.cs` (new), `FlightSession.cs`, `PoweredPhysics.cs`, `SimpleThruster.cs`, `World.cs`, `DemoFreePlaySession.cs`, `SimPresentationAdapter.cs`, new sim tests |
| S2 | `SceneBuilder.cs`, `DemoFreePlayHost.cs`, overlay |
| S3 | `SolarSystemCamera.cs` (focus list), host (reject burn if no craft focus) |
| S4 | `PartVesselRenderer.cs`, `PlaceholderRenderer.cs` |
| S5 | `BodyRenderer.cs` or a small vessel-LOD helper + part material; `DebugOverlay.cs` |
| S6 | `DisplayScale.cs`, `SolarSystemCamera.cs`, `BodyRenderer.cs` (cull by span) |
| S7 | host + camera input, `DebugOverlay.cs` |
| S8 | `DemoFreePlaySession.Create` / spawn path (reuse `CraftSpawn.ToSurface`) |
| S9 | `OrbitLineRenderer.cs`, `OrbitLine.shader` (only if pixel width needs it) |

## Verification (per section, short)

- **S1:** `dotnet test`; SMA up, mass down; no-controls `Step` unchanged.
- **S2:** Play mode idles at 1×; `.` does not go past 5; 15120 gone from SceneBuilder.
- **S3:** Tab walks bodies then crafts; clear focus; Shift does nothing until a craft is focused.
- **S4:** house-and-marble gone; craft at origin × Factor.
- **S5:** focused craft visible near a planet at SOI-ish zoom; gone at full system; passives smaller.
- **S6:** zoom in on focused craft → readable mesh, planet in proportion, no other planets; zoom out → system returns.
- **S7:** burn changes the orbit line; overlay live; no burn unfocused.
- **S8:** from a standstill, burn “up,” altitude climbs.
- **S9:** lines stay thin at system zoom; a prograde burn reshapes the craft line next
  frame; an escape burn is an open hyperbola (no throw); a path that leaves SOI is
  cut at that boundary (at most one change; a second exit is not computed).

## Out of scope (this plan)

- Sun-stationary sky / world tilt (#1).
- Walking, merging Surface into this scale.
- Landing, ground collision, pad furniture.
- Multi-part hierarchy, navball, stock shaders.
- Rails cinematic warp (the old 15120).
- Atmosphere / drag in the live session.
