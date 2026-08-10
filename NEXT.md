# NEXT — implementer brief (clean-room)

**Audience:** implementer working **only** in this `Periapsis` git repository.  
**Previous:** U1 content root service — **done** (`STATUS.md`; 106 data + 265 sim green). F1–F5 + U0–U1 complete.

**Direction:** Unity integration track — see **`UNITY.md`**.  
This brief is **U2: thin Unity 6 host + sim adapter**. Demo free-play only; no install path UI (U3), no stock load (U4).

**Policy already recorded:** ADR-001–003, ADR-015, `UNITY.md` U0–U1 (engine = presentation; sim owns float64; install read-in-place).

**No stretch goals** — required tasks only.  
**No** missions, career, science, path-picker GUI, stock PART/mu, GameData copy/extract.

---

## Hard constraints

1. Work **only** inside this repository. Do not browse parent directories for decompiled sources.
2. Use existing projects, `docs/`, `content/`, `UNITY.md`, `SANDBOX.md`, this file, `README.md`, `STATUS.md`, `data/Content/`.
3. No decompiled / reconstructed game sources.
4. **No hardcoded** machine-specific install paths.
5. **Never write** into a reference install.
6. **Never commit** game bytes or a copied GameData tree.
7. Naming: `docs/06-terminology.md` — UI/docs strings say “reference install” / “game data folder,” not trademarks.
8. Keep **all existing tests green** (Headless free-play must not regress).
9. Prefer small commits.
10. **ADR-002:** zero `UnityEngine` types in `sim/` or `data/`. CI/tests must not require the Unity Editor.
11. **ADR-003:** record the exact Unity 6 version string in the project; upgrades are deliberate.

---

## Gaps this brief targets

| Gap | Deliverable |
|---|---|
| No presentation host | `unity/` Unity 6 project (thin) |
| No sim→render seam implementation | Pure C# adapter: step sim → camera-local float32 snapshot |
| Free-play only in Headless | Demo free-play bootstrap reusable by Unity (and tests) |
| Placeholders only | Draw bodies/vessel as simple spheres (or equivalent primitives) |

---

## Already done (reuse)

| Area | Location |
|---|---|
| Content roots (demo + settings) | `data/Content/` |
| `CameraProjection` / `Float3` | `sim/Frames`, `sim/Math` |
| Free-play World / rails / demo craft | `sim/`, Headless, `content/` |
| Presentation contracts | `docs/10-presentation-layer.md` §1.1 |
| ADR-001–003, 015 | `docs/07-architecture-decisions.md` |

---

## Primary task A — sim presentation adapter **[required]**

Add **engine-free** types under `sim/` (e.g. `sim/Presentation/`), no Unity references:

```text
RenderBodySnapshot     // id, name?, camera-local position, optional radius (float32)
RenderVesselSnapshot   // id/name, camera-local position, camera-local forward/up or quat float32
RenderFrameSnapshot    // UT, camera origin (float64), bodies[], vessels[]
SimPresentationAdapter // pure: World (+ layout) → RenderFrameSnapshot
DemoFreePlaySession    // thin rails free-play: load demo content, Step(dt), CaptureFrame()
```

Requirements:

1. **Camera origin:** active vessel inertial position (flight-near-vessel policy from `docs/10` §1.1); vessel itself projects to ~origin.
2. **Projection:** use existing `CameraProjection.ProjectToCameraLocal` (ADR-001).
3. **Bodies:** project body centres from `World` layout; include equatorial radius as float32 when known (for placeholder scale).
4. **Vessels:** project each vessel inertial position; orientation may be identity / prograde placeholder if full attitude not yet available — document choice.
5. **Demo free-play:** load committed `content/` via `ContentRootResolver` / existing catalogue parsers; spawn circular orbit (or surface) with **demo** craft when files present — same spirit as Headless default, rails-only is enough for U2.
6. **No** `UnityEngine` in this layer.

**Tests** (xUnit in `Periapsis.Sim.Tests`; no Unity):

1. After create, `CaptureFrame` has ≥1 body and ≥1 vessel.  
2. Vessel camera-local position magnitude is small (near origin) when origin follows vessel.  
3. After `Step`, `UniversalTime` advances; frame UT matches.  
4. Same world + origin → bit-stable float32 vessel position (reuse projection invariant).

---

## Primary task B — Unity 6 project shell **[required]**

Create `unity/` presentation host:

1. **Record exact version** in `ProjectSettings/ProjectVersion.txt` (Unity **6** LTS line — prefer current **6.3 LTS** family, e.g. `6000.3.x`; document in `unity/README.md`).  
2. Minimal project layout: `Packages/manifest.json`, `ProjectSettings/`, `Assets/`.  
3. **Assembly references** to `Periapsis.Sim` / `Periapsis.Data`:  
   - Prefer precompiled plugins under `Assets/Periapsis/Plugins/` produced by a repo script (e.g. `unity/sync-plugins.ps1` / `.sh`) that `dotnet build`s sim+data and copies DLLs.  
   - Multi-target or otherwise ensure plugins load in Unity (document TFM; if multi-target `netstandard2.1` is needed for plugins, do the minimal change without breaking net8 tests).  
4. **Do not** require Unity Editor for `dotnet test Periapsis.sln`.  
5. `.gitignore` Unity junk (`Library/`, `Temp/`, `Logs/`, `obj/`, etc.); do not commit `Library/`.

---

## Primary task C — tick loop + placeholders **[required]**

Unity-side (scripts under `Assets/…`, may reference `UnityEngine`):

1. Bootstrap demo free-play session on play (resolve demo root from project / walk-up; **demo-only**, no install UI).  
2. Each frame (or fixed step): `Step(simDt)` → `CaptureFrame()` → update placeholder transforms.  
3. Placeholders: one sphere (or primitive) per body + per vessel; scale bodies by radius if available (clamped/log scale OK if raw metres are huge — **document** scale policy in `unity/README.md`).  
4. Simple camera: follow origin / look at vessel (camera-local zero).  
5. Optional: on-screen UT / vessel count (debug text); no mission UI.

**Manual check** (when Unity 6 Editor available): open project, enter Play, see body + vessel placeholders move/orbit.  
**Automated:** adapter tests above; script `sync-plugins` runs without Editor.

---

## Primary task D — docs + roadmap **[required]**

1. `unity/README.md`: Unity version, how to open, sync-plugins, scale policy, demo-only scope, ADR-002 boundary.  
2. Root `README.md`: one short paragraph + link to `unity/`.  
3. `UNITY.md`: mark **U2** done when finished; U1 already done.  
4. `STATUS.md` when finished.

---

## Acceptance

```powershell
cd Periapsis
dotnet test Periapsis.sln
# plugins sync (no Unity Editor required)
powershell -File unity/sync-plugins.ps1
# Headless still green
dotnet run --project tools/Headless -- --demo-only --steps 2 --dt 1 --no-status
```

Optional (Editor installed): open `unity/` with recorded Unity 6 version → Play FreePlay scene/host.

---

## Out of scope

- Path picker / first-run install UI (U3)  
- Loading stock PART / `.mu` / textures from install (U4)  
- Derived cache (U5)  
- Shaders beyond default primitive materials  
- Missions / career / science  
- Physics mode, warp UI, staging UI (Headless already covers free-play depth)

---

## When finished

Update **`STATUS.md`**. Update **`UNITY.md`** U2 row. Stop for a new `NEXT.md` (likely U3).

---

## Human hand-off

```text
Working directory: Periapsis repo root
Instruction: Follow NEXT.md (U2 thin Unity host). Plan: UNITY.md. No orchestrator. No missions.
git log -1 --oneline
```
