# CelestialBody's Own Fields — Numeric Body Data

**Status:** draft 4 — draft 4 closes the last two open items from draft 3's §8. **Atmosphere data is decoded
and moved to its own document, `16-atmosphere-data.md`** (§8 item 6 now records why draft 3's diagnosis of that
region was wrong, which matters more than the values). **All three remaining auxiliary `scriptId`s are
resolved** (§8 item 7): one has literally zero serialized fields, one holds two per-body RGBA display colours
that match each body's known appearance, and one is a single root-system record, not a per-body component.
Draft 3's content is otherwise unchanged: `m_Radius` and surface gravity located on `CelestialBody` and corpus-validated by
byte-pattern statistics, cross-checked against a citable public reference for every body that has a published
value. **All six classical orbital elements are now located too — but on a separate component
(`241C2ADF73FBC321A567D170381CDE18`, §7), not on `CelestialBody` itself** — cross-checked against a public
reference table for all seven planets with published figures, matching exactly or within source-rounding on
every field. **The body's own internal name string is located** (§3), exactly matching `06-terminology.md`'s
data-literal table, and it turns out to be the cause of the §2 offset split. The gravitational parameter (μ)
and sphere of influence are not directly located but are both derivable from fields now in hand. Atmosphere
data is not yet located.
**Derived from:** the 17 `CelestialBody`-scriptId `MonoBehaviour` instances identified in
`14-planetary-scene-data.md` §7.6, plus the 16 instances of the orbit-holding scriptId
(`241C2ADF73FBC321A567D170381CDE18`, §7 — one per orbiting body, absent on the Sun) already flagged as an
unidentified auxiliary in that same section (`sharedassets9.assets`, reference install Steam build `03190`),
plus the 39-file `KSP_x64_Data` corpus that document's container-format claims already cover.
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

## 2. Two field groups, offset by a constant 4 bytes **[C]** — cause identified in §3

Not every `CelestialBody` instance places its fields at the same offset. Splitting the 17 instances by the
relative offset at which the fields below were found produces exactly two groups:

| Group | Bodies | Radius offset (from `customDataStart`) | Gravity offset |
|---|---|---|---|
| A (12) | `Bop`, `Dres`, `Duna`, `Eve`, `Ike`, `Jool`, `Moho`, `Mun`, `Pol`, `Sun`, `Tylo`, `Vall` | `+76` | `+68` |
| B (5) | `Eeloo`, `Gilly`, `Kerbin`, `Laythe`, `Minmus` | `+80` | `+72` |

Absolute offsets from each object's own start: Group A radius/gravity at `+108`/`+100`; Group B at
`+112`/`+104` (both `= 32 + <above>`). §3 explains the split completely — it is not atmosphere, ocean, or
orbit-parent type (all tried and ruled out before the real cause was found), and not a hidden flag.

---

## 3. The body's own internal name, and why the §2 split exists **[C]**

`customDataStart + 0` is an aligned string (`14` §2's encoding: 4-byte length prefix, ASCII payload, padded to
the next 4-byte boundary) holding the body's own internal name. Found by the same technique already used for
`Texture2D`/`GameObject` names elsewhere (new `scanstrings` mode: scan every 4-byte-aligned offset for a
length-prefixed run of printable ASCII).

**Corpus result, all 17 instances:**

| Body (owning `GameObject`) | Internal name (data literal) |
|---|---|
| `Bop` | `"Bop"` |
| `Dres` | `"Dres"` |
| `Duna` | `"Duna"` |
| `Eeloo`-owning object | `"Eeloo"` |
| `Eve` | `"Eve"` |
| `Gilly` | `"Gilly"` |
| `Ike` | `"Ike"` |
| `Jool` | `"Jool"` |
| `Kerbin` | `"Kerbin"` |
| `Laythe` | `"Laythe"` |
| `Minmus` | `"Minmus"` |
| `Moho` | `"Moho"` |
| `Mun` | `"Mun"` |
| `Pol` | `"Pol"` |
| `Sun` | `"Sun"` |
| `Tylo` | `"Tylo"` |
| `Vall` | `"Vall"` |

**Every value matches `06-terminology.md` §3's data-literal column exactly**, including `"Eeloo"` — note this
is the *five*-letter spelling, from the object whose owning `GameObject` for the root/`CelestialBody` node was
found spelled `"Eloo"` (four letters) in `14` §7.6. That earlier finding stands (it's a different string, on a
different object — the `GameObject`'s own name, not this internal field); the two are now known to disagree
with each other for this one body, which is itself a fact about the shipped data, not a contradiction between
this document and `14`.

**This is also the complete explanation for §2's offset split.** The aligned-string encoding rounds every
name up to a multiple of 4 bytes total (4-byte length prefix + payload, padded): a 3–4 character name (`Bop`
… `Vall`, group A) always rounds to exactly **8 bytes**; a 5–6 character name (`Eeloo`, `Gilly`, `Kerbin`,
`Laythe`, `Minmus`, group B) always rounds to exactly **12 bytes**. That 4-byte difference propagates forward
unchanged through every field that follows — which is exactly, and only, the two groups §2 found. No flag,
no boolean, no per-body branch in the data; ordinary variable-length-string arithmetic, once the field
causing it was actually found.

**Three `#autoLOC_*` localization keys follow the name**, at offsets that inherit the same 4-byte shift
(group A / group B):

| Field | Group A offset | Group B offset | Example (`Bop` / `Kerbin`) |
|---|---|---|---|
| Key 1 | `+8` | `+12` | `"#autoLOC_910023"` / `"#autoLOC_910048"` |
| Key 2 | `+28` | `+32` | `"#autoLOC_6004061"` / `"#autoLOC_6004069"` |
| Key 3 | `+48` | `+52` | `"#autoLOC_910001"` / `"#autoLOC_900101"` |

These are references into the localization dictionary format `01` §4.3–§4.5 already specifies — this document
does not resolve what each key's displayed text actually is (that's `01`'s dictionary lookup, not a new
format), only that `CelestialBody` stores three of them, plausibly a display name, a description, and a
discovery message, in that order — `[H]`, not confirmed by content (the keys were read, not the dictionary
entries they point to).

**Gravity (`14`-numbered §5 below) begins immediately after the third key**, with no further strings in
between — consistent with the name+3-keys block being a complete, self-contained header before the numeric
physical fields start.

---

## 4. `m_Radius` **[C]**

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

## 5. Surface gravity, in units of standard gravity **[C for 11 of 17, cross-checked; [P] for the rest]**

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

## 6. Gravitational parameter (μ) — derived, not (yet) found as its own field

μ was searched for directly with the same all-distinct-value technique used for radius, across the full
custom-data region and across both `double` and `float32` interpretations, restricted only by a broad
finite-magnitude filter. **No corpus-wide all-distinct candidate was found.** Given `radius` (§4) and surface
gravity `g_ASL` (§5) are both located, μ does not need to be stored separately to be *computed*:

```
μ = g_ASL × g₀ × radius²        (g₀ = standard gravity, 9.80665 m/s²)
```

Spot check, `Mun`: `0.166057 × 9.80665 × 200000² ≈ 6.510×10¹⁰ m³/s²` — internally consistent (this is exactly
the physical relationship a surface-gravity-plus-radius design would produce by construction, not an
independent corpus check, so it is not itself evidence for anything beyond arithmetic).

This is recorded as a finding in its own right: **either the game computes μ from these two fields at load
time and never stores it in `CelestialBody`, or μ is stored somewhere this document's scan did not reach**
(a different offset outside the scanned custom-data span, a different data type, or a companion object). Not
distinguishable from this corpus alone — see §8.

---

## 7. Orbital elements — a separate component, not `CelestialBody` **[C]**

§6 left this open: orbital elements might live on `CelestialBody` itself or on a separate orbit-driver-style
object. **They are on a separate object.** One of the auxiliary scriptIds already flagged in `14` §7.6 as
attached to the same `GameObject` as `CelestialBody` — `241C2ADF73FBC321A567D170381CDE18`, 872 bytes, present
on every body **except the Sun** (the Sun has no orbit to describe, which is itself corroborating: an
orbit-holding object should be absent from exactly the one body that has no orbit, and it is) — carries all
six classical orbital elements, found by the same all-distinct-value technique that found `m_Radius`, applied
across the whole 840-byte custom-data region instead of just its first 100 bytes.

**Layout, six contiguous 8-byte `double` fields starting at `customDataStart + 60`:**

```
+60   double  inclination           (degrees)
+68   double  eccentricity          (unitless)
+76   double  semi-major axis       (metres)
+84   double  longitude of ascending node   (degrees)
+92   double  argument of periapsis (degrees)
+100  double  mean anomaly          (radians — 0.0 for every stock body)
```

**Cross-checked against a public reference table** (KSP community wiki figures for the seven planets,
aggregated via web search — same provenance category as §5's surface-gravity check, player-observable
game-design data, no decompiled code consulted):

| Body | Inclination (°) | Eccentricity | Semi-major axis (m) | LAN (°) | Arg. of periapsis (°) |
|---|---|---|---|---|---|
| `Moho` | 7 ✓ | 0.2 ✓ | 5,263,138,304 (5.26314×10⁹) ✓ | 70 ✓ | 15 ✓ |
| `Eve` | 2.1 ✓ | 0.01 ✓ | 9,832,684,544 (9.83268×10⁹) ✓ | 15 ✓ | 0 ✓ |
| `Kerbin` | 0 (below detection floor, see note) | 0 (ditto) | 13,599,840,256 (1.35998×10¹⁰) ✓ | 0 (ditto) | 0 ✓ |
| `Duna` | 0.06 ✓ | 0.05 ≈ (extracted 0.051) | 20,726,155,264 (2.07262×10¹⁰) ✓ | 135.5 ✓ | 0 ✓ |
| `Dres` | 5 ✓ | 0.14 ≈ (extracted 0.145) | 40,839,348,203 (4.08393×10¹⁰) ✓ | 280 ✓ | 90 ✓ |
| `Jool` | 1.304 ✓ | 0.05 ✓ | 68,773,560,320 (6.87736×10¹⁰) ✓ | 52 ✓ | 0 ✓ |
| `Eeloo` | 6.15 ✓ | 0.26 ✓ | 90,118,820,000 (9.01188×10¹⁰) ✓ | 50 ✓ | 260 ✓ |

**All seven semi-major-axis values match to the full precision quoted by the source — not approximately, to
the exact metre.** Inclination, LAN, and argument of periapsis match exactly wherever the source gives a
nonzero value; eccentricity matches exactly for five of seven, with `Duna`/`Dres` differing at the second
decimal place (extracted `0.051`/`0.145` vs. published `0.05`/`0.14` — consistent with the source rounding to
two significant figures, not a decode error, since every other field for those same two bodies matches
exactly). This is `[C]` per `04` §2's bar: seven independent bodies, five fields each, correct to the exact
value the source publishes wherever it publishes one — not a plausible-guess match.

**`Kerbin` is real signal, not a gap.** The published table gives `Kerbin` as `0` for inclination,
eccentricity, and LAN. `0.0` is a valid double, but it was excluded from the *initial* all-distinct scan
because that scan's plausibility filter requires a nonzero magnitude (the same property that makes a value
useful for finding a field by distinctness also excludes the one value most likely to repeat harmlessly
across bodies). Re-querying those exact offsets without the magnitude floor confirms `Kerbin = 0` at all
three — exactly matching the reference, not merely consistent with it.

**Mean anomaly is `0.0` for every single body, including the moons the reference table doesn't cover.**
Read at `customDataStart + 100`, immediately after argument of periapsis, with no exceptions across all 16
orbiting bodies. This is recorded as a `[C]` structural fact (it is exactly what the bytes say, unanimously)
and a `[P]` interpretation (the stock system defines every body's compiled orbit starting at mean anomaly
zero, with actual gameplay position presumably computed from universal time at load rather than a
per-body phase offset) — the interpretation is not independently confirmed, only the byte value is.

**Reference-body identity is not needed from this scriptId.** Which body a given orbit is *around* is already
established structurally, independent of this component: the scene hierarchy's own parent/child chain
(`<Body>System` → `PSystemBody` → the body's `GameObject`, `14` §7.9) gives that for free — and `14` §7.9's
`PSystemBody` component was itself checked for orbital elements first (same technique) and ruled out: its own
fields are a small header plus one `PPtr` per direct child body (sizes are exactly `72 + 12×N` for `N` direct
children), not orbit data.

**One coincidental reuse, noted and excluded.** This exact `scriptId` also occurs once outside the celestial
body hierarchy, on an unrelated `GameObject` named `"flag"` (likely a flagpole/decal prop) — the same pattern
already seen for other scriptIds reused for unrelated purposes elsewhere in the game (`14` §7.10's
`AE0E077A...` case). It was excluded from the table above by cross-referencing owning `GameObject` names, not
counted as an eighteenth body.

---

## 8. Not yet decoded

1. ~~Why instances split into exactly two offset groups.~~ **Closed (§3).** Caused by the body's own internal
   name string's length (3–4 vs. 5–6 characters), nothing else.
2. **μ as a possibly-separate stored field.** §6 shows μ is *derivable* but has not been *found* as its own
   byte range. Not settled: whether it exists elsewhere in this object (outside the scanned span — the scan
   covered the full custom-data region, so "elsewhere in this object" would have to be a data type not tried,
   e.g. a `PPtr` to a companion data object) or is genuinely absent and computed at load time.
3. **Sphere of influence (SOI).** Not found on `CelestialBody`, and not found on the orbit component (§7)
   either — the orbit component's fields are fully accounted for (six classical elements, exactly 48 bytes,
   nothing else all-distinct in the remaining ~700 bytes of that object). Still plausibly derivable rather
   than stored: `r_soi = a·(μ_body/μ_parent)^0.4` (`09-simulation-core.md`), and both `a` (§7) and μ (§6,
   derived) are now known for every body, so this is arithmetic away, not a byte search away.
4. ~~Orbital elements~~ **Closed (§7).** All six classical elements found, cross-checked against a public
   reference, `[C]`.
5. ~~The body's own name/description strings.~~ **Closed for the internal identifier (§3)** — the `#autoLOC_*`
   keys' own *content* (what text they resolve to) is `01`'s dictionary format, not re-specified here.
6. ~~**Atmosphere-presence data — not mapped, but a concrete lead exists `[H]`.**~~ **Closed — see the
   dedicated `16-atmosphere-data.md`.** The lead below was correct (`216.65` is real, and is the ISA
   stratosphere temperature) but **the diagnosis of why the region looked noisy was wrong**, and the way it
   was wrong is the useful part. The text below blames `float32` reads overlapping adjacent `double` fields.
   In fact the region contains almost no `double`s: it is a Unity `AnimationCurve`, a densely packed array of
   **28-byte** `Keyframe` records of seven `float32`s each. Since `28 mod 8 = 4`, every `double` read across it
   straddles two unrelated fields, and the all-distinct filter then *promotes* the resulting garbage, because
   garbage reads are distinct almost by construction. The recommendation below — "identify field boundaries via
   `diffcustom` first" — would also have failed, since no two bodies' `CelestialBody` objects share a size.
   What worked was duller than any of it: dump the range printing `i32`, `f32` and `f64` side by side and read
   down the columns, at which point the repeated `0.333333343` (Unity's default keyframe weight, twice per
   record) makes the 28-byte stride visible by eye. **The generalisable correction: a distribution-based scan
   locates fields in a *sparse* region and has no signal at all in a dense packed array — and its output in
   that case looks like success rather than failure.** `16` §1 records this at length. Decoded there: sea-level
   pressure, mean molar mass, adiabatic index, the full temperature-against-altitude curve and the atmosphere
   depth, for all five atmosphere-bearing bodies, with sea-level pressure matching a published figure exactly
   for 4 of 4 bodies where one could be located, and the home body's temperature constants reproducing the
   real-world ISA profile exactly. Superseded reasoning retained below per `04` §5:

   A low-threshold all-distinct
   scan restricted to the five atmosphere-bearing bodies (`Kerbin`, `Eve`, `Duna`, `Jool`, `Laythe`) finds
   several `float32` fields in the 480–600 byte range with values that look exactly like temperature-altitude
   curve keyframes: `Kerbin = 216.65` at one offset is the ISA stratosphere temperature in kelvin
   (`-56.5°C`, the real-world standard-atmosphere figure KSP's own atmosphere model is publicly known to be
   loosely based on), alongside neighbouring fields with monotonically increasing per-body values consistent
   with altitude breakpoints. **Not confirmed as a field-by-field decode** — this is a promising, concretely
   evidenced lead for the next pass, not a result. The region contains many more all-distinct candidates than
   plausible independent fields, meaning most are artefacts of `float32` reads overlapping adjacent `double`
   fields (the same overlap pattern `14` §7.3 already documents for radius) rather than real distinct data;
   separating true fields from overlap artefacts here needs the same discipline §3–§7 already applied
   (identify field boundaries via `diffcustom` first, then test one field at a time), not a repeat of this
   broad, unfiltered scan.
7. ~~**Three of the four auxiliary `scriptId`s remain unidentified**~~ — **all three now resolved, and the
   earlier `[H]` guess was right in substance: none holds numeric physical parameters, which is exactly why the
   all-distinct scan found nothing.** The reason that scan could not have succeeded is worth stating: it looks
   for per-body *numbers*, and two of these three hold colours, no numbers, and no data at all respectively.

   **`BB114116EAB3B8AAF482FB28DDEB507A` — settled completely, and trivially. [C]** 17 instances, one per body
   including `Sun`, every one **exactly 32 bytes**, which is `14` §7.8's fixed base (28 bytes) plus a 4-byte
   empty-`m_Name` prefix. **`customDataLen` is 0 on all 17.** The component has no serialized fields
   whatsoever. There was never anything to decode, and no scan could have reported that fact — only measuring
   the size against the known base could. Falsification test: a single instance with a non-zero custom length
   would refute it; 17 of 17 are zero.

   **`0DF50409CE725167D38500519256ABD7` — two per-body RGBA colours. [C] for the structure and for "these are
   the body's display colours"; [H] for which display surface.** 116 bytes of own data, 17 instances — the 16
   orbiting bodies (absent on `Sun`, like the orbit component §7) plus one coincidental reuse on an unrelated
   `GameObject` named `"flag"`, the same pattern §7 already documented. `diffcustom` shows the object is
   constant except for two 15-byte runs at `+48` and `+64`, which read as two `float32[4]` groups, every
   component within `[0,1]`:

   | Body | Colour A (RGB) | Colour B (RGB) |
   |---|---|---|
   | `Kerbin` | 0.2706, 0.3961, 0.3804 | 0.5412, 0.7922, 0.7608 |
   | `Duna` | 0.3176, 0.1216, 0.0784 | 0.6392, 0.2471, 0.1569 |
   | `Jool` | 0.1647, 0.2588, 0.0353 | 0.3294, 0.5216, 0.0745 |
   | `Eve` | 0.2118, 0.0627, 0.4471 | 0.4235, 0.1255, 0.8941 |
   | `Mun` | 0.3059, 0.3137, 0.3529 | 0.6118, 0.6275, 0.7059 |

   **This is the strongest falsification test available for a colour field and it passes on every body tried:**
   the rust world reads red-dominant, the gas giant green-dominant, the veiled world purple-dominant, the home
   body's major moon neutral grey, and the home body green-blue — each matching that body's publicly known,
   player-observable appearance, with no input from body identity during extraction. Colour B is a
   consistently brighter variant of colour A. The alpha component is `0.501961` on every body, and **every
   component of every colour is an exact multiple of 1/255** (e.g. `0.270588 = 69/255`, `0.501961 = 128/255`),
   showing they were authored as 8-bit values and widened. `[H]` on which surface consumes them — orbit line,
   map-view marker and navball are all plausible and the data does not distinguish them. The remaining fields
   are `float32 0.03` and `float32 25` at `+80`/`+84`, then five small `int32`s (`1, 0, 1, 0, 3, 1`),
   undecoded.

   **`B8ED259BACFB1C3B4095E31625DAC4AA` — one instance only, fully consumed. [C] for the layout.** It is not
   per-body at all: there is exactly **one** instance in the corpus, on the single root system `GameObject`
   (`14` §7.6 described it as sitting on "the `<Body>System` parent", which is accurate but reads as though
   there were one per body). 44 bytes of own data, consumed exactly:

   ```
   +0    int32    2
   +4    double   1.0
   +12   double   1.0
   +20   string   "Unnamed"        -- aligned (14 SS2)
   +32   PPtr     -> the root PSystemBody component (3BB0062B4B0A928FBAC41A5326A4DDF5)
         = 44 bytes, exact
   ```

   A root record naming the top of the body tree, holding a placeholder name and two unit scale factors. `[H]`
   for the two `1.0`s' meaning — two constants on a single instance offer nothing to reason from.

---

## 9. Measurements

| Measurement | Value |
|---|---|
| `CelestialBody` instances | 17 (exact stock roster, per `14` §7.6) |
| `m_Name` empty on every instance (fixes `customDataStart` at `+32`) | 17 of 17 |
| Instances in offset Group A / Group B | 12 / 5 |
| Internal name strings matching `06-terminology.md` §3's data literals exactly | 17 of 17 |
| `m_Radius` values: distinct across the corpus | 17 of 17 |
| Surface-gravity values matching a located published figure, to ≥3 significant figures | 11 of 11 located |
| Surface-gravity values with no located published figure (kept at `[P]`/`[H]`) | 6 (`Minmus`, `Gilly`, `Ike`, `Vall`, `Sun`, plus `Eeloo` partially cited) |
| Orbit-component (`241C2ADF...`) instances found, of 16 orbiting bodies (`Sun` excluded correctly) | 16 of 16 |
| Orbital-element values matching a published reference exactly, of those the reference states | 33 of 35 (inc/LAN/lpe/sma: 26 of 26; ecc: 5 of 7 exact, 2 of 7 within 2 s.f. rounding) |
| Mean anomaly value across all 16 orbiting bodies | `0.0`, unanimous |
| Auxiliary `BB114116...`: instances, and `customDataLen` on each | 17, and **0 bytes on 17 of 17** |
| Auxiliary `0DF50409...`: instances (16 bodies + 1 unrelated reuse) | 17 |
| `0DF50409...`: colour components that are exact multiples of 1/255 | all sampled, 5 bodies × 8 components |
| `0DF50409...`: bodies whose extracted colour matches their known appearance | 5 of 5 checked |
| Auxiliary `B8ED259B...`: instances corpus-wide | **1** (not one per body), 44 bytes consumed exactly |
| Atmosphere block (`16-atmosphere-data.md`): bodies carrying one | 5 of 17 |

---

## 10. Tooling

```
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> monobase
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> scriptbases <scriptId-hex>
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> diffcustom <scriptId-hex>
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> scandoubles <scriptId-hex> <lo> <hi>
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> finduniqueperbody <scriptId-hex> [minHits]
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> scanstrings <scriptId-hex> [minLen] [maxLen]
```

`monobase`/`scriptbases` are `14` §7.8's tools (base-field decode; `scriptbases` prints `customDataStart` per
instance). `diffcustom` byte-diffs every same-custom-length instance group of a scriptId, reporting runs of
constant vs. varying bytes — the first pass used to scope where per-body data lives before guessing at field
types; with a scriptId that is the *same* size for every instance (like `241C2ADF...`), it diffs all instances
in one group and maps the whole object in one pass. `scandoubles` prints every recurring `double` in a
magnitude range, by offset, across every instance — used with a radius-plausible range (`1e4`–`1e8`), a
μ-plausible range (`1e8`–`1e20`), and (§7) an inclusive-of-zero angle range (`-1`–`400`) to catch orbital
elements that are legitimately zero for some bodies, which an all-distinct/nonzero filter would otherwise
hide. `finduniqueperbody` is the stronger, magnitude-agnostic version: flags offsets where every hit across a
`minHits`-or-more group is pairwise distinct, for both `double` and `float32` — this is what actually found
`m_Radius` and the orbit component's semi-major axis; the surface-gravity and remaining orbital-element
fields were found by lowering `minHits` and manually inspecting neighbouring offsets once a first field
anchored the region. `scanstrings` (§3) is the same recurring-value-by-offset technique applied to aligned
strings instead of numbers: flags every offset where a plausible length-prefixed printable-ASCII run occurs,
across every instance of a scriptId.

---

## 11. The stored rotation period **[C for the field's position and for 13 of 17 values; [P] for its meaning; [H] for the four placeholder bodies]**

*Plan 347.* Plan 341 scanned the body objects for a rotation period and found none: it looked for a double near the home day and for integer-valued doubles in the first 400 bytes, and the field is 600 to 2,400 bytes in. It is there, in all 17 objects.

### 11.1 Where it is **[C]**

Every `CelestialBody` object carries a double `100000` at `+364` (group A, §2) or `+368` (group B), i.e. 288 bytes after the radius (§4); it is the anchor. The rotation period is a **double (seconds) at the first 4-aligned offset after anchor+300 whose preceding int32 is 1 and whose value is in 50 .. 1e8** (`data/Scene/BodyRotationReader.cs`, `assetprobe procmods cbdoubles`). In the 11 objects of 1,248 or 1,252 bytes it is at radius+912 (`+988` group A, `+992` group B); in the six larger objects (curve arrays shift it) it is at a body-specific place: the object-relative offsets are 1,688 (id 3), 1,604 (id 8), 1,632 (id 11), 2,392 (id 5), 1,776 (id 12) and 1,408 (id 1). A second double 28 bytes later holds 230 or 90 where checked (not a period; not used).

| id | stored (s) | id | stored (s) | id | stored (s) |
|---|---|---|---|---|---|
| 1 (star) | 432,000 | 7 | 40,400 | 13 | 100 |
| 2 | 1,210,000 | 8 | 65,517.859375 | 14 | 100 |
| 3 | 80,500 | 9 | 100 | 15 | 12,950 |
| 4 | 28,255 | 10 | 34,800 | 16 | 14,800 |
| 5 (home) | 21,600 | 11 | 36,000 | 17 | 19,460 |
| 6 | 100 | 12 | 21,600 | | |

(`Install_StoredRotationPeriods_AllSeventeenBodies`: 17 of 17 found, 13 plausible periods, 4 of 17 equal to 100.)

### 11.2 What is established and what is not

- `[C]` position and width. `[P]` meaning: a double of seconds at that position, with 13 of 17 values in 12,950 .. 1,210,000 and round or float-widened (65,517.859375 is a float widened), and the home body's value, **21,600**, equal to the six-hour day the project already used for it (plan 341: "the interactive scene's own 6 h"). That is one independent value of 17; the rest are not checked against any second source.
- `[H]` **four bodies (ids 6, 9, 13, 14) store 100.** It is not a period (a 60 km body turning in 100 s would move its equator at 3.8 km/s). They are the only 4 of 17 with that value, no other 4-byte word of the object separates them (*correction, plan 666:* true, but a word at rotation+100 marks them **and three more**, see §11.2a; the comparison asked the wrong question) from the four bodies of that group that store a real period (a word-by-word comparison of the 8 group-A objects ids 2, 6, 9, 10, 13, 14, 15, 16 finds only this double). The data does not say what replaces it, or that they are locked to their orbits. `StockBodyConfigGenerator.ResolveRotationPeriod` turns each into the period of the body's own orbit about its parent (a synchronous rotation); that choice is `[H]`.
- `[P]`/suspect: **id 12 stores 21,600, identical to the home body's.** Both ocean-and-atmosphere bodies share one object shape, so a copied default is likely; the project uses the stored value (the data is the only source) and the `RotationPeriods` table overrides it when a measurement exists.
- Not read: the star's value is kept in the table above but the generator writes no rotation for a body without an orbit.

### 11.2a A per-body flag 100 bytes after the rotation period **[C for position and values; [H] for meaning]**

*Plan 666.* The word-by-word comparison in §11.2 ran over the 8 group-A objects only, and asked what separates the four `100` bodies from the other four. A whole-corpus pass answers a different question and finds a field it missed: every 4-aligned word of all **17 of 17** objects, keyed both by offset from the object start and by offset from the rotation double (`assetprobe procmods cbspin full`), filtered to positions present in all 17 that vary and hold only 0/1-sized values.

- At **rotation+100** every object holds an int32 that is `0` or `1` (a serialized bool padded to 4). It is `1` in **7 of 17**: ids 6, 9, 12, 13, 14, 15, 16. It sits at the same offset from the rotation double in the 11 small objects and in all six larger ones, so it belongs to the same block as the period. `[C]` (exhaustive over 17 objects).
- The seven contain all four `100` bodies (6, 9, 13, 14) and three that store a real-looking period: id 12 (21,600, the value §11.2 already called a suspect copy), id 15 (12,950) and id 16 (14,800). None of the ten unflagged bodies stores `100`. So `100` implies the flag, but the flag does not imply `100`. That is why the group-A comparison found no separating word: two of its four "real period" bodies (15, 16) carry the flag too.
- Other words beside the period, for completeness: rotation−4 is `1` in 17 of 17 (the §11.1 locator; constant, so it carries no information here); rotation+24 is `1` in id 5 (home) only; rotation+104 is `1` in 17 of 17; rotation+108 is `1` in two objects only, id 7 and one of the four `100` bodies (no hypothesis); rotation+28 is a double (25, 90, 180, 230, 5 or 0; not used).
- `[H]` **meaning: "this body turns once per orbit; the stored period is ignored."** It is the only reading found under which all seven make sense: a placeholder `100` is harmless if never read, and the three flagged bodies with plausible-looking values would then also show a day equal to their orbit. Ids 15 and 16 are the test that can falsify it: under the hypothesis the shipped game shows them a day equal to their orbital period, not 12,950 s and 14,800 s. A shipped-game reading is queued (`observations/QUEUE.md`, Q-15-11). Until it is run, this is `[H]`, and so is §11.2's choice for the four `100` bodies; the generator should key that choice on the flag, not on the value `100`, once the reading confirms it.

| id | stored (s) | flag | id | stored (s) | flag | id | stored (s) | flag |
|---|---|---|---|---|---|---|---|---|
| 1 | 432,000 | 0 | 7 | 40,400 | 0 | 13 | 100 | 1 |
| 2 | 1,210,000 | 0 | 8 | 65,517.86 | 0 | 14 | 100 | 1 |
| 3 | 80,500 | 0 | 9 | 100 | 1 | 15 | 12,950 | 1 |
| 4 | 28,255 | 0 | 10 | 34,800 | 0 | 16 | 14,800 | 1 |
| 5 | 21,600 | 0 | 11 | 36,000 | 0 | 17 | 19,460 | 0 |
| 6 | 100 | 1 | 12 | 21,600 | 1 | | | |

#### 11.2b Check against the public body pages **[P]**

*Plan 666, 2026-10-26.* The owner chose the community wiki's per-body info boxes, which record the shipped game's own info screens, over a reading in the game. That is a second source but not a measurement in the shipped game, so what follows is `[P]`, not `[C]`. Sidereal rotation and orbital period for **17 of 17** bodies (the star has no orbit):

| id | flag | stored (s) | rotation (s) | orbit (s) | rotation equals |
|---|---|---|---|---|---|
| 12 | 1 | 21,600 | 52,980.879 | 52,981 | orbit |
| 15 | 1 | 12,950 | 544,507.43 | 544,507 | orbit |
| 16 | 1 | 14,800 | 901,902.62 | 901,903 | orbit |
| 6, 9, 13, 14 | 1 | 100 | 138,984.38 / 65,517.862 / 105,962.09 / 211,926.36 | the same four, each its own | orbit (4 of 4) |
| 1, 2, 3, 4, 7, 8, 10, 11, 17 | 0 | (§11.1) | equal to the stored value | – | stored (9 of 9) |
| 5 | 0 | 21,600 | 21,549.425 | 9,203,545 | see below |

- **Flag set → rotation equals orbit, 7 of 7**, including the three falsifying cases (ids 12, 15, 16), whose stored values are ignored. **Flag clear → rotation from the stored value, 10 of 10.** No exception in 17. The meaning in §11.2a moves from `[H]` to `[P]`. It becomes `[C]` with a reading in the shipped game of id 15 or 16 (Q-15-11 stays open for that).
- **The home body's stored value is a solar day, not a sidereal one.** 1/21,600 + 1/9,203,545 = 1/21,549.425, which matches the page to the last digit shown. It is the only body where stored ≠ shown among the unflagged ones, and the only body with the bool at rotation+24 set (§11.2a). `[H]`: that bool means "the stored period is the solar day; the sidereal period is derived using the body's orbit." One body cannot falsify that. The other 9 unflagged orbiting bodies show their stored value as sidereal, which is consistent with it.
- Not from the flag: id 8's stored 65,517.859375 equals the orbit of one of its moons (65,518 s). That is synchronous rotation the other way round, written into the value, with the flag clear.
- Correction to §11.2: the generator's synchronous choice for the four `100` bodies is right in result (rotation = orbit), but it is right for the wrong reason. Ids 12, 15 and 16 get their stored values from it, and those are wrong by the factors 2.5, 42 and 61.
- **Fixed in plan 667.** `BodyRotationReader.ReadRotations` returns the stored period with both flags; `StockBodyConfigGenerator.ResolveRotationPeriod` writes the period of the body's orbit about its parent for every flagged body (ids 6, 9, 12, 13, 14, 15, 16), `1/(1/stored + 1/orbit)` for the body with the +24 bool (home: 21,549.425 s, test tolerance 1e-3), and the stored value otherwise. A `RotationPeriods` row still wins (the table is now empty). The 100 s value is still treated as a synchronous placeholder when a catalogue lacks the flag. Tests: `Install_RotationFlags_SevenSynchronousBodies_HomeBodyStoresASolarDay`, `Install_GeneratedBodyConfig_GivesEveryOrbitingBodyAPeriod`.

### 11.3 Tooling

```
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data>/sharedassets9.assets procmods cbspin [full]
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data>/sharedassets9.assets procmods cbdoubles <lo> <hi> [all]
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data>/sharedassets9.assets procmods goscripts <body GameObject name> 336B6C216939DF4710FA42DF36EECF85
```
