# Atmosphere Data — `CelestialBody`'s Atmospheric Fields

**Status:** draft 2 — closes `15-celestial-body-data.md` §8 item 6, which recorded a concrete but unconfirmed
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
The altitudes are compressed (the layer breakpoints land at roughly a quarter of their real-world heights,
consistent with a body of about a tenth Earth's radius), but the temperatures are the ISA's own numbers.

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

`N2` equals curve 1's own `N` only for `Kerbin` (9 = 9); the other four show curve 2 with a uniform `N2=4`
against curve-1 `N` values of 6, 6, 7, 8 — so curve 2 is not simply curve 1's own altitude breakpoints
re-expressed in different units, even setting the domain difference aside. Whether the two curves are combined
by simple addition, and whether the independent variable really is latitude, solar angle, local time, or
something else that happens to also range 0–90, are not decidable from the bytes and are recorded as open
(§6 Q1). What *is* now closed: the encoding (§3.1's `Keyframe` layout, re-confirmed independently on this
curve), the full numeric content for all five bodies (§5.1), and two of the three candidate readings draft 1
declined to choose between (fixed-altitude and sea-level-pressure, both refuted; §5.2/§5.3).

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
4. **Whether a pressure-against-altitude curve is stored at all** — **narrowed by elimination, not answered.**
   Sea-level pressure is a scalar and the temperature profile is a curve; the second `AnimationCurve` (§5) is
   now fully read across all five bodies and its time axis (fixed 0–90, independent of `atmosphereDepth`) and
   value axis (no clean relationship to sea-level pressure, §5.3) both behave in ways a pressure-vs-altitude
   curve would not — so **this specific curve is probably not the answer to Q4**, which redirects rather than
   closes the question. A stored pressure curve, if one exists, must lie elsewhere in the object (the region
   `P` onward is now fully accounted for by §2–§5's fields; nothing past curve 2 has been examined, §5.4) or
   may genuinely not be stored, computed instead from pressure, molar mass, adiabatic index and temperature —
   all four of which are now in hand, which remains a reason it might not need storing.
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
