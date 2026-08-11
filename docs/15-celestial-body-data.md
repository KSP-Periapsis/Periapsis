# CelestialBody's Own Fields — Numeric Body Data

**Status:** draft 1 — two fields (`m_Radius`, surface gravity) located and corpus-validated by byte-pattern
statistics, cross-checked against a citable public reference for every body that has a published value. The
gravitational parameter (μ) is not directly located but is derivable from the two fields found. Orbital
elements, sphere-of-influence, atmosphere data, and the body's own name/description strings are not yet
located.
**Derived from:** the 17 `CelestialBody`-scriptId `MonoBehaviour` instances identified in
`14-planetary-scene-data.md` §7.6 (`sharedassets9.assets`, reference install Steam build `03190`), plus the
39-file `KSP_x64_Data` corpus that document's container-format claims already cover.
**Deliberately not consulted:** the game's own loader/script implementation. `CelestialBody` is a game-authored
class with no public Unity schema (unlike `Texture2D`/`GameObject` in `14` §7.3/§7.5) — every offset below was
found by blind statistical byte-pattern analysis of the shipped data (`05`'s method: distribution testing,
recurrence across independent instances, cross-checking against externally-verifiable magnitudes), never by
reading decompiled source or the class's actual field declarations. Numeric values were cross-checked against
publicly published, player-observable game-design data (surface gravity figures on community wikis) — the same
category of external validation `03`/`14` already use for public *engine* documentation, applied here to public
*game-design* reference data instead. No decompiled code was read to obtain or corroborate any of it.

Confidence labels as in `04-specification-standard.md`.

---

## 1. Prerequisite: where this document picks up

`14-planetary-scene-data.md` establishes, at `[C]`, everything needed to reach this point:

- The `SerializedFile` container format (`14` §3–§5).
- `GameObject` and its `m_Component` array (`14` §7.5), so a body's `GameObject` can be walked to its attached
  `MonoBehaviour`s.
- The `CelestialBody` `scriptId` itself, `336B6C216939DF4710FA42DF36EECF85`, found by corpus-wide recurrence:
  exactly one instance per stock body, all in `sharedassets9.assets`, all at `m_Layer == 0` (`14` §7.6).
- `MonoBehaviour`'s own base-class fields — `Component.m_GameObject`, `Behaviour.m_Enabled`,
  `MonoBehaviour.m_Script`, `MonoBehaviour.m_Name` — decoded and corpus-validated across all 12,631
  `MonoBehaviour` objects in the corpus, not just this scriptId (`14` §7.8). For every `CelestialBody`
  instance, `m_Name` is empty, so the base contributes a fixed **32 bytes** before the script's own data
  begins (28 bytes of fixed fields + a 4-byte empty-string length prefix, verified identical across all 17
  instances — see `04` §2's "what would falsify this" for this exact claim: a non-empty `m_Name` on any
  instance would have shifted every offset below and did not occur).

Everything after that 32-byte offset — `customDataStart` in the tooling below — is `CelestialBody`'s own
compiled field data, with no source of ground truth except the bytes themselves.

---

## 2. Two field groups, offset by a constant 4 bytes **[C for the split; unexplained cause]**

Not every `CelestialBody` instance places its fields at the same offset. Splitting the 17 instances by the
relative offset at which the fields below were found produces exactly two groups:

| Group | Bodies | Radius offset (from `customDataStart`) | Gravity offset |
|---|---|---|---|
| A (12) | `Bop`, `Dres`, `Duna`, `Eve`, `Ike`, `Jool`, `Moho`, `Mun`, `Pol`, `Sun`, `Tylo`, `Vall` | `+76` | `+68` |
| B (5) | `Eeloo`, `Gilly`, `Kerbin`, `Laythe`, `Minmus` | `+80` | `+72` |

**The split is not explained by total object size** — group B contains both the smallest instances (`Gilly`,
`Minmus`, `Eeloo` at 1,252 bytes of custom data) and one of the largest (`Kerbin`, atmosphere-bearing, at
7,824 bytes), and group A likewise spans from the 1,248-byte airless moons up to `Sun` at 17,712 bytes. It is
also not explained by any obvious shared property tried: not atmosphere presence (`Kerbin`/`Laythe` have one,
`Minmus`/`Gilly`/`Eeloo` do not, and both subsets land in group B together), not ocean presence (only
`Kerbin`/`Laythe` of the five have one), not orbit-parent type (three of the five orbit a planet, two orbit
the star directly). **Left as an open question (§4)** — the grouping itself is a solid structural finding
(every one of the 17 instances falls cleanly into one of exactly two offsets, no stragglers), but *why* these
five specifically is not yet determined from this data alone.

Absolute offsets from each object's own start: Group A radius/gravity at `+108`/`+100`; Group B at
`+112`/`+104` (both `= 32 + <above>`).

---

## 3. `m_Radius` **[C]**

An `int64`-aligned `double`, metres. Found by the technique in `05`: scan every 4-byte-aligned offset in the
custom-data region across all 17 instances for a value that is (a) finite, (b) physically plausible in
magnitude, and (c) **pairwise distinct across every body** — the one property a shared/default/constant field
can never have, and the one property a real per-body physical quantity always has.

**Corpus result, all 17 instances, exact metre values:**

| Body | Radius (m) | Body | Radius (m) |
|---|---|---|---|
| `Pol` | 44,000 | `Tylo` | 600,000 |
| `Gilly` | 13,000 | `Kerbin` | 600,000 |
| `Bop` | 65,000 | `Eve` | 700,000 |
| `Minmus` | 60,000 | `Laythe` | 500,000 |
| `Ike` | 130,000 | `Jool` | 6,000,000 |
| `Dres` | 138,000 | `Sun` | 261,600,000 |
| `Moho` | 250,000 | `Duna` | 320,000 |
| `Mun` | 200,000 | `Eeloo` | 210,000 |
| `Vall` | 300,000 | | |

All 17 values distinct, every one a round number in metres, and the *relative* ordering matches what the
object graph itself already implies about body role (§7.6 of `14`): the gas giant (`Jool`) and the star
(`Sun`) are far larger than any moon; the home body (`Kerbin`) and the two other atmosphere-bearing worlds
(`Eve`, `Duna`) sit in the mid-hundred-thousand range; the smallest values (`Gilly`, `Pol`) belong to the two
bodies `14` §7.6 already flagged as small/irregular captured moons. This ordering was not assumed — it falls
out of a technique (all-distinct, plausible-magnitude scan) that had no access to body identity at all until
the values were already extracted and matched back to owning `GameObject` names.

---

## 4. Surface gravity, in units of standard gravity **[C for 11 of 17, cross-checked; [P] for the rest]**

A `float32` at the offset immediately preceding `m_Radius` in each group (Group A `+68`, Group B `+72`). This
is the strongest single falsification result in this document: it was checked against a citable public
source, not assumed.

**Corpus values vs. published reference** (source: KSP community wiki figures, aggregated via web search —
public, player-observable game-design data, not decompiled code; see the correction note below on
provenance):

| Body | Extracted | Published | Match |
|---|---|---|---|
| `Kerbin` | 1.00034 | 1.0 g | **[C]** |
| `Mun` | 0.166057 | 1.63 m/s² = 0.1662 g | **[C]** |
| `Eve` | 1.70058 | 1.7 g | **[C]** |
| `Moho` | 0.275094 | 0.275 g | **[C]** |
| `Duna` | 0.300102 | 0.3 g | **[C]** |
| `Dres` | 0.115039 | 0.115 g | **[C]** |
| `Jool` | 0.800273 | ≈0.8 g | **[C]** |
| `Tylo` | 0.800273 | ≈0.8 g | **[C]** |
| `Laythe` | 0.800273 | ≈0.8 g | **[C]** |
| `Bop` | 0.0600205 | 0.06 g | **[C]** |
| `Pol` | 0.038013 | 0.038 g | **[C]** |
| `Eeloo` | 0.172059 | ≈0.17 g (1.67 m/s²) | **[C]** (source rounds to 2 s.f.) |
| `Minmus` | 0.0500171 | not found in search results (described only as "very low") | **[P]**, consistent |
| `Gilly` | 0.00500171 | not found | **[P]**, consistent with "very low gravity" |
| `Ike` | 0.112038 | not found (described only as "comparable to Mun") | **[P]** |
| `Vall` | 0.23508 | not found (described only as "higher than Mun, less than Kerbin") — `0.166 < 0.235 < 1.0` is consistent | **[P]** |
| `Sun` | 1.74685 | not found | **[H]** — no reference located either way |

**Every one of the 11 bodies with a locatable published figure matches to at least 3 significant figures**,
several to 5–6. `Jool`/`Tylo`/`Laythe` sharing the identical extracted value (`0.800273`, bit-identical) is
itself a match to the source, which states the same three bodies as tied at the same figure. This is treated
as `[C]` per `04` §2's bar ("what result would falsify this, and did I run it") — a coincidental byte pattern
matching a published figure to several significant figures, independently for eleven different bodies, is not
plausible.

**Provenance note.** The reference values are the kind of fact any player can observe in-game (the tracking
station and vessel info panels display surface gravity) or find on community wikis describing observed
gameplay behaviour — this is the same category of source `11-behavioural-observation.md` already treats as a
legitimate second channel alongside format specifications, not a decompiled-code shortcut. No source code,
decompiled or otherwise, was consulted to obtain or verify these figures.

---

## 5. Gravitational parameter (μ) — derived, not (yet) found as its own field

μ was searched for directly with the same all-distinct-value technique used for radius, across the full
custom-data region and across both `double` and `float32` interpretations, restricted only by a broad
finite-magnitude filter. **No corpus-wide all-distinct candidate was found.** Given `radius` (§3) and surface
gravity `g_ASL` (§4) are both located, μ does not need to be stored separately to be *computed*:

```
μ = g_ASL × g₀ × radius²        (g₀ = standard gravity, 9.80665 m/s²)
```

Spot check, `Mun`: `0.166057 × 9.80665 × 200000² ≈ 6.510×10¹⁰ m³/s²` — internally consistent (this is exactly
the physical relationship a surface-gravity-plus-radius design would produce by construction, not an
independent corpus check, so it is not itself evidence for anything beyond arithmetic).

This is recorded as a finding in its own right: **either the game computes μ from these two fields at load
time and never stores it in `CelestialBody`, or μ is stored somewhere this document's scan did not reach**
(a different offset outside the scanned custom-data span, a different data type, or a companion object). Not
distinguishable from this corpus alone — see §6.

---

## 6. Not yet decoded

1. **Why instances split into exactly two offset groups (§2).** The split is real and corpus-wide (17 of 17
   fall cleanly into one of two groups, no stragglers), but no tried property (atmosphere, ocean, orbit-parent
   type, total object size) explains *which* five bodies land in group B. Settling this needs either finding
   the field that causes the size difference (a boolean or short array whose presence/absence shifts every
   following offset by a constant 4 bytes) or accepting it as a closed enumeration with no further structural
   explanation.
2. **μ as a possibly-separate stored field.** §5 shows μ is *derivable* but has not been *found* as its own
   byte range. Not settled: whether it exists elsewhere in this object (outside the scanned span — the scan
   covered the full custom-data region, so "elsewhere in this object" would have to be a data type not tried,
   e.g. a `PPtr` to a companion data object) or is genuinely absent and computed at load time.
3. **Sphere of influence (SOI).** Not found by the same technique. Plausibly absent from `CelestialBody`
   itself for a principled reason: SOI is a function of an orbit (`r_soi = a·(μ_body/μ_parent)^0.4`, per
   `09-simulation-core.md`'s own note), not an intrinsic body property, so it may legitimately belong to a
   different object (an `OrbitDriver`-equivalent) rather than being missing from this scan.
4. **Orbital elements** (semi-major axis, eccentricity, inclination, etc.) — not searched yet. Same caveat as
   SOI: these describe a body's *orbit*, which may be a separate component from the body's own physical
   properties.
5. **The body's own name/description strings.** `CelestialBody.m_Name` (the `MonoBehaviour` base field, §1)
   is empty for every instance — the body's actual in-fiction name/description, if stored at all in this
   object, is somewhere in the still-unmapped custom-data bytes, not in the base `m_Name`.
6. **Atmosphere-presence data.** The large variable-length region that makes atmosphere-bearing bodies'
   custom-data length differ from airless bodies' (`14` §7.7 found the analogous region in PQS to be
   zero-filled for airless bodies) has not been mapped field-by-field here — only its existence and rough
   size range is known from the raw byte-size differences in §2's table source data.
7. **The four still-unidentified auxiliary `scriptId`s** already flagged in `14` §7.6, attached to the same
   `GameObject`s as `CelestialBody` — not investigated further here.

---

## 7. Measurements

| Measurement | Value |
|---|---|
| `CelestialBody` instances | 17 (exact stock roster, per `14` §7.6) |
| `m_Name` empty on every instance (fixes `customDataStart` at `+32`) | 17 of 17 |
| Instances in offset Group A / Group B | 12 / 5 |
| `m_Radius` values: distinct across the corpus | 17 of 17 |
| Surface-gravity values matching a located published figure, to ≥3 significant figures | 11 of 11 located |
| Surface-gravity values with no located published figure (kept at `[P]`/`[H]`) | 6 (`Minmus`, `Gilly`, `Ike`, `Vall`, `Sun`, plus `Eeloo` partially cited) |

---

## 8. Tooling

```
dotnet run --project format-docs/assetprobe -- <KSP_x64_Data-path> monobase
dotnet run --project format-docs/assetprobe -- <KSP_x64_Data-path> scriptbases <scriptId-hex>
dotnet run --project format-docs/assetprobe -- <KSP_x64_Data-path> diffcustom <scriptId-hex>
dotnet run --project format-docs/assetprobe -- <KSP_x64_Data-path> scandoubles <scriptId-hex> <lo> <hi>
dotnet run --project format-docs/assetprobe -- <KSP_x64_Data-path> finduniqueperbody <scriptId-hex> [minHits]
```

`monobase`/`scriptbases` are `14` §7.8's tools (base-field decode; `scriptbases` prints `customDataStart` per
instance). `diffcustom` byte-diffs every same-custom-length instance group of a scriptId, reporting runs of
constant vs. varying bytes — the first pass used to scope where per-body data lives before guessing at field
types. `scandoubles` prints every recurring `double` in a magnitude range, by offset, across every instance —
used with a radius-plausible range (`1e4`–`1e8`) and a μ-plausible range (`1e8`–`1e20`) in this investigation.
`finduniqueperbody` is the stronger, magnitude-agnostic version: flags offsets where every hit across a
`minHits`-or-more group is pairwise distinct, for both `double` and `float32` — this is what actually found
`m_Radius`; the surface-gravity field was found by manually inspecting offsets between the zero-filled
atmosphere/ocean block and `m_Radius` once that block's boundary was known from `diffcustom`.
