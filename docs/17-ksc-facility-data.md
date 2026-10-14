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
7. **Why three `RockArch` instances' direction vectors are a factor of ten short of the owning body's radius,
   and why `DeadKraken`'s is 21 % long** (§3.1). The factor-of-ten family is consistent across all three, so it
   is a convention rather than three errors; the data does not say which. Settling this needs either another
   instance of the same pattern on a different body, or a behavioural observation of where those objects
   actually appear.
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
11. **`ZZZZZZZship_spawn`'s placement under the `tracking station` prefab rather than the `launchpad` prefab**
    at the secondary complex (§7.4). Observed; not explained.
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
