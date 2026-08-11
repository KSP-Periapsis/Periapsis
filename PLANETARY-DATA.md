# PLANETARY-DATA.md — Real body textures, numeric catalogue, and terrain

**Written for a fresh thread with no prior context.** If you're picking this up cold: this repo
(`Periapsis`) is a clean-room implementation. It consumes specifications from a sibling directory,
`../format-docs/` (numbered files `00`–`15`, cited below as `docs/NN`), and *only* those — never
`unity-merged/`, `decompiled/`, or `RECONSTRUCTION-NOTES.md` (a separate, unrelated activity in the
same parent folder; do not open them). See the repo's own `CLAUDE.md` for the full rule set before
touching anything here. `format-docs/` is not a git repository — if you edit specs there, that's
expected (it's how this project's RE method works, `docs/05`), but it won't show up in `git status`
in this repo.

## Goal

Replace `BodyRenderer`'s current procedural sun/planet textures and `solar-system.cfg`'s
hand-authored 3-body demo with, where the spec actually supports it: real texture pixels extracted
from the reference install, a real numeric catalogue, and a settled terrain approach. Three
independent pieces, each in a different state of readiness — **do not assume all three are equally
unblocked.**

## Status at a glance

| Part | Spec status | Ready to implement? |
|---|---|---|
| 1. Texture pixel extraction | Closed, `[C]`, corpus-validated | **Yes** |
| 2a. Body radius + surface gravity (+ derived μ) | Closed, `[C]`/cross-checked | **Yes** |
| 2b. Orbital elements, SOI, body names, atmosphere data | Not found / not searched | **No — needs more `docs/15` work first** |
| 3. Terrain elevation/heightmap | Investigation *finished*, negative result, checked three independent ways | **Yes, but as a design decision, not extraction** |

Everything below cites exact doc sections. If you find a doc has moved on since this was written,
trust the doc over this file and update this table. (Last synced against `docs/14` draft with §7.8–
§7.11 added — `MonoBehaviour` base fields, `Transform`/scene hierarchy, the exhaustive height-node
scan, and `Material`/shader quality-tier naming.)

---

## Part 1 — Texture pixel extraction (ready)

**What's closed:** `Texture2D`'s field layout including `StreamingInfo` (`docs/14` §7.3, 2216/2216
corpus-validated), the `.resS`/`.resource` external read (`docs/14` §7.4, exact size-match on
2045/2045 non-crunched objects), and the name-based lookup technique for finding body textures at
all (`docs/14` §7, plus the three candidate files: `sharedassets2.assets`, `sharedassets9.assets`,
`sharedassets0.assets`). PQS's own terrain colour/normal data resolves into this same pipeline —
it's a `Material`→`Texture2D` reference, not a separate format (`docs/14` §7.7).

**One implementation gap, not a spec gap:** PQS terrain textures and one other (`DetailPattern`) use
**BC4** (`m_TextureFormat = 26`). `docs/03` §4 only specifies DXT1/DXT5 (the part-texture corpus
never uses BC4). BC4 is a public, standard DX block-compression format — implementing a decoder for
it does not require reverse-engineering, it's ordinary work, but it *is* a second decoder to write
beyond whatever DXT1/DXT5 code already exists for parts.

### Task breakdown

- **A. Data-layer reader.** Port `docs/14` §7.3/§7.4's validated layout into a `data/`-side reader
  (engine-agnostic, per ADR-002 / `unity/README.md`'s boundary rule): parse `Texture2D` metadata,
  resolve `StreamingInfo`, read the raw block bytes from `.resS`/`.resource`.
- **B. Block decoders.** DXT1/DXT5 (reuse whatever exists for part textures — check
  `unity/Assets/Periapsis/Scripts/TextureLoader.cs` first; the DDS gap flagged in `unity/README.md`
  may mean this doesn't exist yet either) plus a new BC4 decoder.
- **C. Name-based body-texture lookup.** A queryable "give me the pixels for texture named X in file
  Y" API over the three candidate `.assets` files.
- **D. Wire into `BodyRenderer`**, replacing `ApplyProceduralTexture`/`GenerateSunTexture`/
  `GeneratePlanetTexture` for whichever bodies have a real match (the current 3-body demo is Sun/
  Earth/Moon-*analogues*, not the real stock bodies — check `06-terminology.md`'s naming policy
  before deciding whether/how real stock texture names surface anywhere in code or logs).
- **E. Pick a quality tier.** `docs/14` §7.11: each body's terrain materials come in named tiers —
  `Fallback`/`LowQ`/`MedQ`/`HighQuality`/`UltraQuality` (Kerbin-analogue alone also gets `Ultra`) —
  sharing a small closed set of ~6 shader `pathId`s across *different* bodies grouped by tier, not by
  body. Pick one tier consistently (probably the plain, non-suffixed name or `HighQuality`) rather
  than grabbing whichever material happens to resolve first. Note: the shader's own name/on-disk
  layout is *not* decoded (§7.11, §8 item 7 — `SerializedShader` is a deeply nested structure, not a
  simple `NamedObject`) and isn't needed here — `BodyRenderer` uses its own Standard/Unlit shaders,
  only the *texture pixels* referenced by these materials matter for this task.
- **F. Tests.** Round-trip a handful of known textures (e.g. compare decoded dimensions/format
  against `docs/14` §7.3's corpus table) plus the existing `dotnet test Periapsis.sln` suite.

---

## Part 2 — Numeric body catalogue (split; only half ready)

### 2a. Radius + surface gravity — ready

`docs/15` §3 (radius, `[C]`, all 17 stock bodies, pairwise-distinct, round-metre values) and §4
(surface gravity, `[C]` for 11 of 17 cross-checked against public wiki figures to ≥3 significant
figures, `[P]`/`[H]` for the rest). μ is not stored as its own field but is derivable:
`μ = g_ASL × 9.80665 × radius²` (`docs/15` §5) — this is arithmetic, not an extraction, so treat any
consumer of "μ" here as consuming a *derived* value, and say so in code comments/docs rather than
implying it was read directly.

### 2b. Orbital elements, SOI, body names, atmosphere — blocked, needs Activity-A work first

**Do not start building a "real stock system" feature on top of 2a alone.** Radius and gravity tell
you how big a body is and how it feels to stand on, but not where it is or how it moves — without
orbital elements there is no orbit to render, only a static, motionless placement. That's not
useful as a stock-system feature; it needs 2b closed first. Specifically still open (`docs/15` §6):

1. Orbital elements (sma, ecc, inc, lpe, lan, mna) — **not searched for yet at all**, not just
   unresolved.
2. Sphere of influence — not found in `CelestialBody`; plausibly lives on a different object
   (an orbit-driver-equivalent) since SOI is a property of an orbit, not of the body itself
   (`docs/09`'s SOI formula). If/when sma and both bodies' μ are known, SOI is derivable the same
   way μ is (`r_soi = a·(μ_body/μ_parent)^0.4`) rather than needing its own byte search.
3. The body's actual name/description string — `m_Name` is empty on every instance; wherever the
   in-fiction name lives (if anywhere), it's in the still-unmapped custom-data bytes.
4. Atmosphere-presence data — the region exists (it's why atmosphere-bearing bodies have larger
   custom-data spans) but isn't field-mapped.
5. Why instances split into exactly two offset groups (`docs/15` §2) — a real, corpus-wide structural
   finding with no explanation yet; not blocking (you can still read radius/gravity by group), but
   worth closing before trusting offsets for *other* not-yet-found fields, since whatever causes the
   4-byte shift might also shift where sma/SOI/etc. would be found.
6. **PQS's own numeric fields are untouched** (`docs/14` §8 item 1, made explicit in the latest
   revision) — everything found under PQS so far (§7.6–§7.11) is structural (which objects, which
   materials, which shaders), not PQS's own compiled field data. If orbital/physical parameters turn
   out not to live on `CelestialBody`, PQS is an unstarted second place to look.
7. The dozen `_Height`/`_HeightNoise` component `scriptId`s (`docs/14` §7.10) are identified as a
   closed set but not decoded. These are very unlikely to hold orbital elements (they're keyed to
   terrain generation, not orbits), but if the "converge with observed behaviour" design option in
   Part 3 is ever pursued, their own numeric fields (presumably noise parameters) would be the target
   — currently `[H]`, nothing more.

**If you're a fresh thread and want to make progress here:** this is Activity-A work
(`format-docs/`, using `assetprobe`, `docs/05`'s method — blind statistical byte-pattern scanning,
same technique that found radius/gravity), not implementation. Do not write a sim-side orbital
catalogue loader against guessed offsets. The tooling (`docs/15` §8: `diffcustom`, `scandoubles`,
`finduniqueperbody`) is already built and documented; the next candidate technique is probably
`finduniqueperbody` restricted to angle-plausible ranges (0–2π or 0–360) for inclination/lan/lpe, and
a distinct-per-body scan in the `1e6`–`1e12` range for semi-major axis (all body sma values are
guaranteed pairwise-distinct, same property that found radius).

---

## Part 3 — Terrain (design decision, not a spec gap)

**The investigation is finished, not paused.** `docs/07` ADR-013 and `docs/10` §1.3 both record a
settled negative result, now checked three independent ways (the third added since this plan was
first written — I re-verified it myself against the reference install, not just the doc's own
tables):

1. A blind byte-pattern scan of every PQS instance found nothing heightmap-shaped — only the five
   `Material` references already resolved in Part 1 (`docs/14` §7.7).
2. Unity's own built-in `Terrain`/`TerrainData` classes occur **zero times** across all 163,311
   objects in the corpus — if the game used Unity's heightmap terrain system at all, this same
   enumeration technique would have found it, the same way it finds every other class.
3. **Exhaustive scene-hierarchy walk** (`docs/14` §7.9–§7.10, new since the previous revision of this
   plan): decoded `Transform`'s own layout to walk every PQS instance's full descendant tree across
   every stock body, collected all 12 distinct `scriptId`s found on any `_Height`/`_HeightNoise`-named
   node, then checked all 12 corpus-wide for any `Texture2D` reference *anywhere*, not just under
   PQS — zero found on any instance actually attached to a body's height hierarchy. I walked one body
   myself (`walkchildren`, depth 5) and got the same result: `_Height`/`_HeightNoise` nodes carry only
   `Transform` + bare `MonoBehaviour`s, nothing texture-shaped. This closes the one gap the first two
   checks left open (a sibling/child component PQS's own fields couldn't see) — elevation is not a
   stored texture or blob anywhere this document can check, full stop.

There is no stored heightmap to extract. Reproducing the original's actual terrain algorithm would
require decompiled source, which `CONTRIBUTING.md`/ADR-010 prohibit outright — not "prohibit unless
we can't find another way," prohibit, period. **This means Part 3 is not blocked on more
reverse-engineering.** It's blocked on picking an independent design, which is a decision this
project gets to make, not one waiting on evidence:

- Procedural noise quadsphere (fractal/simplex noise, LOD by camera distance) — most consistent with
  how `BodyRenderer`'s existing procedural textures already work, and requires zero extracted data
  beyond radius (already have it, `docs/15` §3).
- A design informed by `docs/11`'s behavioural-observation channel (watching the original run,
  recording what terrain *looks like* — silhouette roughness, colour banding by elevation — without
  reading any code) rather than its internals. Higher fidelity, more effort, not required.
- Plain smooth sphere (no elevation at all) as a placeholder milestone before either of the above.

Recommendation for whoever picks this up: ship the plain sphere first (near-zero cost, unblocks
seeing textured bodies from Part 1 sooner), then decide between the two textured-terrain options
based on how much visual fidelity actually matters once real textures are in.

---

## Boundaries to hold while doing any of this

- Implementation code (readers, decoders, renderers) lives in `data/`/`sim/`/`unity/`, never in
  `format-docs/`.
- If Part 2b or any further Part-3 investigation needs new `assetprobe` modes or corpus
  measurements, that work happens in `format-docs/`, cites exact denominators, and gets `[C]`/`[P]`/
  `[H]` labels — same as everything already there.
- Never introduce the original's trademarked names into project-authored text (code, comments, this
  repo's own docs) — `06-terminology.md` has the substitution table. Data literals quoted verbatim
  from the shipped files (as `docs/14`/`docs/15` already do) are the documented exception, not a
  loophole for everything else.
- Before trusting any of the "ready" claims above at face value, spot-check at least one number
  against the real reference install yourself (`dotnet run --project format-docs/assetprobe --
  <path> <mode>` — see each doc's own §"Tooling" section) rather than taking this file's word for
  it, the same way this file didn't take the docs' word for it uncritically before being written.
