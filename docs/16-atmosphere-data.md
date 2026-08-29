# Atmosphere Data — `CelestialBody`'s Atmospheric Fields

**Status:** draft 1 — closes `15-celestial-body-data.md` §8 item 6, which recorded a concrete but unconfirmed
lead in a region "full of overlap artefacts that were never carefully separated into real fields". The region
is now fully explained: three `double` physical constants followed by a Unity `AnimationCurve` whose
`Keyframe` records are **28 bytes** long. That stride is the entire reason the earlier scans produced noise —
every 8-byte-aligned `double` read and most `float32` reads across a 28-byte-strided array land inside a field
boundary. Sea-level pressure, mean molar mass, adiabatic index, the full temperature-against-altitude curve,
and the atmosphere's outer altitude are decoded for all five atmosphere-bearing bodies and cross-checked
against two independent external references: published, player-observable game figures, and the real-world
International Standard Atmosphere. **Not** closed: the second `AnimationCurve` that follows the temperature
curve (located and delimited, purpose unidentified), and the fields preceding sea-level pressure.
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

**The 12 bodies with no atmosphere are the negative control** and behave as one: `15` §2's table shows their
`CelestialBody` objects at 1,248–1,252 bytes of own data, far too small to contain this block at all, against
2,036–17,712 for the five that do. The block's presence tracks atmosphere-bearing exactly, without needing a
flag to be decoded.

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

## 5. The second `AnimationCurve` — located, delimited, not identified **[C for the structure, none offered for the meaning]**

Immediately after `atmosphereDepth`, a second `AnimationCurve` begins with the identical encoding: a count at
`P+72+28N`, then 28-byte keyframes. For `Kerbin` the count is 9 and the first two keyframes are:

| # | `time` | `value` |
|---|---|---|
| 1 | 0 | 17 |
| 2 | 10 | 12 |

The `time` axis is plainly **not** altitude in metres — a step from 0 to 10 rules that out — so this is a curve
over some other variable. **No interpretation is offered.** Several are available (a latitude or solar-angle
temperature bias, a per-altitude multiplier expressed in different units, a pressure curve in other units) and
the data does not distinguish between them; guessing here would be exactly the failure `04` §4 prohibits.
What *is* established is that the encoding is the same, so a loader can consume it correctly without knowing
what it means, and that the region is bounded rather than open-ended.

---

## 6. Open questions

1. **The second `AnimationCurve`'s meaning** (§5). Structure known, semantics not. Settling this needs
   behavioural observation — vary the candidate independent variable in-game and see whether the measured
   quantity follows this curve — not further byte analysis.
2. **The six `int32`s between the adiabatic index and the curve** (`P+24` … `P+44`, reading `0,0,0,0,1,0`).
   Constant across all five bodies, so the corpus offers no variation to reason from. A `1` among zeros is
   plausibly a serialized `bool`, `[H]`; which one is undecidable here.
3. **The fields immediately preceding sea-level pressure.** `Laythe` reads a `double` of `282` at `P−8` and
   `Eve` a `float32` of `3.8984375` at `P−8`; the region between the third `#autoLOC_*` key (`15` §3) and `P`
   has not been walked. It is bounded and reachable with the same method used here, just not yet done.
4. **Whether a pressure-against-altitude curve is stored at all.** Sea-level pressure is a scalar and the
   temperature profile is a curve; no pressure curve has been identified. It may be the §5 curve, may lie
   further into the object, or may be computed from pressure, molar mass, adiabatic index and temperature —
   all four of which are now in hand, which is itself a reason it might not need storing.
5. **Whether `atmosphereDepth` is genuinely a separate field** (§3.3) or the tail of a structure whose other
   members happen to be zero. Checked on one body only.

---

## 6.1 Implementation-phase note, not a research finding

`sim/Aero/StockAtmosphere.cs` (Periapsis implementation, `docs/plans/019-atmosphere-and-drag.md`)
had to ship *some* pressure/density-vs-altitude model despite Q1/Q4 above being open. It
deliberately does **not** use this document's temperature curve to drive that model — whether
stock physics does that at all is exactly what Q1/Q4 leave unsettled, and a user review of an
earlier draft of that plan specifically flagged the risk of assuming it does. Instead it computes
sea-level density once (ideal gas law, using only the curve's altitude-zero keyframe — a single
confirmed point, not the curve's shape) and derives an altitude falloff from a named,
temperature-independent scale-height convention based only on `atmosphereDepth`, documented in
that type's own doc comment as a design choice pending resolution. The temperature curve is still
decoded and exposed (`Temperature(altitude)`) for a separate, genuine physics need (Mach-number
lookup) but is never consulted for pressure/density. This does not close Q1 or Q4; the tracked
follow-up is `Q-16-pressure-model` in `format-docs/observations/QUEUE.md` (P0 for that plan),
which needs an in-game behavioural observation, not more corpus reading.

## 7. Measurements

| Measurement | Value |
|---|---|
| `CelestialBody` instances carrying an atmosphere block | 5 of 17 |
| Bodies with no atmosphere block, by own-data size (1,248–1,252 bytes) | 12 of 17, no exceptions |
| Sea-level pressure values matching a published figure to every digit stated | **4 of 4 located** (`Laythe` not located) |
| Temperature-curve keyframe counts (`Kerbin`/`Laythe`/`Jool`/`Eve`/`Duna`) | 9 / 8 / 7 / 6 / 6 |
| Curves where `P+52+28N` lands exactly on `m_PreInfinity` | **5 of 5** |
| Keyframes whose `weightedMode`/`inWeight`/`outWeight` read `0`/`1/3`/`1/3` | all, across all five bodies |
| `m_PreInfinity` / `m_PostInfinity` / `m_RotationOrder` values | `2` / `2` / `4`, uniform across 5 of 5 |
| Home body temperature constants matching the real-world ISA exactly | **5 of 5** (288.15, 216.65, 228.65, 270.65, 214.65 K) |
| Top-of-atmosphere altitude confirmed against a published figure | 3 of 5 (`Eve`, `Jool`: sources returned pre-1.0 values) |
| Bodies whose mean molar mass equals the ISA molar mass of dry air (0.0289644) | 2 (`Kerbin`, `Laythe`) |
| Distinct atmospheric compositions across the five bodies | 3 |

---

## 8. Tooling

```
dotnet run --project format-docs/assetprobe -- <KSP_x64_Data-path> ancestry <scriptId-hex>
dotnet run --project format-docs/assetprobe -- <KSP_x64_Data-path> objfloats <filename> <pathId> <lo> <hi>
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
dotnet run --project format-docs/assetprobe -- <KSP_x64_Data-path> objfloats sharedassets9.assets 20668 400 720
```
