# Ground Facilities and Launch Sites — the home body's surface installations

**Status:** draft 2 — **new in draft 2:** `14` §7.17 decodes the `SerializedFile` externals table, which
closes §10 item 3 and **refutes §6's `[P]` reading of the 37 external facility meshes for 33 of them**. Only
**4 of 37** are engine-builtin primitives (`Sphere` ×3, `Quad` ×1, from Unity's own
`Library/unity default resources`); the other **33 of 37** are ordinary authored `Mesh` objects in
`sharedassets0.assets` — including one of 165,380 bytes and one of 133,844 bytes — and the reference reused
15 times, which §6 read as a tiny shared primitive, is research-complex architecture of 25,756 bytes. The
correction and its failure mode are recorded in place in §6. Draft 1's status text follows and is otherwise
unchanged except for the last sentence, amended below.

**Draft 1 status:** the scene-graph location, placement mechanism, geometry source, upgrade-tier structure
and launch spawn transforms of the home body's ground facilities are specified and corpus-validated. The chain
from a celestial body down to a concrete launch-pad spawn transform is closed end to end and every link is
evidenced: the home body's PQS `GameObject` (`14` §7.6) carries an eleven-member roster of static surface
objects; the `KSC`-named member of that roster carries a stored surface **direction vector** (§3, offset
`customLen − 256`, present on **44 of 45** instances of the component corpus-wide, with vector magnitude inside
±1.2 % of the owning body's independently-derived radius on **26 of 29** non-template instances and **exactly
equal** to it on 4); a child node of it names the space-centre prefab, whose eleven facility nodes sit at fixed
positions in metres in a local frame; each facility node references exactly **three** upgrade-tier building
prefabs; and the launch-capable facilities — and only those — carry spawn-marker transforms (**6 of 33** tier
prefabs, being exactly the 3 pad tiers and the 3 runway tiers). **Building geometry is scene-baked Unity `Mesh`
data, not the `.mu` container of `02`** — a clean, exhaustively-searched negative result (§6): **0 of 702**
`.mu` files in the reference install is a facility model, and **0 of 337** distinct facility `Mesh` names
matches any `.mu` basename. Separately, a second and simpler placement mechanism is fully decoded: the
expansion-era launch sites store **(latitude, longitude, altitude) as three consecutive `float64`s** (§4),
validated on **22 of 24** instances with both exclusions individually explained, and confirmed by an internal
oracle that needs no external input at all — one site also carries a Unity `Transform` position, and the two
independent mechanisms agree to **1 mm** in altitude and **7 decimal places** in longitude (§4.2). What is
**not** established: which horizontal axis of the space-centre-local frame is east (`[P]` only, §7.3), and the
meaning of most fields in the facility and destructible-building components. (Draft 1 also listed the identity
of the 37 externally referenced meshes here; that is now settled — §6's correction.)
**Derived from:** the same corpus as `14-planetary-scene-data.md` — the 39 files directly under
`KSP_x64_Data/` that are not `.resS`/`.resource` payload files (`globalgamemanagers`,
`globalgamemanagers.assets`, `level0`–`level17`, `resources.assets`, `sharedassets0.assets`–
`sharedassets17.assets`) — plus, for §6's negative result, the **702** `.mu` files under `GameData/`. Reference
install, Steam build `03190`.
**Deliberately not consulted:** the game's own scene-loading, facility-upgrade or launch code. Every layout
claimed below was derived from the bytes of the shipped scene files. Unity's own engine classes
(`GameObject`, `Transform`, `MeshFilter`, and the collider/renderer class IDs) are taken from the same public
third-party sources `14` §7.5/§7.9 already uses (AssetRipper `TypeTreeDumps`, exact version match for
`2019.4.18f1`) and are labelled accordingly; the game-authored `MonoBehaviour`s have no public schema at all
and are treated exactly as `14` §7.6 treats PQS — located by `scriptId` recurrence, read by statistics over
every instance.

Confidence labels as in `04-specification-standard.md`. Node, component and asset names are **data literals**
quoted verbatim per `06-terminology.md` §2; role names are used in prose.

**A note on this document's filename.** `ksc` in `17-ksc-facility-data.md` is the shipped scene's own
`GameObject` name (`KSC`, §2.2) — a data-contract identifier, not one of the four things `CONTRIBUTING.md` §3
prohibits (the game's title, its abbreviation, the crew species name, a celestial body name). It is retained
because it is the only unambiguous handle for the installation this document is mostly about. Prose throughout
says "the space centre".

---

## 1. Role, and what this document adds to `14`

`14-planetary-scene-data.md` specifies the container (`14` §3–§5), the engine base classes (`14` §7.5, §7.8,
§7.9, §7.11), and the PQS sub-component family that generates and shades terrain (`14` §7.7, §7.13–§7.15).
Two of its findings are the direct starting points here:

- `14` §7.6 located the home body's PQS `GameObject` by `scriptId` recurrence.
- `14` §7.14.6 observed, without pursuing it, that components on nodes named `KSC`, `KSC2`,
  `IslandAirfield`, `Pyramid`, `Sagan`, `_Crater1`, `_Crater2` reference **higher-precision local elevation
  decals** (1024×1024, `bpp = 2`), layered over the global 1-byte map. That section's item 3 called these
  "launch sites" and stopped there.

This document takes the same node names as the entry point and answers what the *installations themselves* are:
where they hang, how they are placed on the sphere, what their geometry is made of, how upgrade tiers are
represented, and where a vessel is put at mission start. It does **not** revisit the terrain-decal mechanism —
that is `14` §7.14.6's, and nothing here contradicts it.

The two documents partition cleanly: `14` covers everything reached from a PQS instance *through the PQS mod
chain*; this covers everything reached from the same PQS `GameObject` *through `Transform.m_Children`*.

---

## 2. Where the ground facilities live **[C]**

### 2.1 The home body's static-surface-object roster **[C]**

Walking `Transform.m_Children` (`14` §7.9) down from the home body's layer-15 PQS `GameObject`
(`sharedassets9.assets` `pathId = 5915`, name `Kerbin`) gives **33 direct children**, which partition into
three groups with no remainder:

| Group | Count | Members |
|---|---|---|
| PQS sub-components (`14` §7.14–§7.15) | 12 | `_HeightNoise`, `_Material_ModProjection`, `_LandClassOcean`, `_Material_AerialPerspective`, `_Material_SurfaceQuads`, `_PQSROCControl`, `_TextureAtlas`, `_Height`, `_CoastlineLOD`, `_CelestialBody`, `_Material_SunLight`, `QuadMeshColliders` |
| the ocean PQS (`14` §7.6) | 1 | `KerbinOcean` (layer 4) |
| **surface installations and anomalies** | 20 | `KSC`, `KSC2`, `IslandAirfield`, `Monolith00`–`02`, `Randolith`, `Pyramids`, `UFO`, `Anniversary1`, `Anniversary2`, 5 × `CommNetDish`, `Crater_Launch_Site`, `MahiMahi_Launch_Site`, `Cove_Launch_Site`, `GlacierLake_Launch_Site` |

The third group is this document's subject. Every member of it carries at least one of three game-authored
`MonoBehaviour` families, and the split between them is the first structural finding:

| `scriptId` | Instances corpus-wide | What carries it |
|---|---|---|
| `0C1973EC2A24A94F288A1D3586AE9978` | **45** | static surface objects and installations placed by a stored direction vector (§3) |
| `D112EBFB312D21BFA3E1535C09C9EA98` | **24** | objects placed by a stored (lat, lon, alt) `float64` triple (§4) |
| `6A102EB8F4CA19603AA13FC80EF65F8A` | **8** | named surface locations (§2.3) |

**These are two genuinely different placement mechanisms, not one mechanism read two ways** — `[C]`. The
`0C1973EC` family stores a `float32` direction vector and leaves its `GameObject`'s `Transform` at the origin;
the `D112EBFB` family stores `float64` geodetic coordinates. The evidence that they are distinct is that no
`GameObject` in the corpus carries both, and that each admits a corpus-wide validation the other fails (§3.1
vs §4.1).

### 2.2 Two `GameObject`s named `KSC`, and the link between them **[C]**

The name `KSC` matches exactly **3** `GameObject`s corpus-wide, **two of them in `sharedassets9.assets`**
(the third is `level5`'s scene stub, §2.4), and confusing the two is the first trap here. They are
distinguished by structure, not by name:

| `pathId` | Layer | Active | Parent | Components | Role |
|---|---|---|---|---|---|
| `5898` | 15 | yes | `Kerbin` (the PQS `GameObject`) | `0C1973EC` (512 B), `C05DC8FF` (152 B), `6A102EB8` (96 B) | the **placement** node: carries the site's surface position (§3), the terrain decal (`14` §7.14.6) and the display name |
| `5726` | 15 | **no** | `Kerbin` | `C8A42CDACF1AE24A9697BB2C405CF2CC` (728 B, 696 B own) | the **prefab template**: 14 children, of which 11 are facility nodes; `m_IsActive == false`, i.e. not instantiated |

**The link between them is in the data, not inferred** — `[C]`, and the reverse-reference scan that found it is
the technique `14` §7.10's correction identifies as the one that works. Node `5898` has four children:

```
"KSC" (pathId 5898)                    localPos (0,0,0)
  "SpaceCenterMarker"                  localPos (-307.3043, 24.78309, 51.86086)   + MonoBehaviour B02F9F29 (64 B)
  "DestructionCollider"  layer 1       localPos (-12.3914, 0, -13.93628)          + SphereCollider
  "SpaceCenter"                        localPos (0,0,0)                           + MonoBehaviour 126E5F3B (80 B)
  "CommNetNode"                        localPos (0, 20, 0)
```

Running the reverse lookup (`refsto`, `14` §10) for `pathId 5726` returns **exactly one** referrer
corpus-wide: the `126E5F3B` component on the `SpaceCenter` child of node `5898`, with the `PPtr` at
`customDataStart + 4`. That closes the chain

> home body PQS → `KSC` (5898, positioned) → `SpaceCenter` → `KSC` (5726, prefab) → facility nodes → tier prefabs

with no unexplained step.

**`126E5F3B` is a generic prefab-instantiation component, not a space-centre-specific one** — `[C]`. It has
**77** instances corpus-wide: **1** on `SpaceCenter`, and **76** on nodes named `wreck` or `Wreck` inside
building prefabs (§8). One component type, two uses: "instantiate this prefab as my child." The
`wreck` count matters again in §8.

### 2.3 Named surface locations: 8 instances, all on the home body **[C]**

`6A102EB8F4CA19603AA13FC80EF65F8A` carries two aligned strings (`14` §2's encoding) — a raw display name and
a localization key — and nothing numeric. **All 8 instances corpus-wide**, resolved to their body by the
ancestor walk (`14` §7.14's `ancestry`):

| Owner `GameObject` | Body | First string (data literal) |
|---|---|---|
| `KSC` | `Kerbin` | `KSC` |
| `KSC2` | `Kerbin` | `Kerbin: Baikerbanur` |
| `CommNetDish` | `Kerbin` | `Kerbin: Mesa South` |
| `CommNetDish` | `Kerbin` | `Kerbin: Nye Island` |
| `CommNetDish` | `Kerbin` | `Kerbin: North Station One` |
| `CommNetDish` | `Kerbin` | `Kerbin: Crater Rim` |
| `CommNetDish` | `Kerbin` | `Kerbin: Harvester Massif` |
| `MobileLaunchPad` | *(prefab root, no body)* | `MobileLaunchPad` |

Each also carries a second string of the form `#autoLOC_600NNNN`, the localization-table key already
documented in `12-moddability.md`'s vocabulary. **Every named location is on the home body — 7 of 7 that hang
under a body at all.** No other body in the corpus has one. That is the cleanest available statement of the
scope question "are there ground facilities elsewhere": for *named, launch-relevant* locations, no.

### 2.4 Three level scenes hold a space-centre hierarchy **[C]**

Three of the 18 `level*` files contain their own `KSC`/`SpaceCenter` subtree, each a lightweight stand-in
rather than a copy of the real thing:

| File | Root | Contents |
|---|---|---|
| `level5` | `SpaceCenterScene` → `KSC` | 10 facility child nodes, each with one `MonoBehaviour` of a **facility-specific** `scriptId`, no geometry and no children |
| `level10` | `VABscenery` → `SpaceCenter` | 5 facility stubs, plus a single `ksc_terrain` mesh node under `Background` |
| `level11` | `SPHscenery` → `SpaceCenter` | 6 facility stubs, plus `ksc_terrain` under `background` |

`level5`'s per-facility components are one distinct `scriptId` each (`E533CFBD…` on `Administration`,
`6105CED8…` on `AstronautComplex`, `0B8BDC29…` on `SPH`, `668797E0…` on `VAB`, …) with the single exception
that `Runway` and `LaunchPad` **share** `C19746A45389320CA69404C6DE30A7EE` at 212 and 228 bytes. Reading that
component's payload finds only aligned strings — `LaunchPad` / `Runway` plus two `#autoLOC_` keys — and no
numeric field of any kind. **The launch-capable facilities are the two that share a component type**, which is
independent corroboration of §7's spawn-marker result arrived at from a completely different direction: the
same two facilities, found by component-type sharing rather than by marker-node presence.

`level10`/`level11` are the two vessel-editor scenes; their `ksc_terrain` node is a single
`MeshFilter`+`MeshRenderer` backdrop, not the real terrain. **No coordinate of any kind occurs in these three
scenes** — a corpus scan of all 20 `MonoBehaviour`s in `level5` for the §4 coordinate signature returns 3
hits, all three on `SpaceCenterScene` and all three the float32-widened-to-double artefact pattern
(`0.0078125`, `32.0000076`) that `14` §7.15.3 already characterises as this corpus's standard false positive.

---

## 3. Placement mechanism 1: a stored surface direction vector **[C]**

### 3.1 Layout, and the offset oracle **[C]**

`0C1973EC2A24A94F288A1D3586AE9978`, 45 instances, own-data lengths 312 / 336 / 360 / 372 / 480 bytes. The
component carries a leading aligned string, so **absolute offsets shift between instances** — the trap `14`
§7.15 records. The field is located by scanning every 4-byte-aligned offset for three consecutive `float32`
forming a vector whose magnitude lands in a planetary-radius band, then looking at where the hits recur
**relative to the object's end**:

```
customLen − 256   float32   x
customLen − 252   float32   y      -- the polar component
customLen − 248   float32   z
```

| Check | Result |
|---|---|
| Instances with ≥1 candidate triple with `1e4 ≤ |v| ≤ 1e7` | **44 of 45** |
| Candidates at offset `customLen − 256` | **44** |
| Candidates at the neighbouring offsets `−260` / `−252` / `−248` (sliding-window shadows of the same three floats) | 43 / 43 / 1 |

**The oracle is the magnitude, and it is external to this scan.** The vector's length should be the owning
body's radius if it is a surface position — and body radius was derived independently, from a different
component, in `15-celestial-body-data.md` §4. Labelling each instance by the body it hangs under (the ancestor
walk of `14` §7.14) and dividing:

| Cohort | Result |
|---|---|
| Instances at `−256`, excluding the 15 `Randolith` template copies (below) | 29 |
| Of those, `|v| / R` within ±1.2 % of the owning body's radius | **26 of 29** |
| Of those, `|v| / R` **exactly** 1.000000 | **4** — `Anniversary1`/`Kerbin` = 600,000; `Anniversary7`/`Laythe` = 500,000; `Anniversary3`/`Eeloo` = 210,000; `Anniversary6`/`Dres` = 138,000 |

Four instances whose vector length equals, to every printed digit, a radius that was measured from an entirely
different component on an entirely different `GameObject`, is not something a coincidental byte pattern
produces. That is what promotes the offset and the field's meaning to `[C]`, per `04` §2's "what result would
falsify this, and did I run it?" bar.

**The 15 `Randolith` instances are excluded as template copies, and the exclusion is itself evidence, not
convenience.** All 15 carry the *byte-identical* vector `(513856, −290549, −122798)`, which is also the vector
on `Monolith02`/`Kerbin`. One value shared verbatim across 15 instances that hang under 15 different bodies
cannot be a per-instance position; and the node's own name says the object is randomly sited. Reporting the
excluded set rather than dropping it silently follows `14` §7.14.1's `pqsbase` convention.

**Corrected by plan 346 (2026-10-18, §13.2): the residuals are explained, and the reasoning that left them open was wrong in one respect.** This section read the vector as *the* place of every instance. For the **eight Mun records
whose `Transform` position is body-sized** the vector is not the place at all (a flag 12 bytes before it says so; the `Transform` is), and for the rest only the vector's *direction* is. That is why a length is not a radius
for them, and why `DeadKraken`'s 1.2145 means nothing. What follows is the text as first written.

**The three residual exceptions are reported, not explained.** `RockArch00`/`01`/`02`, all under `Mun`, give
`|v| / R` = 0.1006, 0.1005, 0.1012 — a consistent factor of ten, not scatter, so a shared authoring convention
rather than three independent errors, but nothing in these bytes says which. `DeadKraken`/`Bop` gives 1.2145.
Since `Bop` is one of the two bodies `06` §3 describes as irregular, 21 % of a 65 km radius is not
self-evidently wrong, but it is not confirmed either. Both are open items (§10).

### 3.2 The geodetic reading and the axis convention **[C]**

```
r   = |(x, y, z)|
lat = asin(y / r)            -- degrees; +y is the north pole
lon = atan2(z, x)            -- degrees; measured from +x toward +z
alt = r − R                  -- metres above the body's datum radius (15 §4)
```

This is **not** assumed from Unity's own Y-up convention. It is fixed by the independent cross-check in §4.2
below, which uses a `GameObject` that carries *both* a `Transform` position and a stored coordinate triple, and
requires no external reference at all. The two candidate conventions (polar axis `y` versus polar axis `z`) are
distinguishable by that check, and only the `y`-polar reading survives it.

Applying it to the three installations on the home body:

| Owner | Stored vector | `|v|` | Latitude | Longitude |
|---|---|---|---|---|
| `KSC` | `(157000, −1000, −570000)` | 591,227.5 | **−0.096910°** | **−74.600388°** |
| `KSC2` | *(see `radialscan` output)* | 600,646.9 | **+20.582890°** | **−146.511590°** |
| `IslandAirfield` | `(186253.59, −16135.68, −570176.81)` | 600,043.6 | **−1.540920°** | **−71.909890°** |

All three land where the corresponding installations are known to be from ordinary play — the space centre
within a tenth of a degree of the equator, the secondary complex in the northern mid-latitudes at about
146.5° W, the airfield about 1.5° south at about 71.9° W. That agreement is corroborative rather than
decisive (§7.3 discusses why, and how far it can be pushed), but three independent sites agreeing on both sign
conventions at once is worth recording.

### 3.3 The terrain-decal component carries the same quantity — `[P]`, and it is not byte-identical

`C05DC8FF1BFE2755789E2FC8FB2A6240` — `14` §7.14.6's local-elevation-decal component, 2 instances, on `KSC` and
`IslandAirfield` — also holds a `float32` triple, at `customDataStart + 36`, immediately after the shared
PQS-sub-component header (`14` §7.14.1) and a `float64`. Its full consumed layout, read across both instances:

```
+0    header (14 §7.14.1)   -- sphere PPtr, flags, enabled, order (KSC: null/0/1/99999; IslandAirfield: {0,20628}/96/1/9999)
+24   int32                 -- 0 on both
+28   float64               -- 7500 (KSC) / 1200 (IslandAirfield)
+36   float32   x           -- 157000 / 186100
+40   float32   y           -- -3000  / -15810
+44   float32   z           -- -570000 / -570000
+48   float32               -- 220 / 110
+52   PPtr      -> the 1024x1024 bpp=2 elevation decal (14 SS7.14.6 locates this same PPtr at +52)
+64   float64               -- 70 / 200
+72   int32, +76 int32, +80 int32
+84   float64               -- 0 / -85
...   remainder consumed, several fields still unread (SS10)
```

The `PPtr` at `+52` resolving to exactly the asset `14` §7.14.6 independently reports at exactly that offset is
what anchors this layout; the triple at `+36` is then read by analogy with §3.1.

**Comparison against §3.1's vector for the same two sites — the honest result:**

| Site | §3.1 vector direction | §3.3 vector direction | Δlat | Δlon | Δ\|v\| |
|---|---|---|---|---|---|
| `KSC` | −0.09691°, −74.60039° | −0.29073°, −74.60039° | 0.1938° | **0.000000°** | 6.8 m |
| `IslandAirfield` | −1.54092°, −71.90989° | −1.51037°, −71.91859° | 0.0306° | 0.0087° | 224 m |

The longitudes agree exactly for the space centre (`x` and `z` are the *same* `float32` values in both
components) and to 0.009° for the airfield; the latitudes differ by up to 0.19°, about 2 km of surface
distance. So the two components hold **the same kind of quantity for the same site, offset from one another** —
which is what a decal centred on a region rather than on a structure would look like. Labelled `[P]`: the
reading is consistent and there is no competing interpretation, but the data cannot show *why* the decal centre
differs from the object origin, and no claim is made that it should be identical.

One shared value is worth flagging without theorising about it: `z = −570000` is the same `float32` in **4 of
4** of these triples across both components and both sites, even though the two sites are at different
longitudes and different radii. Recorded as an observation about how the scene was authored, not as a decoded
field.

---

## 4. Placement mechanism 2: (latitude, longitude, altitude) as three `float64`s **[C]**

### 4.1 Layout and corpus validation **[C]**

`D112EBFB312D21BFA3E1535C09C9EA98`, **24 instances** corpus-wide across `sharedassets0.assets` and
`sharedassets9.assets`, own-data lengths 384–480 bytes. Three consecutive `float64`s:

```
latitude    float64   degrees, [-90, 90]
longitude   float64   degrees, [-180, 180]
altitude    float64   metres above the body's datum radius
```

The absolute offset varies (96 / 100 / 104 …) because a variable-length name string precedes it, exactly as in
§3.1. **The locator is the joint value constraint**, which is the property `05` §3 calls for — a constraint
only one interpretation satisfies rather than one several share: first value inside ±90, second inside ±180,
third inside a habitable altitude band, and not all three integral.

| Check | Result |
|---|---|
| Instances | **24** |
| Instances with a triple satisfying the joint constraint | **22 of 24** |
| The 2 that do not, individually accounted for | **2 of 2** — see below |
| Sites whose triple appears in **two different files** with identical latitude and longitude | **4 of 4** |

**Both exclusions are explained, so the anomaly count is zero.** `Mohole` (on `Moho`) reads `(90, 0, 0)` — the
strict filter rejects it for being wholly integral, and a polar crater at exactly the north pole is the one
place where a real coordinate is integral. `MobileLaunchPad` reads `(0, 0, 0)` and is the one instance that is
a bare prefab root with no body ancestor at all — a relocatable pad, correctly carrying no fixed site.

**The cross-file duplication is strong independent corroboration.** Each expansion-era launch site appears
twice: once as a `*_Launch_Site` node under the home body's PQS in `sharedassets9.assets`, and once as a
set-dressing group root in `sharedassets0.assets`. **Latitude and longitude match to every printed digit on 4
of 4 sites**; altitude matches on **3 of 4** (`Crater` 163.7173, `GlacierLake` 70, `MahiMahi` 820) and differs
on 1 (`Cove`: 8 at the launch-site node, 500 at the set-dressing root). Two separately-authored records
agreeing to seven decimal places is not something a mis-read offset produces; the one altitude disagreement is
recorded as an open observation, not smoothed over — a set-dressing group and the pad it dresses need not sit at
the same altitude, but 492 m of difference is more than that explains.

### 4.2 The oracle: a `Transform` and a coordinate triple that must agree **[C]**

This is the strongest single result in the document and it requires no external reference of any kind.

`Crater_Launch_Site` is the one `GameObject` in this family whose Unity `Transform.m_LocalPosition` is **not**
the origin. Its `Transform` (three `float32`, `14` §7.9's layout) reads `(−593738.2, 87530.82, −3131.917)`.
Its `D112EBFB` component (three `float64`, §4.1) reads `(8.3862086, −179.6977726, 163.717265)`. Converting the
`Transform` position under §3.2's rule and a 600,000 m datum:

| Quantity | From `Transform` (`float32`, engine class) | Stored `float64` (game class) | Δ |
|---|---|---|---|
| latitude | 8.3862088° | 8.3862086° | **2 × 10⁻⁷ °** |
| longitude | −179.6977726° | −179.6977726° | **0** |
| altitude (`r − 600000`) | 163.7183 m | 163.717265 m | **1.0 mm** |

Two mechanisms with nothing in common — one an engine base-class field whose layout came from a public
type-tree dump, one a game-authored payload located by a value-range scan — agreeing to the float32 rounding
floor. This simultaneously confirms four things at `[C]`:

1. the `(lat, lon, alt)` field triple and its order,
2. the axis convention of §3.2 (`y` is the polar axis; longitude runs `atan2(z, x)`) — the `z`-polar
   alternative gives 12.87° / 179.997°, which matches nothing,
3. that `altitude` is measured from the body's datum radius, not from its centre and not from terrain,
4. that positions in this frame are body-fixed metres.

It is **1 of 4** sites where the check can be run at all — the other three `*_Launch_Site` transforms are at
the origin, so they are positioned at load time from the stored triple. The denominator is stated because `05`
§7 requires it, but a single agreement at this precision is not a sampling result.

### 4.3 The site roster **[C]**

| Owner `GameObject` | Body | Latitude | Longitude | Altitude (m) |
|---|---|---|---|---|
| `Crater_Launch_Site` | `Kerbin` | 8.3862086 | −179.6977726 | 163.7173 |
| `MahiMahi_Launch_Site` | `Kerbin` | −49.8023621 | −120.7655967 | 820 |
| `Cove_Launch_Site` | `Kerbin` | 3.7474767 | −72.2130985 | 8 |
| `GlacierLake_Launch_Site` | `Kerbin` | 73.5615270 | 84.2466198 | 70 |
| `CommNetDish` | `Kerbin` | 9.45 | −172.11 | 0 |
| `CommNetDish` | `Kerbin` | −59.59 | −25.87 | 0 |
| `CommNetDish` | `Kerbin` | 5.36 | 108.55 | 0 |
| `CommNetDish` | `Kerbin` | 63.095 | −90.08 | 0 |
| `CommNetDish` | `Kerbin` | −11.95 | 33.74 | 0 |
| `Mohole` | `Moho` | 90 | 0 | 0 |
| `MobileLaunchPad` | *(prefab)* | 0 | 0 | 0 |

Plus 9 instances in `sharedassets0.assets` on set-dressing group roots and individual props
(`ksp_pad_cylTank`, `NissenHut`, `NissenHut (1)`, `NissenHut (2)`, `ksp_pad_waterTower_Flare`, and four group
roots), which reuse the identical component to place props at their own per-prop coordinates — for example the
three `NissenHut` copies at latitudes 73.5675553 / 73.5674052 / 73.5676328, all within 30 m of the
`GlacierLake` site centre at 73.5615270. The mechanism is generic, not launch-site-specific.

**The five `CommNetDish` coordinates are all two-decimal round numbers while the four launch sites carry seven
decimals.** That is a shape observation, not a decode: the dishes were placed by typing coordinates, the launch
sites by reading them back from an authored transform. It is consistent with §4.2's finding that the launch
sites' triples were derived from `Transform` positions.

---

## 5. The facility roster and upgrade tiers **[C]**

### 5.1 The facility component: a fixed-cardinality tier array **[C]**

`842C23C19809C203793975D1088363E6`, **18 instances** — 9 under the space-centre prefab (`KSC`, `pathId 5726`)
and 9 under `SpaceCenter` stubs in the level scenes (§2.4). Each of the 9 real instances holds exactly
**three** `PPtr<GameObject>` references plus one `PPtr<Transform>` to its own `Facility` child. Read in one
pass (`facilitymap`, §12 — written specifically because `14` §7.12 records that hand-cross-referencing separate
command outputs produced wrong rows there):

| Facility `GameObject` | Tier 1 prefab | Tier 2 prefab | Tier 3 prefab |
|---|---|---|---|
| `VehicleAssemblyBuilding` | `VABLevel1` | `VABLevel2` | `VABLevel4` |
| `SpaceplaneHangar` | `SPHLevel1` | `SPHLevel2` | `SPHLevel3` |
| `LaunchPad` | `LaunchPadLevel1` | `LaunchPadLevel2` | `LaunchPadLevel4` |
| `Runway` | `RunwayLevel1` | `RunwayLevel2` | `RunwayLevel3` |
| `TrackingStation` | `TrackingStationLevel1` | `TrackingStationLevel2` | `TrackingStationLevel3` |
| `ResearchAndDevelopment` | `RnDLevel1` | `RnDLevel3` | `RnDLevel4` |
| `AstronautComplex` | `AstronautComplexLevel1` | `AstronautComplexLevel2` | `AstronautComplexLevel3` |
| `MissionControl` | `MissionControlLevel1` | `MissionControlLevel2` | `MissionControlLevel3` |
| `Administration` | `AdminLevel1` | `AdminLevel2` | `AdminLevel3` |

`1DA4B41FE0597984FB842C97BEA785A4`, **12 instances**, is the same idea for structures that are not upgradable
facilities. Two of its instances hold a 3-prefab array (`FlagPole` → `FlagPole_lvl1/2/3`; `Crawlerway` →
`CrawlerwayLevel1/2/4`); the other eight are the paved connectors between facilities (`AC_RnD`, `AC_SPH`,
`VAB_RnD1`, `VAB_RnD2`, `VAB_TS1`, `VAB_TS2`, `VAB_MC`, `VAB_AC`), each holding **2** references into a shared
pool of just four prefabs, `grounds_3sided` (2 `pathId`s) and `grounds_4sided` (2 `pathId`s).

**CORRECTION (plan 223) - the connectors' placement.** An earlier reading took the two referenced `grounds_*` objects'
own transforms as the connector's placement. They cannot be: the pool is shared by all eight connectors, so those
roots are the same four fixed authoring positions for every one of them (`grounds_3sided`: (-2558.18, 0, -152.49) and
(188.03, 0, -146.10); `grounds_4sided`: (-2558.18, 0, 0) and (128.53, 22.40, -277.60)). The placement is the connector
node's own transform under `Grounds` (0, 24.8, 0) with a 90 degree yaw (rot (0, 0.7071, 0, 0.7071)), so the node's local (x, z) lands at (z, -x): eight distinct site positions at `y` 22.28 (`VAB_TS1` 22.30).
Of the two references, the first holds a `filler_apollo_x1/x2` child at the prefab origin (2.5 m under the plateau
once placed), the second a `model_filler_1x/2x_type1_v1` child offset +2.5 m in `y`, which lands it on the plateau;
the second is the drawn one. Code that built both at each root stacked eight copies of each and left every filler's real
site empty.

**Note the tier-index gaps, which are real and a loader must not assume contiguity** — `[C]`: the third tier is
`Level4` for `VAB`, `LaunchPad` and `Crawlerway`, `Level3` for six others, and the `RnD` sequence is
`1, 3, 4`. The *count* is invariant at three; the *names* are not a sequence.

### 5.2 Exhaustive closure on the prefab roster **[C]**

Two independent enumerations of the tier prefabs agree exactly, which is the acceptance-bar result for this
section:

| Enumeration | Count |
|---|---|
| Scene-root `GameObject`s in `sharedassets9.assets` whose name matches `/(Level[0-9]+$\|_lvl[0-9]+$)/` | **33** |
| Prefabs reached by following the tier arrays: 9 facilities × 3 (`842C23C1`) + `FlagPole` 3 + `Crawlerway` 3 (`1DA4B41F`) | **27 + 6 = 33** |

**Zero prefabs found by name that the reference graph does not reach, and zero references that do not land on a
named prefab.** The name pattern was not used to build the reference table and the reference table was not used
to build the name search.

### 5.3 The space-centre-local frame **[C]**

The 11 facility nodes under the prefab `KSC` (`pathId 5726`) sit at fixed `Transform.m_LocalPosition` values in
metres, and the frame is flat and shared: **every one is at `y = 24.8`** except `TrackingStation` at
24.65583. The prefab `KSC` root's own rotation is the identity quaternion, and every facility node's `Facility`
child is at the origin with identity rotation, so the frame composes trivially.

| Facility node | `m_LocalPosition` | `m_LocalRotation` |
|---|---|---|
| `LaunchPad` | (450, 24.8, 0) | (0, 0.70711, 0, 0.70711) — +90° about `y` |
| `Crawlerway` | (100, 24.8, ~0) | — |
| `VehicleAssemblyBuilding` | (−200, 24.8, 0) | — |
| `MissionControl` | (−150.3268, 24.8, 230.1203) | — |
| `Runway` | (−150, 24.8, 490.75) | — |
| `SpaceplaneHangar` | (−350, 24.8, 259.81) | — |
| `ResearchAndDevelopment` | (−450, 24.8, −202.07) | — |
| `AstronautComplex` | (−500, 24.8, 57.74001) | — |
| `FlagPole` | (−556.5136, 21.4, 24.8243), scale 0.15 | — |
| `Administration` | (−639.3989, 24.8, 57.90413) | — |
| `TrackingStation` | (−50, 24.65583, −317.54) | — |

Also present: `SpaceCenterCameraPosition` at (−360, 64.00409, −160) with scale 0.8 — a `Transform`-only node,
so a stored camera pose; `monolith00` at (320.407, 15.21554, 2088.94) with scale 8 and a real mesh; and
`Grounds`, an empty at (0, 24.8, 0) parenting the eight connector nodes at `y = −2.52` relative to it.

`y = 24.8` on 10 of 11 facilities is the useful number: it is the height of the space centre's paved plateau
above whatever datum the frame's origin sits on, and it means facility placement is a two-dimensional problem
in this frame, not a three-dimensional one.

### 5.4 The facility component's per-level records: a price and a tooltip each, and no limit figure (plan 417) **[C for the layout and the prices; [P] for what a price means; the limits are not here]**

Found by dumping the `842C23C1` component's bytes (the one §5.1 reads the tier prefabs from) after the MonoBehaviour header and reading them as aligned `int32` words and length-prefixed strings. The layout, for each of the nine upgradable buildings (the connectors and the flag pole have none of it):

| Part | Content |
|---|---|
| id | an aligned string, `SpaceCenter/<node name>` |
| two `int32` | 1, then the level count (3 on all nine) |
| per level, in order | a `float32`; three zero `int32`; an aligned tooltip string; then a tail of fixed words and prefab references whose length varies (the next record is found by the same shape: three zeros, then a string that opens with `[` or `#`) |

The `float32` of level 1, 2, 3 on each building, read from the install (the unit test `FacilityLevels417Tests` prints them): assembly building and hangar 59911, 225000, 845000; launch pad 8865, 50000, 282000; runway, astronaut complex, mission control 19947, 75000, 282000; tracking station, administration 39964, 150000, 563000; research 120356, 451000, 1690000. **[P]**: the level-2 and level-3 floats are the prices of an upgrade to that level (they rise at every building, and the level-1 float is below them, as a base value the building is repaired from); no file states it, an in-game readout of one upgrade price makes it `[C]`.

The tooltip string is the same at all three levels of a building and names the stats the building lists, as bracketed tags (with a `#autoLOC_` key before some): assembly buildings `CraftParts` `ActionGroups`; pad `CraftSizeHgtDiam` `CraftMass`; runway `CraftSize` `CraftMass`; tracking station `MapMode` `DSNRange` `UnownedObjects` `ManeuverTool`; research `ScienceCost` `EVASrfSample` `FuelTransfer`; astronaut complex `CrewCount` `EVA` `EVAFlags`; mission control `ContractCount` `FlightPlanning`; administration `StrategyCount` `StrategyRange`. The dictionary gives each a label (`Max Parts Supported:`, `Max Vessel Weight:`, `Orbits visible in Map` and `Patched Conics visible in Map` for the two map modes, `Max DSN Power:`, `Kerbals can perform EVAs`, `Kerbals on EVA can place Flags`, `Research Science Limit:` and so on). The dictionary's refusals cross two of them: `Tracking Station Upgrade required for Flight Planning` against the tag `ManeuverTool` on the station, `Mission Control Upgrade required for Maneuver Tool` against `FlightPlanning` on mission control; and `Astronaut Complex Upgrade required for offworld EVA Surface Samples` against the tag `EVASrfSample` on the research building. Which building gates which is an owner observation.

**Negative result, with the search.** The number behind a stat (how many parts, how many tonnes, which level draws patched conics) is not in the component: after each tooltip come a count that differs per building (8 assembly building, 7 hangar, 5 runway, 6 tracking station, 4 research, 1 astronaut complex, 3 mission control, 2 pad, 0 administration; not decoded), the constant 2 and prefab references. It is not in any cfg, not in the dictionary (labels only), and a scan of every `.assets` file for the `int32` and `float32` pairs a part-count or mass table would be (looked for as an oracle, not typed into any table) found none. The figures are an owner observation (`docs/plans/417-career-03-facilities.md`).

---
### 5.5 The limit figures (plan 423) **[P]: the wiki, an owner-approved secondary source; none is from the install**

The figures behind the stats of §5.4 are in `FacilityLimitsTable.Default`, one row per stat and level, each labelled `[P]` with its wiki page (`wiki.kerbalspaceprogram.com/wiki/` `Launch_Pad`, `Vehicle_Assembly_Building`, `Spaceplane_Hangar`, `Kerbal_Space_Center`); the table is listed in `docs/plans/423-facility-limit-values.md`. The price floats of §5.4 equal the overview page's Normal-difficulty costs (vessel assembly building 225,000 and 845,000 at levels 2 and 3); the VAB page's 337,500 and 1,267,500 are exactly 1.5 times those, the funds-penalties difficulty multiplier above Normal. Not given and left unrecorded: DSN power and the unowned-object class.

**Manoeuvre nodes need both buildings (owner decision, 2026-11-02, plan 1381).** The install's text names the tracking station for the manoeuvre tool and plan 423 named mission control (flight planning); the owner chose both: in career a node can be placed only when the Tracking Station and Mission Control are both at level 2 (index 1) or higher. `DemoFreePlaySession.ManeuverFacilityRefusal` reads the tracking station's patched-conics flag and mission control's flight-planning flag, and its message names both buildings with their levels. Sandbox and sessions with no levels are never gated.

---

## 6. Building geometry is scene-baked `Mesh`, not the `.mu` container — **[C], and it is a negative result**

The question this settles is whether ground facilities are built the way vehicle parts are — from `.mu` model
files loaded out of `GameData` (`02-mu-model-container.md`). **They are not**, and the search that establishes
it was exhaustive in both directions.

**Direction one — the `.mu` corpus, fully partitioned.** All **702** `.mu` files in the reference install,
grouped by their top two directory levels:

| Location | Files |
|---|---|
| `Squad/Parts` | 361 |
| `SquadExpansion/MakingHistory` | 99 |
| `Squad/zDeprecated` | 64 |
| `Squad/Spaces` (crew interiors) | 54 |
| `Squad/Props` (interior props) | 54 |
| `SquadExpansion/Serenity` | 52 |
| `Squad/FX` | 18 |
| **Total** | **702** |

**702 of 702 accounted for, and 0 are facility models.** A case-insensitive filename search across the whole
tree for `vab|sph|hangar|launch|runway|track|building|facil|admin|astron|mission|rnd|research|flagpole|crawler|monolith|ksc`
returns 8 hits, and inspection of all 8 shows every one to be a part or prop whose name incidentally contains
a substring (`probeStackSphere_v2` contains "sph"; `launchClamp1`, `LaunchEscapeSystem`,
`fireworksLauncherBig`, `AtmosphereSensor` contain "launch"/"sensor"). **0 of 8 is a building.**

**Direction two — the mesh names actually used.** Walking all 33 tier prefabs and reading `m_Name` from every
`Mesh` their `MeshFilter`s reference (`MeshFilter`'s layout is `PPtr m_GameObject` then `PPtr m_Mesh`, public
Unity engine layout, same provenance category as `14` §7.5) yields **337 distinct `Mesh` names**. Intersecting
that set with the basenames of all 702 `.mu` files: **0 matches.**

**Direction three — where the geometry is instead.** It is inline `Mesh` objects (`classId 43`) in the same
`SerializedFile`:

| Check across all 33 tier prefabs | Result |
|---|---|
| `MeshFilter` components | **616** |
| `m_Mesh` resolving to an in-file `classId == 43` `Mesh` | **578** |
| `m_Mesh` that is an external reference (`m_FileID ≠ 0`) | **37** |
| `m_Mesh` that is the null reference | **1** |
| Total, accounted for | **578 + 37 + 1 = 616** |
| Distinct `Mesh` object bytes referenced (summed per prefab) | **22,283,948** |
| `Mesh` objects in `sharedassets9.assets` overall | 1,162, totalling 63,787,224 bytes |

Zero unaccounted references. **The 37 external ones use only 2 distinct `m_FileID` values (3 and 5) and only 8
distinct `pathId`s, with one `pathId` used 15 times** — heavy reuse of a handful of tiny meshes across the
higher-tier prefabs, which is what engine-builtin primitives (cube, cylinder, sphere) used as simple shapes or
collision proxies look like. Labelled `[P]` and left open (§10) because confirming it needs the
`SerializedFile` externals table, which `14` §8 item 8 records as undecoded.

> **Correction, recorded in place per `04` §5. That `[P]` was wrong for 33 of the 37.** The externals table is
> now decoded (`14` §7.17) and the 37 references resolve as follows — re-run with the same walk, reproducing
> this section's accounting exactly (33 roots, **616** `MeshFilter`s, **578** internal, **37** external, **1**
> null, 616 of 616, 0 dangling):
>
> | `m_FileID` | Resolves to | `pathId` | Target `m_Name` | `byteSize` | Occurrences |
> |---|---|---|---|---|---|
> | 5 | `sharedassets0.assets` | 1608 | `RnD_ap_cylinderRoom_01` | 25,756 | **15** |
> | 5 | `sharedassets0.assets` | 1273 | `Mesh1` | 2,056 | 4 |
> | 5 | `sharedassets0.assets` | 1317 | `obj_tank_002` | 133,844 | 4 |
> | 5 | `sharedassets0.assets` | 1377 | `obj_base` | 1,420 | 4 |
> | 3 | `Library/unity default resources` | 10207 | `Sphere` | 33,848 | 3 |
> | 5 | `sharedassets0.assets` | 1422 | `obj_base` | 1,420 | 3 |
> | 5 | `sharedassets0.assets` | 1442 | `obj_tower` | 165,380 | 3 |
> | 3 | `Library/unity default resources` | 10210 | `Quad` | 600 | 1 |
>
> All 8 targets are `classId == 43` (`Mesh`), **8 of 8**; distinct external `Mesh` bytes **364,324**.
> **Confirmed for 4 of 37, refuted for 33 of 37.** `m_FileID == 3` is Unity's own builtin asset library and
> does contribute genuine primitives (`Sphere`, `Quad`). `m_FileID == 5` is `sharedassets0.assets` — an
> ordinary shipped scene-asset file — contributing 33 references to six authored meshes. `obj_tower`
> (165,380 bytes) and `obj_tank_002` (133,844 bytes) are larger than anything a primitive could be, and the
> one reused 15 times is `RnD_ap_cylinderRoom_01`, research-complex architecture shared across tier prefabs,
> not a collision proxy.
>
> **Why the earlier reasoning failed, since that is the part worth keeping.** It inferred "builtin primitive"
> from *reference concentration alone* — few distinct targets, one heavily reused — because with the externals
> table undecoded neither the target's size nor its name was reachable. But concentration is equally consistent
> with shared set-dressing geometry pulled from a common scene file, and that is what it is. This is `05` §6's
> "reference counts do not predict file counts" wearing another hat: **reference concentration does not predict
> object size or kind.** The available move was to label it `[P]` and name what would settle it, which is what
> was done; the available-but-not-taken move was to state the alternative reading alongside it rather than only
> the one that felt likely.
>
> **Consequence for a loader, which is the practical half.** The facility geometry is *not* confined to
> `sharedassets9.assets`. Rendering the higher-tier prefabs completely requires resolving into
> `sharedassets0.assets` and into `<data>/Resources/unity default resources` as well — the latter being a file
> shipped with the engine rather than with the game's own scenes, and the only place in this document's work
> where that library is load-bearing.

**Consequence for an independent implementation, stated plainly:** the `.mu` reader is not a path to the ground
facilities. Rendering them requires reading Unity `Mesh` objects out of `SerializedFile`, which is a different
and currently unspecified format (§10). Nothing in `02` or `03` helps here. This is the single most
load-bearing finding in this document for anyone planning work.

**Names in the hierarchy are `.mu`-pipeline fossils, which is why a name search is misleading here.** Several
prefab child nodes are named `model_launchpad_ground_v46n`, `model_runway_new_v43`,
`model_island_ap_exterior_v41`, `model_crew_exterior_ground_flagbase_v30` — the `model_*_vNN` convention of the
part-model pipeline. **None of them exists as a `.mu` file.** This is exactly the fossil pattern `05` §6 warns
about ("stored names may be fossils… when a reference does not resolve, suspect the reference"), at a different
layer: the names record that these assets once came through the model pipeline, not that they still do.

---

## 7. The launch spawn transform **[C for the marker nodes; [P] for the composed geodetic position]**

### 7.1 Spawn markers exist on exactly the launch-capable facilities **[C]**

Walking all 33 tier prefabs and collecting every descendant named `*_spawn` or `SpawnPoint`:

| Check | Result |
|---|---|
| Tier prefabs whose subtree contains a spawn marker | **6 of 33** |
| Which 6 | `LaunchPadLevel1`, `LaunchPadLevel2`, `LaunchPadLevel4`, `RunwayLevel1`, `RunwayLevel2`, `RunwayLevel3` |
| Tier prefabs whose subtree contains a `MarkerAnchor` node | **30 of 33** |
| Which 3 lack one | `CrawlerwayLevel1`, `CrawlerwayLevel2`, `CrawlerwayLevel4` |

**6 of 33 is the whole result.** The two launch-capable facilities, at all three tiers each, and nothing else —
found by marker-node name, with no input from §2.4's completely independent observation that `LaunchPad` and
`Runway` are the two facilities sharing a component type in `level5`. Two unrelated searches selecting the same
two facilities is the pattern `14` §7.14.1 calls a finding rather than a residue.

`MarkerAnchor` is a `Transform`-only child present on 30 of 33 and absent on exactly the three tiers of the one
"facility" that is a paved road rather than a building — again a clean partition. Its position is well above
the structure (`LaunchPadLevel2`'s is at (0, 17.67971, 0)), consistent with an overhead label anchor; `[P]`,
from position and name only.

**Marker cardinality differs between the two facilities and matches their geometry** — `[C]`:

| Prefab | Markers | Offsets within the prefab (rotation and scale composed; the prefab root's own residual transform excluded) | End-to-end |
|---|---|---|---|
| `LaunchPadLevel1` | 1 × `LaunchPad_spawn` | (0, 0.035, −2.6937249) | — |
| `LaunchPadLevel2` | 1 × `LaunchPad_spawn` | (0, 2.3034, −1.9686275) | — |
| `LaunchPadLevel4` | 1 × `LaunchPad_spawn` | (0, 4.9000001, −2.6449885) | — |
| `RunwayLevel1` | 2 × `SpawnPoint` | (−3.9887104, 0.19049263, −1003.0956) and (−3.949414, 0.47263718, 1130.8048) | 2133.9 m |
| `RunwayLevel2` | 2 × `SpawnPoint` | (1034.5734, 0.16863784, −7.4858398) and (−1156.3987, 0.16858253, −4.5588379) | 2191.0 m |
| `RunwayLevel3` | 2 × `SpawnPoint` | (1153.0336, 0.13959122, −6.13134) and (−1274.7312, 0.061908841, −5.9485397) | 2427.8 m |

**Three independent consistency signatures fall out of this table**, none of which was designed for:

1. **The pad marker's `x` is exactly `0` at all three tiers**, with only its height changing — 0.035 m,
   2.3034 m, 4.9 m. A pad that gets taller as it is upgraded, with the vessel placed on its centreline.
2. **The two runway markers are at opposite ends**, and their parents are named `End09` and `End27` — runway
   headings 090° and 270°, i.e. the two ends of one east–west strip.
3. **End-to-end separation grows monotonically with tier** (2134 → 2191 → 2428 m), i.e. the runway gets longer
   as it is upgraded. Nothing in the byte layout predicts a monotone sequence.

### 7.2 Composing the launch-pad spawn into the space-centre frame **[C]**

The `LaunchPad` facility node is at (450, 24.8, 0) with a +90° rotation about `y`; its `Facility` child is at
the origin with identity rotation and is where the tier prefab is parented (§5.1, §5.3). Composing:

| Tier | Marker offset in the prefab's parent frame | Space-centre-local position | Height above the plateau datum |
|---|---|---|---|
| `LaunchPadLevel1` | (0, 0.035, −2.6937) | **(447.3063, 24.8350, 0)** | 24.835 m |
| `LaunchPadLevel2` | (0, 2.3034, −1.9686) | **(448.0314, 27.1034, 0)** | 27.103 m |
| `LaunchPadLevel4` | (0, 4.9, −2.6450) | **(447.3550, 29.7000, 0)** | 29.700 m |

**All three land at `z = 0` exactly** — the pad, the crawlerway and the vertical assembly building are all on
the frame's `z = 0` line (§5.3: `LaunchPad` `z = 0`, `Crawlerway` `z ≈ 0`, `VehicleAssemblyBuilding` `z = 0`),
which is a straight paved route between them. The `z = 0` result was not put in by hand; it emerges from
rotating a `z`-only marker offset by the facility node's 90° `y` rotation.

### 7.3 The geodetic launch-pad position — **[P]**, and this is where the confidence stops

Combining §3.2's site direction for `KSC` (lat −0.096910°, lon −74.600388°) with §7.2's 448 m offset, using a
600,000 m radius:

| Tier | Latitude | Longitude | Altitude above datum |
|---|---|---|---|
| `LaunchPadLevel1` | −0.096910° | −74.557674° | ≈ 24.8 m + site elevation |
| `LaunchPadLevel2` | −0.096910° | −74.557605° | ≈ 27.1 m + site elevation |
| `LaunchPadLevel4` | −0.096910° | −74.557669° | ≈ 29.7 m + site elevation |

**This is `[P]`, not `[C]`, and the reason is specific: it assumes the space-centre frame's `+x` axis points
east.** That assumption is doing real work — 448 m of surface arc is 0.0428° of longitude at this radius, which
is the entire difference between the site centre's −74.6004° and the pad's −74.5576°. Three things bear on it,
and none of them is conclusive alone:

- **Internal, weakly supporting.** The runway markers sit at the prefab's ±`x` extremes, and their parents are
  named `End09` (heading 090°, east) and `End27` (west), with `End09` at positive `x`. But the runway prefab is
  itself rotated: `RunwayLevel2`'s root rotation is −90° about `y` and `End27`'s is +90°, which cancel, so the
  markers' `x` values are already in the frame the prefab is parented into. This says `+x` is east *within the
  runway prefab's parent frame*, and that frame is the `Facility` child of the `Runway` node — whose own
  rotation was not measured. The chain is one link short.
- **External, strongly supporting but not first-party.** The composed longitude −74.5576° and latitude
  −0.09691° agree closely with the launch-pad coordinates that are visible in the reference implementation's
  own coordinate readout and widely quoted in community references (approximately 0.097° S, 74.56° W). The
  agreement is at the metre level in longitude. It is recorded here as corroboration, and deliberately not
  used to promote the claim, for the reason `15` §5 makes explicit: a community-aggregated figure is not a
  measurement this project has taken, and the figures in circulation for this particular coordinate are not
  fully consistent with one another at the fourth decimal.
- **What would settle it.** A behavioural observation of exactly the kind `11-behavioural-observation.md`
  prescribes: place a vessel at the pad and at one other facility, read the in-game latitude/longitude
  readout at both, and check the sign and axis assignment against §5.3's table. Two readings settle it
  permanently. This is queued in §10.

The **`[C]` part of §7 is everything except the east assignment**: the marker nodes exist on exactly the
launch-capable facilities, their offsets within the prefab are as tabulated, the space-centre-local
composition is as in §7.2, and the site's own direction vector is as in §3. An implementation can place a
vessel correctly *relative to the buildings* on that basis alone, without resolving the compass question,
because the buildings come from the same frame.

### 7.4 The secondary complex has its own spawn marker **[C]**

`KSC2`'s `0C1973EC` component references **4** prefabs (`vehicle assembly`, `monolith00`,
`tracking station`, `launchpad`), and the `tracking station` prefab contains a `Transform`-only node named
`ZZZZZZZship_spawn` at (−804.336, 2.6461303, 102.32166) relative to that prefab's root. The leading `Z`s are a
sort-order hack rather than a name, and the node sits under the wrong-looking prefab — recorded as observed,
not explained. Its existence means the secondary complex is launch-capable in the data, consistent with `KSC2`
carrying a `6A102EB8` named-location component (§2.3) that the purely-decorative anomalies do not.

`IslandAirfield` likewise carries a `SpawnPoint` child directly (not inside a tier prefab), and references
2 prefabs (`model_island_ap_exterior_v41`, `IslandParts`).

**Corrected by plan 346 (§13.6): the marker is not misplaced.** Composed through its prefab's rotation and scale, `ZZZZZZZship_spawn` lands at (−798.09, 2.65, −930.72) relative to `KSC2`, within 0.1 m horizontally of the
`launchpad` child (−798.1, −3.1, −930.8). It is the launch pad's marker; only its parent is odd. §10 item 11 is closed by the same measurement.

---

## 8. Per-building data: destructibility, colliders, animation, effects **[C for the counts; [P] for meaning]**

The question "is this purely decorative geometry with the gameplay logic elsewhere" has a clear answer: **no,
each structure carries per-structure state components, and they pair up exactly.**

### 8.1 The destructible-structure component and its wreck, 1 : 1 **[C]**

| `scriptId` | Instances | Owning node names (top by count) |
|---|---|---|
| `661100F75FF89DC87B0BF407ECD86A16` | **76** | `mainBuilding` ×9, `ksp_pad_cylTank` ×5, `Building` ×5, `building` ×4, `ksp_pad_waterTower` ×2, `Tank` ×2, `Section1`–`Section5`, `End09`, `End27`, `Flag`, `SmallTanks`, `BigTanks`, … |
| `126E5F3BDECDFC43F54B991C067D87ED` | **77** | `wreckSpawner` ×76, `SpaceCenter` ×1 |

**76 destructible structures, 76 wreck spawners.** Every `661100F7` component sits on a node that also has an
(inactive) `wreck` child holding one `126E5F3B` prefab-spawner, and the only `126E5F3B` that is not a wreck is
the one §2.2 identified as the space-centre instantiator. A 76 : 76 pairing across two independently-counted
`scriptId`s is `[C]` as a structural fact; what the `661100F7` payload's ~230 bytes actually contain (impact
tolerance, mass, repair cost) is not decoded (§10).

**The runway is subdivided for this purpose, and the subdivision differs between tiers** — `[C]`:
`RunwayLevel2` carries **7** `661100F7` components (`End09`, `End27`, `Section1`–`Section5`), while
`RunwayLevel3` carries **10** (`End09`, `End27`, `Section1`–`Section4`, and four `runway_light_NE/SE/SW/NW`
nodes). So a runway is a set of independently destructible segments rather than one object, and the upgraded
runway adds destructible approach lighting while using one fewer mid-section. Corresponding `*_DemolitionFX`
prefabs exist as separate scene roots
(`RunwayEnd_Level4_DemolitionFX`, `RunwaySection_Level4_DemolitionFX`, `VAB_Level2/3/5_DemolitionFX`,
`SPH_Level1/2/4_DemolitionFX`, `RnD_Level1/3/5_*_DemolitionFX`, `MC_Level1/2/3_DemolitionFX`,
`Admin_Level2/3_DemolitionFX`, `AC_Level2/4_DemolitionFX`, `TS_Level4_DemolitionFX`,
`Launchpad_Level4/5_DemolitionFX`) — a parallel per-tier destruction-effect roster.

### 8.2 A per-mesh marker component with **zero** serialized fields **[C]**

`963C3B7EAA2FF6DE64419805063E5219`, **217 instances**, **32 bytes each with no exceptions**. Decoding
`MonoBehaviour`'s base fields (`14` §7.8) gives `customDataStart = +32` and **`customDataLen = 0` on every
instance** — the 32 bytes are exactly the 28-byte base plus a 4-byte empty-`m_Name` length prefix. So this
component carries **no data at all**; its presence *is* the information.

It appears on nodes that carry both a `MeshFilter` and a collider (`Water Tower` ×20, `Ladder` ×20,
`Water Tank` ×18, `PadFXReceiver` ×21, `Fuel Tank` ×10, `Lamp` ×8, `collider_support_2`/`_3` ×6 each, …). This
is the same clean-negative shape `14` §7.14.3 found for `_PQSROCControl`: fully consumed, references nothing,
so whatever it governs is not reachable from the component. `[C]` that it holds nothing; `[H]` as to what
tagging a node with it means. Recorded because a loader will meet 217 of them and should know they are inert.

### 8.3 Collider, animation and effect inventory across all 33 tier prefabs **[C]**

| `classId` | Class (Unity public ID) | Count |
|---|---|---|
| 4 | `Transform` | 1,556 |
| 33 | `MeshFilter` | 616 |
| 23 | `MeshRenderer` | 603 |
| 114 | `MonoBehaviour` | 442 |
| 64 | `MeshCollider` | **425** |
| 65 | `BoxCollider` | **173** |
| 136 | `CapsuleCollider` | **73** |
| 95 | `Animator` | 31 |
| 137 | `SkinnedMeshRenderer` | 12 |
| 111 | `Animation` | 8 |
| 198 | `ParticleSystem` | 7 |
| 199 | `ParticleSystemRenderer` | 7 |

> **The 616 `MeshFilter` vs. 603 `MeshRenderer` difference is resolved in `14` §7.19.8.** All **13**
> are `MeshFilter`-without-`MeshRenderer`; there is **no** node with the reverse. Every one is an active
> collision or effects node rather than drawn geometry — 8 carry only a `MeshCollider` (7 of them named
> `*_collider_v4N`), 3 are `OxygenTank` nodes with a `CapsuleCollider`, one is `LP_main`, and one is
> `PadFXReceiver` on layer 30. **Consequence for a loader:** iterate `MeshRenderer`s, not `MeshFilter`s —
> a filter without a renderer is geometry the original does not draw.
>
> **What the 12 skinned meshes, the 31 `Animator`s and the 8 `Animation`s do is §8.5.**
>
> **The 12 `SkinnedMeshRenderer`s are reachable, per `14` §7.19.9.** A `SkinnedMeshRenderer` carries its mesh
> reference itself (`m_Mesh`), not through a sibling `MeshFilter`, so it sits outside both rows above. All 12
> resolve to a real `Mesh` — 8 `Flag` nodes (15 bones each), 4 `Rope` nodes (2 bones each) — with every
> `m_Bones`/`m_RootBone` entry resolving to a `Transform`. A loader reaches these the same way it reaches
> `MeshRenderer`-based geometry: iterate the renderer, not a `MeshFilter` that does not exist for this class.
| 108 | `Light` | 1 |

**Collision is real and it is mesh-based**: 425 `MeshCollider`s against 616 `MeshFilter`s across 1,556 nodes.
The class-ID-to-name mapping is Unity's public Class ID Reference, so `[P]` for the names as `14` §4 already
states; the *counts* are `[C]`. Higher tiers shift toward primitive colliders — `VABLevel4` has 47
`BoxCollider` and 15 `CapsuleCollider` against 6 `MeshCollider`, while `VABLevel1` has 2 `MeshCollider` and no
primitives — which is a hand-built collision proxy for a large building, `[P]`.

### 8.4 LOD, occlusion and effect structure inside one prefab **[C]**

`LaunchPadLevel2` (94 nodes, 37 `MeshFilter`, 35 distinct meshes, 614 KB of mesh data) is representative:

```
LaunchPadLevel2                                     <- scene root, MonoBehaviour 4FC9F363 (68 B)
  building                                          <- MonoBehaviour 661100F7 (228 B): destructible unit
    FxTarget                                        <- Transform only: effect attach point
    wreck  (INACTIVE)  ->  wreckSpawner             <- MonoBehaviour 126E5F3B: the ruin prefab
    LP_lev3                            Animator
      gasTanks  -> bigDeepTank1..5 (MeshCollider), deepTank1..5 (CapsuleCollider)
      LP_lev3 1
        concreteSlopes -> concreteSlope1..3
        PadFXReceiver  layer 30        MonoBehaviour 6C94DD12 (116 B), BoxCollider
          PadSmokeLvl2 x5              ParticleSystem + ParticleSystemRenderer
        LP_barsAlpha, LP_main          MeshCollider
      pipework -> pipes01, pipes02
      LP_lev2_occlusion                Animator
        occlusion_horiTanks, occlusion_main, occlusion_southTanks, occlusion_tower
  grounds -> LP_ground                 MeshCollider, MonoBehaviour 940640B8 (144 B)
  LaunchPad_spawn                      <- Transform only (SS7)
  MarkerAnchor                         <- Transform only
  SmallTanks, BigTanks, Flag           <- three more 661100F7 destructible units
```

**These buildings use no LOD groups, and the check is scoped precisely because the class does exist
elsewhere.** Unity's `LODGroup` is `classId 205`; walking all 39 type tables for it finds it in **exactly one
file, `sharedassets0.assets`** — and **not** in `sharedassets9.assets`, whose 104-entry type table
(`1 4 21 23 28 33 43 48 64 65 74 82 83 89 90 95 108 111 114 117 121 134 135 136 137 150 187 198 199`) is where
all 33 tier prefabs live. Since a `SerializedFile` cannot contain an object whose class is absent from its own
type table (`14` §4–§5), **no facility prefab can carry a `LODGroup`** — a structural impossibility, not a
sampling result. Instead the geometry named `*_occlusion` is a separate low-polygon set under its own
`Animator`: occlusion/proxy geometry rather than distance LOD, `[P]` from names and structure.
`PadFXReceiver` on layer 30 with five `ParticleSystem` children is the launch-exhaust receiver, `[P]` likewise.

An earlier draft of this paragraph asserted flatly that `LODGroup` "does not occur." **That was wrong**, and it
is the same failure mode `05` §6 names for reference counts: a class absent from the file you are looking at is
not a class absent from the corpus. The corrected claim is stronger, not weaker, because scoping it to the type
table turns an absence-of-evidence statement into a structural one.

`4FC9F36399BC23EF194B8DC67A9E7BC4`, **46 instances**, sits on tier prefab roots (all of `VABLevel1/2/4` and
others) and additionally on `IslandAirfield` and on each of the 4 `*_Launch_Site` nodes (2 each). A component
type shared between "a building prefab root" and "a launch site root" is plausibly the generic
scenery-registration component; `[H]`, not decoded.

### 8.5 What animates: eight flag poles and one beacon, and no `Animator` drives anything (plan 398) **[C for the counts; [P] for the meaning of the wrap flags]**

The 12 skinned renderers of §8.3 and the 31 `Animator` and 8 `Animation` components of the tier prefabs are the buildings' whole animation. What each of them does, measured over the 33 tier
prefabs and the connector pieces (`FacilitySiteSource`, `tests/Periapsis.Data.Tests/FacilityAnimation398Tests.cs`):

- **No `Animator` component drives anything.** Every one of the **56** `Animator` components of `sharedassets9.assets` (the tier prefabs' 31 and the rest of the file's: wrecks, the ground planes, the
  occlusion proxies) has a null controller pointer, `(0, 0)` (**56 of 56**, `analysis-tools/assetprobe animatorscan sharedassets9.assets`). Each carries only an avatar (an import residue). A
  loader that plays no controller loses nothing.
- **The animation is the legacy `Animation` component (`classId 111`, `30` §4).** Every one of the **8** skinned `Flag` meshes and **4** skinned `Rope` meshes hangs under an `Animation` component
  (**12 of 12**), on the flag pole's own node: `Building` (pole tiers 3 and the launch pad's tier 4 flag) or `flagPole_lev1`/`flagPole_lev2` (the rest), eight owners in all, each with **one clip**, and
  every one has `m_PlayAutomatically = 1` and the component's wrap mode `0`. The clips (all legacy, 24 frames a second, the clip's own wrap mode `2`, which is the loop: `30` §5.2):

  | Owner (prefab) | Clip | Length | Curves | Skinned meshes below |
  |---|---|---|---|---|
  | `flagPole_lev1` (`FlagPole_lvl1`, `LaunchPadLevel1`), `flagPole_lev1 (1)` (`AdminLevel1`) | `Take 001` | 18.75 s, 389 keys at most | 60 (20 rotation, 20 position, 20 scale) on 20 paths | Flag (15 bones), Rope (2) on the first two; Flag only on the third |
  | `flagPole_lev2` (`AdminLevel2`) | `Take 001` | 18.75 s | 60 on 20 paths | Flag (15) |
  | `flagPole_lev2` (`FlagPole_lvl2`, `LaunchPadLevel2`) | `Take 001` | **0.9583 s**, 21 keys at most | 60 on 20 paths | Flag (15) |
  | `Building` (`FlagPole_lvl3`, `LaunchPadLevel4`) | `animation_2` | 18.7917 s, 390 keys at most | 60 on 20 paths | Flag (15), Rope (2) |

  The file holds 4 animation clips in all: `KSC_Blink_Cycle` (pathId 2391, below), `Take 001` (2392, 0.9583 s), `animation_2` (2393, 18.7917 s) and `Take 001` (2394, 18.75 s); the eight poles
  use the last three.
- **Every curve path resolves under its owner: 480 of 480** (8 owners, 60 curves each), and every bone of every skinned mesh is a node under that owner (**128 of 128**). The twenty paths are the
  pole's `joints01/bn_flag_pole01` and its `bn_rope01`, then three chains of six nodes (`bn_flag_a01` to `_e01` and an end node `be_flag_f01`; the same under `bn_lower_flag_*` and
  `bn_upper_flag_*`). The Flag mesh is skinned to the three chains' fifteen `a` to `e` bones, the Rope to `bn_flag_pole01` and `bn_rope01` (17 distinct skin bones under one pole, the three end
  nodes carry no weight). Each path is driven by a position, a rotation and a scale curve (20 of each over 20 paths), so a bone's whole local transform comes from the clip.
- **The stored hierarchy is not the bind pose [C].** The bind poses are 4 x 4 row-major matrices (`30` §3): the 3 x 3 block is a rotation on **128 of 128** bones (worst orthonormality error
  4 x 10^-7; the bone's and the renderer's scales, both 30, cancel) and the translation, in the last column, reaches the bone (the column-major reading has none), at 1.0 to 2.4 times the rest
  hierarchy's distance. But the oracle that closed the crew figure's bind order (`30` §3: the bone's world matrix times its bind pose is the renderer's) **fails here**: the worst element is
  **62.7** over the 128 bones. The prefab's rest hierarchy is a snapshot taken in some other pose than the one the bind poses were taken in (`[P]`: a frame of the animation, not the flat flag), so it is
  neither what a skinless drawing shows (the mesh at its carrier's transform: the flat bind pose, which is how the Godot head drew the flag before plan 398) nor what the original shows. **The clip
  poses the cloth**: it drives every skin bone, so the rest hierarchy is shown for no frame after the component starts.
- **The skin weights are plain [C].** **2,200 vertex visits** over the 12 meshes: every weight set sums to 1 (**0 of 2,200** off by more than 10^-3) and every bone index with weight is inside the mesh's
  bone list (0 bad). Four weights a vertex, as the figure's.
- **The clips loop seamlessly [C].** The first and last pose of `animation_2` agree (the skinned cloth's largest vertex difference between the clip's start and its end is 0.0000 m, plan 398 harness
  `facility-animation`); a looped playback has no jump.
- **One float curve in the placed scenery [C].** The island airfield's `model_runway_new_fx_flare_wide_02` beacon (`§13`; the `MobileLaunchpad` flares and the runway's lights have no `Animation`)
  carries a clip `KSC_Blink_Cycle`: 7 s, 60 samples a second, wrap `2` (loop), **no transform curve**, one float curve on the empty path (the owner itself) with the attribute string `_Color.a` and class
  id `0` (the material of the owner's renderer; a byte-match literal): keys at 0 s (1), 2.5 s (0), 4.9833 s (1) and 7 s (1), slopes 0 at the first and last keys and 0.00134 at the middle one. The alpha of the
  flare's colour falls to 0 and returns, once a seven-second cycle. `[P]`: the curve's attribute `_Color.a` is the alpha of the shader's `_Color` property (the way `21` §1.1 reads a material property
  curve). Of the **28** `Animation` components in the placed objects' trees (`SurfaceObjectSource`), **1** has a clip; the other 27 (the monoliths, the arches and the like) have none.
- **Open [H].** The component's `m_WrapMode` is `0` on all 36 components of the file and every clip says `2`; a clip's non-default wrap mode wins over the component's is the engine's rule as public
  knowledge, not something the bytes show (`30` §4). Whether the original starts the clips at time 0 or at a random phase is not in the data; all eight poles of a build start together at 0.

Tooling: `analysis-tools/assetprobe animatorscan <file>` (the 56 Animators), `animcomp sharedassets9.assets` (the 36 `Animation` components with their owners), `animclip sharedassets9.assets`
(the 4 clips), `animbind sharedassets9.assets <poleRootPathId> v` (one pole's meshes, bones and clip paths against its hierarchy; `FlagPole_lvl3` is 4806).

---

## 9. Negative results, with the search that produced them

Recorded per `05`'s instruction to write these down, because each one saves a repeat of the same search.

1. **No stored `float64` longitude near the space centre exists anywhere in the corpus.** A corpus-wide scan of
   all **12,631** `MonoBehaviour` objects for a `float64` in `[−75.0, −74.0]` returns **8** hits: 7 inside one
   large unowned data asset in `sharedassets9.assets` (scattered scatter-placement values) and 1 on a
   `GameObject` named `Text` in `sharedassets0.assets`. **0 are owned by any space-centre node.** The space
   centre is positioned by §3's `float32` direction vector, not by geodetic coordinates — which is why a
   coordinate-shaped search finds nothing and a magnitude-shaped search finds everything.
2. **No coordinate of any kind is stored in the three level scenes that contain a space-centre hierarchy**
   (§2.4). All 20 `MonoBehaviour`s in `level5` scanned; 3 signature hits, all 3 the float32-widened-double
   artefact `14` §7.15.3 documents.
3. **No `.mu` file in the reference install is a facility model**, 702 of 702 partitioned (§6).
4. **No facility `Mesh` name matches any `.mu` basename**, 337 distinct names, 0 matches (§6).
5. **The facility-roster component `C8A42CDA…` (696 bytes on the prefab `KSC`) references no `GameObject` at
   all** in its own file. The 11 facility nodes are its `Transform` children and are found by hierarchy, not by
   `PPtr`. Worth stating because it is the natural place to look for the roster and it is not there.
6. **A blind `PPtr` scan has a measurable false-positive floor, and here is a clean example of it.** The same
   scan applied to `C8A42CDA…`'s two instances in `level10` and `level11` reports a hit at the same offset
   `+48` in both, resolving to `pathId 4` — which is `bn_upper_flag_b01` in one file and `Facility` in the
   other. Two different objects at the same `pathId` in two files is the signature of a small integer being
   read as a reference, not of a real field. This is the same failure mode `14` §7.15.3 records for string
   scanning, and it is why §3 and §4 rely on offset recurrence *and* an external magnitude/range oracle rather
   than on resolvability alone.
7. **`Unity`'s built-in terrain system is not used here either**, consistent with `14` §9: `classId 156`
   (`TerrainData`) and `218` (`Terrain`) occur 0 times in the whole corpus.

---

## 10. Not yet decoded

1. ~~**Unity `Mesh` (`classId 43`) on-disk layout.**~~ — **CLOSED. See `20-unity-mesh-format.md`.** This was
   this document's highest-value open item: §6 establishes that all facility geometry is inline `Mesh`
   objects — 578 resolved references, 22.3 MB — and this document reads only their `m_Name`. `20` now
   specifies the layout and validates it at zero anomalies across **2,156 of 2,156** `Mesh` objects
   (96,763,236 bytes), including the decisive check that decoded vertices reproduce the authoring tool's own
   stored `m_LocalAABB` bit-identically on **2,155 of 2,156**. Facility geometry is reachable in practice, not
   just in principle: `20` §10 demonstrates `VAB_lev1` (12,190 vertices / 8,748 triangles / 27 submeshes),
   `VAB_lev3_wrecked`, `runway_lev1_polySurface4` and others, at building scale in metres and consistent with
   §5.3's frame. **Read `20` together with §6's correction above**: the geometry a complete tier prefab needs
   is spread across `sharedassets9.assets`, `sharedassets0.assets` *and* the engine's own builtin resource
   file, so a loader needs `14` §7.17's externals table as well as `20`'s mesh decode.
2. **Which horizontal axis of the space-centre-local frame is east** (§7.3). Settled by two in-game coordinate
   readings, not by more scanning. Queued for `observations/QUEUE.md`.
3. ~~**The 37 external `m_Mesh` references**~~ **Closed.** `14` §7.17 decodes the externals table; §6's
   correction resolves all 37 by target file, `pathId`, `m_Name`, `byteSize` and class (**8 distinct targets,
   8 of 8 `classId == 43`**), and **refutes this document's `[P]` for 33 of them** — only 4 are engine-builtin
   primitives. What this leaves is not a research question but item 1's: decoding `Mesh` itself. The one new
   *requirement* it adds is a loader-scope one, stated in §6: facility geometry lives in `sharedassets0.assets`
   and in `<data>/Resources/unity default resources` as well as `sharedassets9.assets`.
4. **The `661100F7` destructible-structure payload** (~224–236 bytes × 76 instances, §8.1). Impact tolerance,
   mass and repair cost are the obvious candidates and none is located. The instance count and the uniform
   size band make this a good target for `customtable`'s per-offset comparison — it was not attempted here.
5. **The `842C23C1` facility payload beyond the tier array** (364–436 bytes × 18, §5.1). The three prefab
   `PPtr`s and the `Facility` `PPtr` are located; upgrade cost, unlock tier and capability limits (part count,
   mass, size) are not. Same technique applies.
6. **`4FC9F363` (46 instances, §8.4), `963C3B7E` (217 instances, 4 bytes of own data, §8.2), `6C94DD12`,
   `940640B8`, `B02F9F29` (`SpaceCenterMarker`), `C8A42CDA` (the 696-byte roster component)** — all located,
   none decoded.
7. ~~**Why three `RockArch` instances' direction vectors are a factor of ten short of the owning body's radius,
   and why `DeadKraken`'s is 21 % long** (§3.1).~~ — **CLOSED by §13.2 (`[P]`).** The three are Transform-placed (a flag says so); their vectors are
   their positions divided by about 10.1, which the bytes do not explain, and `DeadKraken`'s vector length is not a place. The earlier text here guessed "a convention"; it was a
   different placement mechanism, found by comparing the eight objects with a far-from-origin `Transform`.
8. **Why the terrain-decal component's direction vector differs from the static-object component's for the same
   site** (§3.3) — 0.19° for the space centre, 0.03° for the airfield. Two candidate readings (the decal is
   deliberately centred elsewhere; the middle `float32` is not part of the triple in that component) are
   observationally equivalent on two instances. More instances would settle it and there are only two.
9. **The remaining unread fields of `C05DC8FF`** (§3.3) — the `float64`s at `+28`, `+64`, `+84` and the
   `float32` at `+48` are read as values but not identified. `14` §8 item 12's texel-to-metres question is
   adjacent: these are plausibly decal extent and blend parameters in the same units.
10. **Why one of the four launch sites' two records disagree on altitude** (§4.1) — `Cove` reads 8 m at its
    `*_Launch_Site` node and 500 m at its `sharedassets0.assets` set-dressing root, while the other three sites
    agree exactly. Latitude and longitude agree on 4 of 4, so this is not an offset error. Either the two
    records mean different things by "altitude" (site datum versus prop-group origin) or one is stale content;
    the data cannot distinguish them with a denominator of 1.
11. ~~**`ZZZZZZZship_spawn`'s placement under the `tracking station` prefab rather than the `launchpad` prefab**
    at the secondary complex (§7.4).~~ — **CLOSED by §13.6 `[C]`.** Composed through its parent it is at the launch pad's own position (0.1 m); only its parent is odd.
12. **Whether the tier-array cardinality of exactly 3 is a hard structural constant or a stock-content
    coincidence.** 11 of 11 upgradable structures have exactly three tiers, but the `*_DemolitionFX` roster
    contains `Level5` entries (`VAB_Level5_DemolitionFX`, `RnD_Level5_*`, `Launchpad_Level5_DemolitionFX`) with
    no corresponding `Level5` building prefab. Either the effect roster is indexed differently from the
    building roster, or content was removed. This matters for a moddable implementation (`12-moddability.md`)
    and is not answerable from these bytes.

---

## 11. Measurements

| Measurement | Value |
|---|---|
| Direct children of the home body's PQS `GameObject` | 33 (12 PQS sub-components + 1 ocean PQS + 20 surface installations/anomalies) |
| `GameObject`s named exactly `KSC` corpus-wide | **3** (2 in `sharedassets9.assets`, 1 in `level5`) |
| Referrers to the space-centre prefab `pathId 5726`, corpus-wide | **1** (the `126E5F3B` component on its own `SpaceCenter` sibling) |
| `0C1973EC…` (static-surface-object) instances | **45** |
| Of those, with a radius-band `float32` triple at offset `customLen − 256` | **44 of 45** |
| Candidate count at `−256` / `−260` / `−252` / `−248` | 44 / 43 / 43 / 1 |
| Non-template instances at `−256` with `|v|/R` within ±1.2 % of the body's radius (`15` §4) | **26 of 29** |
| Instances whose `|v|` equals the body's radius exactly | **4** (600,000 / 500,000 / 210,000 / 138,000) |
| Template copies excluded (`Randolith`, all sharing one byte-identical vector) | 15 |
| Unexplained residuals at `−256` | 3 `RockArch` (×0.1006–0.1012) + 1 `DeadKraken` (×1.2145) |
| `D112EBFB…` ((lat, lon, alt) `float64`) instances | **24** |
| Of those, with a triple satisfying the joint value constraint | **22 of 24** |
| The 2 exclusions, individually explained | **2 of 2** (`Mohole` = (90,0,0); `MobileLaunchPad` = (0,0,0)) |
| Launch sites whose triple appears in two files with identical lat/lon | **4 of 4** |
| Of those, with identical altitude too | 3 of 4 (`Cove` differs: 8 vs 500) |
| `Crater_Launch_Site`: `Transform`-derived vs stored latitude | 8.3862088° vs 8.3862086° (Δ 2 × 10⁻⁷ °) |
| `Crater_Launch_Site`: `Transform`-derived vs stored longitude | −179.6977726° vs −179.6977726° (Δ 0) |
| `Crater_Launch_Site`: `Transform`-derived vs stored altitude | 163.7183 m vs 163.717265 m (**Δ 1.0 mm**) |
| Sites where that cross-check can be run (others have origin `Transform`s) | 1 of 4 |
| `6A102EB8…` (named surface location) instances | **8**, of which on the home body 7, prefab-only 1 |
| `842C23C1…` (upgradable facility) instances | **18** (9 real + 9 level-scene stubs) |
| Real instances holding exactly 3 tier-prefab `PPtr`s | **9 of 9** |
| `1DA4B41F…` instances | **12** (2 × 3-tier + 8 × 2-ref connectors + 2 level stubs) |
| Facility-tier prefabs found by name pattern, as scene roots | **33** |
| Facility-tier prefabs reached through the reference graph | **33** (27 + 6) — exact closure, 0 either way |
| Facility nodes at `y = 24.8` in the space-centre-local frame | **10 of 11** (`TrackingStation` at 24.65583) |
| Total descendant `GameObject`s across the 33 tier prefabs | **1,556** |
| `MeshFilter` components across them | **616** |
| `m_Mesh`: in-file `Mesh` / external / null | **578 / 37 / 1** = 616, fully accounted |
| Re-run of that accounting with the externals table decoded (`14` §7.17) | identical: 33 roots, **578 / 37 / 1 = 616 of 616**, 0 dangling |
| The 37 external refs: distinct targets / of those `classId == 43` | **8 / 8 of 8** |
| Of the 37: engine-builtin primitives vs. authored meshes in `sharedassets0.assets` | **4 vs. 33** (§6's correction) |
| Distinct external `Mesh` bytes; largest external target | **364,324**; `obj_tower`, 165,380 |
| External `m_Mesh`: distinct `m_FileID` values / distinct `pathId`s / max reuse | 2 / 8 / 15 |
| Distinct `Mesh` object bytes referenced by the 33 prefabs | **22,283,948** |
| `Mesh` objects in `sharedassets9.assets` overall | 1,162 / 63,787,224 bytes |
| Distinct facility `Mesh` names | **337** |
| `.mu` files in the reference install | **702**, fully partitioned by directory; **0** are facility models |
| Facility `Mesh` names matching a `.mu` basename | **0 of 337** |
| Tier prefabs containing a spawn marker | **6 of 33** (3 pad tiers + 3 runway tiers) |
| Tier prefabs containing a `MarkerAnchor` | **30 of 33** (the 3 absences are exactly the `Crawlerway` tiers) |
| `LaunchPad_spawn` `x` offset within the prefab, all three tiers | **0** exactly |
| Pad spawn height above the plateau datum, tiers 1 / 2 / 3 | 24.835 / 27.103 / 29.700 m |
| Pad spawn space-centre-local `z`, all three tiers | **0** exactly |
| Runway spawn markers per tier | **2** (parents named `End09` and `End27`) |
| Runway end-to-end separation, tiers 1 / 2 / 3 | 2133.9 / 2191.0 / 2427.8 m (monotone) |
| `661100F7…` destructible-structure instances | **76** |
| `126E5F3B…` prefab-spawner instances | **77** (76 on `wreck`/`Wreck` + 1 on `SpaceCenter`) — a 76 : 76 pairing |
| `963C3B7E…` instances / own-data bytes past the `MonoBehaviour` base | **217** / **0 on all 217** |
| `661100F7…` components on `RunwayLevel2` / `RunwayLevel3` | 7 / 10 |
| `4FC9F363…` instances | **46** |
| Colliders across the 33 tier prefabs: `MeshCollider` / `BoxCollider` / `CapsuleCollider` | **425 / 173 / 73** |
| `Animator` / `Animation` / `ParticleSystem` / `Light` across them | 31 / 8 / 7 / 1 |
| Files of 39 whose type table contains `LODGroup` (`classId 205`) | **1** (`sharedassets0.assets`); **not** `sharedassets9.assets`, so 0 facility prefabs can carry one |
| `classId 156` (`TerrainData`) or `218` (`Terrain`) occurrences, whole corpus | **0** (confirms `14` §9) |
| `transform`-mode revalidation after retaining TRS in the parser | 49,328 / 49,328 parse and tile exactly; reciprocity 48,861 of 48,884 — identical to `14` §7.9 |
| Corpus-wide `float64` values in `[−75.0, −74.0]` across 12,631 `MonoBehaviour`s | **8**, none owned by a space-centre node |
| Composed launch-pad longitude, tier 2 (`[P]`, east-axis assumption) | **−74.557605°** |
| Composed launch-pad latitude (`[P]`) | **−0.096910°** |
| Space-centre site direction: latitude / longitude / `|v|` | −0.096910° / −74.600388° / 591,227.5 |
| Secondary complex site direction: latitude / longitude | +20.582890° / −146.511590° |
| Airfield site direction: latitude / longitude | −1.540920° / −71.909890° |

---

## 12. Tooling

New modes, all in `analysis-tools/assetprobe/KscProbe.cs`, following the project's one-question-per-mode
convention (`05` §7):

```
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> findgo <needle> [exact]
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> subtree <filename> <goPathId> [maxDepth]
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> subtreembs <filename> <goPathId>
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> worldpos <filename> <goPathId>
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> meshsizes <filename> [name-filter]
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> facilitytally <filename> <name-regex> [all]
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> facilitymap <scriptId-hex>
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> radialscan <scriptId-hex> [magLo] [magHi]
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> sitecoords <scriptId-hex>
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> latlonscan <filename> [latAbsMax] [lonAbsMax]
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> numrange <lo> <hi> [f32]
```

Why each exists rather than extending an older mode:

`findgo` is the cheap locator that has to precede everything else — `components` (`14` §7.5) prints every
component of every hit, which is unusable for a broad name sweep, and it reports neither the parent's name nor
the child count, both of which are what tell a scene root from a leaf.

`subtree` takes a `(filename, pathId)` pair rather than a name filter, which `walkchildren` (`14` §7.10) cannot
— and §2.2's whole point is that two distinct `GameObject`s share the name `KSC`, so a name-matching walker
merges them. It also prints each node's `m_LocalPosition`/`m_LocalScale`, resolves `MeshFilter.m_Mesh` to the
mesh's own `m_Name`, and closes with an exhaustive tally including the **disposition of every unresolved
`m_Mesh`** (external / null / dangling / not-a-mesh) rather than dropping them, which is what makes §6's
`578 + 37 + 1 = 616` accounting possible. It reports an external `m_Mesh`'s *disposition* but cannot name it;
`14` §7.17's `extmesh` mode (`Externals.cs`) re-runs the same walk with the externals table resolved and is
what produced §6's correction table:

```
dotnet run --project analysis-tools/assetprobe -- <KSP_x64_Data-path> extmesh sharedassets9.assets '(Level[0-9]+$|_lvl[0-9]+$)'
```

It takes the same name oracle §5.2 uses, so the 33-root denominator is not re-derived by a different rule.

`worldpos` composes a full TRS chain (quaternion rotation and scale, not just translation) from a `GameObject`
up to its scene root, then reports the resulting position's spherical coordinates under **both** candidate
polar-axis conventions rather than picking one. It is the mode that made §4.2's cross-check a one-command
result.

`facilitytally` answers the "all of them, with the denominator" form of the per-facility question (`04` §3) in
one run: one line per matching scene root with node count, mesh accounting, per-class collider counts and
marker-node presence, then aggregate totals. A sequence of `subtree` runs cannot state a denominator.

`facilitymap` exists specifically because of `14` §7.12's recorded failure — that section's first draft was
compiled by cross-referencing separate command outputs and got several rows wrong. This mode emits §5.1's
table, including each referenced prefab's node count and its spawn marker's composed offset, from a single
pass, so the published table is not a hand-assembly.

`radialscan` is §3.1's locator: it scans for `float32` triples in a magnitude band and prints, per instance,
the offset **from the object's end as well as from its start** (the leading variable-length string makes
absolute offsets useless), the implied latitude/longitude, and the owning body from an ancestor walk — so the
magnitude can be checked against `15` §4's independently-derived radius, an oracle the scan itself knows
nothing about.

`sitecoords` is §4.1's corpus-validation table: every instance of one `scriptId`, the offsets at which an
`(lat, lon, alt)` `float64` triple satisfies the joint value constraint, and an explicit
`-- no triple --` line for instances where none does, so the denominator is never silently reduced.

`latlonscan` is the broader, noisier version of the same search across a whole file with no `scriptId` filter —
the mode that found the coordinate field in the first place, and whose per-owner tally is what pointed at the
facility-geometry node names (`ksp_pad_launchPad`, `runway_light_NE`, `mainBuilding`, …) before anything about
them was known.

`numrange` is §9 item 1's instrument: a corpus-wide window search for one `float64` (or `float32`) value band,
reported with owner and `scriptId`. Its value here was entirely negative — proving that no stored longitude for
the space centre exists — which is exactly the use `05` §5 has for a cheap exhaustive check.

Two changes to existing code were needed and are noted because they affect every mode:

- **`TransformParser` now retains `m_LocalRotation` / `m_LocalPosition` / `m_LocalScale`** instead of skipping
  40 bytes. The hierarchy walkers in `14` did not need them; nothing here works without them. The parse is
  otherwise unchanged, and this was verified rather than assumed: re-running `transform` mode reproduces
  `14` §7.9's table digit for digit — **49,328 of 49,328** parse without error and land exactly on the object's
  end, `m_GameObject` and `m_Father` resolve 49,328 of 49,328, children 48,903 of 48,903, and reciprocity is the
  same 48,861 of 48,884 including the same 23 known exceptions (`14` §8 item 6).
- **`Program.Main` now pins `CultureInfo` to invariant.** On the host this analysis ran on, a decimal comma
  rendered `−593738.2` as `−593738,2`, which in the tree output is indistinguishable from a two-component
  tuple. Every number in a specification is evidence; it must not depend on the operator's locale. Flagged
  rather than quietly fixed because any earlier tool output pasted into a document from a non-invariant host is
  suspect for the same reason.

`Types.Known` gained the collider/animation/renderer class IDs that actually occur in these subtrees
(`64 MeshCollider`, `65 BoxCollider`, `95 Animator`, `108 Light`, `111 Animation`, `135 SphereCollider`,
`136 CapsuleCollider`, `137 SkinnedMeshRenderer`, `198 ParticleSystem`, `199 ParticleSystemRenderer`, and
others). These are Unity's public Class ID Reference values, so they carry `14` §4's `[P]` caveat: plausible
from public documentation, not independently confirmed against this corpus's content.

---

## 13. Placed surface objects: the island airfield, the anomalies, the other launch sites **[C for the roster, the tree contents and the record offsets; [P] for the placement rules, as marked]**

*Added 2026-10-18 (plan 346). Instrument: `analysis-tools/placedscan` (modes `list`, `fields`, `ground`, `tree`, `extent`, `markers`, §13.10). Derived from the bytes of
`KSP_x64_Data/sharedassets9.assets`; the game's own placement, terrain or launch code was not consulted and no decompiled source was read. One input comes from outside the install
and is labelled where it enters: `observations/OBS-2026-10-03-launch-site-terrain-heights.md` (the island deck's altitude, §13.5), whose §0 caps anything taken from it at `[P]`.
Anything shown as a heading, a name or a body is a data literal quoted from the file.*

### 13.1 Where the placed scenery lives, on every body **[C]**

§2.1 found the home body's installations as children of its PQS `GameObject`. The same walk, started from every body's PQS `GameObject`, finds **55 placed records on 15 bodies**
(`placedscan list`): **45** of the `0C1973EC` family (§3) and **10** of the `D112EBFB` family (§4). A record with no body above it (the `MobileLaunchPad` prefab root, the
`*_Launch_Site` roots in `sharedassets9.assets` and the nine set-dressing roots in `sharedassets0.assets`) is a template, not a place, and is left out.

| Body (data literal) | Records |
|---|---|
| `Kerbin` (20) | `KSC`, `KSC2`, `IslandAirfield`, `Monolith00`–`02`, `Randolith`, `Pyramids`, `UFO`, `Anniversary1`, `Anniversary2`, 5 × `CommNetDish`, `Cove_Launch_Site`, `Crater_Launch_Site`, `GlacierLake_Launch_Site`, `MahiMahi_Launch_Site` |
| `Mun` (9) | `ArmstrongMemorial`, `Monolith00`–`02`, `RockArch00`–`02`, `UFO`, `Randolith` |
| `Duna` (5) | `Pyramid`, `Face`, `MSL`, `Anniversary4`, `Randolith` |
| `Vall`, `Tylo`, `Moho`, `Minmus`, `Laythe`, `Ike`, `Eeloo`, `Dres`, `Bop` (2 each) | `Icehenge` · `Cave` · `Mohole` · `Monolith00` · `Anniversary7` · `Anniversary5` · `Anniversary3` · `Anniversary6` · `DeadKraken`, and a `Randolith` on each |
| `Pol`, `Gilly`, `Eve` (1 each) | `Randolith` |

Every one of them is **ordinary scene data in the same file**: the record's own `GameObject` is the root of a subtree of `Transform`s, `MeshFilter`s (internal or through the externals
table, `14` §7.17), colliders, materials and textures, and the facility extraction (`20`, `FacilityModelExtractor`) reads it unchanged. **55 of 55 records extract with no error**;
two carry nothing to draw (`Mohole` has no child, the `Duna` `Pyramid` holds only an audio source). Sizes, as a measure of the work: most anomalies are one mesh (`Monolith`:
72 vertices; `ArmstrongMemorial` 1,316; `UFO` 642; `RockArch01`/`02` 270 each; `Cave` 807; `Icehenge` 864 over 16 pieces), the larger ones are `RockArch00` (7,280),
`Anniversary2` (6,308), `Anniversary6` (18,429), `Anniversary4` (19,825), `Anniversary3` (11,873), `Anniversary7` (92,266 over 56 meshes), `IslandAirfield` (36,525), the four
mobile pads (41,902 each, one shared prefab) and `KSC2` (46,271).

### 13.2 The static-object record beyond its direction vector **[C for the offsets; [P] for what the fields mean]**

§3.1 located the direction vector at `customLen − 256`. Read across all 45 instances (`placedscan fields`, per-offset variation within each of the five length families),
the same anchor gives the rest of the record. `d` is the vector's offset:

| Offset | Type | Content |
|---|---|---|
| `d − 12` | `int32` | **Placed-by-vector flag** (the 336-byte family and longer only): `1` on 22, `0` on the **8 whose own `Transform` is far from the origin** |
| `d + 0` | `float32 × 3` | the direction vector (§3.1) |
| `d + 16` | `float32` | a small signed length in metres, −3.6 to +6.4 (§13.4) |
| `d + 20` | `int32` | `1` |
| `d + 24` | `float32 × 3` | an **initial up** vector: (0, 1, 0) on **45 of 45** |
| `d + 36` | `float32` | an angle in degrees: −117.65 to 230 (`KSC` −15, `IslandAirfield` 150, `KSC2` −117.65, `Randolith` 45) |

**The flag, and the Mun's eight objects `[P]`.** The records whose flag is `0` are exactly `ArmstrongMemorial`, `Monolith00`–`02`, `RockArch00`–`02` and `UFO`, all on the Mun, and
they are exactly the records whose `Transform` position is a body-sized vector (|position| 200,6xx m) instead of the origin. For them the `Transform` is the place and the vector is
not; for the other 37 static records the `Transform` is at the origin (two carry a small local offset, `UFO`/`Kerbin` 64 m and `Anniversary1` 2.9 m, and `Anniversary4`
a scale of 0.01) and the vector is the place. **This closes §3.1's three residuals.** `RockArch00`–`02`'s vectors are 0.1006, 0.1005 and 0.1012 of the Mun's radius because
they are not positions; each is the `Transform` position divided by 10.07, 10.13 and 10.10 on all three axes (`RockArch00`: vector (15,233, 4,336, 12,414) against position
(153,332, 43,645, 124,957)); why the authors stored a tenth is not in the bytes. `DeadKraken`'s 1.2145 is a vector length that is not used either: for a vector-placed object only the
*direction* is the place (§13.4), and the vectors' lengths do not track the ground (`KSC` −8,772 m against the radius, a `Minmus` `Monolith00` −56,354 m).

### 13.3 Orientation **[P, with two independent checks and one falsifier]**

A vector-placed object is stood on the local vertical by the shortest rotation taking its initial up (0, 1, 0) to the radial, in the scene's own y-up axes, and then turned by the
stored angle about the radial, positive from local +Z toward local +X. A Transform-placed object keeps its stored rotation. The scene's axes become body-fixed as (x, y, z) → (x, z, y),
a reflection (`17` §3.2, `23` §1).

| Check | Result |
|---|---|
| The space centre's stored −15° must turn the reference orientation to true north (the one fact the rule was built on, and the site frame's measured heading: plan 262) | local +Z comes out **0.400°** east of north. The reference alone leaves it 15.4° out; the opposite sign of the angle gives 30.8° out |
| The island airfield's strip must run east–west, as the space centre's does (not used to fit anything) | the spawn marker's x axis comes out **89.62° / 269.62°**, the deck mesh's flat top (principal axis, §13.5) within **4.3°** of it |
| Transform-placed objects: the quaternion convention (matrix from the stored rotation, `(x, y, z)` as the vector part) must stand the object's local +Y on the radial | **8 of 8** at cosine 1.0000 |
| **The strongest, and not fitted to anything:** where the rule puts the island's spawn marker, 270 m from the object's origin through the heading, against the reference reading of the original's own spawn point (`OBS-2026-10-03`, §0 caps it at `[P]`: (−1.529275, −71.885305)) | **(−1.529275, −71.885307)**: 2 × 10⁻⁶ degrees, about 0.2 m. The origin's direction, the angle, the axes' mirror and the marker's pose all have to be right for a point 270 m away to land there |

The two 0.4° residuals are the same number: the reference rotation's heading error at longitude −74.6° and −71.9°, which a round-number stored angle cannot absorb. `[P]`, not `[C]`, because
two sites near one meridian test one convention twice; an object at a very different longitude has not been checked against an independent fact.

### 13.4 Height **[P]**

Only the direction is the place; the object stands on the **ground at that direction**, plus the record's small length (`d + 16`). Evidence, from the oracle the eight Mun records give
(their `Transform` position is the place the original authors put the object, so its height above the datum is the original's ground there; `placedscan ground`):

| Mun object | Stored position above the datum (m) | This project's sampler, same place (m) |
|---|---|---|
| `ArmstrongMemorial` | 680.4 | 676.3 |
| `Monolith00` | 1,439.9 | 1,430.6 |
| `RockArch00` | 2,558.0 | 2,593.8 |
| `Monolith01` | 3,722.9 | 3,568.0 |
| `RockArch01` | 3,840.5 | 3,793.3 |
| `Monolith02` | 4,318.0 | 4,725.9 |
| `UFO` | 4,482.8 | 4,467.9 |
| `RockArch02` | 4,637.4 | 4,864.7 |

**8 of 8 agree within 10 %** (largest: `Monolith02`, 9.4 %). That is also a check of the sampler (`14` §7.14) against ground the sampler was never fitted to. The small length
(`ArmstrongMemorial` 3.69, `Monolith` 2.7 to 5.2) is read as the lift of the object's origin above the ground, because the objects' own geometry sits at that height below the origin
(`KSC2`'s pad stands 3.1 m under its origin and its length is 3.64); it is `[H]`: it is the same number the space centre's record carries (3.08) and no field says what it is.

### 13.5 The island airfield **[C for the tree and the numbers below; [P] for the deck's altitude]**

`IslandAirfield` has three children (`model_island_ap_exterior_v41`, `IslandParts`, `SpawnPoint`) and 22 nodes in all, 36,525 vertices (`placedscan tree IslandAirfield`):

- `model_island_ap_exterior_v41` at (−59.7, 17.9, −200.7): `_ground` (2,617 vertices), `_ground_collider` (264, mesh collider), `_structures` (mesh collider), `_decals`, an `ExtraTowerCollider` box and a flare.
- `IslandParts` at (−103, 18.9, −109): `fuelTank`, `liquidEngine`, `mk1pod` (scale 3), part models laid on the apron; no colliders.
- `SpawnPoint` at **(−277.00, 18.11, −66.20)**, its z axis (−0.20, 0, −0.98) and its x axis (−0.98, 0, 0.20).

**The deck.** 2,248 of `_ground`'s 2,617 vertices lie above y = 14 and *all* sit at y = **17.87** (`placedscan extent IslandAirfield ground 14`): a perfectly flat top spanning x −684 to 573 and
z −400 to 19 (about 1.26 km by 0.42 km), principal axis **15.8°** from +x toward −z (the collider: 13.7°). The spawn point is 0.24 m above it. The mesh below 14 m is a skirt down to −140 m.
**The strip runs along the spawn point's x axis**, which is perpendicular to its z axis to 0.1°, and agrees with the mesh's principal axis to 4°; in the body-fixed frame it heads 89.6° / 269.6°.
**A runway marker's +x axis is the take-off heading `[C]`** (§13.6: the space centre's `End09` has x axis (1, 0, 0) and `End27` (−1, 0, 0), each named for the heading it takes off on), so the island marker, x axis (−0.98, 0, 0.20),
points a craft at **89.6°, east**. The deck has 407 m of flat top ahead of it and 850 m behind, with the two hangars (a 22 m block at x −200 to −150, z −120 to −70) west of it and a thin 0.65 m object on the
centreline 62 m ahead (`_structures`, a mesh collider).

**The spawn point is on the apron, not on the strip `[P]`.** Binned along the marker's x axis (`placedscan widths IslandAirfield ground 14 -277 -66.2 -0.98 0.20 50`), the deck's width across the axis is **60 to 116 m for the 550 m west of
the spawn point** (along −900 to −350), **227 to 276 m for the 400 m around it** (the apron, along −300 to 50) and **61 to 139 m for the 350 m east** (along 100 to 400). The narrow runs are one strip, 1.3 km long, centred about
**135 m north of the spawn point** (across +97 to +205), beyond the hangars; the spawn point stands on the apron in front of them, facing east.

**The collider covers only part of it.** `_ground_collider` is a coarse shell: a ray cast straight down every 5 m from the spawn point along the strip hits it at 17.87 m for the **first 85 m** and
then at heights falling to −28 m (its skirt), where the drawn deck is flat for another 400 m. So the rest of the take-off run is carried by the **terrain**, which the island's decal (`C05DC8FF`, §3.3, 256 × 256, disc radius
1,200 m) levels in play. That decal's height rule is not decoded (`14` §7.14.6.4: not determined for the island); this project levels the ground itself (§13.8).

**The deck's altitude `[P]`.** The object's origin is 20.8 m below the deck (17.87 plus the small length 2.94), so the stored numbers alone do not give the airfield's height. The one reading of the original's
terrain there is `OBS-2026-10-03`'s island spawn point, **114.927 m** (less the point's 0.24 m above the deck: **114.69 m**). The terrain model of this project gives 134.8 m at the object's origin without
its procedural relief and 338 m with it, so the airfield is stood at the measured altitude and not on the model's ground.

### 13.6 Launch markers **[C for the markers; [P] for which of them the original lets a craft launch from]**

`placedscan markers 'spawn|marker|bottomcenter'` composes each marker's pose down its tree (rotation and scale included, the record's own transform left out):

| Object | Marker | Position in the object's axes |
|---|---|---|
| `IslandAirfield` | `SpawnPoint` | (−277.00, 18.11, −66.20), x axis (−0.98, 0, 0.20): the take-off heading, along the strip (§13.5) |
| `KSC2` | `ZZZZZZZship_spawn` (under the `tracking station` child) | **(−798.09, 2.65, −930.72)** |
| `Cove_Launch_Site`, `Crater_Launch_Site`, `GlacierLake_Launch_Site`, `MahiMahi_Launch_Site` | `SpawnPoint` (under `MobileLaunchPad`) | (−0.04, 1.56, −4.00), identical on all four |
| `KSC` | `SpaceCenterMarker` | (−307.30, 24.78, 51.86): a marker for the space centre, not a spawn |

**The marker's x axis is the heading `[C]`.** The space centre's runway markers, composed the same way (the `Runway` tier-3 prefab: `End09` at site-local (−1,303, 24.9, 496.9), `End27` at (1,124.7, 24.9, 496.7)), have x axes
**(1, 0, 0)** and **(−1, 0, 0)** and z axes (0, 0, 1) and (0, 0, −1): the strip runs along x, `End09` faces +x (east, 090) and `End27` −x (270), the name each carries (`OBS-2026-10-03` §5, finding 2). A spawn marker's +x axis is
the direction a craft on it faces; 2 of 2 space-centre markers agree, and the island's follows the same rule.

**This closes §7.4's open observation `[C]`.** `ZZZZZZZship_spawn` is not at the tracking station: composed through the `tracking station` prefab's own rotation and scale (1.69) it lands at
(−798.09, 2.65, −930.72), **within 0.1 m horizontally of the `launchpad` child's position (−798.1, −3.1, −930.8)**. It is the launch pad's marker, parked under the wrong prefab; the leading `Z`s are the sort-order hack §7.4 said.

The mobile pad's deck (`floor2 1`, 1,362 vertices) spans x −11 to 11, z −15 to 7, top at y 1.23 under the marker, and **no collider covers it**: the prefab's boxes are a side block (7.5 × 3.7 × 8.1 m at
(7.5, −0.6, −11.3)), the ladders and the ramp, and its capsule colliders sit under inactive groups (`PontoonColliders`, `PontoonLadders`, the `pontoons` meshes are all `m_IsActive == false`). Whether the original
launches from these four pads is **not** in these bytes (they come with the expansion's set-dressing roots, §4.3, and the expansion's own asset bundles, §13.9); the data supports a pad with a marker.

### 13.7 Anomalies: what each is, and what is missing **[C for the extraction; [P] for the readings]**

| Record | Body | Reading |
|---|---|---|
| `Monolith00`–`02` | `Kerbin`, `Minmus`, `Mun` | a 16 m, 72-vertex slab with one mesh collider (`monolith00`); `Randolith` is the same slab (`monolith01`) on **every** body |
| `Randolith` (15) | every body | all 15 carry the byte-identical vector (513,856, −290,549, −122,798), also `Monolith02`'s on `Kerbin` (§3.1); the two coincide on `Kerbin`, so one is drawn |
| `UFO` | `Kerbin` (82° N), `Mun` | a 642-vertex saucer, tilted (the stored rotation on the Mun, the angle 80° on `Kerbin`) |
| `ArmstrongMemorial` | `Mun` | a plinth and a plaque (1,316 vertices; a capsule collider) |
| `RockArch00`–`02` | `Mun` | `RockArch00` is a 311 m arch of two meshes (7,280 vertices, mesh colliders) with light flares; `01` and `02` 270 vertices |
| `Icehenge`, `Cave`, `Face`, `MSL`, `DeadKraken` | `Vall`, `Tylo`, `Duna`, `Duna`, `Bop` | a ring of standing slabs (16 pieces), a cave mouth, a head, a lander with its rock, a wreck |
| `Anniversary1`–`7` | `Kerbin` ×2, `Eeloo`, `Duna`, `Ike`, `Dres`, `Laythe` | seven props (a rocket, a satellite, a snowman, a rover at scale 0.01, a boulder, a car, a whale); their vector length is *exactly* the body's radius (§3.1) |
| `CommNetDish` | `Kerbin` ×5 | the same 13-node dish at five stored (lat, lon) pairs (§4.3), altitude 0 |
| `Pyramids` | `Kerbin` | `The Great Pyramid`, 352 vertices **entirely below its own origin**: y −103.8 to −30.7. It stands in a pit that its terrain decal (`pyramid`, `A8E17262`, `14` §7.14.6) digs; without the decal it is buried |
| `Pyramid`, `Mohole` | `Duna`, `Moho` | nothing to draw (an audio source; no child). `Mohole` is stored at (90°, 0°) |

### 13.8 What levels the ground **[P / H]**

The data names the mechanism and not its rule: the island (`C05DC8FF`, §3.3) and the secondary complex (`A8E17262`, `14` §7.14.6) carry map decals, and so do `Pyramid`, `_Crater1`, `_Crater2` and `Sagan`;
none has a decoded height rule except the space centre's (`14` §7.14.6.4). So the levelling this project applies is its own, built on the sampler's existing site flatten (a tangent plane about a point,
blending back over a band), not a decoded rule: the island airfield (the deck's plane, 114.69 m at the origin's direction, 800 m inner and 1,100 m outer), the second space centre (the ground at its origin, 1,300 and 1,800 m)
and the four mobile pads (the ground at the object, 120 and 300 m). Every other object stands on the unlevelled ground. The ground an object stands on is always the terrain *without* the flattens, so a levelled
site is levelled at the height the ground had, and the object does not depend on its own flatten.

### 13.9 Not decoded, and why it is not guessed

- **Heading of the geodetic records (`D112EBFB`).** Its layout past the (lat, lon, alt) triple is variable (a name string, a prefab reference and set-dressing group references; 412 to 488 bytes). Three of the four launch sites keep an identity `Transform`
  and no field that reads as an angle was found; `Crater_Launch_Site` alone carries a full `Transform` (position and a rotation). Those three are stood level with +Z north, `[H]`.
- **The decals' height rules** (§13.8), and with them the pits and mounds some anomalies depend on (`Pyramids`; the shapes of `Face`, `Cave`).
- **The expansion's own launch sites.** The install also carries the expansion's content as Unity AssetBundles under `GameData/SquadExpansion/MakingHistory/AssetBundles/`, whose readme names two more launch sites; the bundle format
  (`08`) is not read for scene objects here.
- **The `d − 12` flag's neighbours** (`d − 16`, `d − 8`, `d − 4`: 0/1 values, one per behaviour switch) and the `lod` arrays after `d + 40`; `d + 12`, `d + 20` and `d − 20` (a float 1.0 on every 336-byte record).
- **Why the Mun records store a tenth** (§13.2) and the meaning of `d + 16` (§13.4).

### 13.11 Materials of the placed scenery **[C for the shader table; [P] for how the island deck is meant to look]** (plan 354)

Every scene material names its shader by pointer, and the shader's own blend state is readable (`analysis-tools/placedscan shaderstates`, through the type tree of the part-shader bundle builder: first forward pass of the first sub-shader).
For the shaders the 55 placed records use (blend factors `src>dst` with the engine's numbering: 0 Zero, 1 One, 3 SrcColor, 5 SrcAlpha, 10 OneMinusSrcAlpha):

| Shader | First pass | Meaning |
|---|---|---|
| `KSP/Scenery/Diffuse`, `Diffuse Multiply` | 5>10, depth written, opaque queue | a lit solid (the multiply in the name is a colour multiplied into the texture; `_Opacity` is 1) |
| `KSP/Scenery/Diffuse Multiply (Fixed UV)` | 1>0 | a solid |
| `KSP/Scenery/Decal/Blended` | 5>10, no depth write, transparent queue | a decal blended by its texture's alpha |
| `KSP/Scenery/Decal/Multiply`, `Mobile/Particles/Multiply` | 0>3, transparent | a product with what is behind |
| `MaskedTexture` | 5>10, no depth write, transparent | the flare quads (the island's tower beacon, the mobile pads' lamps) |
| `Shader Forge/Monolith` | 1>0 | a solid with an emissive mask the monolith's own numbers keep faint |

The island's deck is one submesh of `_ground` (2,739 of 2,812 triangles, y from -155 to 0 about the object, 0.97 km2) with `Diffuse Multiply`, a dark asphalt noise texture and `_Color` (0.29, 0.40, 0.18, 0.40); the apron is sub-meshes 0 to 3
(17 to 282 triangles). **The placed object has no runway markings**: the `_decals` mesh is 6 m2 at the tower. 142 of the 439 material entries have a non-unit `_MainTex` tiling; 0 of 752 texture slots fail to resolve (47 `_MainTex` slots are
empty on colour-only materials). `data/Scene/SceneryMaterialRules` is the rule the heads share; `SurfaceMaterials354Tests` pins it to these states.

### 13.10 Tooling

`analysis-tools/placedscan` (new; `dotnet run --project analysis-tools/placedscan -- <install root> <mode>`), one question per mode and the invariant culture (§12's lesson):

```
list                      every placed record: body, name, placement mode, vector or triple, offset, angle, Transform, children
fields [name [body]]      the 0C1973EC bytes as int/float words, or the per-offset variation table of each length family
ground                    each static record's place against the sampler's ground (the Mun's Transform-placed ones are the oracle)
tree <name>               the extracted tree: transforms, meshes, colliders with their trigger flag, active flags
extent <name> <mesh> <y>  bounds of the meshes whose node name contains <mesh>, composed to the root, and their principal axis in x-z
markers <regex>           nodes whose name matches, with their composed pose in each record's root
materials [regex]         (plan 354) every material: shader, family, texture slots and whether they resolve, values, per-submesh triangles and extents, failure-class counts
shaderstates <regex>      (plan 354) blend factors, depth write, cull and queue of the player-file shaders; shaderdump <name> [depth] prints the whole m_ParsedForm
```

Shipped code that reads these records: `data/Scene/SurfaceObjectCatalogue` (the layout of §13.2), `data/Scene/SurfaceObjectSource` (the trees and markers), `sim/Frames/SurfaceObjectFrames` (§13.3 and §13.4),
`sim/Presentation/SurfaceSites` (§13.5 to §13.8); the tests `SurfaceObjectFrames346Tests` and `SurfaceObjectWorld346Tests` pin the checks of §13.3 and §13.5 on the corpus.

## 14. The vessel-editor interiors: ambient crew and vehicles (plan 546, `docs/observations/OBS-2026-10-23-editor-ambient-crew-and-vehicles.md`) **[C for the figures, waypoints and baked loops; [H] for how the figures move]**

Derived from the bytes of the six interior scenes (`level12`-`level14` the hangar, `level15`-`level17` the assembly building, one per facility level); the observation has the method, the counts and the two CSVs (243 figures, 210 waypoints), and plan 546 the code. In short: each scene has a crew root (`SPHCrew`/`VABCrew`) holding three actor groups (8 ground crew, 28 or 27 mechanics, 5 scientists: 41 and 40 figures, nine kinds, each with a fixed clip list) and 35 waypoint transforms (`MechanicWaypoint` 20, `PlatformWaypoint` 8, `ScientistWaypoint` 1, `ShellWaypoint` 6). Each figure has a script of a float (0.7, or 0 on the ground crew), a count and that many waypoint pointers: 12 + 12 n bytes on 243 of 243. A figure sits under its group node, so its place in the crew root's frame takes the group's transform in, and the crew root's place in the room takes in every ancestor's rotation too (the `level17` interior node turns the crew +90 degrees about the up axis with the room: the observation's CSV rows for that scene left that out, corrected in the observation and in `EditorAmbientCrewTests`, which finds 243 of 243 figures and 210 of 210 waypoints at the observed places). Vehicles exist only in the level-3 scenes, as legacy clips on prop groups (30 s truck loops in both; a 62 s loop with the elevator truck and two platforms in the assembly building, whose truck reaches 64 m at the interior's 0.9 scale: 57.6 m in the room), reproduced exactly by the scene's `Animation` components (`FacilityAnimator`). **[H]**: the walk, the pauses and the clip choice are not in the data; `sim/Presentation/AmbientWalker` is Periapsis's own design (a route over the listed waypoints at 0.7 m/s, jobs and idles at each stop), documented in its summary and in plan 546.
