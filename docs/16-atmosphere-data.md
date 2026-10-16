# Atmosphere Data — `CelestialBody`'s Atmospheric Fields

**Status:** draft 4 (2026-10-13) adds §9, the *visual* atmosphere parameters per body (the scaled-space
atmosphere shell, its one shared material, and a per-body colour on `CelestialBody`); §1–§8 are unchanged.
Draft 3 (2026-10-10) — **a stored pressure-against-altitude curve exists** (§5.5): each body's block
holds eight `AnimationCurve`s, not two, and the eighth is a pressure profile; draft 2's §6 Q4 ("nothing past
curve 2 has been examined") is answered, §3.2's altitude-compression figure is corrected, and §6 Q6 is
narrowed. Everything below this paragraph is draft 2's text, corrected in place where §5.5 overturns it.
Draft 2 — closes `15-celestial-body-data.md` §8 item 6, which recorded a concrete but unconfirmed
lead in a region "full of overlap artefacts that were never carefully separated into real fields". The region
is now fully explained: three `double` physical constants followed by a Unity `AnimationCurve` whose
`Keyframe` records are **28 bytes** long. That stride is the entire reason the earlier scans produced noise —
every 8-byte-aligned `double` read and most `float32` reads across a 28-byte-strided array land inside a field
boundary. Sea-level pressure, mean molar mass, adiabatic index, the full temperature-against-altitude curve,
and the atmosphere's outer altitude are decoded for all five atmosphere-bearing bodies and cross-checked
against two independent external references: published, player-observable game figures, and the real-world
International Standard Atmosphere. **New in draft 2:** the second `AnimationCurve` (§5) is now dumped in full,
not just its first two keyframes, for all five bodies — its structure is `[C]`, and the corpus evidence now
positively **refutes** the "pressure curve" reading of §6 Q4 for *this specific curve* (time axis is a fixed
0–90 range independent of each body's own `atmosphereDepth`; the value axis has no clean relationship to
sea-level pressure) while **supporting** a temperature-bias-by-some-0–90°-independent-variable reading, one of
the candidates §5 originally listed without being able to choose between them. The meaning is still not
settled to observational certainty — see §6 Q1's update. **Also newly found while running the corpus-wide
scan, and recorded as a correction to §2's framing:** the block is not, in fact, absent from the 12 bodies
without a real atmosphere — it is present at the identical offset in all 17 instances, just populated with
Unity's own empty/uninitialized defaults on 11 of them, and **`Sun` is the twelfth exception**: its own
`AnimationCurve` (curve 1, "temperature") is genuinely populated (§2.1). **Still not closed:** the fields
preceding sea-level pressure, and — now — what `Sun` carrying a populated temperature curve implies for the
"five atmosphere-bearing bodies" framing used throughout this document's `Derived from` line and elsewhere.
**Derived from:** the 17 `CelestialBody`-scriptId `MonoBehaviour` instances identified in
`14-planetary-scene-data.md` §7.6 (`scriptId 336B6C216939DF4710FA42DF36EECF85`, all in `sharedassets9.assets`,
reference install Steam build `03190`), and specifically the five carrying atmosphere data — `Kerbin`,
`Eve`, `Duna`, `Laythe`, `Jool` — plus the 12 that do not, as the negative control. Offsets are relative to
`customDataStart` as defined in `15` §1 and split into the two name-length groups `15` §3 established.
**Deliberately not consulted:** the game's own loader, physics, or atmosphere implementation. `CelestialBody`
is a game-authored class with no public schema; every offset below was found by walking the bytes forward from
the anchors `15` §4/§5 had already located, and every value was cross-checked against externally published
figures rather than against any implementation. The one layout used here that is *not* derived from this
corpus is Unity's own public `Keyframe`/`AnimationCurve` serialization shape — engine-owned, documented in
Unity's public scripting API, the same provenance category `14` §7.3/§7.5/§7.9 already use for `Texture2D`,
`GameObject` and `Transform` — and even that is not taken on trust: §3.2 validates it against this corpus by
exact byte consumption before it is relied on. No decompiled code was read to obtain or corroborate anything
here.

Confidence labels as in `04-specification-standard.md`.

---

## 1. Why the earlier attempt produced noise

`15` §8 item 6 is worth quoting because the diagnosis in it was half right and the half that was wrong is
instructive:

> The region contains many more all-distinct candidates than plausible independent fields, meaning most are
> artefacts of `float32` reads overlapping adjacent `double` fields.

The observation — too many candidates — was correct. The explanation was not. The overlaps are not `float32`
reads straddling `double`s; **the region contains almost no `double`s at all.** It is a densely packed array of
seven-`float32` records, 28 bytes each, and the scanning strategy that had worked for radius, gravity and the
orbital elements (`15` §4, §5, §7) is structurally unable to read it:

- `scandoubles` and `finduniqueperbody` step in 4-byte increments and interpret 8 bytes as a `double`. Against
  a 28-byte stride, `28 mod 8 = 4`, so consecutive records alternate phase and *every* `double` read spans two
  unrelated `float32` fields. None of the values mean anything.
- The all-distinct filter then makes it worse rather than better. Garbage reads are all distinct almost by
  construction, so the filter that reliably isolated a real per-body field in a sparse region promotes noise to
  the top of the report in a dense one.
- `216.65` surfaced anyway because it is a genuine `float32` field that happens to sit at a 4-byte-aligned
  offset — but with no way to tell it apart from its neighbours, it read as one lucky-looking value among many.

**The generalisable lesson, and it is the reason this section exists rather than a bare table:** a
distribution-based scan finds fields in a *sparse* region, where real values are rare and surrounded by zeros
or structure. In a *dense* region — a packed array of records — it has no signal to work with, and its output
looks like success. The instrument that worked here is the dullest available one: dump every offset in the
range as `i32`, `f32` and `f64` **in parallel**, print them next to each other, and read down the columns
(`objfloats`, §6). A repeating value in the `f32` column (`0.333333343`, twice per record) made the stride
visible in a single screen. No statistics were needed at all.

---

## 2. Where the atmosphere block sits **[C]**

`15` §3 established that every `CelestialBody` field offset is shifted by 4 bytes between two groups, caused
entirely by the length of the body's own name string (3–4 characters → Group A, 5–6 → Group B). That shift
propagates into this region unchanged, so every offset below is given for both groups.

Anchoring one field fixes the rest. **Sea-level pressure is the anchor**, because it is externally checkable
to the exact quoted digit for four of the five bodies (§4):

| | Group A (`Eve`, `Duna`, `Jool`) | Group B (`Kerbin`, `Laythe`) |
|---|---|---|
| Sea-level pressure (`double`) | `+396` | `+400` |

Writing `P` for that offset, the whole block is:

```
P+0    double   sealevelPressure       -- kilopascals
P+8    double   meanMolarMass          -- kilograms per mole
P+16   double   adiabaticIndex         -- ratio of specific heats, dimensionless
P+24   int32    0
P+28   int32    0
P+32   int32    0
P+36   int32    0
P+40   int32    1
P+44   int32    0
P+48   int32    keyframeCount N        -- start of an AnimationCurve (§3)
P+52   Keyframe[N]                     -- 28 bytes each (§3.1)
P+52+28N   int32   m_PreInfinity       -- 2 on all five bodies
P+56+28N   int32   m_PostInfinity      -- 2 on all five bodies
P+60+28N   int32   m_RotationOrder     -- 4 on all five bodies
P+64+28N   int32   0
P+68+28N   float32 atmosphereDepth     -- metres  [P]
P+72+28N   int32   keyframeCount of a second, unidentified AnimationCurve (§5)
```

The three `double`s sit at 4-byte-aligned but not 8-byte-aligned offsets, the same packing `15` §7 recorded for
the orbital elements and `14` §7.14.4 for `_CoastlineLOD`. A loader must not assume `double` alignment.

**The 12 smaller-object bodies behave as one on total object size** — `15` §2's table shows their
`CelestialBody` objects at 1,248–1,252 bytes of own data, against 2,036–17,712 bytes for the bodies whose
temperature curve carries real keyframes. **Correction, made while running the corpus-wide scan for §5:** the
next sentence in draft 1 said this size gap meant the atmosphere block was "far too small to [...] exist at
all" on the 12 smaller bodies. That is wrong, and the reasoning failure is worth recording because it is
exactly `05` §6's "a constant is not a mask" trap in a new shape: draft 1 inferred block *absence* from total
object size *difference* without ever reading the block itself on a smaller-object body to check. Doing so
(§2.1) shows the block is present, at the identical offset, in **all 17 of 17** instances — it is simply
populated with Unity's own default/uninitialized values on 11 of them, which take only a few dozen bytes to
encode (an empty `AnimationCurve` needs no keyframes at all), so the size gap has nothing to do with this
block's presence and is entirely explained by *other* fields elsewhere in the larger objects that this
document does not decode. §2.1 also found a twelfth instance, `Sun`, whose temperature curve is genuinely
populated despite its object being 1,248–17,712-sized like the "smaller" group by no consistent rule — see
§2.1 for the actual numbers, because the object-size heuristic this paragraph originally relied on turns out
not to predict atmosphere-bearing status at all once it is checked against the bytes.

### 2.1 The block always exists; only its *contents* distinguish real atmosphere data from defaults — and `Sun` is an exception the size heuristic missed **[C]**

Reading §2's layout at the same offsets on **every one of the 17** `CelestialBody` instances (not just the
five already known to have atmosphere), rather than assuming presence/absence from total object size, gives a
clean two-way split with one instance that does not fit either side cleanly:

| | `N` (curve 1 count, `P+48`) | `atmosphereDepth` (`P+68+28N`) | Curve 2 (§5) |
|---|---|---|---|
| 11 bodies (`Bop`, `Dres`, `Eeloo`-owning object [read as `"Eloo"` here, `15` §3], `Gilly`, `Ike`, `Minmus`, `Moho`, `Mun`, `Pol`, `Tylo`, `Vall`) | **0** (empty curve) | `-3.4028235e38` — IEEE-754 `float.MinValue`, Unity's own default/uninitialized `float`, on all 11 | `N2=1`, single keyframe `(time=0, value=0)`, on all 11 |
| `Kerbin`, `Eve`, `Duna`, `Laythe`, `Jool` | 9 / 6 / 6 / 8 / 7 (`04` §3.3) | a real metre figure matching curve 1's own last keyframe `time` exactly on all 5 (§3.3) | populated, §5 |
| **`Sun`** | **6**, real keyframes | **600,000** — matches curve 1's own last keyframe `time` exactly, the identical self-consistency check the 5 known bodies pass | `N2=1`, single keyframe `(time=0, value=0)` — **identical to the 11 empty-curve bodies, not to the 5 populated ones** |

`Sun`'s curve 1 (`objfloats sharedassets9.assets 20678 396 780`) reads: `sealevelPressure` = **16** kPa,
`meanMolarMass` = **0.0022** kg/mol, `adiabaticIndex` = **1.43** — the identical molar mass and adiabatic
index already recorded for `Jool` (`04.1`'s hydrogen-composition row), which is an internally coherent
pairing (a star and a gas giant sharing a hydrogen-dominated bulk composition) and not a coincidence a
misread offset would produce. Its 6 temperature keyframes are `(0, 5840)`, `(10000, 4465)`, `(50000, 4000)`,
`(250000, 5800)`, `(500000, 6000)`, `(600000, 10000)` — a dip followed by a rise, which is at least directionally
consistent with the real Sun's well-known temperature-minimum-then-corona-heating profile, though the
corpus offers no way to confirm the game intends that specific real-world analogy `[H]`. **5840 K is within
1.1% of the real Sun's photosphere temperature (5778 K)** — a public astronomical figure, not decompiled or
game-internal data, offered the same way `03`/`04` already cross-check other constants against public
external references — which is suggestive but held at `[P]`, not `[C]`, unlike the exact-digit ISA match in
§3.2: a 1.1%-close match is real evidence, not proof, and this document is not the place to over-claim it.

**What this does and does not change:** the header's "five atmosphere-bearing bodies" framing throughout §3–§4
is unaffected for those fields — `Sun` was never included in any of those tables and nothing there needs
correction. What it does mean: (a) the negative-control classification used to justify skipping deeper
analysis of the 12 non-atmosphere-listed bodies was a size-based assumption that happened to be right for 11
of them and wrong for `Sun`; (b) `Sun`'s curve 2 patterning with the 11 truly-empty bodies rather than with the
5 populated ones is itself informative for §5/§6 — whatever curve 2 encodes, it tracks something `Sun` lacks
even though `Sun` has a fully genuine, populated temperature curve, which rules out "curve 2 is populated
whenever curve 1 is" as an explanation and is consistent with curve 2 depending on something specific to a
landable/aerodynamic atmosphere that a heat-only stellar corona would not need. This is **not** pursued further
here — reclassifying `Sun` is outside this draft's scope and is recorded as `06`'s new item instead (§6 Q6).

---

## 3. The temperature curve **[C]**

### 3.1 `Keyframe` is 28 bytes, and this corpus proves it independently

Unity's public `Keyframe` gained `weightedMode`, `inWeight` and `outWeight` in Unity 2018.1, giving a
seven-field, 28-byte serialized record; this corpus is `2019.4.18f1` (`14` §3). That is public engine
documentation, so per `14`'s provenance convention it is a legitimate *starting hypothesis* and nothing more.
It is confirmed here by two corpus facts that are independent of the documentation:

1. **Exact consumption.** For all five bodies, `P+48` reads a count `N`, and `P+52 + 28N` lands precisely on
   three `int32`s whose values are `2`, `2`, `4` — Unity's documented defaults for `m_PreInfinity`,
   `m_PostInfinity` and `m_RotationOrder`. Any other stride overshoots or undershoots. Five bodies with five
   different values of `N` (9, 8, 7, 6, 6) all landing exactly is the falsification test, and it was run.
2. **The weight fields are visible as constants.** Fields 6 and 7 of every single keyframe across all five
   bodies read `0.333333343` — `float32(1/3)`, Unity's default weight — and field 5 reads `0`
   (`WeightedMode.None`). A repeating pair of identical constants at a fixed position inside a record is
   exactly what makes a stride measurable by eye, and it is not a pattern arbitrary bytes produce.

```
+0    float32   time          -- altitude above the datum, metres
+4    float32   value         -- temperature, kelvin
+8    float32   inTangent
+12   float32   outTangent
+16   int32     weightedMode  -- 0 in every keyframe observed
+20   float32   inWeight      -- 0.333333343 in every keyframe observed
+24   float32   outWeight     -- 0.333333343 in every keyframe observed
```

### 3.2 The home body's curve, in full **[C]**

Nine keyframes, read from `Kerbin`'s instance (`pathId 20668`, Group B, so the curve begins at `+452`):

| # | Altitude (m) | Temperature (K) | Temperature (°C) |
|---|---|---|---|
| 1 | 0 | **288.15** | 15.0 |
| 2 | 8,815.22 | **216.65** | −56.5 |
| 3 | 16,050.39 | 216.65 | −56.5 |
| 4 | 25,729.23 | 228.65 | −44.5 |
| 5 | 37,879.44 | 270.65 | −2.5 |
| 6 | 41,129.24 | 270.65 | −2.5 |
| 7 | 57,440.13 | 214.65 | −58.5 |
| 8 | 68,797.88 | 186.946 | −86.2 |
| 9 | **70,000** | 186.946 | −86.2 |

**This is the International Standard Atmosphere's temperature profile, reproduced to the exact published
constant, and that is the strongest single result in this document.** The real-world ISA defines sea level at
288.15 K, an isothermal tropopause layer at **216.65 K**, a rise to 228.65 K at 32 km, a further rise to
270.65 K at 47 km, and a fall to 214.65 K at 71 km. Keyframes 1, 2, 4, 5, 6 and 7 carry those five constants
**exactly** — not approximately, and not one of them, but the whole published sequence in the published order.
The altitudes are compressed (the layer breakpoints land at about 0.80 of their real-world heights), but the
temperatures are the ISA's own numbers.

> **Correction (draft 3).** Draft 2 said the breakpoints land at "roughly a quarter" of the real-world heights,
> "consistent with a body of about a tenth Earth's radius". Both halves were wrong. The ratios are
> 8,815.22 / 11,000 = 0.801, 16,050.39 / 20,000 = 0.803, 25,729.23 / 32,000 = 0.804, 37,879.44 / 47,000 = 0.806,
> 41,129.24 / 51,000 = 0.806, 57,440.13 / 71,000 = 0.809 — about 0.80–0.81, not 0.25. The earlier figure was
> never computed from the table above it; it was a remembered impression, and the radius it was reconciled with
> was then a coincidence fitted to the wrong number. The ratio matters: §5.5 shows the same ≈0.8 compression in
> the stored pressure curve.

The `216.65` that `15` §8 item 6 flagged as a lead is keyframe 2's `value` field. The lead was correct.

**Keyframe 9's altitude is exactly 70,000 m**, and the published, player-observable figure for this body's
atmosphere depth is 70 km. The curve ends precisely where the atmosphere does.

### 3.3 All five bodies **[C]**

| Body | Group | `N` | Sea-level T (K) | Top-of-atmosphere altitude (m) |
|---|---|---|---|---|
| `Kerbin` | B | 9 | 288.15 | 70,000 |
| `Laythe` | B | 8 | 277 | 50,000 |
| `Eve` | A | 6 | 420 | 90,000 |
| `Duna` | A | 6 | 233 | 50,000 |
| `Jool` | A | 7 | 200 | 200,000 |

The final keyframe's `time` and the standalone `atmosphereDepth` field at `P+68+28N` carry the same value
(verified on `Kerbin`: both read 70,000), so the depth is stored twice — once as the curve's endpoint and once
as its own field. `[P]` that the standalone field is the atmosphere depth rather than a coincidentally equal
quantity; it is a single field checked on one body against the curve endpoint on the same body.

---

## 4. Cross-check against published figures **[C for four of five]**

Same provenance category as `15` §5 and §7: publicly published, player-observable game-design data aggregated
via web search from community wiki pages. No source code, decompiled or otherwise, was consulted.

| Body | Extracted pressure (kPa) | Published | Match |
|---|---|---|---|
| `Kerbin` | **101.325** | 101.325 (1 atm) | **[C]** exact |
| `Eve` | **506.625** | 506.625 (5 atm) | **[C]** exact |
| `Duna` | **6.755** | 6.755 | **[C]** exact |
| `Jool` | **1519.875** | 1,519.88 (15 atm) | **[C]** exact to the source's rounding |
| `Laythe` | 60.795 | not located in search results | **[P]** — and note `60.795 = 0.6 × 101.325` exactly, i.e. 0.6 atm, which is the same round-multiple-of-one-atmosphere pattern the other four follow |

**Four of five match a published figure to every digit the source states.** Four independent bodies is past the
point where a byte pattern could coincide, so the field identification is `[C]`.

**Atmosphere depth is a weaker check and the reason is worth recording rather than glossing.** `Kerbin`'s
70,000 m and `Duna`'s 50,000 m are confirmed directly, and `Laythe`'s 50,000 m is confirmed loosely ("stops at
about 50000 meters"). For `Eve` and `Jool` the search results returned **96,708.574 m and 138,155.11 m** —
which are neither wrong nor a decode failure, but the *pre-1.0* figures from the game's earlier exponential
atmosphere model; one of the sources returned is literally a forum thread about how those heights differed in
older versions. This corpus is a much later build. So: 3 of 5 atmosphere depths confirmed, 2 not confirmable
from the sources reached because the published values are version-dependent and the search did not
disambiguate. Recorded as a partial result at `[P]` rather than quietly counting five out of five.

### 4.1 Composition is internally coherent across bodies, which is a second, independent check

Neither molar mass nor adiabatic index is a figure the sources publish, so neither can be checked the way
pressure was. They can be checked against physics instead:

| Body | Mean molar mass (kg/mol) | Adiabatic index | Consistent with |
|---|---|---|---|
| `Kerbin` | 0.0289644 | 1.4 | **Exactly** the ISA's molar mass of dry air (0.0289644) and γ for a diatomic gas (1.4) |
| `Laythe` | 0.0289644 | 1.4 | identical to the above |
| `Eve` | 0.043 | 1.2 | carbon dioxide (0.044 kg/mol) |
| `Duna` | 0.043 | 1.2 | carbon dioxide |
| `Jool` | 0.0022 | 1.43 | hydrogen (0.002 kg/mol), the expected bulk composition of a gas giant |

Three distinct, physically sensible compositions, assigned to the bodies one would expect: breathable air on
the two bodies with oceans and life, a heavy CO₂ atmosphere on the two "rusty/veiled" worlds, and hydrogen on
the gas giant. **This is a genuine independent check, not a restatement of the decode**: the molar-mass field
was located purely by position (8 bytes after a field whose identity is separately confirmed), and it landed on
the real-world molar mass of dry air to six significant figures for exactly the two bodies whose temperature
curve is the real-world ISA. Two unrelated fields agreeing on the same physical model is not something a
misread offset produces.

`Jool`'s γ of 1.43 sits slightly above hydrogen's real 1.41 and `Eve`/`Duna`'s 1.2 below CO₂'s 1.28; these are
authored game values, not measurements, and no claim is made that they match physics exactly — only that they
are in the right region for the composition the molar mass implies.

---

## 5. The second `AnimationCurve` — full corpus dump, one hypothesis refuted, one supported **[C for the structure and the corpus numbers; [P]/[H] for the meaning]**

Immediately after `atmosphereDepth`, a second `AnimationCurve` begins with the identical encoding: a count at
`P+72+28N`, then 28-byte keyframes, same 7-field `Keyframe` layout as §3.1. Draft 1 read only `Kerbin`'s first
two keyframes. New `assetprobe` mode `atmocurve` (§8) reads the *entire* keyframe set, for all five
atmosphere-bearing bodies at once, plus the same self-consistency checks §3.1/§3.3 already used (curve header
ints, `atmosphereDepth`-vs-last-keyframe-time) as a running correctness check on the offsets. All five ran
clean: `m_PreInfinity`/`m_PostInfinity`/`m_RotationOrder` read `2`/`2`/`4` and `atmosphereDepth` matches curve
1's own last keyframe `time` exactly, on **5 of 5** bodies — the same falsification test §3.1/§3.3 already
passed, now re-run past the point draft 1 stopped reading.

### 5.1 Full keyframe dump, all five bodies **[C]**

| Body | `N2` | Keyframes (`time`, `value`) |
|---|---|---|
| `Kerbin` | 9 | (0, 17), (10, 12), (18, 6.364), (30, 0), (35, −10), (45, −23), (55, −31), (70, −37), (90, −50) |
| `Laythe` | 4 | (0, 5), (50, 1), (70, −10), (90, −30) |
| `Jool` | 4 | (0, 30), (50, 10), (70, −20), (90, −40) |
| `Eve` | 4 | (0, 0), (30, −15), (55, −30), (90, −60) |
| `Duna` | 4 | (0, 20), (50, 0), (70, −30), (90, −50) |

Every one of the 25 keyframes across these five bodies reads `weightedMode=0`, `inWeight=0.333333343`,
`outWeight=0.333333343` — **25 of 25**, the identical constants §3.1 found for curve 1, confirming the same
`Keyframe` encoding a second time on an independent curve. `inTangent`/`outTangent` vary per keyframe (not
constant), as expected for a genuinely authored curve shape rather than a filler pattern.

### 5.2 The time-axis-fixed-range hypothesis: confirmed **[C]**

Every one of the five bodies' curves starts at `time=0` and ends at **exactly `time=90`** — `Kerbin`, `Laythe`,
`Jool`, `Eve`, and `Duna` all terminate at the identical value, bit-for-bit **5 of 5** — despite their
`atmosphereDepth` (the quantity curve 1's own `time` axis is scaled to) spanning **50,000 to 200,000 metres**,
a fourfold range, and their curve-1 keyframe count `N` spanning 6 to 9. A curve genuinely parametrised by
altitude in metres, the way curve 1 is, would not produce the same endpoint on five bodies whose atmospheres
differ by a factor of four — this is the same kind of argument draft 1 already made from `Kerbin`'s single
`0→10` first step, now confirmed corpus-wide with the strongest form the data offers: not merely "not metres"
but "a fixed 0–90 domain, body-independent." Three of the four non-`Kerbin` bodies (`Laythe`, `Jool`, `Duna`)
additionally share the *interior* breakpoints `50` and `70` exactly, and all four non-`Kerbin` bodies use `90`
as the last interior-or-final breakpoint before it — recurrence of round, designer-chosen numbers across
independently-specified bodies, not a derived physical quantity. **A domain that maxes out at exactly 90,
identically across bodies, is most consistent with a variable expressed in degrees** — the two standing
candidates that naturally range 0–90° are latitude (equator to pole) and solar elevation or zenith angle
(subsolar point to the terminator); the corpus cannot distinguish between them (§6 Q1).

### 5.3 The pressure-correlation hypothesis: refuted for this curve **[C as a negative result]**

| Body | Sea-level pressure (kPa) | `value` at `time=0` | `value[0]` / pressure |
|---|---|---|---|
| `Kerbin` | 101.325 | 17 | 0.1678 |
| `Laythe` | 60.795 | 5 | 0.0822 |
| `Jool` | 1519.875 | 30 | 0.0197 |
| `Eve` | 506.625 | 0 | 0 |
| `Duna` | 6.755 | 20 | 2.9608 |

No constant relates `value[0]` to sea-level pressure — the ratio spans three orders of magnitude (0 to 2.96)
with no consistent scale factor, and `Eve`'s `value[0]` is exactly zero, a fifth data point that isn't merely
"off" but qualitatively incompatible with any nonzero multiplicative or additive relationship to `Eve`'s own
506.625 kPa. **This refutes a reading of curve 2 as sea-level pressure (or any fixed transform of it) at
`time=0`, on 5 of 5 bodies — not a majority result with exceptions, a clean refutation (`05` §4).** The value
axis *is* well-behaved in one respect: it is monotonically non-increasing across every keyframe on **5 of 5**
bodies (`Kerbin`'s finer 9-point curve falls smoothly from 17 to −50; the four coarser 4-point curves fall
from a small positive-or-zero number to something in the −30…−60 range) — a real, repeatable shape, just not
one that tracks sea-level pressure.

**What the shape *does* resemble:** curve 2's value magnitude (tens of Kelvin, same units and encoding as
curve 1's temperature) plus its universally-declining shape from a small positive number at `time=0` to
roughly `−30` to `−60` at `time=90` is consistent with a **temperature bias or modifier** — added to curve 1's
own altitude-based temperature at whatever the (still-unidentified) independent variable's value is — rather
than an independent physical quantity like pressure. Combined with §5.2's degree-shaped domain, the single
best-supported reading among the three draft 1 offered without choosing is: **a temperature-bias curve as a
function of latitude or solar angle**, warmer near `time=0` (equator / subsolar point) and colder near
`time=90` (pole / terminator). This is `[H]`, not `[C]` — the corpus is entirely consistent with it but cannot
distinguish it from other degree-domain readings, and settling it needs the behavioural test §6 Q1 names.

### 5.4 What this leaves open

> **Draft 3 note.** The remark below that nothing past curve 2 was examined is superseded by §5.5, which found six
> more curves, one of them a pressure profile.

`N2` equals curve 1's own `N` only for `Kerbin` (9 = 9); the other four show curve 2 with a uniform `N2=4`
against curve-1 `N` values of 6, 6, 7, 8 — so curve 2 is not simply curve 1's own altitude breakpoints
re-expressed in different units, even setting the domain difference aside. Whether the two curves are combined
by simple addition, and whether the independent variable really is latitude, solar angle, local time, or
something else that happens to also range 0–90, are not decidable from the bytes and are recorded as open
(§6 Q1). What *is* now closed: the encoding (§3.1's `Keyframe` layout, re-confirmed independently on this
curve), the full numeric content for all five bodies (§5.1), and two of the three candidate readings draft 1
declined to choose between (fixed-altitude and sea-level-pressure, both refuted; §5.2/§5.3).

### 5.5 The other six curves, and the eighth is a pressure profile **[C for the structure; [P] for the meaning]**

*(Draft 3. §5 above stopped at curve 2 because the block's field walk stopped there; §5.4 and §6 Q4 both said
"nothing past curve 2 has been examined". It had not been looked at, and it holds the answer to Q4.)*

**Method — an oracle that does not depend on the field walk.** A serialized `AnimationCurve` is
`int32 N`, `N` × 28-byte `Keyframe`, then the `int32`s `(m_PreInfinity, m_PostInfinity, m_RotationOrder)` =
`(2, 2, 4)` (§3.1). `assetprobe curvescan` accepts a 4-byte-aligned offset in a body's custom data as a curve
only if `1 ≤ N ≤ 64`, the three `int32`s at `+4+28N` are exactly `(2,2,4)`, **and** every keyframe has
`weightedMode = 0` and both weights `1/3`. Random bytes pass the middle test with probability ≈ 2⁻⁹⁶, so an
accepted offset is a curve, and the scan runs over the whole custom data, not just where a walk has reached.

**Result.** On the 6 bodies that carry a populated curve 1 (the five of §2.1 plus `Sun`), the scan finds **exactly
8 curves in each, at identical relative positions**, separated by fixed-size gaps:

| # | `Kerbin` offset | `N` (`Kerbin`) | Domain | What it holds |
|---|---|---|---|---|
| 1 | `+448` | 9 | altitude 0…`atmosphereDepth` | temperature, K (§3) |
| 2 | `+724` | 9 | 0…90 | §5's bias curve (`[H]`) |
| 3 | `+1000` | 6 | 0…90 | a second 0…90 curve, values 9→5 (`Kerbin`); **not previously known**, unidentified |
| 4, 5 | `+1192`, `+1244` | 1, 1 | — | Unity empty-curve default (a single `(0,0)` key) |
| 6 | `+1296` | 8 | altitude 0…`atmosphereDepth` | values 1→1.2 (`Kerbin`, `Laythe`), 1→2 (`Eve`), 1→1 (`Duna`), 0→1.5 (`Jool`); **unidentified**, altitude-keyed, dimensionless-looking |
| 7 | `+1552` | 1 | — | empty default |
| **8** | **`+1660`** | **21** | **altitude 0…`atmosphereDepth`** | **pressure, kPa, 101.325 → 0** |

The gaps between consecutive curves are 8, 8, 8, 8, 16, 64 bytes (identical on all 6 bodies). The 8-byte gaps
carry `int32 0` and a `float32` equal to the preceding curve's domain end (`70000.0` after curve 1, `90.0` after
curves 2 and 3, ±`float32` max after curve 5); the 16- and 64-byte gaps were not decoded. Curves 4, 5 and 7
are empty on all six. Of the eight slots, the five bodies populate 1, 2, 3, 6 and 8; **`Sun` populates only 1
and 8** (a temperature curve over 0–600,000 m and a pressure curve 16 → 0 kPa over the same span).

**Curve 8 passes every check a pressure profile must (6 of 6 bodies):** times strictly increasing; values
non-increasing; first time 0; last time exactly equal to curve 1's last time (= `atmosphereDepth`, §3.3); last
value exactly 0; and `value[0]` equals the scalar sea-level pressure of §2 on **5 of 6** (`Kerbin` 101.325,
`Laythe` 60.795, `Eve` 506.625, `Duna` 6.755, `Sun` 16 kPa, each to every stored digit). The sixth, `Jool`, starts
at 5,066.25 — **exactly 10/3 of its scalar 1,519.875** — a discrepancy with no explanation here (§6 Q7).

`Kerbin`'s curve 8 in full (altitude m → kPa; the full set for every body is in `curvescan-output.txt`):

| h | 0 | 1,241.03 | 2,439.59 | 3,597.11 | 4,714.94 | 5,794.41 | 6,836.79 | 7,843.33 | 8,815.22 | 10,786.42 | 12,101.40 |
|---|---|---|---|---|---|---|---|---|---|---|---|
| p | 101.325 | 84.0292 | 69.6814 | 57.7800 | 47.9086 | 39.7215 | 32.9317 | 27.3011 | 22.6321 | 15.3684 | 11.8731 |

| h | 13,417.05 | 16,678.47 | 21,143.10 | 26,977.92 | 33,593.82 | 42,081.87 | 49,312.13 | 56,669.95 | 62,300.84 | 70,000 |
|---|---|---|---|---|---|---|---|---|---|---|
| p | 9.1728 | 4.84226 | 2.0501 | 0.690593 | 0.220173 | 0.0576847 | 0.0175379 | 0.00459182 | 0.00149707 | 0 |

**Why `[P]` and not `[C]` for "this is the pressure profile".** Structure, endpoints and the scalar-equality are
byte facts (`[C]`). That the curve is *used* as pressure-against-altitude by the original at run time is a
behavioural claim the bytes cannot settle, and a curve that merely *looks* like pressure (a density-shaped table
scaled to it, say) is not excluded by anything above. `observations/QUEUE.md` Q-16-pressure-model is reframed to
exactly this confirmation (two or three pressure readings).

**Run-time check in the reconstruction (`observations/OBS-2026-10-10-pressure-curve-reconstruction.md`, reconstruction-sourced, `[P]` ceiling).** The reconstruction's own pressure function, sampled at 203–219 altitudes per body, returns this curve on **5 of 5 bodies**: worst relative error 0.0013 % (`Kerbin`), 0.0011 % (`Eve`), 0.0324 % (`Laythe`), 0.46 % (`Duna`) and 0.62 % (`Jool`), the last two confined to the final 1,000 m below the top at ≤ 2.1e-8 kPa absolute (single-precision rounding, `[H]`). So the curve is not merely present but is what the function uses, `[P]`; the shipped-game check (`analysis-tools/pressureprobe/`) would lift the cap.

**It is not a hydrostatic integral of the temperature curve with the body's own gravity** `[C]` as a negative
result over 5 bodies (`atmopressurefit.py`, output in `atmopressurefit-output.txt`). Worst relative error against
the stored keys, over the keys below the last:

| Body | (a) isothermal exp., best single H | (b) integral of curve 1, surface gravity (`15` §5) | (c) same, gravity fitted | 
|---|---|---|---|
| `Kerbin` | 20.2 % | 726.8 % | 10.3 % (needs g = 12.23 m/s², surface is 9.81) |
| `Laythe` | 5.6 % | **3.3 %** | 7.6 % |
| `Eve` | 77.4 % | 100 % | 83 % |
| `Duna` | 31.1 % | 2,198 % | 42.5 % |
| `Jool` | 296 % | 403,809 % | 2,573 % |

Only `Laythe` is explained by a physical model (b), and only to ~3 %. For `Kerbin`, the gravity each key's own
tangent implies (`gEff = −out/p · R·T(h)/M`) is 11.96–12.26 m/s², a constant ≈ 1.25 × the surface value, which is
what a standard-atmosphere profile with **altitudes compressed by a single factor** produces: an Earth reference
atmosphere with altitudes × 0.808 fits `Kerbin`'s curve to 3.3 % worst / 1.55 % rms, and 0.808 is the same
compression the temperature curve's breakpoints show (0.80–0.81, §3.2's correction). So `Kerbin`'s pressure curve
is a compressed copy of an Earth profile, not derived from `Kerbin`'s gravity — `[P]`, a fit, not a proof.
`Eve`, `Duna`, `Jool` fit nothing physical; their keyframe altitudes are round numbers (`Eve` 15,000 / 25,000 /
40,000 / 50,000 / 60,000 / 70,000 / 80,000 / 90,000; `Duna` 12,000 / 20,000 / 35,000 / 50,000) — hand-authored
tables, `[P]`.

**Consequence for an implementation:** the pressure profile must be read from curve 8, not computed. Neither the
isothermal model nor the barometric formula (the two candidates Q-16-pressure-model offered) reproduces it for
4 of 5 bodies. Density follows from the ideal-gas law with the stored temperature, `ρ = P·M / (R·T(h))` — `[H]`
as a statement about the original; it is this project's own choice and is internally consistent.

**Negative result — what was not found.** Curves 3 and 6's meaning, and the bytes in the 16- and 64-byte gaps and
after curve 8 (`Kerbin`: 5,560 bytes), are undecoded. 11 of 17 bodies (the vacuum ones) show only 6 curves under
this oracle, all empty: their trailing slots use different keyframe constants (weights not `1/3`), so the oracle
rejects them; the position of their curve 8 was not established.

---

## 6. Open questions

1. **The second `AnimationCurve`'s meaning** (§5) — **narrowed, not closed.** Draft 1 offered three
   undistinguished candidates; the full corpus dump (§5.2/§5.3) refutes two of them (fixed altitude in metres;
   a direct or scaled reading of sea-level pressure) and leaves one standing: a temperature-bias curve over a
   fixed 0–90° domain, most likely latitude or solar angle. That is now the specific, falsifiable claim to
   test — settling *which* 0–90° variable (latitude vs. solar angle vs. local time vs. something else sharing
   that domain) still needs behavioural observation: vary the candidate independent variable in-game (e.g.
   compare measured surface temperature at different latitudes at the same local time, and at different local
   times at the same latitude) and see whether the delta from curve 1's own altitude-based prediction follows
   this curve. Not further byte analysis — the bytes have been read in full.
2. **The six `int32`s between the adiabatic index and the curve** (`P+24` … `P+44`, reading `0,0,0,0,1,0`).
   Constant across all five bodies, so the corpus offers no variation to reason from. A `1` among zeros is
   plausibly a serialized `bool`, `[H]`; which one is undecidable here.
3. **The fields immediately preceding sea-level pressure.** `Laythe` reads a `double` of `282` at `P−8` and
   `Eve` a `float32` of `3.8984375` at `P−8`; the region between the third `#autoLOC_*` key (`15` §3) and `P`
   has not been walked. It is bounded and reachable with the same method used here, just not yet done.
4. **Whether a pressure-against-altitude curve is stored at all** — **answered in draft 3: yes, `[C]` that it is
   stored, `[P]` that it is the pressure profile (§5.5).** Draft 2's reasoning — "this specific curve [2] is
   probably not the answer, so a stored pressure curve must lie elsewhere or not exist, since all four inputs to
   computing it are in hand" — was right about curve 2 and wrong in its conclusion, for a reason worth keeping:
   it treated "the region `P` onward is now fully accounted for" as established when only the first two curves
   had been read, and it argued that pressure *might not need storing* from physics (the barometric formula)
   without testing that the formula reproduces anything. Both were skipped checks, not evidence: §5.5's
   structural oracle found the curve in minutes, and its fit table shows the barometric formula does **not**
   reproduce the stored profile for 4 of 5 bodies. What remains open is only behavioural: that the original
   *uses* curve 8 at run time (`observations/QUEUE.md` Q-16-pressure-model).
5. **Whether `atmosphereDepth` is genuinely a separate field** (§3.3) or the tail of a structure whose other
   members happen to be zero. Checked on one body only.
6. **`Sun`/`Kerbol` carries a genuinely populated temperature curve** (§2.1), unlike the other 11 bodies
   outside the five this document calls "atmosphere-bearing," while its own second curve (§5) patterns with
   those 11 empty ones rather than with the five populated ones. Not pursued here — it surfaced as a
   byproduct of building the §5 tooling, not this draft's target — but it bears directly on whether "five
   atmosphere-bearing bodies" is the right frame for this whole document, and on whether curve 2 depends on
   "has a temperature curve" or on something more specific (a landable/aerodynamic atmosphere, most plausibly,
   since that is the one property `Sun` lacks that the five do have). Settling it needs the same kind of
   corpus read this document already does — reading `Sun`'s full object past the end of curve 2 (`P+72+28N+4+28·N2`, unexamined here and on every body, §5.4) —
   not behavioural observation, so it is a natural next `format-docs` task rather than an open design question.
   **Draft 3 did that read (§5.5): `Sun` populates curves 1 and 8 and nothing between** — a temperature curve and
   a pressure curve (16 → 0 kPa over 0–600,000 m, scalar sea-level pressure 16 kPa), with curve 2's slot
   an empty default. So `Sun` is not "temperature but no pressure": by curves 1 and 8 it has an atmosphere in the
   data, and the five-body frame holds only for curves 2, 3 and 6. Whether the original treats `Sun` as having a
   pressure profile is a behavioural question; `[H]`.
7. **`Jool`'s pressure curve starts at 5,066.25 kPa, 10/3 × its scalar sea-level pressure (1,519.875 kPa)** (§5.5).
   The other four bodies with a curve 8 and a scalar agree exactly. Candidates: the scalar and the curve describe
   different reference levels (the scalar at the cloud-top "surface", the curve at a deeper datum) `[H]`; or one
   of them is stale. `Jool` has no surface to stand on, so it affects no flight, but an implementation must pick
   one — the curve is the choice consistent with the other bodies' use. Undecidable from the bytes.

---

## 7. Measurements

| Measurement | Value |
|---|---|
| `CelestialBody` instances where the block at `P` is structurally present and readable (§2.1) | **17 of 17** — corrects draft 1's "5 of 17," which conflated block presence with non-default *content* (§2's in-place correction) |
| `CelestialBody` instances where curve 1 and curve 2 both carry real (non-default) data — the "five atmosphere-bearing bodies" used everywhere else in this document | 5 of 17 (`Kerbin`, `Eve`, `Duna`, `Laythe`, `Jool`); `Sun` has a real curve 1 but a default curve 2 (§2.1, §6 Q6) |
| Bodies whose total own-data size is 1,248–1,252 bytes | 11 of 17, no exceptions — no longer used as an atmosphere-presence test (§2's correction); `Sun` is 17,712 bytes despite its curve 2 being a default like the 11 |
| Sea-level pressure values matching a published figure to every digit stated | **4 of 4 located** (`Laythe` not located) |
| Temperature-curve keyframe counts (`Kerbin`/`Laythe`/`Jool`/`Eve`/`Duna`) | 9 / 8 / 7 / 6 / 6 |
| Curves where `P+52+28N` lands exactly on `m_PreInfinity` | **5 of 5** |
| Keyframes whose `weightedMode`/`inWeight`/`outWeight` read `0`/`1/3`/`1/3` | all, across all five bodies |
| `m_PreInfinity` / `m_PostInfinity` / `m_RotationOrder` values | `2` / `2` / `4`, uniform across 5 of 5 |
| Home body temperature constants matching the real-world ISA exactly | **5 of 5** (288.15, 216.65, 228.65, 270.65, 214.65 K) |
| Top-of-atmosphere altitude confirmed against a published figure | 3 of 5 (`Eve`, `Jool`: sources returned pre-1.0 values) |
| Bodies whose mean molar mass equals the ISA molar mass of dry air (0.0289644) | 2 (`Kerbin`, `Laythe`) |
| Distinct atmospheric compositions across the five bodies | 3 |
| `CelestialBody` instances where curve 2's structural self-check (curve-1 header ints `2`/`2`/`4`, `atmosphereDepth` == curve-1 last keyframe `time`) passes | **5 of 5** atmosphere-bearing bodies |
| Curve 2 keyframes read total, across all 5 bodies | 25 (`Kerbin` 9, `Laythe`/`Jool`/`Eve`/`Duna` 4 each) |
| Curve 2 keyframes whose `weightedMode`/`inWeight`/`outWeight` read `0`/`1/3`/`1/3` | **25 of 25** |
| Curve 2 bodies whose curve ends at `time=90` | **5 of 5**, despite `atmosphereDepth` spanning 50,000–200,000 m |
| Curve 2 bodies where `value[0]` scales cleanly with sea-level pressure | **0 of 5** (ratio spans 0 to 2.96, no common constant) |
| Curve 2 bodies whose `value` is monotonically non-increasing across all keyframes | **5 of 5** |
| Curve 2 `N2` equal to curve 1's own `N` | 1 of 5 (`Kerbin` only, 9 = 9; the other four are uniformly `N2=4` against `N` of 6/6/7/8) |
| `CelestialBody` instances (of 17) where curve 1 (temperature) is populated (`N`>0) rather than Unity's empty-curve default | **6 of 17** (`Kerbin`, `Eve`, `Duna`, `Laythe`, `Jool`, and **`Sun`** — §2.1) |
| `CelestialBody` instances where curve 2 is populated (`N2`>1) | **5 of 17** — the same five bodies as every other atmosphere table in this document; `Sun` is not among them |
| `CelestialBody` instances (of 17) with exactly 8 curves under the §5.5 oracle | **6 of 17** (`Kerbin`, `Laythe`, `Eve`, `Duna`, `Jool`, `Sun`); the other 11 show 6 empty curves (oracle rejects their trailing slots) |
| Bodies whose curve 8 passes the pressure-profile checks (strictly increasing time; non-increasing value; 0…`atmosphereDepth`; last value 0) | **6 of 6** |
| Bodies whose curve 8 `value[0]` equals the scalar sea-level pressure | **5 of 6** (`Jool`: 10/3 ×, §6 Q7) |
| Bodies whose curve 8 is explained by the barometric formula with surface gravity (≤ 5 %) | **1 of 5** (`Laythe`, 3.3 %); `Sun` excluded (no surface) |
| Keyframes in curve 8, `Kerbin`/`Laythe`/`Eve`/`Duna`/`Jool`/`Sun` | 21 / 8 / 9 / 5 / 7 / 9 |

---

## 8. Tooling

```
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> ancestry <scriptId-hex>
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> objfloats <filename> <pathId> <lo> <hi>
```

`ancestry` (specified in `14` §10) is needed first: `scriptbases` lists every `CelestialBody` instance's
`pathId` but not which body owns it, and this document's every table is per-body. `objfloats` is the mode that
did the actual decoding — a plain sequential dump of one instance over an offset range, printing `i32`, `f32`
and `f64` **side by side** for each 4-byte offset. Printing all three in parallel is the whole point, and it is
what the earlier attempt lacked: a `float32` that is really the low half of a `double` is immediately visible
as such, and conversely a `double` column reading garbage next to a sensible `float32` column is what reveals
a `float32`-packed array. Both modes take the corpus path as an argument (`CONTRIBUTING.md` §4).

Reproducing §3.2's table:

```
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> objfloats sharedassets9.assets 20668 400 720
```

`atmocurve` (new for §5/§2.1) automates the whole §2 walk end to end for every `CelestialBody` instance at
once, rather than requiring a known `pathId` and a hand-picked offset range per body: it finds all 17
`336B6C216939DF4710FA42DF36EECF85` instances, resolves each one's owning `GameObject` name the same way
`GameObjectMode.ScriptIdOwners` does, determines the offset group (`15` §2/§3) by reading the *actual*
internal-name string length at `customDataStart+0` rather than assuming it from the body's own name, derives
`P` from that, then reads and prints the sea-level pressure, curve 1's header self-check, and curve 2's full
keyframe set for every instance where the layout is present (all 17; §2.1). Reproduces §5's full dump:

```
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> atmocurve
```

Optionally takes a `scriptId` override (default the `CelestialBody` one above) and a body-name filter as
further arguments, e.g. `atmocurve <path> 336B6C216939DF4710FA42DF36EECF85 Kerbin` for one body only. `Sun`'s
raw bytes (§2.1) were read directly with the existing `objfloats` mode rather than a new one, since the
question there was "what's actually in this range," the same use `objfloats` was written for:

```
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> objfloats sharedassets9.assets 20678 396 780
```

`curvescan` (new for §5.5) scans each body's whole custom data for `AnimationCurve`s with the (2,2,4)-trailer and
`1/3`-weights oracle, independently of the field walk above, lists every curve found (offset, `N`, domain,
value range, inter-curve gap), tests the eighth as a pressure profile, and prints the implied effective gravity
of each pressure key. `atmopressurefit.py` then tests curve 8 against the isothermal and barometric models from
that output alone (no game file read). Reproduces §5.5's tables:

```
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> curvescan > analysis-tools/curvescan-output.txt
python analysis-tools/atmopressurefit.py analysis-tools/curvescan-output.txt
```

Committed outputs: `analysis-tools/curvescan-output.txt`, `analysis-tools/atmopressurefit-output.txt`. The scan's
oracle was validated on the whole corpus: 17 of 17 bodies scanned, 8 curves found on exactly the 6 bodies with a
populated curve 1, every curve-8 check passing 6 of 6.

---

## 9. Visual atmosphere parameters — what the bytes hold per body **[C for structure and values; [P]/[H] for meaning]**

*(Draft 4. Question: what per-body data controls how an atmosphere looks — sky colour from the ground, limb glow
from space — and what do the two original atmosphere shaders take as input? The shader half is `27` §1.3. How the
shaders compute the sky is out of scope and was not examined; the programs stay opaque, `27` §7.)*

**Derived from:** `KSP_x64_Data/*.assets` (Steam build `03190`) — every `MonoBehaviour`, every `Material` and the
scaled-space `GameObject` tree in `sharedassets9.assets`; the shader property tables of `27` §1.3. **Deliberately not
consulted:** the original's atmosphere, scaled-space or camera code, the reconstruction and its notes, and the shader
programs. Field *meanings* below come only from value statistics, from the shaders' own declared property names and
descriptions (`27` §1.3), and from the publicly published scattering model those names follow (O'Neil, *GPU Gems 2*,
ch. 16, whose parameter vocabulary — wavelength, Kr, Km, ESun, g, scale depth — the property names reproduce). The
publication is used for vocabulary only; nothing here says how the original's shader uses any value.

### 9.1 Where it sits: one shell per atmosphere body, under the scaled-space body **[C]**

Each of the five atmosphere bodies' scaled-space root (`m_Layer` 10, `14` §7.16) has exactly **one** child,
named `"Atmosphere"`, on layer **9**, carrying `Transform`, `MeshFilter`, `MeshRenderer` and one `MonoBehaviour` of
scriptId **`6BC69BCE55E9D444B0588E4B1BF2B148`**. That scriptId has **5 instances corpus-wide**, one under each of
`Kerbin`, `Eve`, `Duna`, `Laythe`, `Jool` (`assetprobe ancestry`), and none elsewhere — not on `Sun`, which by
curves 1 and 8 has an atmosphere in the physics data (§6 Q6), and not on any vacuum body.

| | value | evidence |
|---|---|---|
| Shell mesh | `GeoSphere01` (16,002 vertices, AABB extent 1000) on 4; `Jool`'s shell uses the same external sphere as its own body mesh | `subtree`, `meshone` |
| Shell `localScale` | **1.0** on 4 of 5; **1.025** on `Laythe` | `subtree` |
| Shell material | **one `Material`, shared by all 5**: `sharedassets9.assets` pathId 635, named `"AtmosphereFromGround"`, shader → `resources.assets` pathId 286 = `AtmosphereFromGround` (`27` §1.3) | `rendererhex` ×5, `matone` |

**Consequence [C]:** the shell is serialized at the body's own scaled radius (the parent's scale already maps the
1000-unit sphere to `R/6000`, `14` §7.16), i.e. ×1.0 of the surface on four bodies and ×1.025 on one. It does **not**
encode the physics `atmosphereDepth` (§3.3), which would need ×1.117 (`Kerbin`, 70 km over 600 km), ×1.129 (`Eve`),
×1.156 (`Duna`), ×1.100 (`Laythe`), ×1.033 (`Jool`). A visual outer radius tied to the physics depth, if the
original has one, is set at run time `[H]`; nothing in the files carries it. 1.025 is the outer/inner ratio of the
published sample (outer 10.25 / inner 10) and of the stale material values below (100 / 97.5 = 1.0256) — a
convention, not this body's depth `[P]`.

**The ground-view and space-view shaders are not split by material.** Of **1,149** `Material` objects in the player
files, exactly **1** uses any of `AtmosphereFromGround`, `AtmosphereFromSpace`, `GroundFromSpace` or
`Terrain/GroundFromSpace` (`assetprobe matsbyshader resources.assets 280,286,291,309`): the shared shell material,
on `AtmosphereFromGround`. `AtmosphereFromSpace` has **no** material in the player files, so whatever binds it does
so at run time — `[C]` for the absence, `[H]` for the mechanism. The shell seen from orbit is therefore, as
serialized, drawn with the shader named "from ground". (Bundle materials were not scanned; no bundle carries either
atmosphere shader, `27` §1.2.)

### 9.2 The shared material's saved values are a stale, inconsistent set **[C for values; [P] that they are overwritten]**

`matone sharedassets9.assets 635`, every saved scalar (colours all zero except the alpha of `_OffsetTransform` and
`_SunColor`, which is 1):

```
_fInnerRadius 97.5      _fInnerRadius2 97500     _fOuterRadius 100      _fOuterRadius2 10000
_fCameraHeight 99       _fCameraHeight2 81000    _fScale 0.17740637     _fScaleDepth 0.25
_fScaleOverScaleDepth -1.3754867                 _fKrESun 5.382145      _fKmESun 2.197278
_fKr4PI 2.8825996       _fKm4PI 9.576667         _G -0.85               _G2 9989
_Samples 2.5514035      _Exposure 0  _fExposure 0  _SkyBloomThreshold 0  _lightDot 0
_fCamHeightUnderwater 0  _underwaterOpacityAltBase 0  _underwaterOpacityAltMult 0
_cInvWaveLength (0,0,0,0)  _v4CameraPos 0  _v4LightDir 0  _underwaterColorStart/End 0
```

The property names pair a quantity with its square (`…Radius` / `…Radius2`, `_fCameraHeight` / `…2`). **Only 1 of 3
pairs is self-consistent** (100² = 10000; 97.5² = 9506 ≠ 97500; 99² = 9801 ≠ 81000); `_fScaleOverScaleDepth` is
negative where its name says scale ÷ scale depth (0.177 / 0.25 = 0.71); `_Samples` is non-integral. Two of the saved
names (`_Exposure`, `_SkyBloomThreshold`) are not properties of the current shader at all (`27` §1.3) — fossils of an
earlier revision (`06` §4). Read together, these are leftover authoring values, not a parameter set, and the
camera/light inputs a view-dependent shader needs are zero. **An implementation must not take them as per-body
data** — they are shared by all five bodies anyway. That the original overwrites them at run time is `[P]`: it is the
only reading under which one shared material draws five differently-coloured atmospheres.

### 9.3 Per-body data on the shell component — a wavelength colour **[C structure; [P] meaning]**

The component's custom data is **260 bytes on 5 of 5**, and `diffcustom` finds it constant except for three runs:
`+48..+59`, `+62..+63`, `+252..+255`. Every non-zero word (`assetprobe atmovisual`, part B):

| Body | `+48` R | `+52` G | `+56` B | `+60` A | `+252` |
|---|---|---|---|---|---|
| `Kerbin` | 0 | 0 | 0 | 0 | 0 |
| `Eve` | 0.449885 | 0.514925 | 0.347322 | 1 | 0 |
| `Duna` | 0.509466 | 0.588403 | 0.643137 | 0 | **1.035** |
| `Laythe` | 0.843284 | 0.668219 | 0.498304 | 0 | 0 |
| `Jool` | 0.674510 | 0.596078 | 0.850980 | 0 | 0 |

Constant on all five: `+156` = 2.5, `+208` = 10, `+220` = 1, `+228` = 0.001 (`float32`), `+248` = `int32 1`. Every
other 4-byte word — all of `+0..+47` and `+64..+155` among them — is **zero on all five**.

**`+48` is a `Color` of per-channel wavelengths, in micrometres [P].** Three tests, none of which uses body identity
during extraction:

1. *Range.* All twelve non-zero channels lie in 0.347–0.851, the visible band in µm (0.38–0.75) widened slightly —
   the unit the published model's wavelength uses, and the one the shader's `_cInvWaveLength` ("Inverse
   WaveLength", `27` §1.3) implies.
2. *Inverse, not direct.* Under λ⁻⁴ (the published model's scattering weight, and what "inverse wavelength"
   names), the channel that scatters most is the one with the **smallest** λ. Normalised λ⁻⁴ (R, G, B):
   `Laythe` (0.12, 0.31, **1.0**) blue; `Duna` (**1.0**, 0.56, 0.39) red; `Jool` (0.61, **1.0**, 0.24) green;
   `Eve` (0.36, 0.21, **1.0**) blue with red second, i.e. violet. Each matches that body's publicly known,
   player-observable sky/limb tint — **4 of 4** — and the direct reading (largest channel dominant) gets all 4
   wrong (`Laythe` red, `Duna` blue, `Jool` purple, `Eve` green). This is why it is not a display colour.
3. *Authoring grain.* `Jool`'s triple is exactly (172, 152, 217)/255; the other three are not 8-bit values, so they
   were typed as numbers rather than picked from a swatch — consistent with a physical parameter `[H]`.

The alpha is 1 on `Eve` and 0 elsewhere; no evident meaning `[H]` (a wavelength has three channels).

**`Kerbin`'s wavelength is stored as (0, 0, 0, 0)** — a byte fact `[C]`. Read literally that is a zero wavelength,
which no scattering weight survives, yet the home body's sky is visibly blue; its effective wavelength comes from
somewhere the files do not show — a run-time default or override `[H]`. The published sample's default
(0.650, 0.570, 0.475) is the obvious candidate and is **not** evidenced here. An implementation needs a
project-chosen value for the home body and should record it as one.

**The five constant fields are not identified [H].** Against the shader's input names, plausible but unproven
readings are ESun = 10 (`+208`) and Km = 0.001 (`+228`), both typical of the published model, and `+248` a `bool`
enable flag plus padding. Nothing in the corpus varies them, so nothing tells candidates apart (`05` §6, "a constant
is not a mask"). The 23 zero words in `+64..+155` and the 12 in `+0..+47` (room for four null 12-byte `PPtr`s,
`[H]`) are equally undecidable. **Notably absent: any field that varies with the physics `atmosphereDepth`** (§3.3),
and any per-body Kr, Km, g or scale depth — on this component every such slot, if it exists, holds the same value
or zero on all five bodies.

**`Duna`'s `+252` = 1.035** is the only other per-body value. It is not the physics depth ratio (1.156) and not
`Duna`'s shell scale (1.0); a ×1.035 on some radius or intensity is the plain reading, `[H]`.

### 9.4 A second per-body colour on `CelestialBody` — not atmosphere-specific **[C structure; [H] meaning]**

`CelestialBody` (`15`, scriptId `336B6C21…`) carries, after curve 8, an `int32 8` followed by eight non-decreasing
`float32` altitudes starting at 0 (`Kerbin`: 0, 30,000, 30,000, 60,000, 120,000, 240,000, 480,000, 600,000 m —
plausibly the time-warp altitude limits, `[P]`, not used here). The `atmovisual` part-A locator finds that array by
its value properties alone, **exactly once on 17 of 17 bodies**. Immediately after it sits a `float32[4]`:

| Body | R | G | B | A | ×255 |
|---|---|---|---|---|---|
| `Kerbin` | 0.243137 | 0.250980 | 0.254902 | 1 | (62, 64, 65), exact |
| `Eve` | 0.223535 | 0.194325 | 0.305882 | 1 | (57.0, 49.6, 78) |
| `Duna` | 0.323529 | 0.220171 | 0.173659 | 1 | (82.5, 56.1, 44.3) |
| `Laythe` | 0.187128 | 0.239393 | 0.305882 | 1 | (47.7, 61.0, 78) |
| `Jool` | 0.075482 | 0.208955 | 0.068612 | 1 | (19.2, 53.3, 17.5) |
| `Eeloo`-owning object | 0.074627 | 0.074627 | 0.074627 | 1 | grey |
| `Tylo` | 0 | 0 | 0 | 1 | black, opaque |
| the other 10 (incl. `Sun`) | 0 | 0 | 0 | 0 | — |

All five atmosphere bodies carry a dark, non-zero, opaque colour whose hue matches the body's tint (`Duna` red,
`Jool` green, `Eve` violet, `Laythe` blue, `Kerbin` near-neutral) — **5 of 5** — but two airless bodies carry one
too, so it is **not** an atmosphere-only field. Low intensity (every channel ≤ 0.33) and presence on airless bodies
fit an ambient-light tint better than a sky colour `[H]`. Recorded because an implementation looking for "the body's
atmosphere colour" will find this one and should not assume it is the sky. The word that follows (`int32` 382 /
191 / 191 / 955 / 1337 on `Kerbin` / `Eve` / `Duna` / `Jool` / `Sun`, 0 elsewhere) looks like the count of a
following array; not decoded.

### 9.5 Not atmosphere: the two other scaled-space components

The scaled-space body roots also carry scriptIds `1DC32390…` (52-byte custom data, **16** instances, four varying
bytes) and `EB0F305B…` (36 bytes, 7 instances, constant). Both sit on airless bodies too (`14` §7.12 already lists
them as shared across bodies), so neither is atmosphere data. Not decoded further.

### 9.6 Summary — what an implementation can take from the files

| Per body | Source | Label | Used by plan 240 as |
|---|---|---|---|
| Has a visual atmosphere shell | presence of the `6BC69BCE…` child (5 bodies; **not** `Sun`) | `[C]` | `BodyRecord.AtmosphereVisual` is set, and `AtmosphereShell` is created under the body's spin transform |
| Scattering wavelengths (R, G, B), µm | shell component `+48` | `[C]` values, `[P]` meaning; **`Kerbin` stored as zero** | RGB 1/λ⁴ in the shader. A zero triple takes the project fallback 0.68 / 0.59 / 0.44 µm (`UsedFallbackWavelengths`; the published 0.650 / 0.570 / 0.475 was tried first and gave yellow, not orange, sunsets; plan 305 moved green from 0.55 to 0.59, which kept the noon horizon from leaning teal, and added a green-only absorption term, `AtmosphereRules.OzoneAbsorptionGreen`, that keeps the low sun orange) |
| Shell scale relative to the body | shell `Transform` (1.0; `Laythe` 1.025) | `[C]`; not the physics depth | **Not used.** The shell's scale is the top-of-atmosphere ratio `(R + atmTop) / R` from the physics `atmTop` |
| `Duna` extra factor 1.035 | shell component `+252` | `[C]` value, `[H]` meaning | **Not used** |
| Constants 2.5 / 10 / 1 / 0.001 / 1 | shell component | `[C]` values, `[H]` meaning; identical on all 5 | **Not used** as constants. The project's own values take their place (next row) |
| Kr, Km, ESun, g, scale depth, samples per body | **not stored per body**; the shared material holds one stale set (§9.2) | `[C]` for the absence | **Project choices**, not decoded, tuned against noon and sunset captures (plan 240): Kr 0.02, Km 0.0005, ESun 10, sky g −0.85, haze g −0.75, scale depth 0.12, 5 samples, tone-map exposure 1.2, view-path extinction ×0.3 with the sun high blending to ×2.0 with the sun at the horizon (a stand-in for multiple scattering), and a sun halo (intensity 6, cosine power 600); the published O'Neil defaults (Kr 0.0025, Km 0.0010, g −0.95, scale depth 0.25) were the starting point; Kr and Km scaled per body by `DensityScale` = (sea-level pressure / 101.325 kPa) x (atmTop / 70 km), clamped 0.05–2. Marked as such on `BodyAtmosphereVisual` and `AtmosphereShell` |
| Visual outer radius vs physics depth | not stored | `[C]` absence; relation at run time `[H]` | The **physics** `atmTop` (`AtmosphereTopAltitude`, §3.3), so the shell matches the flight model. Checked in the Editor (plan 240 §Verification results): the limb fades out at this radius with no visible edge |
| Body colour (ambient?) | `CelestialBody`, after the altitude array | `[C]` values, `[H]` meaning; not atmosphere-specific | **Not used** |

**Plan 240 (2026-10-14).** The renderer is a project-authored single-scattering shader. It takes only the
wavelength triple from the install, plus the project choices above. It never binds or imitates the install's
`AtmosphereFromSpace` or `AtmosphereFromGround` programs, and it does not read the shared material's saved values (§9.2).

**Open, all behavioural:** (1) the home body's effective wavelength triple; (2) the visual outer radius against
`atmosphereDepth` — photograph the limb from orbit at a known altitude; (3) what binds `AtmosphereFromSpace`, and
when; (4) the meanings of the five constants and of `Duna`'s 1.035; (5) whether the `CelestialBody` colour of §9.4 is
an ambient tint.

### 9.7 Measurements and tooling

| Measurement | Value |
|---|---|
| Shell component (`6BC69BCE…`) instances / bodies owning one | 5 / 5 (`Kerbin`, `Eve`, `Duna`, `Laythe`, `Jool`) |
| Shell custom-data length | 260 bytes on 5 of 5 |
| Shells sharing the single material pathId 635 | 5 of 5 |
| Player-file materials using any of the four atmosphere / ground-from-space shaders | 1 of 1,149 |
| Non-zero wavelength triples whose smallest-λ channel matches the known tint | 4 of 4 (`Kerbin` stored zero) |
| Same, under the direct (largest-channel) reading | 0 of 4 |
| Shared-material square pairs self-consistent | 1 of 3 |
| `CelestialBody` instances where the altitude-array locator hits exactly once | 17 of 17 |
| Bodies with a non-zero colour after that array | 7 of 17 (5 atmosphere bodies, the `Eeloo` owner, `Tylo` alpha only) |

```
dotnet run --project analysis-tools/assetprobe -c Release -- <KSP_x64_Data-path> atmovisual
dotnet run --project analysis-tools/assetprobe -c Release -- <KSP_x64_Data-path> ancestry 6BC69BCE55E9D444B0588E4B1BF2B148
dotnet run --project analysis-tools/assetprobe -c Release -- <KSP_x64_Data-path> diffcustom 6BC69BCE55E9D444B0588E4B1BF2B148
dotnet run --project analysis-tools/assetprobe -c Release -- <KSP_x64_Data-path> matone sharedassets9.assets 635
dotnet run --project analysis-tools/assetprobe -c Release -- <KSP_x64_Data-path> matsbyshader resources.assets 280,286,291,309
dotnet run --project analysis-tools/assetprobe -c Release -- <KSP_x64_Data-path> subtree sharedassets9.assets <scaled-root-pathId> 2
```

`atmovisual` (new, `AtmoVisual.cs`) prints part A (§9.4) and part B (§9.3). `matone` and `matsbyshader` (new, in
`Material.cs`) print one material's saved properties, and every material bound to the given shader objects.
