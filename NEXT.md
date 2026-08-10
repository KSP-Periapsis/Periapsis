# NEXT — implementer brief (clean-room)

**Audience:** implementer working **only** in this `Periapsis` git repository.  
**Orchestrator:** separate session.  
**Previous brief:** F3 free-play decouple — **accepted** (`STATUS.md`; 98 data + 250 sim green).

**Direction:** **Sandbox = free flight** (`SANDBOX.md`). No missions, scenarios, career, science.  
This brief is **F4: multi-body free flight (moon SOI)**.

**Unity:** deferred.  
**No stretch goals** — required tasks only.

---

## Hard constraints

1. Work **only** inside this repository. Do not browse parent directories.
2. Use only existing projects, `docs/`, `content/`, `SANDBOX.md`, this file, `README.md`, `STATUS.md`.
3. No decompiled / reconstructed game sources.
4. No hardcoded install paths. Do not write under a game install.
5. Naming: `docs/06-terminology.md`, `docs/CONTRIBUTING.md`.
6. Demo content stays **synthetic** (not stock).
7. Keep **all existing tests green**.
8. Prefer small commits. No Unity.
9. **Do not** add missions, scenarios, career, or science.

---

## Gaps this brief targets

| Gap | Deliverable |
|---|---|
| Body positions often all at origin / single body | Full demo hierarchy with distinct centres |
| Moon (body 3) unused in free-play Headless | Spawn / fly with dominant body 3 |
| SOI change only unit-mocked | Free-play path where primary `body=` becomes 3 |

---

## Already done (reuse)

| Area | Location |
|---|---|
| Demo bodies 1–3 (root, planet, moon) | `content/demo-bodies.cfg` |
| `SphereOfInfluence.SelectDominant` | `sim/Bodies` |
| Rails SOI re-select + re-elementise | `RailsPropagator` |
| Headless `soi:` transition + `body=` samples | F1-era SOI report |
| `--body` flag | exists (default 2) |
| Warp for long coasts | `--warp` |

---

## Primary task A — hierarchical body positions **[required]**

Today Headless often places only the active body at the origin (or all zeros). Free-play multi-body needs **consistent inertial centres** for the whole catalogue.

1. Add a small helper (e.g. `BodyLayout` / `BodyPositions`) that, given the demo catalogue, returns `id → Vec3` centres:  
   - Root (id 1): origin (or document).  
   - Planet (id 2): fixed offset from root (synthetic, e.g. on +X).  
   - Moon (id 3): fixed offset from **planet** centre, **inside** planet SOI, far enough that moon SOI is a distinct ball (use moon `soi` + margin).  
2. Optional static keys in `demo-bodies.cfg` (`posX`, `posY`, `posZ` relative to parent **or** absolute — pick one, document). If not in cfg, constants in code next to demo layout are OK for this brief.  
3. Headless / World free-play create paths that load **all** demo bodies must use this layout (not “only active body at 0”).  
4. Vessel relative states remain relative to **dominant** body; SOI uses inertial positions.

**Tests:**

1. Layout: distance(planet, moon) &lt; planet.SOI; moon SOI ball does not contain planet centre.  
2. Point near moon centre → `SelectDominant` = 3.  
3. Point in low planet orbit (planet-relative) → dominant = 2.

---

## Primary task B — free-play spawn around moon **[required]**

```text
dotnet run --project tools/Headless -- --body 3 --alt 50000 --steps 10 --dt 1
```

Rules:

1. `--body 3` circular (or surface) spawn about the **moon**, with full multi-body layout present.  
2. Sample lines show `body=3`.  
3. Existing `--body 2` LEO behaviour stays green (positions may shift planet off origin — vessel still relative to body 2; tests should use relative elements, not absolute inertial assumptions).  
4. `--atmosphere` on body 3 → error if moon has no atm fields (already the pattern).

**Tests:**

1. Session with body 3: `PrimaryBodyId == 3`, circular radius ≈ R_moon + alt.  
2. Body 2 LEO still works; no SOI flip to 3 on short LEO coast.

---

## Primary task C — free-play SOI entry (planet → moon) **[required]**

Operator free-play path to change dominant body **without** a mission script.

Pick **one** approach and implement it fully (document which):

**Preferred:** Headless flag to place the vessel on a free-play intercept-ish state, e.g.

| Flag | Meaning |
|---|---|
| `--near-body 3` | After normal spawn setup (or instead of circular about 2), place primary just inside body 3’s SOI on a gentle moon-centric orbit (or hyperbolic flyby). Free-play placement, not a guided mission. |

**Alternative:** high planet orbit + `--dv-prograde` + `--warp` documented numbers that enter moon SOI within N steps — only if reliable with static moon.

Minimum bar:

1. Automated test: start with dominant 2 (or explicit placement), after the free-play action/steps, dominant is **3** and at least one `soi:` transition 2→3 was reported (or `PrimaryBodyId` changed).  
2. Headless CLI can reproduce it with flags only (no mission file).  
3. Not a “win condition” — just free-play placement / navigation proof.

If static moon makes ballistic transfer awkward, **`--near-body 3` placement is enough** for F4.

---

## Primary task D — docs + roadmap **[required]**

1. `content/README.md` / root README: multi-body free-play (`--body 3`, `--near-body` if any).  
2. Note: free flight only — no mission.  
3. `SANDBOX.md`: mark **F4** done when finished.

---

## Acceptance

```powershell
cd Periapsis
dotnet test Periapsis.sln
dotnet run --project tools/Headless -- --body 3 --alt 50000 --steps 10 --dt 1
# body=3 on samples

# free-play SOI path (adjust to your flag names):
dotnet run --project tools/Headless -- --near-body 3 --steps 5 --dt 1
# or documented planet→moon flag sequence
```

---

## Out of scope

- Moving moon ephemeris / n-body barycentre (static layout OK)  
- Autopilot rendezvous with moon  
- Missions / scenarios / career / science  
- F5 session status block (next)  
- Stock body catalogue  
- Unity / joints  

---

## When finished

Update **`STATUS.md`**. Update **`SANDBOX.md`** F4 row. Stop for a new `NEXT.md`.

---

## Human hand-off

```text
Working directory: Periapsis repo root
Instruction: Follow NEXT.md only. Sandbox = free flight (SANDBOX.md); no missions/scenarios.
git log -1 --oneline
```
