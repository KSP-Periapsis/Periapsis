# Simulation Core — Requirements and Contracts (Phase 2)

**Status:** requirements skeleton for Phase 2 (§3 of `00-project-plan.md`), revised through rev. 6 (2026-11-02, see §7).
§3.1–§3.2 contracts include confirmed save-orbit angle units and a closed search for the stock
body catalogue location. §3.3–§3.5 remain data-contract level, with one exception: the
drag-cube payload layout is now corpus-validated against independent mesh geometry (§1.5.1),
which closes most of Q5 and refutes part of what revision 2 asserted about it.
~~No simulation code is present.~~ *(Correction, 2026-10-02: true when this skeleton was written in the workshop, which holds no code; no longer true in this repo — see below.)*
Implementation now lives in `sim/` (plans 001–062, `docs/00-project-plan.md` §3) during the implementation phase, written against this document
and published physics — not against any original-game program text.

**Derived from:**

1. **Published two-body and patched-conic orbital mechanics** (standard textbook material:
   Keplerian elements, universal-variable propagation, sphere-of-influence handoff). Cited by
   equation form, not by any particular code base.
2. **Shipped data files in a reference install**, treated as the simulation's external I/O
   surface:
   - install-root `Physics.cfg` (global aero / thermal / buoyancy / joint / range scalars and
     curves; **109** `key` lines under drag and lifting-surface curve nodes);
   - `GameData/Squad/Resources/ResourcesGeneric.cfg` (**10** `RESOURCE_DEFINITION` nodes);
   - `GameData/SquadExpansion/Serenity/Resources/PhysicsMaterials.cfg` (**4**
     `PHYSICMATERIAL_DEFINITION` nodes);
   - install-root `PartDatabase.cfg` (precomputed `DRAG_CUBE` tables; first sample line carries
     **24** numeric fields after the variant label);
   - part configs under `GameData/**/*.cfg` (`mass`, `maxTemp`, `crashTolerance`,
     `atmosphereCurve`, `PROPELLANT`, `flowMode`, attachment nodes — see `01`);
   - stock scenario and save files under `saves/**/*.sfs` (orbit-element nodes and vessel
     situation tokens).
3. **Architecture already decided** in `07` (ADR-001 coordinates, ADR-002 headless sim,
   ADR-008 multibody provisional) and vocabulary in `06`.

**Deliberately not consulted:** any decompiled, disassembled, or reconstructed program text of
the original game; any loader, solver, or class layout from such text. Behaviour that cannot be
settled from data files or textbooks is listed as an open question and deferred to a dated
behavioural observation (§6 of the project plan) — never inferred from original source.

---

## 0. What this document is

Phase 2 of the project plan is the **headless simulation core**. The plan states explicitly that
this phase is built from published physics, not from behavioural extraction. This document is the
requirements surface that phase writes against:

| Plan section | This document |
|---|---|
| §3.1 Coordinates and frames | §1.1, §2.1, §3.1 |
| §3.2 Orbital mechanics | §1.2–§1.3, §2.2–§2.4, §3.2 |
| §3.3 Atmosphere and aerodynamics | §1.4–§1.5, §2.5–§2.6 (contracts only) |
| §3.4 Structural dynamics | §2.8 (principles + ADR-008; prototype-gated) |
| §3.5 Vessel systems | §1.6, §2.9 (resource contracts; staging open) |

It is organised as four compliance domains: **I/O boundary**, **atomic business principles**,
**resiliency**, and **ecosystem dependencies**. Nowhere does it prescribe control-flow graphs,
call order inside an original program, or named types from any decompilation.

Confidence labels follow `04` §2.

---

## 1. The I/O boundary (data contracts)

### 1.1 Coordinate frames — abstract API

The simulation owns all authoritative spatial state. The presentation layer never owns world
position (ADR-001, ADR-002).

#### Inputs

| Symbol | Type | Meaning |
|---|---|---|
| \(t\) | scalar time, SI seconds | universal mission clock (matches save field `UT` **[C]** observed in stock scenarios) |
| body catalogue | set of body records (§1.2) | gravitational attractors and surface geometry |
| vessel tree | connected part graph | mass, inertia, attachment frames, resources |

#### Frame set (project vocabulary)

| Frame id | Kind | Authoritative quantity |
|---|---|---|
| **Star-inertial** | non-rotating, origin at system primary barycentre approximation (star centre for stock two-body tree) | float64 position / velocity of bodies and vessels when free |
| **Body-inertial** | non-rotating, origin at a named body's centre | float64 state used during patched-conic dominance by that body |
| **Body-fixed** | rotates with the body | surface longitude / latitude / altitude; ground tracks |
| **Vessel-local** | part-attachment and thrust frames | float64 relative to vessel reference part |
| **Camera-local** | presentation only | float32 positions after subtracting a recentring origin |

#### Outputs at the projection boundary

```
project(world_position_f64, camera_origin_f64) → render_position_f32
project(world_orientation, camera_origin_f64) → render_orientation
```

**Guarantees the sim must provide [C — architectural]:**

1. Authoritative positions are float64 (or int64 fixed-point with documented scale). No
   engine transform type appears inside `sim/`.
2. The projection is a pure function of \((r_{\mathrm{world}}, o_{\mathrm{camera}})\):
   \(r_{\mathrm{render}} = \mathrm{f32}(r_{\mathrm{world}} - o_{\mathrm{camera}})\).
3. Re-running projection with the same inputs yields bit-identical float32 outputs on the same
   platform (no hidden mutable origin inside the sim).

**Precision acceptance targets** (plan §3.1; numerical thresholds are design choices to lock in
tests, not recovered from original code) **[H until test suite exists]:**

| Regime | Characteristic distance from home-body centre | Positional error budget after projection round-trip |
|---|---|---|
| Home-body surface | \(\sim R_{\mathrm{home}}\) | sub-centimetre in vessel-local relative vectors |
| Low home orbit | \(\sim R_{\mathrm{home}} + 70\,\mathrm{km}\) class | centimetre-class relative; metre-class absolute vs analytic orbit over one period |
| Outer-gas-giant distance | order \(10^{10}\,\mathrm{m}\) from star | relative vessel–vessel error still centimetre-class inside one SOI |

Exact numeric bounds are test constants, recorded when the precision suite lands.

---

### 1.2 Celestial body parameter contract

A body record is an **input** to the simulation. The schema below is fixed by orbital mechanics
and by what saves already serialise. **Where stock numbers live in the reference install is a
separate, now much narrower, question** (§1.2.1).

#### Required fields per body (schema)

| Field | Symbol | Unit | Role |
|---|---|---|---|
| Stable id | — | string data literal or integer index | matches save `REF` / catalogue lookup |
| Gravitational parameter | \(\mu = GM\) | m³/s² | two-body acceleration \(-\mu r / \|r\|^3\) |
| Equatorial radius | \(R\) | m | altitude = \(\|r\| - R\) (spherical baseline) |
| Sphere of influence radius | \(R_{\mathrm{SOI}}\) | m | patched-conic dominance boundary |
| Rotation period | \(T_{\mathrm{rot}}\) | s | body-fixed frame angular rate |
| Initial rotation phase at epoch | \(\theta_0\) | rad | body-fixed orientation at \(t = t_0\) |
| Has atmosphere | flag | — | gates aero / thermal atmosphere sampling |
| Atmosphere outer altitude | \(h_{\mathrm{atm}}\) | m | density → 0 for \(h \ge h_{\mathrm{atm}}\) |
| Sea-level pressure / temperature / molar mass / adiabatic index | \(p_0, T_0, M, \gamma\) | SI | atmosphere model inputs **[P — needed if stock thermo/aero matched]** |
| Atmosphere curves | density, temperature, pressure vs altitude | curve keys per `01` §6 | data-driven profiles |
| Parent body id | — | — | defines the orbital tree |
| Heliocentric / parent-relative orbital elements of the body itself | classical set | — | ephemeris of the attractor |

**[H]** Oblateness, biomes, and heightmaps are presentation/gameplay extensions; the flight
mechanics minimum is the spherical body + SOI + optional atmosphere table above.

#### 1.2.1 Where stock body scalars are *not* (search result) **[C]**

Exhaustive negative result across the reference install's open data surfaces:

| Surface searched | Result |
|---|---|
| All `GameData/**/*.cfg` for `gravParameter`, `sphereOfInfluence`, `rotPeriod`, `semiMajorAxis`, `staticPressureASL`, `temperatureSeaLevel`, `molarMass`, `geeASL` as body tables | **zero** body-definition hits. (`geeASL` appears only in contract text / changelog prose; `atmosphereDepth` only as IVA prop content.) |
| Install-root text (`Physics.cfg`, `PartDatabase.cfg`, …) | no body catalogue |
| `GameData/**/*.ksp` AssetBundles (string scan of `squadcore.ksp`) | no `gravParameter` / `sphereOfInfluence` / body field names |
| Unity data directory `KSP_x64_Data/{level*,sharedassets*,resources*,global*}` excluding multi-hundred-MB `.resS` streams | body **type names** (`PSystemManager`, `PSystemBody`, `CelestialBodySubtree`, `CBAttributeMap`) appear in `globalgamemanagers.assets` as managed-script references; **field-name strings** for body physics (`gravParameter`, `sphereOfInfluence`, `GeeASL`, `rotPeriod`, …) do **not** appear in any scanned asset |
| Body **display-name** data literals (full stock set including `Minmus`, `Moho`, `Eeloo`, `Laythe`, `Tylo`, …) | concentrated in **`sharedassets0.assets`** (~202 MB) and **`sharedassets9.assets`** (~527 MB), with partial overlap in `resources.assets` / level files. Best remaining data-plane targets for a SerializedFile walk — names are present even though physics field labels are not |
| Same assets, little-endian `float64` search for commonly published stock magnitudes (e.g. \(6\times10^5\), \(3.5316\times10^{12}\), \(8.4159\times10^7\)) | **no hits** in `sharedassets0/2`, `resources.assets`, `globalgamemanagers.assets` (values are not bare IEEE-754 doubles of those exact figures, or use another layout) |
| `KSP_x64_Data/Managed/Assembly-CSharp.dll` **string table only** (not IL, not decompilation) | field-name literals **are** present: `gravParameter`, `sphereOfInfluence`, `GeeASL`, `atmosphereDepth`, `rotPeriod`, `isHomeWorld`, `flightGlobalsIndex`, `atmospherePressureCurve`, … |

**Interpretation (provenance-safe):** stock body physics is **not** part of the GameData text
modding surface. It is owned by the managed runtime / Unity serialisation path whose *type*
names show up in `globalgamemanagers.assets` and whose *field* names show up only in the
managed assembly's string table. Body *name* strings cluster in `sharedassets0` / `sharedassets9`,
so those files are the first place a data-plane catalogue extractor should look. Recovering the
numeric catalogue without reading program logic therefore requires one of:

1. a **Unity SerializedFile / scene-graph parser** starting at `sharedassets0.assets` /
   `sharedassets9.assets` (extends `08` work; still data-plane), or
2. a **dated behavioural observation** that dumps body parameters from a running reference
   session (plan §6), or
3. an **independent body catalogue** (new system design — plan Q10 / product choice).

~~Until one of those lands, sim unit tests use **synthetic bodies**. Stock-flight acceptance
cannot close on catalogue fidelity.~~ *(Correction, 2026-10-02: option 1 landed — `15-celestial-body-data.md` decodes
the catalogue from the serialized assets and `data/Scene/BodyCatalogue.cs` / `StockBodyConfigGenerator.cs` load it.
Synthetic bodies remain for unit tests that must run without an install.)*

*Earlier draft of this section left storage "open" between bundles and binary. The search
above refutes GameData text and plain AssetBundle string embedding, and relocates the residual
to Unity serialised solar-system objects + observation. Reasoning failure: assumed body tables
would resemble part configs.*

#### Body reference indices observed in stock scenarios **[P → partial C]**

Save field `REF` on `ORBIT` nodes is an integer. Across **all** `saves/scenarios/*.sfs`
(**138** `ORBIT` nodes), small `REF` values co-vary cleanly with scenario location and SMA
scale:

| `REF` | n | SMA range (m) | Scenario evidence | Role reading |
|---|---|---|---|---|
| `0` | 90 | \(1.31\times10^{10}\) … \(5.64\times10^{10}\) | heliocentric scale in many scenarios | **star** (system primary) **[C]** |
| `1` | 23 | \(-3.8\times10^{7}\) … \(3.9\times10^{7}\) | `EVA in Kerbin Orbit.sfs`, `Powered Landing.sfs` | **home body** **[C]** |
| `2` | 6 | \(1.0\times10^{5}\) … \(7.0\times10^{5}\) | `Mun Orbit.sfs`, `Mun Rover.sfs` | home body's major moon **[C]** |
| `3` | 3 | \(6.94\times10^{4}\) … \(7.09\times10^{4}\) | `Refuel at Minmus.sfs` | home body's minor moon **[C]** |
| `6` | 7 | \(1.6\times10^{5}\) … \(7.0\times10^{5}\) | `EVA on Duna.sfs` | rust world **[C]** |
| `8` | 2 | hyperbolic … \(6.4\times10^{8}\) | `Jool Aerobrake.sfs` | outer gas giant **[C]** |
| `13` | 2 | \(\sim 9.5\times10^{3}\) | `Exploring Gilly.sfs` | veiled world's captured moon **[C]** |
| `16` | 3 | \(3.0\times10^{5}\) … \(1.5\times10^{7}\) | `Prospecting Eeloo.sfs` | far world **[C]** |
| `5`, `15` | 1 each | `0` / `NaN` | `Transmissions.sfs` only | **[H]** placeholders / non-flight rows — do not treat as physical |

Large multi-billion `REF` values also appear and are consistent with **procedural object ids**
(asteroids / comets), not the stock body table **[P]**.

A loader must accept both small catalogue indices and large procedural ids without assuming a
dense 0…N enum. Indices not listed above remain unmapped until a full catalogue dump exists.

---

### 1.3 Orbit state contract (save / scenario I/O)

Stock `.sfs` files serialise vessel orbits as a child node literally named `ORBIT` with this
pair set **[C — all 138 `ORBIT` nodes under `saves/scenarios/*.sfs` carry the eight fields]:**

| Key (data literal) | Meaning in classical elements | Unit / domain |
|---|---|---|
| `SMA` | semi-major axis \(a\) | metres (can be negative for hyperbolic) |
| `ECC` | eccentricity \(e\) | dimensionless ≥ 0 |
| `INC` | inclination \(i\) | **degrees** **[C]** |
| `LPE` | argument of periapsis \(\omega\) | **degrees** **[C]** |
| `LAN` | longitude of ascending node \(\Omega\) | **degrees** **[C]** |
| `MNA` | mean anomaly at epoch \(M\) | **radians** **[C]** |
| `EPH` | epoch \(t_0\) | seconds, same time base as `UT` |
| `REF` | gravitating body reference | integer (§1.2) |

#### Angle-unit falsification (corpus of 138 stock scenario orbits) **[C]**

| Field | min | max | count with value \(> 6.3\) | Reading |
|---|---|---|---|---|
| `INC` | 0 | 178.206 | 19 / 138 | degrees (radians cannot exceed \(\pi\); 178° is decisive) |
| `LPE` | 0 | 360.000 | 116 / 138 | degrees (majority already above \(2\pi\)) |
| `LAN` | −2.686 | 360.000 | 122 / 138 | degrees (same; rare small negative = wrap artefact) |
| `MNA` | −π | 6.279 | **0** / 138 | radians (entire population inside \([-\pi,\,2\pi]\); never approaches 360) |

**Angular-unit split is load-bearing and confirmed:** a loader that treats all angles as radians,
or all as degrees, will corrupt state. Convert `INC`/`LPE`/`LAN` with \(\pi/180\) on ingest;
leave `MNA` as radians.

*Earlier draft marked this **[P]** pending a write/reload observation. The stock scenario
corpus alone falsifies every alternative: no further observation is required for unit identity.
A write/reload test remains useful as a regression fixture, not as discovery.*

#### Vessel situation token

Pair `sit` on vessels takes at least these values in stock scenarios **[C]:**

| `sit` literal | Count in `saves/scenarios/*.sfs` survey |
|---|---|
| `ORBITING` | 113 |
| `LANDED` | 10 |
| `ESCAPING` | 10 |
| `SUB_ORBITAL` | 3 |
| `FLYING` | 2 |

These align name-wise with `VesselRanges` child nodes in `Physics.cfg` (`prelaunch`, `landed`,
`splashed`, `flying`, `orbit`, `subOrbital`, `escaping`) **[P — spelling differs:
`ORBITING` vs `orbit`, `SUB_ORBITAL` vs `subOrbital`]**. The sim's internal situation enum must
map to both the save token and the range table without conflating them.

#### Abstract orbit API

```
elements_from_state(μ, r_vec, v_vec, t) → {a, e, i, Ω, ω, M, t0, body}
state_from_elements(μ, elements, t) → {r_vec, v_vec}
propagate_on_rails(μ, elements, t0, t1) → {r_vec, v_vec}   // Kepler / universal variable
propagate_physics(state, forces, Δt) → state                // numerical integration
```

Round-trip guarantee for elliptical non-degenerate orbits:  
\(\mathrm{state\_from\_elements}(\mathrm{elements\_from\_state}(s)) = s\) within a documented
tolerance **[C as requirement; implementation must prove it]**.

---

### 1.4 Global physics constants — `Physics.cfg`

File: install-root `Physics.cfg`. Same text container as `01`. All keys below are **data
literals** the sim configuration layer must ingest. Comments in the file state intended
formulae; those comments are treated as **authoritative documentation shipped with the data**,
not as recovered program text.

#### 1.4.1 Aerodynamic force scalars **[C]**

| Key | Example value | Role (from shipped comment) |
|---|---|---|
| `dragMultiplier` | `8` | global drag multiplier |
| `dragCubeMultiplier` | `0.1` | drag-cube contribution scale |
| `angularDragMultiplier` | (present) | angular drag scale |
| `liftMultiplier` | `0.036` | lifting-surface lift scale |
| `liftDragMultiplier` | `0.015` | induced / surface drag scale |
| `bodyLiftMultiplier` | (present) | body-lift path scale |
| `partRBMassMin` | `0.002` | minimum dynamic mass floor |

#### 1.4.2 Mach-indexed drag curves **[C]**

Nodes (each a list of `key = mach value [inTangent outTangent]` curve samples):

| Node | Shipped role summary |
|---|---|
| `DRAG_TIP` | face toward velocity |
| `DRAG_SURFACE` | face orthogonal to velocity |
| `DRAG_TAIL` | face away from velocity |
| `DRAG_MULTIPLIER` | overall mach multiplier |
| `DRAG_CD` | final Cd evaluation curve |
| `DRAG_CD_POWER` | exponent vs mach applied to Cd |
| `DRAG_PSEUDOREYNOLDS` | maps \((\rho \cdot v)\) to a Cd multiplier |

**Correction (rev.4):** this section previously read "arity 2 in the file body." Direct
inspection of the reference install's `Physics.cfg` (every `key =` line under all seven `DRAG_*`
nodes, and under every `LIFTING_SURFACE_CURVES` sub-curve — see §1.4.3 — counted programmatically
while building a Physics.cfg parser for the implementation phase) found **zero** 2-field lines:
every key in this file carries all four fields (`time value inTangent outTangent`). The 2-field
form remains part of the general curve syntax (`01` §6, needed elsewhere, e.g. the atmosphere
temperature curve read from `CelestialBody`'s `AnimationCurve`, `16` §3), but nothing in
`Physics.cfg` itself exercises it. Curve evaluation rules otherwise still follow `01` §6.

**`DRAG_CD` extrapolation `[H]` (plan 054).** The curve's last key is `(1, 1, inTangent=1,
outTangent=1)`. Deployed chute faces have coefficients 6.5–8.6 (26 of 787 install cubes have a
face Cd > 1). Clamping past the last key reads all of them as Cd 1, losing ~7.5× of drag and
producing a ~20 m/s landing instead of the reference 5.2 m/s. With extrapolation the measured
descent is 6.52 m/s (`DescentRateTests`). Plan 204 closes the remaining ~1.6× on `parachuteSingle` with a per-part `[P]` fit, 1.65 on its `DEPLOYED` cube areas (`DragCubeBlend.DeployedDragScale`, no mechanism: the lone cube matches the reconstruction, its in-flight descent needs more); `parachuteLarge` lands at the shipped 4.8 m/s unscaled. Extending linearly along the last
key's out-tangent (slope 1) makes the curve read as identity past Cd 1: a face with coefficient
6.5 evaluates to 6.5. The clamp is **refuted** by the 5.2 m/s reference descent rate.
Extrapolation is opt-in on `HermiteCurve.Evaluate(time, extrapolate: true)` and applies past the
**last** key only; below the first key the curve still clamps (no evidence for the low end). Only
`DRAG_CD` uses it. Every other curve keeps the clamp — nothing else has evidence for a change. The 048 ascent
reference (Mach ~1, within 5%) is unaffected because its parts have no face Cd > 1.

**Per-face Cd `[P]` (plan 172).** A stored face coefficient of 1 or less contributes a Cd of exactly 1: face drag =
area x facing (`DRAG_TIP`/`SURFACE`/`TAIL`) with the mach and pseudo-Reynolds multipliers and the two global scalars, and
neither the stored coefficient nor `DRAG_CD`/`DRAG_CD_POWER` scales it. Lone `MK1Fuselage`, 160 m/s, 500 m air (q 13,550.6 Pa,
Mach 0.4537; tip 1.026, surface 0.02, tail 1, mach multiplier 0.5, pseudo-Reynolds 0.8603, x 8 x 0.1): nose-on drag area
1.213 x (1.026 + 1) + 4 x 2.432 x 0.02 = 2.652 m2 gives 12,367 N, the reference value to 1 N, and 15,027 N at AoA 7 (reference
15,028); `fuelTank` (end coefficients 0.91 against 0.97) gives 12,366 / 15,026 against 12,366 / 15,026, which the shaped Cd
could not (10,739 / 12,067). Ceiling `[P]`: reconstruction-sourced, `OBS-2026-10-11b`. **Correction.** The earlier rule read
the stored coefficient as the Cd to shape and raise to the power; that fit nothing the reference measures, and no data
distinguished it from Cd 1 until two parts with different coefficients and equal reference drag were available. Coefficients
above 1 (deployed canopies) keep the `DRAG_CD` extrapolation above; the synthetic fairing shell cube keeps shaping by its own
coefficients.

**Correction (plan 174): the Cd-1 rule is withdrawn.** The readings plan 172 fitted came from a reconstruction whose cubes
were flattened to 1.0 for 402 of 471 parts (`OBS-2026-10-11` section 4.8); with every face at 1.0, "Cd exactly 1" and the
shaped rule are indistinguishable, so the fit described the defect. Every face is shaped again: Cd = `DRAG_CD`(coefficient)
raised to `DRAG_CD_POWER`, `[P]` against the section 4.9 "reference" rows (shipped cubes). Lone parts, 160 m/s, 500 m air,
nose-on, AoA 0: `MK1Fuselage` 11,567 N, `fuelTank` 10,739, `pointyNoseConeB` 6,191, `solidBooster1-1` 9,583, all reproduced
exactly (also 100 and 256 m/s). At AoA 7 the tanks and nose cone are within 0.7 % of the reference (`MK1Fuselage` 12,914
against 12,881), `solidBooster1-1` 8 % low (15,262 against 16,600 at 160 m/s). The sentences above describe plan 172's
withdrawn rule and are kept as history. The fairing shell cube again shapes by its own coefficients (plan 174).

**Body lift `[H]` (plan 239; was `[P]` plan 172/174, `[H]` plan 120).** On. Per part, the two side surfaces (cube axes X and Z; the
stack axis Y, the part's ends, makes none) each lift, perpendicular to the flow, as
`q * A * (K1 sin a + (K2 sqrt(L/D) + K3) sin^2 a) * (1 - sin^4 a) * liftMach(M) / liftMach(0.284) * bodyLiftMultiplier * liftMultiplier`,
with `A` the mean face-pair area of the surface (no dependence on face coefficients), `L/D` the cube's stack-axis extent over the
geometric mean of its side extents, `K1 = 0.15089/0.648`, `K2 = 1.37622/0.648`, `K3 = 0.37694/0.648` (`BodyLiftK1/K2/K3`, the fitted constants over the corpus multiplier product 0.648), fitted by weighted least squares to
`OBS-2026-10-14-body-lift-aoa.csv` (five parts at AoA 3-15 deg, 100 m/s, 500 m): RMS per part 2.3-8.5 % of the 15 deg lift, individual points -15 to +16 % from 7 deg up and +16 to +37 % at 3 deg (small forces). The earlier
rule (one 2.47 scale on the `BodyLift` curve, three surfaces) fitted tanks at AoA 7 only: it was 2x high at 3 deg, saturated by 10 deg
and was 18 % / 11 % low on `pointyNoseConeB` / `solidBooster1-1` (history: plans 120, 172, 174, 175, 177; plan 172's 3.36 was
withdrawn, a flattened-cube reading). The `(1 - sin^4 a)` taper is `[H]` (zero when the flow meets a side face head on), never
measured beyond 15 deg. No `Physics.cfg` term gives the constants. Body lift adds no drag (the cube drag alone matches the reference's
total). The `BodyLift` curve's lift column is no longer read by body lift (only its Mach column).

#### 1.4.3 Lifting-surface curve sets **[C]**

Under `LIFTING_SURFACE_CURVES`, four named sets appear:

| `name` literal | Notes |
|---|---|
| `Default` | general lifting surfaces |
| `BodyLift` | body-lift path |
| `CapsuleBottom` | blunt-body family |
| `SpeedBrake` | speed-brake family |

Part modules select a set by name; missing name is a data error.

**Nesting, confirmed by direct inspection (rev.4):** `LIFTING_SURFACE_CURVES` is a single
top-level node containing exactly four `LIFTING_SURFACE` child nodes (one per row above), each a
flat `name = <literal>` pair plus four child curve nodes — `lift`, `liftMach`, `drag`, `dragMach`
— every one of them 4-field per §1.4.2's correction. No deeper nesting was found. The shipped
comments on these four curves are explicit about role: `lift` converts `Sin(AoA)` to a lift
coefficient, `liftMach` is a mach multiplier on it, `drag`/`dragMach` are the equivalent pair for
induced drag — all four then scaled by dynamic pressure, area, and the relevant §1.4.1 global
multiplier.

#### 1.4.4 `ModuleLiftingSurface` part modules **[P]**

Stock winged parts (e.g. `basicFin`, `MainWing`, `wingShuttleDelta`) carry a `MODULE` block in
their `.cfg` with:

| Key | Type | Role |
|---|---|---|
| `name = ModuleLiftingSurface` | string (module type) | Identifies the module among other MODULE children |
| `deflectionLiftCoeff` | float, lift rating | Wing area = 3.51 × this value (plan 049, `[P]`; see below). Earlier revisions read it as m² directly |
| `liftingSurfaceCurve` | string (optional) | `LIFTING_SURFACE_CURVES` set to evaluate; absent → `Default`. Stock: `CapsuleBottom` on 9 parts, `Custom` on 9 rotor blades and propellers (inline curves; see the census below, plan 215) |
| `transformDir` / `transformSign` | `X`/`Y`/`Z`, ±1 (optional) | Part-local axis of the surface normal; absent → +Z. Stock: `Y`, `-1` on the 9 capsule bottoms and 8 EVA crew parts; no wing declares it |
| `nodeEnabled` + `attachNodeName` | bool, node id (optional) | Surface acts only while that node is free (`[H]` on meaning). Stock: `True`, `bottom` on the 9 capsule bottoms |
| `dragAtMaxAoA` / `dragAtMinAoA` | float (optional) | Drag coefficients at max/min AoA bounds — commented-out or absent on several stock parts; not used by this implementation (handled by Physics.cfg defaults) |

**Inline curve sets `[P]` (plan 215; census `[C]`, run over the whole `GameData` tree of the reference install).** 72 parts carry a surface module (`ModuleLiftingSurface`, `ModuleControlSurface` or `ModuleAeroSurface`); 63 name a set that `Physics.cfg` defines (`Default`, `CapsuleBottom`, `SpeedBrake`) and 9 name `Custom`, which it does not. The 9 are the blades and propellers `smallFanBlade`, `mediumFanBlade`, `largeFanBlade`, `smallHeliBlade`, `mediumHeliBlade`, `largeHeliBlade`, `smallPropeller`, `mediumPropeller`, `largePropeller`; all are `ModuleControlSurface`, not `ModuleLiftingSurface` (plan 215's stub said 6; the census found 9). Each carries four child nodes of its own module, named `liftCurve`, `liftMachCurve`, `dragCurve`, `dragMachCurve`, the same four curves a `Physics.cfg` set holds under the shorter names `lift`, `liftMach`, `drag`, `dragMach`. Key counts, 9 of 9: `liftCurve` 5, `dragCurve` 5, `dragMachCurve` 9; `liftMachCurve` 5 on the three heli blades, 7 on the three fan blades, 8 on the three propellers. Every blade defines all four, so 9 of 9 define the full set and the fallback rule below is never exercised by stock data (it is for mods). Stock craft: 6 of 220 craft files use one of these parts (by part: `mediumPropeller` and `smallFanBlade` in 2 craft each; `largeFanBlade` in 1; `smallPropeller` and `mediumHeliBlade` together in 1). **Rule `[P]`:** a module naming a set absent from `Physics.cfg` evaluates its inline curves for the ones it defines and the `Default` set's for any it lacks; the area, deflection and drag-cube rules are unchanged. With no inline curve at all, the surface makes no lift. Evidence level: the census is a count of what the files hold; that the game evaluates them this way is inferred from the key names and has no shipped-game reading yet.

**Correction (plan 049).** This section used to say no module names a curve set and that
orientation has no explicit axis on the module. Both were wrong: the check only looked at wings.
15 stock modules name a curve set and 17 declare `transformDir`/`transformSign` (table above). The
area pairing below was also recorded without being applied: `deflectionLiftCoeff` 7.8 ↔ 27.41 m²
(`MainWing.cfg`), 5.0 ↔ 16.5 m² (`delta.cfg`), 0.12 ↔ 0.42 m² (`basicFin.cfg`), i.e. area ≈ 3.5 ×
the coefficient. A public description of the game's behaviour gives 1.0 ↔ 3.51 m², adopted as
`LiftingSurfaceData.SquareMetresPerLiftRating`. **`useInternalDragModel` (plan 154, `[P]`).** The key
is `True` on all 45 wing-like modules (20 `ModuleLiftingSurface` wings/fins/blades, 24 `ModuleControlSurface`, 1
`ModuleAeroSurface`) and `False` on all 37 body modules (capsules, heat shields, Mk2 parts, EVA suits). Rule: with `True`
the surface's own curve drag (`drag` x `dragMach` x q x area, plus induced drag) is used instead of the part's drag cube;
with `False` the cube stays. The cube is still computed for occlusion, heating and the breakdown; a disabled surface
keeps its cube.

**Lift scale `[P]` (plan 170; was `[H]`, plan 049).** Lift = Cl x liftMach x q x area x `liftMultiplier` (0.036), with
area = `deflectionLiftCoeff` x 1000 (`LiftingSurfaceData.AreaPerLiftRating`); induced drag = Cd x dragMach x q x area x
`liftDragMultiplier` (0.015) with the same area. Lone `deltaWing` (coefficient 2.0), 160 m/s, AoA 7°, 500 m air (q
13,553 Pa, Mach 0.4538): Cl x liftMach = 0.2401 x 0.3762 = 0.0903, lift 0.0903 x 13,553 x 2,000 x 0.036 = 88.1 kN
against the reference 87.5 kN (+0.7 %); surface drag 1,111 N. Ceiling `[P]`: the reference is the owner's decompiled
reconstruction, `OBS-2026-10-11-wing-lift-reconstruction.md`; a shipped-game lift readout lifts it.
**Correction.** Plan 049 dropped `liftMultiplier` and used 3.51 per rating (net 3.51 against 36, 10.3x low), arguing from
a flat-plate sanity check and a public formula. That check could not tell a missing multiplier from a wrong area: only a
reference with known q, AoA and curve values separates them. The reference's total drag (11,852 N) is the 1,111 N above
plus 10,741 N = L sin 7°, i.e. lift acting along the wing normal rather than perpendicular to the flow (plan 171, below). Body lift (plan 120) is unchanged: `Sample` now carries
`liftMultiplier`, so the body path no longer multiplies by it again.

**Normal force `[P]` (plan 171).** The lift term above is a force along the surface normal: seen from the flow, lift = L cos α
and drag = |L| sin α + the curve drag. Lone `deltaWing`, 160 m/s, 7°: 87,476 N / 11,852 N against reference 87,479 / 11,852
(`OBS-2026-10-11`, ceiling `[P]`). The alternative (flow-lift = L, drag = L tan α + curve drag) gives 88,133 / 11,932 and
cannot be excluded at the table's resolution (differs under 1 % at 7°, about 1.5 % at 10°); the first is exact at the lone
wing. Whole-craft wing drag/lift is 0.02 above the lone-wing ratio across the 12 cases (mounted incidence and vertical
surfaces); the trend with AoA and speed matches. Body lift (plan 120) is not tilted.

**Centre of lift [P], plan 233.** A lifting surface's force (lift, induced drag, surface drag, control deflection) acts at the part origin plus its `CoLOffset` (part axes, through the body basis and part rotation like `CoPOffset`; 63 part files, e.g. `deltaWing` -1.2, 0.4, 0). [P]: the key name, and the stability it produces (centre of lift behind the centre of mass, the owner's reference). **Centre of mass [P], plan 297.** A part's mass sits at its origin plus `CoMOffset` (part axes through the part rotation; 79 part files, equal to `CoLOffset` on wings); the centre of mass and the moment of inertia weight that point. The stock `Aeris 4A` is then stable in pitch at 100 / 50 / 10 % fuel.

**Flow at a turning part [P], plan 355.** A part meets the vessel's velocity relative to the air plus its own turning speed about the centre of mass, `v + omega x r`, at the point its force acts (cube: origin + `CoPOffset`; lifting surface: origin + `CoLOffset`; body lift: cube centre); the Mach number scales with the local speed. This is the damping a tail gives in pitch, yaw and roll (a tail moving down meets air moving up past it); at zero angular velocity it is exactly the vessel's flow. For the stock plane at 300 m/s it adds about 0.05 to the short-period damping ratio (0.21 to 0.26). The scalar moment of inertia (plan 020) was checked against a tensor built from the same part masses and boxes: pitch 107,938, yaw 132,693, roll 30,411 against 129,987 kg.m2, so it is above the pitch value (not what makes the plane light in pitch) and 4.3 times the roll value.

**Surface axes [P], fixed in plan 049.** The part-local axes for a lifting surface, measured from
the stock corpus:

- **Normal = part +Z** unless the module declares `transformDir`/`transformSign`. The drag-cube
  face with the largest area is the Z face for 58 of 66 lifting parts (all wings, fins, canards,
  control surfaces) and none of them declares an axis. The other 8 are capsule bottoms/heat
  shields, whose broad face is Y, and they declare `transformDir = Y`, `transformSign = -1`: the
  data and the default agree.
- **Span = part +X.** The `node_attach` direction for lifting parts with one is +X for 47 of 52
  (−X for 2; the remaining 3 are fuselage adapters attaching on Z−). The surface attaches at its
  root, so the attach direction is the span.
- **Chord = part +Y.** The remaining in-plane axis. Not used by the sampler (sin α from the normal
  alone is sufficient; the chord would only matter for which way lift acts *within* the plane, and
  `LiftingSurfaceSampler.LiftDirection` derives that from the flow and the normal).

The normal is composed through `CraftAssembly.AssemblyToBodyBasis` the same way the drag-cube path
does (plan 048): `partToVessel.Rotate(B.Rotate(UnitZ))`.

#### 1.4.4b `ModuleParachute` part modules **[P]** (plan 050)

Five stock parts carry the module (5 of 5 parsed; `ParachuteDataTests`): two drogues and three mains.
Key names are the evidence; what each key means is a reading.

| Key | Values seen | Reading |
|---|---|---|
| `minAirPressureToOpen` | 0.04 main, 0.02 drogue | Ambient pressure (atm) at or above which a staged chute opens (semi-deploys) `[P]` |
| `deployAltitude` | 1000 main, 2500 drogue | Height above ground (m) at or below which a semi-deployed chute fully deploys `[P]` |
| `semiDeploymentSpeed` | 0.5 | Packed → semi-deployed transition, fraction per second (2 s) `[H]` |
| `deploymentSpeed` | 0.12 main, 0.16667 drogue | Semi → fully deployed transition, fraction per second (8.3 s / 6 s) `[H]` |
| `autoCutSpeed` | 0.5 | Speed (m/s) below which a landed chute is cut `[P]` |
| `stowedDrag` / `semiDeployedDrag` / `fullyDeployedDrag` | 0.22 / 1–2 / 100–500 | Scalars of an older drag model; the per-state cubes supersede them. Not used `[P]` |
| `chuteMaxTemp`, `machHeatMultBase`, … | | Canopy heating (plan 119) and the safety and destruction rules of plan 693 `[H]`; see §1.4.4c "Implementation" |

**Drag.** Each chute ships `PACKED`, `SEMIDEPLOYED` and `DEPLOYED` cubes in `PartDatabase.cfg`. The
sim flies the cube of the chute's state; across each opening transition it blends face areas,
coefficients, lengths, centre and extent linearly `[H]` (the data gives the end states, not the
path). Mk16-XL, flow along the stack axis, Mach 0.02, ρ = 1.225 (`--drag-cube-probe`, and the same
through `VesselAeroSampler`): `PACKED` 0.60 m², `SEMIDEPLOYED` 2.3 m², `DEPLOYED` **93.7 m²** of
drag area.

**Correction (plan 050).** The plan put the Mk16-XL's `DEPLOYED` drag area at 234 m² and `PACKED` at
1.50 m², and from that a 7.8 m/s landing. Both figures are 2.5× the probe's own output (2653 N and
17.0 N at 6.8 m/s); the probe line is the measurement. With 93.7 m², a 1.1 t pod + Mk16-XL descends
at 14.0 m/s at 200 m in the Headless reproduction, which is what the cubes predict. Whether that
matches the original game's landing speed is not established here; see `known-bugs.md`.

**Cut `[H]`.** A cut chute stays on the vessel with its `PACKED` cube; nothing detaches. Staging a
chute while landed opens and cuts it in the same step.

#### 1.4.4c Parachute deploy safety, drag per state, and failure **[P]** (2026-10-27)

*Derived from the shipped data files only: the five chute part `.cfg` files, the crew-figure part files,
`PartDatabase.cfg`, `Physics.cfg`, `GameData/Squad/Localization/dictionary.cfg`, and every `.sfs` / `.craft`
under the install. No decompiled source was read.* The question was how chutes deploy, how much drag each
state gives, and when a chute fails. **Short answer: the data gives the inputs and names the rules, but not
the safe-speed formula or the failure rule.** Those need the observation `Q-chute` (`observations/QUEUE.md`).

**(a) Module key census `[C]`, 5 of 5 `ModuleParachute` blocks** (one per chute part; no other stock part
carries the module). Every block has `invertCanopy = true`, `autoCutSpeed = 0.5`, `capName = cap`,
`canopyName = canopy`, `stowedDrag = 0.22`, `semiDeploymentSpeed = 0.5`, and
`clampMinAirPressure` equal to its `minAirPressureToOpen`. The rest:

| Part (`name`) | semi / full anim | `semiDeployedDrag` | `fullyDeployedDrag` | `minAirPressureToOpen` | `deployAltitude` | `deploymentSpeed` | `chuteMaxTemp` | `machHeatMultBase` | `chuteThermalMassPerArea` | part `maxTemp` |
|---|---|---|---|---|---|---|---|---|---|---|
| `parachuteSingle` (Mk16) | `semiDeploySmall` / `fullyDeploySmall` | 1 | 500 | 0.04 | 1000 | 0.12 | 650 | — | — | 2500 |
| `parachuteLarge` (Mk16-XL) | `…Large` | 1 | 500 | 0.04 | 1000 | 0.12 | 650 | — | — | 2500 |
| `parachuteRadial` (Mk2-R) | `…Large` | 1 | 500 | 0.04 | 1000 | 0.12 | 650 | — | — | 2500 |
| `parachuteDrogue` (Mk25) | `…Large` | 4 | 170 | 0.02 | 2500 | 0.16667 | 1600 | 0.25 | 0.09 | 2500 |
| `radialDrogue` (Mk12-R) | `…Large` | 2 | 100 | 0.02 | 2500 | 0.16667 | 1100 | 0.5 | 0.08 | 2500 |

Each part also carries two `ModuleDragModifier` blocks, one with `dragCubeName = SEMIDEPLOYED`, one with
`dragCubeName = DEPLOYED`:

| Part | `SEMIDEPLOYED` modifier | `DEPLOYED` modifier |
|---|---|---|
| Mk16 | 1.25 | 12 |
| Mk16-XL | 0.67 | 25 |
| Mk2-R | 1 | 58 |
| Mk25 | 0.67 | 3.5 |
| Mk12-R | 2.5 | 8 |

The crew-figure part files (8 of 8 `kerbalEVA*`) carry a sibling module, `ModuleEvaChute`, with the
main-chute values above except `deploymentSpeed = semiDeploymentSpeed = 1.0`, plus steering keys
(`chutePitchRate`, `chuteYawRateAt{Min,Max}Speed`, `chuteMaxSpeedForYawRate = 50`, `rotationSpeedDPS = 180`,
…) and `stagingEnabled = false`.

**Negative results `[C]`, across all 5 + 8 blocks:** no key named `semiDeployedAltitude`,
`semiDeployedPressure`, `spreadAngle`, `rotationSpeed`, or anything with `safe`, `risk`, `fail`, `destroy`,
`break`, `maxSpeed` or `maxQ` in it. **No stored number is a safe deploy speed.** `Physics.cfg` has no chute
key either. The three mains carry no `machHeatMultBase` or `chuteThermalMassPerArea`. Whatever values those
take for the mains are code defaults, and the data does not give them.

**(b) Drag cubes per state `[C]` for the values.** Each chute has exactly three cube variants in
`PartDatabase.cfg`, named `PACKED`, `SEMIDEPLOYED` and `DEPLOYED`. None of them is `STOWED`, although that
is the saved state name (d). The table gives the **Y-axis face pair** (slots 2/3, the canopy axis: the
largest extent in every deployed cube) as `area m² / coefficient`, using the §1.5.1 layout:

| Part | `PACKED` | `SEMIDEPLOYED` | `DEPLOYED` | `DEPLOYED` X / Z faces | `DEPLOYED` extent (x, y, z) m |
|---|---|---|---|---|---|
| Mk16 | 0.277 / 0.642 | 0.527 / 1.225 | 52.78 / 8.568 | 72.8 / 7.57, 73.5 / 7.51 | 8.26, 17.83, 8.21 |
| Mk16-XL | 1.108 / 0.733 | 9.335 / 0.655 | 115.0 / 22.31 | 52.6 / 13.2 | 12.15, 18.61, 12.15 |
| Mk2-R | 0.084 / 0.692 | 2.625 / 0.976 | 32.22 / 51.81 | 14.9 / 30.6, 15.1 / 31.3 | 6.45, 10.07, 6.45 |
| Mk25 | 1.108 / 0.781 | 1.108 / 0.624 | 12.23 / 3.131 | 6.08 / 1.87 | 3.96, 10.54, 3.96 |
| Mk12-R | 0.021 / 0.692 | 0.656 / 2.44 | 8.056 / 7.146 | 3.72 / 4.23, 3.78 / 4.31 | 3.23, 5.04, 3.23 |

**The cube coefficient is the `ModuleDragModifier` value times a near-constant `[P]`.** On the canopy
face, divide the coefficient by that state's modifier:

| | Mk16 | Mk16-XL | Mk2-R | Mk25 | Mk12-R |
|---|---|---|---|---|---|
| `SEMIDEPLOYED` coeff ÷ modifier | 0.980 | 0.978 | 0.976 | 0.931 | 0.976 |
| `DEPLOYED` coeff ÷ modifier | **0.714** | 0.892 | 0.893 | 0.895 | 0.893 |

Nine of the ten ratios fall between 0.93 and 0.98, or between 0.89 and 0.90. Modifiers that span 0.67 to
58 do not produce that by chance. This is why the 26 cubes with coefficient > 1 in §1.4.2 / §1.5.1 are
chute canopies: **the precomputed cubes already contain the modifier.** It follows `[H]` that a reader
taking cubes from `PartDatabase.cfg` must not multiply by `ModuleDragModifier` again. Whether the original
applies the modifier at runtime to a cube it renders itself is not in the data. Mk16's 0.714 is unexplained.

**One anomaly, recorded and not resolved.** Take raw canopy-face drag area (area × coefficient) in the
deployed state. Mk2-R gives 32.22 × 51.81 = 1669 m². Mk16 gives 52.78 × 8.568 = 452 m², and Mk16-XL gives
115 × 22.31 = 2566 m². So the cubes make the Mk2-R 3.7× the Mk16, yet its description calls it
"comparable". The description is flavour text, not a measurement, so this does not refute the cubes. It is
a reason to observe the Mk16 and Mk2-R side by side (`Q-chute` step 4). The remaining drogue values: Mk25
38.3 m², Mk12-R 57.6 m².

**Drag at a given q.** The cubes are only an input. Force = q × (the §2.6 assembly over the six faces, the
`DRAG_*` curves and the global multipliers), and that assembly is not closed (§1.4.2: a 1.57× gap remains).
The implementation's own measurements show the size of the factor between raw cube products and flown
drag area. They are not corpus findings:

- Mk16-XL `DEPLOYED`: 93.7 m² flown against 2566 m² raw, a factor of 0.037 (§1.4.4b).
- Mk2-R, from plan 680: 570 kN at 123 m/s and 1.127 kg/m³ is q ≈ 8.53 kPa, so 66.9 m² per chute, against
  1669 m² raw, a factor of 0.040.

The two factors agree within 10%. That supports one shared pipeline and argues against any chute-specific
term `[P]`.

**The legacy scalars `[P]`.** `stowedDrag = 0.22` and `semiDeployedDrag` / `fullyDeployedDrag` do not
follow the cubes. They rank Mk16 = Mk16-XL = Mk2-R (500), while the cubes rank them 452 / 2566 / 1669. They
remain "not used" as in §1.4.4b.

**(c) Localised text `[C]` for the strings. What the strings imply is labelled per line.** The dictionary
search covered "chute", "parachute", "deploy", "safe", "risky", "unsafe", "cut", "destroy" and "shred".
Strings a loader or UI must match are quoted as code literals:

| Key | Text | What it establishes |
|---|---|---|
| `#autoLOC_7003409/10/11` | `Safe`, `Risky`, `Unsafe` | Three safety states `[C]` |
| `#autoLOC_6001342` | `Safe to deploy?` | Per-chute UI field showing that state `[C]` |
| `#autoLOC_6001343–46` | `Deploy Mode`: `When Safe` / `When Risky` / `Immediate` | A user setting: how bad conditions may be before an armed chute opens `[P]` |
| `#autoLOC_6001340/41/53` | `Min Pressure`, `Spread Angle`, `Deploy Limit` | Adjustable fields. `Spread Angle` is the saved `spreadAngle` (d) `[P]` |
| `#autoLOC_6001347–51` | `Cut Chute`, `Deploy Chute`, `Cut Parachute`, `Repack Chute`, `Disarm` | Actions. A chute can be disarmed after staging and repacked after a cut `[C]` |
| `#autoLOC_214899` | `Max Safe Deploy Speed at Home: Approx <<1>> m/s` | A safe speed exists and is **computed** for the home body. It is approximate, and no file stores it (a) `[C]` |
| `#autoLOC_214897/98` | `Semi-Depl. Effective Diam`, `Fully-Depl. Effective Diam` | Per-state diameters, also computed `[C]` |
| `#autoLOC_214903–08` | Stowed / Semi / Fully-Deployed Drag, `Full Deployment Altitude … m`, `Semi Deploy Min Pressure … atm` | The legacy scalars are shown in the part info. `deployAltitude` is in metres and the pressure in atm, which settles both units in §1.4.4b `[C]` |
| `#autoLOC_215326/27` | `Chute destroyed by aero forces and heat.` | Destruction exists, and one message names **both causes together** `[C]` |
| `#autoLOC_214578` | `Cannot deploy while stowed!` | "Stowed" here is a cargo/inventory condition `[P]` |
| tutorial `#autoLOC_314627` | *by default parachutes will not deploy when unsafe, even if you stage them* | The default mode blocks opening while `Unsafe` `[P]` |
| tutorial `#autoLOC_314629` | Icon background shows Safe / Risky / Unsafe. Icon foreground shows Armed, Deployed, Cut/shredded | Four post-staging states; shredding shows as cut `[P]` |
| tutorial `#autoLOC_314692`, `314734` | Once red, an armed chute will not deploy until clear; it deploys itself once low and slow enough | An armed chute waits for safe conditions `[P]` |
| tutorial `#autoLOC_314857`, `315776` | Staged *while still going too fast*, the chute *ripped up* | Speed at opening causes failure `[P]` |
| tutorial `#autoLOC_316452` | A failed drogue *goes to the cut state* (red icon on any background) | **A destroyed chute shows as cut. Whether the part is also removed is not stated** `[H]` |
| `#autoLOC_8004228` | `Cannot deploy parachute while speed is less than 1.0m/s` | Crew-figure chute only `[C]` |

No string names a heat or temperature threshold for chutes. No string says that an open chute fails when
the vessel speeds up afterwards. The destruction message is the only failure string, and its wording does
not say when it fires.

**(d) Saved state `[C]`.** `persistentState` takes only `STOWED`, `ACTIVE` or `CUT`:

| Corpus | Module blocks | `STOWED` | `ACTIVE` | `CUT` |
|---|---|---|---|---|
| Stock `.sfs` (`saves/scenarios` + `saves/training`, 14 of 30 files) | 38 | 31 | 2 | 5 |
| Other `.sfs` (multiplayer and modded saves) | 55 | 53 | 2 | 0 |
| `.craft`, install-wide (72 of 220 files) | 153 | 153 | 0 | 0 |
| `ModuleEvaChute`, all `.sfs` | 261 | 261 | 0 | 0 |

**Negative `[C]`: no file in the corpus has `SEMIDEPLOYED`, `DEPLOYED`, `ARMED` or `DESTROYED` as a saved
value.** Armed, semi-deployed and deployed must therefore be either `ACTIVE` with `animTime` telling them
apart, or values none of these saves happened to catch `[H]`. `animTime` is 0 or 1 in every block (stock:
22 × 0, 5 × 1). The other saved keys:

- `automateSafeDeploy = 0` in every block that has it: 12 of 38 stock, 55 of 55 other, 152 of 153 craft.
  The older stock saves predate the key. Reading 0 as the first option, `When Safe`, fits the tutorial's
  "by default" `[P]`.
- `spreadAngle = 7` in 206 of 206 blocks that have it (absent from stock `.sfs`). It is a per-instance
  field, not a part key.
- Edited `deployAltitude` (50 to 5000) and `minAirPressureToOpen` (0.01 to 0.75) values both occur, which
  confirms both are per-instance settings.

The data cannot say whether a destroyed chute leaves a `CUT` part or no part.

**(e) Heat `[P]` for what is tied, `[H]` for how.** `chuteMaxTemp` is 650 / 1100 / 1600 K on parts whose
`maxTemp` is 2500 in all five. The canopy therefore has a temperature limit well below the part's own,
and the two drogues are rated higher. Only the drogues carry `machHeatMultBase` (0.25, 0.5) and
`chuteThermalMassPerArea` (0.08, 0.09). Read by name `[H]`, these are a separate canopy temperature with
thermal mass = canopy area × `chuteThermalMassPerArea`, heated by a Mach-scaled term weighted by
`machHeatMultBase`. It would sit on the `Physics.cfg` shock-heating scalars (`machTemperatureScalar = 21`,
`machTemperatureVelocityExponent = 0.75`). The only data link between heat and destruction is the
message in (c), which names "aero forces and heat" together. **Whether these are two triggers, one
combined trigger, or heat alone is not in the data.**

**What is not in the data, stated plainly:**

1. The safe-speed formula, and the Risky and Unsafe bands.
2. Whether a fully open chute fails when the vessel later speeds up.
3. Whether destruction removes the part or leaves it `CUT`.
4. The heating model, and the defaults the mains use for the two missing thermal keys.
5. Whether a semi-deployed chute can be destroyed.
6. Whether `ModuleDragModifier` is applied again on top of the `PartDatabase` cubes.

`Q-chute` covers items 1–3 and 6. A Periapsis that keeps chutes indestructible meets the data. A Periapsis
that adds failure must label the rule `[H]` until `Q-chute` reports.

**Implementation (plan 693, owner preferences: the original where the data says it, otherwise fun over realism). Every rule below is `[H]`, in `sim/Craft/ParachuteSafety.cs`, to be replaced by the `Q-chute` readings.**

- *Safety:* load ratio = the larger of dynamic pressure over `34.5 Pa/K x chuteMaxTemp` (Mk16 22.4 kPa, Mk12-R 37.9, Mk25 55.2) and the flow's recovery temperature over `chuteMaxTemp`; under 0.75 Safe, 0.75 to 1 Risky, 1 and over Unsafe.
- *Deploy Mode* (saved `automateSafeDeploy`; 0 = When Safe `[P]`, 1 = When Risky and 2 = Immediate `[H]`): a staged chute arms and opens when the mode allows the safety (When Safe: Safe; When Risky: not Unsafe; Immediate: always). A hand deploy ignores the wait.
- *Max Safe Deploy Speed at Home* (editor part info): the speed at which sea-level home air (1.225 kg/m^3) gives ratio 0.75: Mk16 / Mk16-XL / Mk2-R 166, Mk12-R 216, Mk25 260 m/s.
- *Failure:* a canopy that is out while dynamic pressure is at or over its limit is destroyed: `Cut`, the part stays, "Chute destroyed by aero forces and heat". Heat alone does not destroy it at once; an Unsafe heat reading holds a staged chute, and one opened anyway burns by plan 119's canopy temperature ("canopy burned"). `ModuleDragModifier` is not applied again on the cubes.

#### 1.4.5 `ModuleReactionWheel` and `ModuleRCSFX` part modules **[C]**

Both are `MODULE` blocks inside a `PART` node, and — like every part module — the config node's own
name is the literal string `MODULE`; the module *type* is the value of its `name` key. A reader that
matches the node name against the module type resolves nothing at all. Counts below are over the
stock `GameData/Squad/Parts` tree (358 parts, 343 of which carry at least one `MODULE` node).

**`ModuleReactionWheel` — 23 of 358 parts.**

| Key | Type | Role |
|---|---|---|
| `name = ModuleReactionWheel` | string (module type) | Identifies the module |
| `PitchTorque`, `YawTorque`, `RollTorque` | float, **kN·m** | Per-axis torque capacity. Present on every instance |
| `torqueResponseSpeed` | float | Rate at which output ramps to the commanded value; not modelled |
| nested `RESOURCE { name = ElectricCharge; rate = … }` | node | Power draw; not modelled (documented simplification) |

Units are kN·m, not N·m: `advSasModuleLarge` declares `PitchTorque = 30`, which is 30 kN·m, matching
the 30 kN·m the stock UI reports for that part. Reaction-wheel torque applies to the vessel directly
with no lever arm, so a vessel total is a scalar sum per axis over the parts *that vessel is built
from* — not over the part catalogue.

**`ModuleRCSFX` — 6 of 358 parts.** No plain `ModuleRCS` instance exists in the stock corpus.

| Key | Type | Role |
|---|---|---|
| `name = ModuleRCSFX` | string (module type) | Identifies the module |
| `thrusterPower` | float, **kN** | Thrust per part (`rcsBlockRV-105` declares `1`, i.e. 1 kN) |
| `resourceName` | string | Propellant; `MonoPropellant` on every instance |
| `thrusterTransformName` | string | Names the `.mu` transforms holding real per-nozzle directions — not resolved here |
| nested `atmosphereCurve` | node | Isp against ambient pressure in atm; `key = 0 <isp>` is the vacuum figure |

**Stability assist holds an attitude, not merely a rate.** With assist on and an axis not being
commanded, the commanded rate for that axis comes from the *attitude* error — error angle divided by
`AttitudeHoldTimeConstantSeconds`, clamped — and the rate controller then nulls to that. Outer loop
on angle, inner loop on rate, the outer one deliberately slower than the inner one it commands.
**Added 2026-09-03, after measurement.** The law was rate-nulling alone, which damps rotation but
keeps no memory of heading: a 0.585° nose-over pulse on a straight-up launch left the craft frozen
at 0.585° off vertical with `ω` at zero and gimbal torque at 1e-33 N·m — assist stopped the tumble
and then abandoned the craft at its new attitude. Against a *sustained* disturbance, such as an aero
moment acting off the centre of mass, the craft instead settles at whatever rate the authority
cannot cancel and tips progressively until the trajectory arcs into the ground. This is the "hold
current" mode `023`'s umbrella assigns to `023b`, implemented early because `T` is not usable
without it; `023b` extends the same seam with the other hold targets by supplying a different hold
attitude. The target follows the craft while the player is steering, so releasing the stick holds
the new heading rather than snapping back to the old one, and assist being switched off drops the
target so re-engaging holds the current attitude rather than a stale one.

**Assist on aerodynamic surfaces [H], plan 355.** The proportional hold has a steady attitude error under a steady aerodynamic moment (`M * 1 s * 0.25 s / I`: 14 degrees on the stock plane at 300 m/s, a descent of 39 to 54 m/s with the stick centred). On an axis whose actuator is an aerodynamic surface (surface authority above zero), assisted, not hand-commanded and not on the ground, the demand carries a trim torque that integrates the proportional demand with a 0.5 s time constant (`AssistTrimIntegralSeconds`), bounded by the surfaces' authority and frozen while the demand is saturated; it resets with assist. A craft with no surface authority runs the old law. With a rudder in air the yaw axis is damped, not held (the airframe's weathervane turns the nose into the flow; a held heading kept 1 to 3.6 degrees of sideslip for tens of seconds); pitch and roll keep the hold. A hold-current target for such a craft in air turns with the local vertical (an inertial pitch target drifts up 0.029 degrees per second at 300 m/s over a 600 km body); rockets and craft out of the air keep the inertial hold. Surface authority counts in the hold's braking capacity. Steering surfaces follow their command as a first-order lag at the module's `actuatorSpeed` read as a 1/s rate (25 to 40: 25 to 40 ms); the earlier reading as degrees per second made a 25 degree stroke take 0.6 s and the assist brake a pull 1 s late (10.6 degrees past the release attitude against 1.4); the unit is `[H]`. Airbrakes keep the 70 degree sweep at their speed.

**Hold targets (plan 023b).** Beyond "hold current," stability assist can hold directional targets,
read from the navball frame computed for the active view mode. Each mode uses
`FlightControls.LookRotation(forward, upHint)` to build the hold quaternion from a pair of vectors:
forward is the direction to slew to, and upHint guides the roll component. Four orbital modes
(normal, anti-normal, radial out, radial in) hold fixed directions in the orbital basis and decline
when the orbital basis is undefined (on the pad or at zero velocity). Prograde and retrograde hold
the vessel's velocity direction in the *active speed frame*: in surface view, velocity relative to
the body's surface rotation; in orbit/docking view, inertial velocity. This is a correction to 023a's
navball marker, which was orbital even in surface view — the marker and the nose now agree. When
velocity is near zero (on the pad or in a radial trajectory) these modes decline. Reserved modes
`Target`, `AntiTarget`, and `Manoeuvre` (for 023c/023d) remain inert until their vectors are supplied.

| Mode | Forward | Up hint | Why this pair |
|---|---|---|---|
| Prograde | speed-frame velocity direction | radial out | belly toward body; only pair with obvious meaning to player |
| Retrograde | opposite of prograde | radial out | same |
| Normal | orbital normal | radial out | exactly orthogonal; normal is `r × v` normalised |
| AntiNormal | opposite of normal | radial out | same |
| RadialOut | radial out (away from body) | orbital normal | radial becomes forward; hint falls to other orthogonal axis |
| RadialIn | radial in (toward body) | orbital normal | same |

When the hint is nearly parallel to the desired forward (e.g. vertical ascent where surface prograde
and radial out both point up), LookRotation's fallback hint would produce arbitrary roll. Instead,
substitute the vessel's current up axis, so pitch and yaw are commanded but roll is not. This is
caught by checking if the hint's dot product with forward exceeds cos(0.1 rad) ≈ 0.995 in magnitude.

**Stability assist is a toggle, not a permanent state.** With assist off, reaction wheels and RCS
produce torque only on axes the player is actively commanding.
**Corrected, 2026-09-03:** this sentence used to read "with assist off — *the state a craft launches
in*". That parenthesis is no longer true. Assist now defaults **on** at spawn, a deliberate
divergence from the original game made on request: forgetting to press `T` is a recurring annoyance
and not an interesting decision to have to remember. The consequence for the paragraph below is
real and worth stating rather than burying — the *default* flight experience is now the stabilised
one, so a player who wants an aerodynamic departure to be able to build must switch assist off
first. What the paragraph says about the law itself is unchanged, and the toggle still exists, so
the original's behaviour remains one keypress away.
With it on, the same rate-nulling law also runs on uncommanded axes, holding attitude against
disturbance. Running the nulling law unconditionally (as the first implementation did) makes every
craft immune to aerodynamic departure: release the controls mid-flip and the wheels immediately
spend their full capacity opposing the rotation, so a flip can never build no matter how far aero
torque exceeds wheel authority. The rate-nulling law is the same law whether or not gimballed engines
are present — assist is still a toggle over that law, and this change gives it more authority through
a new torque source, not a different control law.

**Blending policy adopted — gimbal first, then wheels, then RCS.**
**Corrected, 2026-09-03.** This section previously specified wheels first "because they are free",
with the gimbal taking only the shortfall. That was wrong in effect rather than merely in taste: a
stock command pod carries 5 kN·m of wheel authority while a small launcher demands roughly
1.7 kN·m, so the wheels absorbed the entire demand, the gimbal received nothing, and the nozzle did
not move at any stick input. The engine is the dominant authority while thrusting and it is the term
the player can see, so it now takes the demand first and the wheels supplement what full deflection
cannot reach. Because the gimbal is clamped to its own capacity, full stick puts the nozzle on its
`gimbalRange` stop and eases it off as the rate error decays — the gimbal behaves as a position
actuator answering the control input while remaining a torque-limited term inside the rate
controller. Stability assist needs no special case: it places demand on the uncommanded axes, and
the gimbal answers demand from whatever source.

**Correction: attitude-hold gains did not reach the craft's actual torque capacity.** The outer hold
loop clamped commanded rate to `MaxAttitudeHoldRateRadPerSec = 0.25` rad/s and the inner rate loop
converted rate error to torque as `demand = I · omega_error / DefaultResponseTimeSeconds` with
`DefaultResponseTimeSeconds = 2.0` s. The largest torque the hold loop could ever request was therefore
`I × 0.25 / 2.0 = 0.125 · I`. Dividing by `I` in the integrator left a constant angular acceleration —
independent of how much torque the craft carried:

| Vessel inertia | Torque at 45° error | Share of 5000 N·m | Angular acceleration |
|---|---|---|---|
| 2,000 kg·m² | 250 N·m | 5 % | 0.125 rad/s² |
| 8,000 kg·m² | 1,000 N·m | 20 % | 0.125 rad/s² |
| 40,000 kg·m² | 5,000 N·m | 100 % | 0.125 rad/s² |

Why the earlier reasoning failed: 021d deliberately kept `I` out of the *gain* so that `I` would
survive in the *saturation comparison* instead — that is what makes the controller mass-aware. With
these two constants the demand never reached saturation on a light craft, so the saturation comparison
was dead code and mass-independence came back in through the gains.

The fix is three constants, not the two the diagnosis first named.

- `DefaultResponseTimeSeconds` (the inner rate loop) shortens from 2.0 s to **0.25 s** — five
  substeps of `DemoFreePlaySession.PhysicsMaxStep` = 0.05 s. Do not tune below the 0.15 s floor
  without re-deriving it against `PhysicsMaxStep`; too short a time constant asks a substep to
  correct itself entirely each step, which is a limit cycle rather than control.
- The flat `MaxAttitudeHoldRateRadPerSec` clamp is **deleted** and replaced by a braking-distance
  limit. Commanded rate becomes the smallest of `theta / AttitudeHoldTimeConstantSeconds`,
  `sqrt(2 · alpha_max · theta)`, and a civility ceiling of 45 °/s — the player's own full-stick
  rate, on the principle that assist should never slew faster than the player can command by hand.
  `alpha_max` is the craft's genuinely available torque about the error axis (wheels + gimbal at
  the current throttle + RCS only when RCS is enabled) divided by its moment of inertia, so a
  strong craft may slew fast because it can brake and a weak one is held back because it cannot.
  Because `alpha_max` counts only the sources enabled that step, a craft's permitted slew rate
  changes when the player toggles RCS. That is deliberate: the limit must never promise braking
  the craft cannot perform.
- `AttitudeHoldTimeConstantSeconds` (the outer hold loop) shortens from 3.0 s to **1.0 s**.

**The third one was missed by the diagnosis and found only by measuring afterwards, and that is the
part worth remembering.** With the clamp gone and the inner loop stiffened, the binding term became
`theta / 3.0`, so demand was `I · theta / (3.0 × 0.25)` — an angular acceleration once again fixed
by constants alone, with the saturation comparison still never reached. The 2,000 kg·m² pod asked
for 2094 N·m of its 5000 N·m and doubling its wheels still changed that figure not at all. 42 % is
better than 5 % and is the same defect. The braking term did not catch it because the braking limit
and the proportional term cross at `theta = 2 · alpha_max · tau²`, which at 3.0 s sits at 45 rad for
an ordinary pod — beyond any attitude error that exists — so the braking term never bound anything.
1.0 s is four times the inner loop's constant, keeping the cascade separation that stops the outer
loop ringing, and it puts the linear term equal to the 45 °/s ceiling at exactly a 45° error.

After the change the same pod saturates its wheels at a 45° error (5000 N·m of 5000, against 250
before), and doubling its wheels raises commanded torque to 6283 N·m. The properties are pinned by
`ControlAuthorityTests`: capacity is reachable, stronger wheels turn harder, a heavier craft on the
same wheels still accelerates more slowly, the loop settles from 45° in 60 s without its commanded
torque alternating sign, and a weak craft brakes onto its target rather than sailing past it.

**A note on how the earlier numbers survived review, because it generalises.** The tests around the
old gains computed the expected torque as `I · omega / tau` and compared it against the controller's
own `I · omega / tau`. That is a tautology and passes whatever the constants are. The defect was
found only when a test asserted against the *part's declared 5000 N·m* instead. Assert against a
figure known independently of the code under test.

With assist off the behaviour is unchanged: an uncommanded axis produces exactly zero torque, so an
aerodynamic departure is still free to build. That is 021d's deliberate property and none of the
above weakens it.
shorten `DefaultResponseTimeSeconds` from 2.0 s to **0.25 s** (five substeps of `DemoFreePlaySession.PhysicsMaxStep = 0.05` s; do not tune below 0.15 s without re-deriving the physics floor); replace the flat `MaxAttitudeHoldRateRadPerSec` clamp with a braking-distance limit, where the commanded rate becomes the smallest of `theta / AttitudeHoldTimeConstantSeconds`, `sqrt(2 * alpha_max * theta)`, and a civility ceiling of 45 °/s (the player's own full-stick rate, on the principle that assist should never slew faster than the player can command by hand). `alpha_max` is the craft's genuinely available torque on that axis (wheels + gimbal at current throttle + RCS only when RCS is enabled) divided by its moment of inertia — so a strong craft may slew fast because it can brake, and a weak one is held back because it cannot. Note that because `alpha_max` counts only the sources enabled that step, a craft's permitted slew rate changes when the player toggles RCS; that is deliberate, so the limit never promises braking the craft cannot perform. With assist off, the behaviour is unchanged and an uncommanded axis still produces exactly zero torque, so an aerodynamic departure is still free to build.

Demanded torque is `I · ω_error / responseTime`. Gimballed engines supply it first, but only while
firing: gimbal capacity is zero at zero throttle, so cutting the engine restores the pre-gimbal
behaviour exactly, and it covers pitch and yaw only (roll is zero across the stock corpus:
`docs/18` §5.1 records that `gimbalRange` is a single uniform cone on all 36 active `ModuleGimbal`
blocks with no per-axis keys or `gimbalLock`, so there is no data basis for roll authority).
Per-axis gimbal capacity is the sum over gimballed engine mounts of
`thrust share × throttle × lever arm × sin(cone half-angle)`. Reaction wheels then supply whatever
the gimbal could not — all of roll, and any pitch/yaw beyond full deflection — because they are free
but comparatively weak. RCS covers only what remains after both, because it costs propellant. A craft with none of the three sources produces exactly zero
control torque. Gimbal torque per part and RCS torque per part are both idealised as `thrust ×
perpendicular distance from the axis` — upper bounds, since real nozzles fire in fixed directions
recorded in part meshes rather than `.cfg` data. A deflection is a rotation of the thrust vector,
not a free torque: the axial component falls by `cos θ` and a lateral component of `sin θ` appears,
so taking the torque without the force would manufacture angular momentum and silently make the gimbal
a second reaction wheel. Deflection is applied immediately; response-rate slew toward the commanded
angle is not implemented (docs/18 §5.1 notes `gimbalResponseSpeed` exists only on newer parts, so
most stock engines have no slew rate to apply).

**Correction: deflection sign is the negative of commanded torque.** Thrust runs along body +Z and
engines sit aft (arm along body −Z), so for a pitch deflection θ the rotated thrust makes a torque of
−(arm)(thrust)sin(θ) — a positive pitch torque needs a negative deflection. The first implementation
derived the deflection angle from the torque magnitude only, which lost the sign; nose-up and nose-down
commands tilted the thrust the same way and one of the two directions pushed the craft opposite to its
own torque demand.

**Why the moment of inertia must be taken about the centre of mass.** The demanded torque above
carries `I`, and the integrator then divides by `I` again to get angular acceleration. Two failure
modes follow, both observed during 021d: measuring `I` about the vessel's inertial position instead
of its CoM inflates it by roughly `(orbital radius / craft size)²` and zeroes every torque; and
setting the controller gain equal to `I` cancels it exactly, restoring mass-independent rotation.

**Two inputs the aero model cannot run without.** Both were absent in a live session while every
aero evaluator above was individually correct and tested, so both are worth stating as requirements
rather than leaving implicit:

1. An `AtmosphereSource` for the body. A catalogue carrying only `atmTop` (§1.4.3's space/camera
   line) parses cleanly and produces **no** atmosphere source at all — pressure, mean molar mass,
   adiabatic index and the temperature curve must all be present, which means the generator has to
   be given the directory holding `sharedassets9.assets`.
2. Per-part drag cubes joined by part name. See §1.5.1: the authoritative source is
   `PartDatabase.cfg`, not the part `.cfg` files.

With both present, a two-part stack flying broadside at 500 m/s at 5 km on the home body produces
roughly 90 kN·m of aerodynamic torque, against 5 kN·m of reaction-wheel authority for a stock
one-man pod — i.e. aerodynamics dominates attitude control by more than an order of magnitude at
speed, and a craft that shrugs the airflow off is evidence one of the two inputs is missing.

#### 1.4.6 Thermal / radiation scalars (selected) **[C]**

| Key | Value | Role summary from shipped comment |
|---|---|---|
| `spaceTemperature` | `4` | cosmic background temperature |
| `solarLuminosityAtHome` | `1360` | W/m² at home-body orbital distance |
| `solarInsolationAtHome` | `0.15` | atmospheric extinction fraction at home sea-level density, zenith |
| `standardSpecificHeatCapacity` | `800` | kJ / (tonne·K) default part \(c_p\) |
| `blackBodyRadiationMin` / `Max` | `798` / `7000` | visible glow temperature band |
| `thermalIntegrationMinStep` | `0.014` | s, minimum spacing between thermal integration passes |
| `thermalIntegrationMaxTimeOnePass` | `0.07` | s, cap related to multi-pass integration |
| `thermalMaxIntegrationWarp` | `100` | warp factor above which analytic thermal replaces integration |
| `machTemperatureScalar` | `21` | high-mach shock temperature scale |
| `machTemperatureVelocityExponent` | `0.75` | exponent on speed (m/s) in that law |
| `newtonianMachTempLerpStartMach` / `EndMach` | `2` / `5` | blend band between low- and high-mach convection / shock models |
| `aeroFXStartThermalFX` / `aeroFXFullThermalFX` | `2.5` / `3.75` | Mach band over which the re-entry plasma comes in (plan 610; since plan 646 the plasma strength is scaled by it, and the white condensation is only the brief transonic collars) |
| `aeroFXVelocityExponent` | `3.5` | exponent on speed in the air effect's strength |
| `aeroFXDensityScalar1` / `Exponent1` / `Scalar2` / `Exponent2` | `0.0091` / `0.5` / `0.09` / `2` | the density term `s1*d^e1 + s2*d^e2` |
| `aeroFXMachFXFadeStart` / `End` | `0.25` / `0.0875` | density (kg/m3) where the white condensation fades out; the plasma never does |
| `aeroFXDensityFadeStart` | `0.0015` | density below which the whole effect thins out (a square root since plan 646), near the atmosphere's edge |

Full key list is the file itself; a loader must not drop unknown keys (forward compatibility with
mods).

#### 1.4.7 Vessel activation ranges **[C]**

Node `VesselRanges` with seven situation children, each carrying:

| Key | Meaning |
|---|---|
| `load` | distance (m) to load vessel |
| `unload` | distance (m) to unload vessel |
| `pack` | distance (m) to pack (on-rails / sleeper) |
| `unpack` | distance (m) to unpack (off-rails / active) |

Stock values (metres):

| Situation node | load | unload | pack | unpack |
|---|---|---|---|---|
| `prelaunch` | 2250 | 2500 | 350 | 200 |
| `landed` | 2250 | 2500 | 350 | 200 |
| `splashed` | 2250 | 2500 | 350 | 200 |
| `flying` | 2250 | 22500 | 25000 | 2000 |
| `orbit` | 2250 | 2500 | 350 | 200 |
| `subOrbital` | 2250 | 15000 | 10000 | 200 |
| `escaping` | 2250 | 2500 | 350 | 200 |

**Invariant [C as data]:** for several rows `unpack < pack < load ≤ unload` does **not** hold
universally — `flying` has `pack = 25000 > unload = 22500`. Range logic is therefore not a
single nested onion; each threshold is independent and situation-specific.

#### 1.4.8 Orbit drift compensation thresholds **[C]**

| Key | Value | Shipped meaning |
|---|---|---|
| `orbitDriftFramesToWait` | `5` | frames to wait after threshold before engaging compensation |
| `orbitDriftSqrThreshold` | `1E-10` | squared position error vs rails position |
| `orbitDriftAltThreshold` | `4E8` | orbital radius below which compensation may engage (m) |

These are **numerical hygiene** parameters for long-duration on-rails flight, not gameplay
tuning disguised as physics.

---

### 1.5 Part-level mechanical / aero / propulsion inputs

From the config container (`01`) and `PartDatabase.cfg`:

| Source | Fields consumed by sim | Notes |
|---|---|---|
| `PART` pairs | `mass`, `maxTemp`, `skinMaxTemp` (if present), `crashTolerance`, `breakingForce`, `breakingTorque`, thermal modifiers | mass in tonnes in stock content **[P — community convention; confirm via resource density·volume]** |
| `PART/DRAG_CUBE` or `PartDatabase` | named cube variants, 24-float payloads | **787 / 787** `cube =` lines in `PartDatabase.cfg` have exactly **24** numerics after the variant label **[C]**. Layout: six faces × `(area, coefficient, length)` = 18 values, then centre `(x,y,z)`, then size `(x,y,z)` — **grouping, opposite-face pairing, axis mapping and the trailing six confirmed [C] in §1.5.1**; the "depth" reading of the third slot is **refuted**, and the sign ordering inside each face pair is **unresolved**. |
| `MODULE` with `atmosphereCurve` | Isp or thrust multiplier vs atmosphere parameter | 2-field keys dominate (118 of engine-curve keys surveyed); evaluator per `01` §6 |
| `MODULE/PROPELLANT` | resource name + `ratio` | mixture fractions |
| `maxThrust`, `heatProduction` | engine output and waste heat | pairs on engine modules |
| attachment `node_stack_*` / `node_attach` | position, direction, size class | joint anchors; size-class rule still behavioural (`01` §9) |

**Crash tolerance and wheel suspension (shipped-data census, 2026-11-02; denominator 565 top-level `PART` nodes in GameData).**

- `crashTolerance` is present on 558 / 565 parts; values 4–325, median 11.5, mode 12 (107 parts). Its correlation with part mass is r = 0.30 (0.10 on a log scale), so it is not a per-mass energy threshold **[P]**. The changelog tests impact speed against it, which makes its unit metres per second **[P]**. *(2026-11-02, plan 1383: the community wiki page for the basic fin, https://wiki.kerbalspaceprogram.com/wiki/Basic_Fin, shows Impact Tolerance 4 m/s, the config's `crashTolerance = 4`: an impact speed in m/s **[P]**, a second source beside the changelog; the code already reads it so.)* *Owner in-game test pending: impact speed at which a part of known `crashTolerance` breaks.*
- Wheel suspension: 14 `ModuleWheelSuspension` parts. `springRatio` 16–144; `damperRatio` 0.3–7.0, with 6 of 14 above 1, so it is not a standard dimensionless damping ratio **[H]**. `maximumLoad` 3–90 correlates with mass (log-log r = 0.91), but load ÷ mass spans 48–533. **Negative result [C]:** the plan 068 formula `k = springRatio × maxLoad / travel / 18` is not supported. `springRatio × maximumLoad / travel` varies 77× across the 14 parts, and `springRatio` is uncorrelated with `maximumLoad` (r = −0.17) and with mass (r = −0.12). *Owner in-game test pending: suspension stiffness on a wheel of known `springRatio`.*

**Abstract part aero sample API:****Abstract part aero sample API:**

```
sample_drag_cube(cube, v_dir_part_frame, mach, density) → {F_drag, τ_drag}
sample_lift(curve_set, aoa, mach, density, area) → {F_lift, F_induced_drag}
```

Exact composition with the global multipliers in §1.4 is a formula to pin by observation once;
the **inputs and dimensional roles** are fixed by data.

**Implementation-phase note, not a research finding:** `sim/Aero/DragCubeSampler.cs` and
`LiftingSurfaceSampler.cs` (Periapsis implementation, `docs/plans/019-atmosphere-and-drag.md`)
ship a documented `[H]` composition of the §1.4 curves/scalars into this abstract API, reasoned
per-curve from the shipped comments (§1.4.2/§1.4.3) rather than pinned by observation against the
real game, since that behavioral pass has not been done. Treat it as a placeholder implementation
to compare a future observation-pinned formula against, not as this open question's resolution.

---

### 1.5.1 The 24-field drag-cube payload, tested against real part geometry

**Correction to record first.** Revision 2 of this document published the 18 + 3 + 3 split at
`[P]` with the note "face order and axis mapping still observation material." The axis mapping
and most of the face order are settled here **from data alone, with no observation**; only the
sign inside each face pair still needs one. One thing rev.2 *asserted* rather than deferred —
that the third slot of a face triple is a *depth* — does not survive contact with the geometry.
The earlier reasoning failed for a specific and instructive reason:
it read a single `cube =` line, saw eighteen numerals fall into six plausible triples followed
by two plausible vectors, and stopped. It never checked the split against anything outside the
line. Every claim below is checked against a quantity derived independently of the cube payload.

#### The oracle

`PartDatabase.cfg` is a shipped *cache* of precomputed tables. Its trailing six fields make a
claim about real geometry, and the geometry is available independently: `muprobe bbox` composes
every mesh vertex of a `.mu` model into the part frame straight from the bytes — positions from
mesh sub-tag 14 (`02` §8.2), hierarchy from the tag-1 close-marker rule (`02` §8.9.1), root
translation discarded as authoring-scene junk (`18` §10.8) — and reports the axis-aligned
bounds. The two sides share no code and no inputs, so agreement is a falsification test rather
than a restatement.

The walker is the same one `xformsp` uses and reproduces its published figure: **701 of 702**
files byte-exact, the single residual being `decouplerRadialHDM/model.mu` (`02` §8.9).

#### Resolution and cohorts

| Step | Count |
|---|---|
| `cube =` lines in `PartDatabase.cfg`, all with exactly 24 numerics | **787** |
| Distinct `PART` entries carrying at least one cube | **497** |
| Resolved through their `.cfg` to a shipped `.mu` (`18` §10.2 method) | **450** |
| — no part `.cfg` or no matching part node at the `url` path | 35 |
| — model reference did not resolve | 12 |
| Of the 450, referencing exactly one model | **432** |
| **Clean cohort** — exactly one cube variant *and* no geometry-changing module | **155** |

The cohort restriction is not a convenience. A part with several cube variants has a cube per
*animation or variant state* while the shipped mesh is in one authored pose, and a part carrying
`ModulePartVariants`, `ModuleProceduralFairing`, a `ModuleDeployable*`, `ModuleAnimateGeneric`,
`ModuleLight` or an `FXModuleAnimate*` can add, remove or move whole models. Scoring those
against a static mesh would measure the pose mismatch, not the layout. They are counted, not
discarded: the whole-corpus figure with the best-fitting variant per part is given below too.

#### Result 1 — fields 18–20 are the bounding-box centre, 21–23 the extent **[C]**

Cohort of 155 clean parts, relative tolerance 1% (`PartDatabase.cfg` stores four significant
figures, so a tighter bar tests the printer, not the layout):

| Bar | size slots match | centre slots match | both |
|---|---|---|---|
| 10% | 149 / 155 | 148 / 155 | 147 / 155 |
| 1% | 147 / 155 | 148 / 155 | **145 / 155** |
| 0.1% | 144 / 155 | 145 / 155 | 142 / 155 |

The flatness of that column from 10% down to 0.1% is the important part: matches are exact or
they are structural, with almost nothing in between. Over all 450 resolved parts, taking the
best-fitting variant per part, 372 of 441 match both within 1%.

**Falsification test actually run — the axis-permutation control.** All six assignments of the
three measured extents to size slots 21, 22, 23 were scored. Rotationally symmetric parts cannot
tell an X↔Z swap from the identity, so the decisive denominator is the 96 clean parts whose three
extents are pairwise distinct by more than 2%:

| Assignment | Whole clean cohort | Axis-asymmetric subset |
|---|---|---|
| `(x,y,z)` — identity | 147 / 155 | **90 / 96** |
| `(x,z,y)` | 6 / 155 | **0 / 96** |
| `(y,x,z)` | 2 / 155 | **0 / 96** |
| `(y,z,x)` | 2 / 155 | **0 / 96** |
| `(z,x,y)` | 2 / 155 | **0 / 96** |
| `(z,y,x)` | 49 / 155 | **0 / 96** |

Zero for every alternative on the parts that can distinguish them. The `(z,y,x)` row scoring 49
on the full cohort is exactly the rotationally symmetric population and is not a competing
reading. The model-frame axes therefore map straight through: **X→X, Y→Y, Z→Z, no swap, no sign
flip, no permutation.**

**The residual is characterised, not waved away.** Of the 10 clean-cohort parts outside the 1%
bar, **9** are off by a *single common factor on all three axes and all three centre
components* — a correctly-shaped box of the wrong magnitude. That is itself further evidence for
the reading: a mis-parsed field trio would not yield one factor across six fields. The factors
are 0.600, 0.668, 0.800, 0.800, 0.978, 0.995, 1.000, 1.000 and 2.150, and none is derivable from
any scale key present in the part's `.cfg` (`rescaleFactor` is `1` on all of them, no `MODEL`
carries a `scale`). Best available reading **[H]:** `PartDatabase.cfg` is a generated cache and
these entries are stale, computed against an earlier revision of the model — the same class of
trap as `05` §6's "stored names may be fossils". Two of the nine have a factor of exactly 1.000
and fail only on the centre, both landing-gear/rover-wheel parts whose suspension geometry moves.

**The tenth residual is a genuine shape mismatch, and it is the file the byte-level walk already
flags:** `decouplerRadialHDM/model.mu`, the one `.mu` in the corpus that does not consume
exactly (`02` §8.9). Two independent instruments — byte consumption and geometric agreement —
single out the same file with no shared mechanism. That is a corroboration worth stating, and it
means the geometric residual across the clean cohort is **1 of 155**, not 10.

#### Result 2 — fields 0–17 are six `(area, coefficient, length)` triples, faces in opposite pairs **[C]**

Two properties of the *pairing* are checkable without any external geometry at all.

**The area slot is equal between pair members.** Two opposite faces of one convex silhouette
sweep the same projected area, so slots (0,3), (6,9) and (12,15) must agree. They do, within
0.1%: **432 of 435** pairs in the verified cohort, and **740 of 787** lines across the whole
file. Every one of the 47 whole-line exceptions is a flag or flag-decal part where one member of
a pair is **exactly 0** while its partner is large — consistent with a single-sided surface
being invisible from behind, and inconsistent with any reading in which those slots are not a
matched pair. A competing `[6 areas][6 coefficients][6 lengths]` grouping predicts nothing of
the kind, and is independently impossible: it would require slots 6–11 to be drag coefficients,
and those exceed 2.0 on **322 of 787** lines.

**The triples are ordered ±X, ±Y, ±Z, on the same axis mapping as the size vector.** A convex
silhouette normal to axis *k* projects into the plane of the other two axes, so its area cannot
exceed the product of those two extents, and for a boxy part the bound is tight. Testing the
bound rather than equality assumes nothing about the part's shape:

| Face-axis assignment | Area within the predicted bound |
|---|---|
| `(0,3)`→X, `(6,9)`→Y, `(12,15)`→Z | **830 / 870 (95.4%)** |
| rotated one place | 566 / 870 (65.1%) |
| rotated two places | 584 / 870 (67.1%) |

Median fill ratios under the identity assignment are 0.89 (X), 0.78 (Y), 0.92 (Z) with a maximum
of 1.03 — silhouettes that fill most of their box face, which is what real parts look like. The
1–3% overshoots are within the combined slack of four-significant-figure storage and the
renderer-mesh restriction.

**Within a triple, the second field is dimensionless and the third is a length [C].** This is
what separates `(area, Cd, depth)` from `(area, depth, Cd)`, and it is measurable: divide each
field by its axis's extent and see whether the spread tightens (a length) or worsens (a
dimensionless number). Over 870 face records in the verified cohort:

| Slot | p90/p10 spread, raw | p90/p10 spread, divided by that axis's extent |
|---|---|---|
| second (coefficient) | **1.75** | 25.24 |
| third (length) | 15.95 | **8.82** |

The second slot is additionally bounded to `(0, 1]` on **870 of 870** face records in the
verified cohort — minimum 0.0094, maximum exactly 1.0, median 0.82. Corpus-wide it exceeds 1.05
on **26 of 787** lines, and all 26 are `DEPLOYED` parachute canopies or the asteroid/comet
`TypeH` / `TypeI` variants, i.e. entries whose geometry is not the shipped mesh. Reading it as a
normalised drag coefficient is therefore consistent with every line the geometry can vouch for.

**Both trailing fields are per-face, not per-axis [C].** Within a pair they agree only 246 of 435
times (second slot) and 280 of 435 times (third slot). Six faces are genuinely six.

#### Sign census, 2026-11-02 (default cubes in `PartDatabase.cfg`)

These results bear on Q5a. None of them settles it.

- **Area slot** is equal across the pair on 310 / 310 parts symmetric about Y and on 309 / 310 about X **[C]**. Equal areas hold for any convex silhouette, so this cannot say which member is `+`.
- **Coefficient slot** is equal across ±X on 295 / 310 such parts; the 15 that differ are cones and flat parts **[C]**.
- **Nose cone:** the default cube gives +X coefficient 0.041 and −X coefficient 0.536, although the part is mirror-symmetric about X. An unexplained data fact **[C as a reading of the file]**; its cause is not established.
- **±Y:** length differs across the pair on 217 round parts, split 107 / 110 between the two directions; coefficient differs on 95 / 87. There is no global convention for which Y face is `+` **[C]**. The centre offset agrees with one candidate sign reading on about 65% of parts **[H]**.

*Owner in-game test pending: nose cone drag with flow from each end (the Q5a procedure).*

#### Result 3 — what is *not* established

**The third slot is not the axis's own depth. Refuted [C as a negative].** The published `[P]`
called it `depth`, which invites reading it as the extent along that axis or as a recession from
that box face; either would bound it by the extent. It is not bounded:

| Bucket, third slot ÷ that axis's extent | Count of 870 |
|---|---|
| ≤ 1.005 | 710 (81.6%) |
| 1.005 – 1.5 | 137 |
| 1.5 – 2 | 16 |
| > 2 | 7 |

Median 0.51–0.65 by axis, p95 1.18–1.40, maximum 2.27. Per `05` §4 an 81.6% fit is a refutation,
not a rule with exceptions. What survives is only what Result 2 establishes: the field is a
length that scales with the part, is direction-dependent, and is not the extent. Naming it
`depth` in an implementation is a guess dressed as a finding; call it what it measurably is until
an observation settles it.

**Which member of each pair is the `+` face is unresolved.** Nothing in the payload carries a
sign, and the strongest handle the vertex data offers is where the geometry bunches up along the
axis — skew = (vertex centroid − box centre) ÷ extent. If the length field were any kind of
"how far back does the surface sit from this face", the sparse side would carry the larger value
consistently. Over the 98 informative axis-records (|skew| > 0.05) it does so **63 times, 64.3%**
— comfortably below the bar, so the probe is inconclusive and the question stays open (Q5).
Recorded as a negative result so the next attempt does not repeat it: the centroid is too blunt
an instrument, because it is dominated by vertex *density* rather than by occupied volume.

**Implementation-phase note, not a research finding:** `sim/Aero/DragCubeSampler.cs` (Periapsis
implementation, `docs/plans/019-atmosphere-and-drag.md`) had to pick *some* convention to ship a
working evaluator despite Q5a being open, and documents, in its own doc comment, that it treats
the first stored member of each axis pair as the `+` face (i.e. field order 0..5 → `+X,−X,+Y,−Y,
+Z,−Z`). This is an engineering placeholder, isolated to one lookup table in that file so a real
answer to Q5a is a local change, and is **not** evidence toward closing Q5a — it carries no `[C]`/
`[P]`/`[H]` label because it is not a claim about the corpus at all.

#### Two secondary rules the comparison forced out

Both are needed to get from the mesh to the cube frame at all, and both have small but unanimous
denominators, so both are `[P]`, not `[C]`.

1. **An absent `rescaleFactor` key means `1.25`, not `1` [P].** 14 of the 450 resolved parts omit
   the key; of the 4 in the clean cohort, **4 of 4** fit within 1% reading it as `1.25` and
   **0 of 4** reading it as `1`. Aggregate scores agree in direction (277 vs 271 of 309
   single-variant parts).
   The same key also fixes the units of attach-node positions (x `scale` x `rescaleFactor`, [C]) and,
   as the **model rule [P]**, the drawn model's size (x `rescaleFactor`, not `scale`): see `01` §7.1
   "Units of a node position".
2. **The cube frame excludes the model root object's own rotation and scale [P].** Only parts
   whose `.mu` root carries a non-identity transform can distinguish this; there are 2 in the
   clean cohort, and **2 of 2** fit only when the root transform is treated as identity, **0 of
   2** when it is applied. The clearest single case is `strutCubicOcto/model.mu`, whose root
   holds a −90° rotation about X: applying it swaps the Y and Z extents relative to the stored
   cube, and dropping it makes them agree. This does **not** contradict `18` §10.8 — that
   section is about placing a model in a part for rendering, and a table precomputed in the
   root's local frame is a different question. A loader must therefore not reuse one composed
   transform chain for both purposes.

#### What a loader should do

1. Parse a `cube =` line as `<label>` then exactly **24** comma-separated numbers; reject any
   other arity rather than padding.
2. Read fields 0–17 as six triples in the order **+X, −X, +Y, −Y, +Z, −Z** *up to the unresolved
   sign within each pair* — i.e. treat the pair as `{X, X}` and do not depend on which member is
   which until Q5a closes. Field 0 of a triple is a projected area in m², field 1 a coefficient in
   `(0,1]`, field 2 a length in metres of unestablished meaning.
3. Read fields 18–20 as the bounds centre and 21–23 as the bounds extent, in the part frame,
   axes unpermuted.
4. Expect several cubes per part, keyed by label: **341 of 497** parts ship exactly one, and the
   distribution runs 1 (341), 2 (70), 3 (61), 4 (10), 5 (13), 9 (2). Assuming one cube per part
   silently drops 156 parts' worth of states. **36** distinct labels appear; the vocabulary is
   not a closed enum a loader may validate against — `Default` (343 occurrences) dominates, and
   the rest are state names (`neutral` / `fullDeflectionPos` / `fullDeflectionNeg`,
   `RETRACTED` / `EXTENDED_A` / `EXTENDED_B`, `PACKED` / `SEMIDEPLOYED` / `DEPLOYED`,
   `Fairing` / `Clean`, `A` / `B`, `TypeA`…`TypeI`) and bare integers (`0`, `1`, `2`, `3`, `4`,
   `50`, `100`) used as animation-state or variant keys. One part lists the label `Default`
   twice. Keep them as strings.
5. Do not treat the table as authoritative geometry. It is a generated cache and **at least 9 of
   155** clean entries are demonstrably stale by a uniform scale factor. If the engine
   recomputes cubes, these are a fixture set to compare against, not ground truth.

**Two file-level malformations, found reaching 787/787 (rev.4) [C].** The 787/787 arity figure
above (also §1.5, §7) is exact only if a loader recovers from two genuine defects in the shipped
`PartDatabase.cfg`, found by a naive `PART`→`DRAG_CUBE` walk landing on 783, four short:
1. `.../SP-10C/solarPanelSP10C` is missing its own `PART {` header: its `url` line and a 3-cube
   `DRAG_CUBE` node sit at file scope, followed by a surplus closing brace (the container parser,
   `01`, already surfaces this as a diagnostic). A loader must adopt an orphaned `DRAG_CUBE` into
   the most recently seen `url` at the same nesting depth, not require it to be a `PART` child.
2. `.../Size5Flag/FlagDecal_5_0/size5_flagPart` is missing its own closing brace, so the next
   `PART` (`.../MpoProbe`, one cube) parses as its child rather than a sibling. A loader that
   recurses into a `PART`'s non-`DRAG_CUBE` children recovers it — at the cost of that one part's
   cube appearing twice in a naive per-`PART` count (once nested, once wherever it is otherwise
   listed), which is the reason distinct-`url` and total-entry counts differ by exactly one (§1.5,
   497 vs 498) once both defects are handled. This is the same class of defect `05`'s method
   expects to find in shipped data — not decoded incorrectly, genuinely malformed — and is
   recorded here rather than silently patched around, per `04` §5.

#### Tooling

```
dotnet run -c Release --project analysis-tools/muprobe -- <GameData-path> bbox "*" > bbox.tsv
python3 analysis-tools/dragcubecensus.py <install-root>
python3 analysis-tools/dragcubegeom.py <install-root> bbox.tsv
```

`bbox` is a new single-purpose mode: composed mesh bounds per file, under three filters (all
mesh chunks / renderer-owned meshes only / renderer-owned with the root transform treated as
identity) plus the vertex centroid. `dragcubecensus.py` is the text-only stage — arity, label
vocabulary, and the internal pair invariants. `dragcubegeom.py` is the cross-reference and
produces every number in this section.

#### Computed cubes for third-party parts (plan 629) **[H]**

`PartDatabase.cfg` is written by the original game and holds only the parts it has seen, so a part of a
third-party folder under `GameData` has no entry. For those parts (any folder but `Squad/` and
`SquadExpansion/`, with no inline `DRAG_CUBE` node either) `ComputedDragCube` fills the same fields from the
model: the render meshes are drawn orthographically along each axis into a grid of 96 pixels on the longer
side; a face's **area** is the covered pixels (the silhouette, the same on both sides of an axis); its
**coefficient** is the mean over those pixels of the squared cosine between the axis and the normal of the
nearest triangle on that side (Newtonian impact: 1 for a flat end, less for a cone), mapped by
`0.29 + 0.72 x` (a fit against the stock cubes); its **length** is the extent along the axis. Centre and
extent are the mesh bounds, as `PartMeshBounds` measures them.
Calibration on the stock install (293 parts whose stored extent agrees with the mesh within 10 %, the
variant parts left out): silhouette area computed over stored, median 1.001 (10th to 90th percentile 0.987 to
1.031), within 10 % on 761 of 820 axis pairs; coefficient, stored mean 0.804 against computed 0.799, mean
absolute error 0.085 over 1640 faces (the unmapped Newtonian value fits at R^2 0.66). The areas are close; the
coefficients are a rough match, and nothing here claims the original's numbers for a part it never measured.

---

### 1.6 Resource system contract

#### Definitions — `ResourcesGeneric.cfg` **[C, 10 of 10]**

| `name` | `density` | `flowMode` | `transfer` | `hsp` (heat capacity related) |
|---|---|---|---|---|
| `LiquidFuel` | 0.005 | `STACK_PRIORITY_SEARCH` | `PUMP` | 2010 |
| `Oxidizer` | 0.005 | `STACK_PRIORITY_SEARCH` | `PUMP` | 1551 |
| `SolidFuel` | 0.0075 | `NO_FLOW` | `NONE` | 920 |
| `MonoPropellant` | 0.004 | `STAGE_PRIORITY_FLOW` | `PUMP` | 3000 |
| `XenonGas` | 0.0001 | `STAGE_PRIORITY_FLOW` | `PUMP` | 120 |
| `ElectricCharge` | 0 | `STAGE_PRIORITY_FLOW` | `PUMP` | 0 |
| `IntakeAir` | 0.005 | `ALL_VESSEL` | `PUMP` | 10 |
| `EVA Propellant` | 0.005 | `NO_FLOW` | `PUMP` | 3000 |
| `Ore` | 0.010 | `ALL_VESSEL` | `PUMP` | 1000 |
| `Ablator` | 0.001 | `NO_FLOW` | `NONE` | 400 |

#### `flowMode` vocabulary observed on parts + definitions **[C]** (counts superseded 2026-11-02, see the correction below)

| Token | Occurrences (part+definition survey) |
|---|---|
| `STAGE_PRIORITY_FLOW` | 37 |
| `STAGE_STACK_FLOW_BALANCE` | 11 |
| `NO_FLOW` | 3 |
| `ALL_VESSEL` | 2 |
| `STACK_PRIORITY_SEARCH` | 2 |

**Correction, 2026-11-02.** The counts above are not tank or part-definition data. Tanks carry no `flowMode`. The tokens occur in two places only:

- the per-resource definitions in `ResourcesGeneric.cfg`: `LiquidFuel` and `Oxidizer` `STACK_PRIORITY_SEARCH`; `MonoPropellant`, `XenonGas`, `ElectricCharge` `STAGE_PRIORITY_FLOW`; `SolidFuel`, `EVA Propellant`, `Ablator` `NO_FLOW`; `IntakeAir`, `Ore` `ALL_VESSEL`;
- `resourceFlowMode` / `FlowMode` overrides on 20 parts: jets and rapier engines (`STAGE_STACK_FLOW_BALANCE` for `LiquidFuel`), and RCS and some converters (`STAGE_PRIORITY_FLOW`).

The original counts (37 / 11 / 3 / 2 / 2) reproduce only if a saved game file is counted: 34 of the 37 `STAGE_PRIORITY_FLOW` occurrences come from saves. Save files are neither part nor definition data, so they were the wrong population for this table. `Both` in craft files is a UI state, not a flow mode. Reachability for each mode remains **[H]**. *Owner in-game test pending: which mode a tank, a jet and an RCS block actually draw from.*

**Semantic requirement (what, not algorithm source):** each mode is a pure function

```
request(resource, amount, consumer_part, vessel_graph, stage_state) → allocations[]
```

such that \(\sum \mathrm{//} = \min(\mathrm{amount}, \mathrm{available\_under\_mode})\) and no
allocation references a part outside the mode's reachability set. Reachability rules per token
are **[H]** until observation or an independent design decision documents them; the **names**
are fixed data literals a stock-compatible flow layer must recognise.

`transfer = PUMP | NONE` gates manual transfer UI/actions **[P]**.

Save-level `resourceTransferAllowedRadius = 250` (metres) appears consistently in career
persistents **[C in sampled saves]** — cross-vessel transfer range.

#### Intake air and jet thrust (plan 091)

Measured from the part files (`analysis-tools/intakecensus.py`, 2026-10-09, 489 live parts): `ModuleResourceIntake` is on
12 parts, with `resourceName = IntakeAir`, `area` 0.001 to 0.03, `intakeSpeed` 5 to 75, `checkForOxygen = true` on 12 of
12 and a `machCurve` on 11 of 12; 7 of 7 engine modules that burn `IntakeAir` carry `ignoreForIsp = True` on it,
`useVelCurve = True`, `useAtmCurve = True`, a `velCurve` (x from 0 to 2.1 .. 6) and an `atmCurve` (x from 0 to 1) **[C]**.
What follows is how Periapsis turns those keys into numbers; the corpus gives the keys, not the formula.

| Rule | Label |
|---|---|
| `IntakeAir` is `ALL_VESSEL`: an engine group may draw it from any intake tank aboard, not only from its own feed section. Every other resource keeps the section rule. | **[P]** (the flow mode is `[C]`; its use for a jet is the plain reading) |
| `ignoreForIsp`: `ṁ = F / (Isp · g0)` is the flow of the propellants **without** the key; each ignored propellant is drawn on top at its volume ratio. The turbofan (ratio 8, equal densities) burns fuel at `F/(Isp·g0)` and 8 air units per fuel unit, nine times the flow of the old whole-mix reading. Δv and burn-time estimates count the fuel only (air is gathered, not carried). | **[P]** |
| Jet thrust and flow are scaled by `velCurve(Mach) · atmCurve(ρ/ρ₀)`, each factor only when its `use…Curve` flag is set. Mach is the surface-relative airspeed over `√(1.4 · 287 · T)` (340 m/s without a temperature); ρ₀ is the body's sea-level density; curve inputs clamp to the key range; zero density gives zero thrust for a jet with an `atmCurve`. That the x axes are Mach and density ratio fits the key ranges. | **[H]** |
| Each intake gathers `K · area · ρ · (airspeed + intakeSpeed) · machCurve(Mach)` units of `IntakeAir` per second into its own tank, capped at its capacity, with `K = 120` (`sim/Resources/IntakeAir.cs`): the smallest round value that lets the stock plane (2 shock-cone intakes, 2 turbofans: demand 10.6 units/s) hold full thrust standing still at sea level (supply 11.0). Orientation and angle of attack are ignored. Gathering runs on every physics step (landed or flying) and never on rails or warp steps. | **[H]** |
| Every atmosphere is treated as breathable. `checkForOxygen` is `[C]` on the intakes, but no body data this repository reads carries an oxygen flag. | **[H]** |
| Unlimited-propellant mode keeps the intake tanks full, so a harness can test thrust apart from supply. | design choice |

Production is gathered at the start of the step and drawn during it, so a step longer than the tanks' capacity over the
demand (about 0.4 s for the stock plane) would starve; the session's steps are far shorter. See
`docs/plans/091-air-intakes.md`.

#### Engine modes and spool (plan 092)

Census: `docs/analysis-tools/enginemodecensus.py` and its committed output.

| Rule | Label |
|---|---|
| A part's engine modes are its engine modules. With a `MultiModeEngine` module (2 parts in the install), the module whose `engineID` equals `primaryEngineID` is the primary mode, the one equal to `secondaryEngineID` the secondary (2/2 match). Without it a part has one mode, its first engine module | **[C]** keys and match; file-order fallback on a mismatch is a design choice |
| A saved `MultiModeEngine` carries `runningPrimary` (`True` 19/19) and `autoSwitch` (`True` 4, `False` 15). Periapsis reads both at launch and saves both in flight saves | **[C]** keys |
| Auto-switch is available unless the module says `autoSwitchAvailable = False` (the key appears only with that value, 1/2 parts) | **[H]** |
| Auto-switch: on a powered step, an active two-mode engine with auto-switch on goes to the secondary when the primary mode's jet scale (`velCurve · atmCurve`, above) falls below 0.05 or its mix is starved, and back when the primary's scale rises above 0.15. A primary without jet curves never auto-switches. The thresholds are invented | **[H]** |
| `engineAccelerationSpeed` / `engineDecelerationSpeed` (18 / 7 engine modules: the 7 air-breathing modules carry both, 11 solid boosters only the first) are the rates of a first-order lag: each engine's output fraction approaches its target (throttle × thrust limit, 0 when unfed) by `1 − exp(−rate · dt)` per step, the first rate rising, the second falling. A missing key is instant in that direction. The output fraction replaces the throttle for that engine's thrust. Propellant flow follows `min(output, target)` instead: on spool-up the engine burns at its output, on spool-down at its target (zero after a cut), so the rotor coasts down without burning fuel (owner's design choice, 2026-10-14, plan 225). An engine starved of propellant likewise coasts down rather than stopping. Engines without spool keys follow the throttle exactly, also on a craft where another engine spools | keys **[C]**; the lag reading **[H]** (a linear ramp would fit the keys as well); the fuel rule **[H]** |
| Spool state is not saved. A loaded flight starts each engine at its target; on rails it snaps to the target | design choice |

#### Mass coupling

\[
m_{\mathrm{part}}(t) = m_{\mathrm{dry}} + \sum_i \rho_i \, q_i(t)
\]

with \(\rho\) from definitions and \(q\) in resource units. `ElectricCharge` has \(\rho = 0\)
**[C]**, so it does not affect mass.

**Rule (plan 232):** the centre of mass and the moment of inertia follow the current resource mass. Each part's mass is its dry mass plus the contents of the tanks it owns now, not the launch load; the vessel is refreshed when the summed part change passes 0.1 % of its mass (at least 1 kg), and the vessel's position moves by the centre-of-mass shift so the craft does not jump. The rotation's velocity change at the shift is neglected **[H]**. Tanks with no owning part stay in the part that was counted with them at spawn.

---

### 1.7 Outputs the simulation must expose

| Output channel | Contents | Consumer |
|---|---|---|
| Vessel state | \(r, v, q, \omega\) in body-inertial; situation; reference body | presentation, map, targeting |
| Part state | temperatures (skin/internal), resources, joint forces, failed flags | UI, shaders (`_TemperatureColor`, `_BurnColor` — data literals in materials, see `02`/`03`) |
| Environment sample | atmosphere \(\rho, p, T, c_s\); insolation; biome id **[H]** | aero, intake, science |
| Orbit predict | elements, Apoapsis/Periapsis radii, period, time-to-AN/DN | map view, manoeuvre tools |
| Impulsive Δv solve | burn vector in vessel frame, UT | manoeuvre nodes |
| Per-source forces and torques | thrust, drag, lift (each separate), gravity, reaction-wheel torque, gimbal torque, RCS torque; each with magnitude and application point in vessel body frame | force visualization, diagnostics **[C plan 025]** |
| Events | SOI enter/exit, stage, decouple, dock, splash, crash, overheat | systems / career later |

All outputs are plain data transfer objects. No engine types cross this boundary (ADR-002). Per-source force components are required to reconstruct the total forces and torques the simulation computes.

---

## 2. Atomic business principles (the what)

### 2.1 Coordinate and rigid-body invariants

Let \(r\) be position, \(v = \dot r\), \(q\) orientation, \(\omega\) body rate.

1. **Single owner:** for each vessel, exactly one authoritative \((r,v,q,\omega)\) at time \(t\).
2. **Frame consistency:** converting body-inertial ↔ star-inertial uses only the current
   ephemeris of the reference body; conversion is invertible within numerical tolerance.
3. **Mass positivity:** \(m \ge m_{\min} > 0\) with \(m_{\min}\) informed by `partRBMassMin`
   when dynamic bodies are active.
4. **Quaternion unit:** \(\|q\| = 1\) after every orientation update (renormalise; do not let
   integration drift accumulate).
5. **Projection purity:** camera origin never writes back into authoritative state.

### 2.2 Two-body orbital mechanics

Dominant attractor with gravitational parameter \(\mu\). Point-mass field:

\[
\ddot r = -\mu \frac{r}{\|r\|^3} + a_{\mathrm{pert}}(t, r, v)
\]

where \(a_{\mathrm{pert}}\) collects thrust, aero, third bodies (normally zero under patched
conics), etc.

#### Classical element set

\[
\{a, e, i, \Omega, \omega, \nu\}\quad\text{or equivalently}\quad\{a, e, i, \Omega, \omega, M\}
\]

with mean motion \(n = \sqrt{\mu / |a|^3}\) for ellipse, and hyperbolic analogue for \(e > 1\).

#### Kepler / universal-variable propagation (on-rails)

Given elements at epoch \(t_0\), state at \(t_1\) is the unique two-body solution along the conic.
Implementation choice (universal variable vs classical anomaly iteration) is internal; the
**acceptance tests** are closed-form:

| Case | Invariant |
|---|---|
| Circular equatorial | constant \(\|r\|\), period \(T = 2\pi\sqrt{a^3/\mu}\) |
| Elliptical | \(r_p = a(1-e)\), \(r_a = a(1+e)\); energy \(E = -\mu/(2a)\) constant |
| Hyperbolic | excess speed \(v_\infty = \sqrt{-\mu/a}\) for \(a < 0\) |
| State ↔ elements round trip | identity within tolerance for \(e \in [0, 1-\varepsilon]\) and safe \(e > 1\) |

**Degenerate guards** (must not throw through normal gameplay; return defined errors — §3):

- \(e \approx 0\): \(\omega\) undefined → freeze conventional zero.
- \(i \approx 0\): \(\Omega\) undefined → freeze conventional zero.
- parabolic \(e \approx 1\): use universal variable; do not divide by \(1-e\).

### 2.3 Patched conics — SOI state machine

Abstract states for a vessel's **gravitational domain**:

```
                    R_SOI test
   ┌──────────────────────────────────────────┐
   │                                          │
   ▼                                          │
┌──────────────┐   enter child SOI   ┌─────────────────┐
│ DOMINATED_BY │ ─────────────────► │ DOMINATED_BY     │
│ parent body  │ ◄───────────────── │ child body       │
└──────────────┘   exit child SOI    └─────────────────┘
```

**Transition rules (invariants):**

1. At most one dominant body at a time **[C as design of patched conics]**.
2. Enter child when \(\|r - r_{\mathrm{child}}\| < R_{\mathrm{SOI,child}}\) (and child is the
   deepest such body in the tree — moon before planet when both contain the point).
3. Exit child when \(\|r - r_{\mathrm{child}}\| > R_{\mathrm{SOI,child}}\) (with hysteresis
   **[H]** if observation shows chattering; not evidenced from data alone).
4. On transition, **state vector is continuous** in star-inertial frame; only the element set
   and `REF` rewrite. Energy w.r.t. the new primary jumps by definition of patched conics —
   that discontinuity is allowed; position/velocity are not.

**Escape / capture** are labels on the conic w.r.t. the current primary (\(e>1\) vs bound),
reflected in situation tokens `ESCAPING` / `ORBITING` **[P mapping]**.

### 2.4 Time propagation modes

Abstract modes:

| Mode | State label | Principle |
|---|---|---|
| Physics integration | `PHYSICS` | integrate forces at high rate; joints, aero, thrust live |
| On-rails | `RAILS` | Kepler propagation under dominant \(\mu\); structure frozen |
| Seamless handoff | `RAILS ↔ PHYSICS` | at mode switch, \(r,v\) match; elements recomputed |

Warp factor \(w \ge 1\) scales the mission-time advance per wall tick. Thermal data
(`thermalMaxIntegrationWarp = 100`) implies a **threshold where analytic thermal replaces
stepped thermal** **[C as config intent]**; orbital mode selection thresholds are otherwise
**[H]** pending observation (altitude, acceleration, time-to-SOI, player warp UI).

**Invariant:** wall-clock instability must not corrupt mission time monotonicity:
\(t_{n+1} \ge t_n\).

**Physics runs on a fixed tick, not on the frame time (plan 1485, implementation choice).** The step of the `PHYSICS` mode is a fixed tick (two global settings, 5 to 120 Hz: a high rate of 30 Hz and a low one of 10 Hz by default, plan 1494; the original's own is a constant 0.02 s), so a craft flown with the same inputs follows the same trajectory at any frame rate. **The rate follows what the flight needs (plan 1494, implementation choice, owner's rule).** The high rate holds on any ground or surface contact (or a descent that reaches the ground within 5 s), another craft within 200 m, inside an atmosphere, while RCS fires, at a stage press or when the vessel list changes, under player input, and while the throttle or an engine's spool moves; the low rate is for vacuum with no contact and nothing near. It goes up in the frame a reason appears and comes down after 3 s of real time without one; the tick length changes only between frames. Attitude control and the other integrators run in substeps of at most 0.05 s inside a tick, so a 5 Hz tick (0.2 s) is four substeps of the same stability as a 20 Hz one. An accumulator turns the frame time into whole ticks (at most 0.1 s of real time a frame; what is over is dropped and the game slows down), the picture between two ticks is the blend of the last two, and rails warp (10x and above) is analytic and keeps one step per frame. Physics warp 2x to 5x runs that many base ticks a frame while they fit under the cap, then stretches the ticks (to 2x), then lets the time rate fall. The original's own behaviour here is from public knowledge, **[P]**.

### 2.5 Atmosphere sampling

For a body with atmosphere, at altitude \(h = \|r\| - R\):

\[
\begin{align}
h &< 0 &&\rightarrow && \text{subsurface / ocean branch (separate)} \\
0 \le h &< h_{\mathrm{atm}} &&\rightarrow && (\rho, p, T, c_s) = \mathrm{EvalCurves}(h,\ldots) \\
h &\ge h_{\mathrm{atm}} &&\rightarrow && \rho = 0,\ \text{vacuum thermo}
\end{align}
\]

Curve evaluator = same Hermite family as `01` §6 **[C shared requirement]**. Static pressure
and temperature tables are body inputs (§1.2); global solar constants come from `Physics.cfg`.

Speed of sound and mach: \(c_s = c_s(T,\gamma,M)\), \(\mathrm{Ma} = \|v_{\mathrm{rel}}\| / c_s\)
with \(v_{\mathrm{rel}}\) relative to co-rotating air **[P — co-rotation assumed for stock-like
aero]**.

### 2.6 Aerodynamic force principle

Dimensional skeleton required by the data (multipliers × cubes × mach curves):

\[
F_{\mathrm{drag}} = - \tfrac{1}{2}\, \rho\, \|v\|^2\, A_{\mathrm{ref}}\, C_D(\hat v, \mathrm{Ma}, \mathrm{cube})\, \hat v
\times \text{(global drag multipliers)}
\]

\[
F_{\mathrm{lift}} = \tfrac{1}{2}\, \rho\, \|v\|^2\, A\, C_L(\alpha, \mathrm{Ma}, \mathrm{curve\_set})\, \hat L
\times \text{(lift multipliers)}
\]

Exact \(C_D\) assembly from tip/surface/tail cubes and `DRAG_*` curves is a single pure
function to be pinned by fixture tests against recorded samples — **not** by reading original
code. Until fixtures exist, treat §1.4–§1.5 as the complete input alphabet.

What §1.5.1 now adds to that alphabet: per face the sampler has a projected **area** in m², a
**dimensionless coefficient in `(0,1]`**, and a **length** whose meaning is open (Q5b). The
tip / surface / tail distinction in `Physics.cfg` is therefore a function of the flow direction
against the six faces, not of a fourth stored quantity — there is no unaccounted field left in
the payload to carry it.

### 2.7 Thermal principles (data-documented)

Shipped comments in `Physics.cfg` define the *shape* of the model the configuration expects:

1. **Dual temperatures per part:** skin and internal, with separate analytic lerp rates
   (`analyticLerpRateSkin`, `analyticLerpRateInternal`).
2. **Convection** blends a low-mach Newtonian branch and a high-mach branch between mach 2 and 5.
3. **Shock temperature** (high mach) scales as
   \(T_{\mathrm{shock}} \sim \mathtt{machTemperatureScalar}\cdot v^{\mathtt{machTemperatureVelocityExponent}}\)
   (speed in m/s) — formula shape from shipped comment **[C as config documentation]**.
4. **Integration vs analytic:** below `thermalMaxIntegrationWarp`, stepped integration with
   min/max passes; above, analytic approach to equilibrium.
5. **Failure:** when temperature exceeds part `maxTemp` / skin max, part is destroyed or
   disabled — exact residual behaviour is observation material.

Shader-facing outputs `_TemperatureColor` and `_BurnColor` are presentation bindings driven by
these temperatures (plan §4.2); the sim emits scalars, not colours.

#### 2.7.1 Thermal PART keys — census (2026-10-03, Periapsis plan 070)

**Derived from:** the bytes of the shipped `GameData/**/*.cfg` part files and install-root
`Physics.cfg` only, by `analysis-tools/thermalkeycensus.py <install-root>` (PART-anchored: a key counts
only as a direct pair of a top-level `PART` node, or of a depth-2 child where stated). No loader or
program text consulted. Effective values follow `01` §2.2: the text after the first `=`, cut at the
first `//`, trimmed.

Denominator: **565** top-level `PART` nodes in 565 files.

| Key | Where | PART nodes | Values (most common) | Trailing `//` comment |
|---|---|---|---|---|
| `maxTemp` | PART pair | **556 / 565** | 2000 ×313, 1200 ×60, 2400 ×49, 2600 ×29, 2500 ×29; 19 distinct | 427, of which **421** have the form `// = N` |
| `skinMaxTemp` | PART pair | 32 / 565 | 2000 ×9, 800 ×8, 2400 ×5; 8 distinct | 1 |
| `emissiveConstant` | PART pair | 218 / 565 | 0.8 ×84, 0.95 ×74, 0.87 ×17; 11 distinct | 54 (prose) |
| `thermalMassModifier` | PART pair | 133 / 565 | 8.0 ×41, 2.0 ×25, 6.0 ×24; 16 distinct | 5 (prose) |
| `heatConductivity` | PART pair | 78 / 565 | 0.06 ×50, 0.04 ×13, 0.001 ×6, 0.12 ×3 | 64; on 0.06 lines the comment reads "half default" (39) |
| `skinInternalConductionMult` | PART pair | 77 / 565 | 4.0 ×49, 0.25 ×18, 2000 ×6 | 0 |
| `heatProduction` | **not** a PART pair (0 / 565) | 58 / 565 inside a `MODULE` child: `ModuleEngines` 33, `ModuleEnginesFX` 25 | 550 ×9, 175 ×6, 150 ×5 | — |

Findings, with labels:

1. **`maxTemp = A // = B` has effective value A** **[C]** under `01` §2.2's comment rule (421 of 556
   lines carry such a comment; 0 of 556 values fail to parse). What B denotes is not stated in the
   data and is not used.
2. **`skinMaxTemp` is never below `maxTemp`** **[C]**: 32 parts carry both, 0 have the skin value
   lower. A model that keeps one temperature per part and takes the lower of the two limits therefore
   uses `maxTemp` on every stock part.
3. **Parts without `maxTemp`: 9 / 565** **[C]** — the flag, the six crew prefabs, and two `PART` nodes
   named `HECS2_ProbeCore`. A consumer needs a fallback.
4. **The default conductivity is 0.12** **[P]** — read from the comment "half default" on the 50 lines
   whose value is 0.06, and consistent with the 3 lines at 0.12; not otherwise stated.
5. **Meaning of `maxTemp`** — "the part is destroyed above this temperature, in kelvin" — **[P]**
   (§2.7 item 5 is a config-comment statement; the unit is not written anywhere). Observation queued:
   `Periapsis/docs/observations/QUEUE.md`, "Part temperature at failure".
6. **Value range, unit and comment form (census, 2026-11-02; denominator 565 `PART` nodes).** `maxTemp` is present on 556 / 565, values 800–3300, 19 distinct, most common 2000 (313). 427 lines carry a trailing `//` comment; 424 of them parse as `A // = B` under `01` §2.2, and 3 do not. The earlier 421 (§2.7 table, literal `// = N` form) and this 424 use different rules; the three-line difference is not itemised here **[H]**. `B` is not a unit conversion of `A`, so its meaning is unknown **[H]**. **Unit kelvin [P]:** `basicFin.cfg` line 30 reads `maxTemp = 934 // Aluminum melting point`, and 933 K is aluminium's melting point (660 °C). This is one comment matched to one constant, not a proof. *(2026-11-02, plan 1383: a second source agrees. The community wiki page for the basic fin, https://wiki.kerbalspaceprogram.com/wiki/Basic_Fin, lists Max. Temp. 934 K, the config's `maxTemp`; so `maxTemp` is in kelvin **[P]**, now from two independent readings, still not an in-game failure test.)* Behaviour above `maxTemp` is not in the data **[H]**. *Owner in-game test pending: the temperature at which a part is destroyed, against its `maxTemp`.*

`Physics.cfg` thermal scalars (values **[C]**): `machTemperatureScalar = 21`,
`machTemperatureVelocityExponent = 0.75`, `thermalMaxIntegrationWarp = 100`,
`analyticLerpRateSkin = 0.003`, `analyticLerpRateInternal = 0.001`,
`newtonianConvectionFactorBase = 8.14`, `newtonianConvectionFactorTotal = 4`,
`convectionFactorSplashed = 5000`. How the reference combines them is not documented and is not
reconstructed; the Periapsis model (plan 070) is a designed engineering model that reads these values.

### 2.8 Structural dynamics principles

ADR-008 is **provisional**: prefer reduced-coordinate multibody with modelled flex; fall back to
stiff constrained rigid bodies if prototypes fail performance gates.

**Invariants independent of solver choice:**

1. A vessel is a **connected graph** of parts + joints (undirected while docked; directed stage
   order is separate).
2. Cutting a joint partitions the graph into two vessels; momentum is partitioned by mass
   **[C as physics requirement]**.
3. Docking merges graphs; relative velocity at ports must be below a capture tolerance **[H
   numeric]**.
4. Joint break thresholds scale with data (`breakingForce` / `breakingTorque` on parts) and
   global factors `jointBreakForceFactor = 50`, `jointBreakTorqueFactor = 50` **[C]**.
5. Performance gates (plan): profile 50 / 150 / 300 / 600 parts before committing.

`Physics.cfg` also exposes auto-strut related keys (`autoStrutTechRequired`,
`showRigidJointTweakable`) — career/tech gated rigidity aids. Treat as optional modifiers on
joint stiffness, not as a separate physics theory.

### 2.9 Resource flow and staging principles

1. **Conservation:** resource units are neither created nor destroyed except by modules that
   explicitly produce or consume (engines, generators, intakes, drills).
2. **Flow modes** restrict *which* part tanks may satisfy a consumer (§1.6).
3. **Staging** is a monotonic stage index on the vessel; activation enables engines/decouplers
   in that stage. Cooldown: `stagingCooldownTimer` in `Physics.cfg` **[C key exists; value
   governs re-stage rate]**.
4. **Cross-feed** and stack priority interact with `fuelCrossFeed` part flags (`01`) — exact
   boolean logic **[H]** pending observation (`01` §9 still lists related open questions).
   *Implemented (plan 084):* a fuel line (`01` §12.6.5) carries fuel from its parent's decoupler-bounded
   section into its target's, transitively; an engine burns its own section and every section that feeds into
   it, and within that set drains the tanks with the higher stage (dropped soonest) first. The flow direction
   is **[H]**. *Implemented (plan 634):* a decoupler or pylon with a `ModuleToggleCrossfeed` lets fuel flow
   through it when its `crossfeedStatus` is on (the craft's or save's value, else the module's own config `crossfeedStatus`,
   false on every stock part, so a placed decoupler blocks fuel), so the feed section is not cut there (it still separates when staged); off cuts it as before. The
   toggle is in the editor and flight part windows (`toggleEditor`/`toggleFlight`). The stock Stratolauncher goes from
   5,909 to 12,739 m/s total dv with the file's crossfeed read. Still open: `fuelCrossFeed = False` on ordinary tanks,
   docking-port cross-feed, and any priority rule beyond stage order.

### 2.10 Manoeuvre / Δv budgeting (functional)

Given a vessel on rails and a desired impulsive Δv in a local frame at UT \(t_b\):

\[
v^+ = v^- + \Delta v,\quad r^+ = r^-
\]

then re-elementise about current `REF`. Transfer solving (Hohmann, bi-elliptic, plane change)
is textbook composition of such impulses; numerical Lambert is allowed for general transfers.
Outputs feed map UI only through the DTO channel in §1.7.

---

## 3. Resiliency and exception paradigms

### 3.1 Conditions that must produce defined failure (not crashes)

| Condition | Expected sim behaviour |
|---|---|
| Unknown `REF` / missing body catalogue entry | reject load; report body id; do not propagate |
| Non-finite \(r,v,\omega,T\) after a step | roll back step; drop to safe rails or halt physics with error event |
| \(m \le 0\) after resource update | clamp to `partRBMassMin` / dry mass floor; log data error |
| Joint graph becomes inconsistent (dangling id) | treat as decouple of orphan; never dereference |
| Atmosphere curves empty for atmospheric body | vacuum fallback + data error |
| `flowMode` token unknown | deny flow; log; do not invent a default that silently matches stock |
| Hyperbolic / parabolic element edge cases | universal-variable path; no raw \(1-e\) division |
| SOI transition exactly on boundary | hysteresis or closed/open interval policy documented once chosen |
| Save `ORBIT` missing a required key | fail that vessel load; continue others if possible |

### 3.2 Numerical / performance boundaries (constraints, not code)

| Boundary | Source | Constraint |
|---|---|---|
| float64 world extent | outer system scale ~1e11 m | relative epsilon planning at projection boundary |
| Thermal min step | `thermalIntegrationMinStep = 0.014` s | do not subdivide thermal below without reason |
| Thermal warp switch | `thermalMaxIntegrationWarp = 100` | analytic branch above |
| Orbit drift gate | `orbitDriftSqrThreshold = 1E-10` | rails correction deadband |
| Vessel range hysteresis | `VesselRanges` four thresholds | streaming load/pack must use situation-specific table |
| Part count | plan §3.4 | prototype budgets at 50/150/300/600 |
| Angular velocity clamp | `maxAngularVelocity` in `Physics.cfg` | integration stability |
| Resource transfer radius | `250` m in saves | proximity gate |

### 3.3 Time and concurrency

- Mission time \(t\) is the only sim clock that systems may read for physics.
- Streaming load/unload (`VesselRanges`) may create/destroy vessel simulations but must not
  rewind \(t\).
- No wall-clock timeouts appear in the physics data files; any real-time watchdog is an
  engine/host concern outside `sim/`.

---

## 4. Ecosystem and framework dependencies

Only **public, standard, or already-specified project** dependencies. No original-game private
protocols.

| Dependency | Purpose in this phase |
|---|---|
| **SI units** | metres, seconds, kilograms; stock configs often use **tonnes** for part mass and resource density in t/unit — document conversion once and test it |
| **Classical / universal-variable Kepler propagation** | on-rails motion; textbook (e.g. Vallado, Curtis) |
| **Patched-conic SOI model** | interplanetary domain switching |
| **Cubic Hermite curve evaluation** | `atmosphereCurve`, `DRAG_*`, lifting curves; same family Unity animation curves use — numerical compatibility with 2-field tangent inference is required by `01` §6 |
| **Quaternion rigid-body kinematics** | orientation integration; standard |
| **Text config container (`01`)** | all of `Physics.cfg`, resources, parts |
| **Save orbit schema (`01` + this doc §1.3)** | read/write flight state |
| **Optional later: AssetBundle body catalogue (`08`)** | if body scalars live only in bundles |
| **No Lingoona / no commercial grammar engine** | irrelevant to sim core |
| **No proprietary aero SDK** | drag cubes + curves are data; evaluator is ours |

Explicit **non-dependencies** for authorship: any decompiled solver, any reverse-engineered
private call graph, any binary-compatible recreation of original internal types (ADR-007).

---

## 5. Open questions

Each item states what would settle it.

| # | Question | Status | Blocked work | Settlement channel |
|---|---|---|---|---|
| Q1 | Where are stock body \(\mu, R, R_{\mathrm{SOI}},\) atmosphere tables stored? | **Narrowed [C negatives].** Not GameData text; not plaintext in scanned Unity assets / `.ksp`. Field names only in managed assembly string table; type names in `globalgamemanagers.assets`. Numeric values not yet extracted. | stock catalogue loader; M3 fidelity | Unity `PSystemBody` SerializedFile parse **or** behavioural dump **or** independent catalogue (Q10) |
| Q2 | Angle units for `INC`/`LPE`/`LAN` vs `MNA` | **Closed [C].** Degrees / degrees / degrees / radians (§1.3) | — | regression write/reload optional |
| Q3 | Exact `REF` map for all stock bodies | **Partial [C]** for 0,1,2,3,6,8,13,16 via scenarios; remaining bodies unmapped | full patched-conic tree | Q1 dump or more scenario/ craft coverage |
| Q4 | `flowMode` reachability algorithms | open | resource system | observation matrix; independent design allowed if bit-identity not required |
| Q5 | Drag-cube face order / axis map inside the 24 floats | **Mostly closed [C], §1.5.1.** Arity 24; grouping into six `(area, coefficient, length)` triples; faces in opposite pairs; triples ordered ±X, ±Y, ±Z on an unpermuted axis map (every alternative permutation 0 of 96 on axis-asymmetric parts); fields 18–23 = bounds centre then extent (145 of 155, residual 1 of 155 once stale cache entries are separated out) | — | — |
| Q5a | Which member of each face pair is the `+` face | open. The centroid-skew probe reaches 64.3% of 98 informative records — refuted as a rule (§1.5.1). 2026-11-02 sign census: no global ±Y convention, and the coefficient is equal across ±X on 295 / 310 parts, so it does not settle the sign either (§1.5.1) | signed per-face aero sampling | a rasterised silhouette/first-hit probe per axis direction, **or** observation: apply flow along +X and −X to an axially asymmetric part and compare drag |
| Q5b | What the third slot of a face triple measures | open. It is a length, scales with the part, is direction-dependent, and is **not** bounded by that axis's extent (710 of 870 — refuted, §1.5.1) | exact \(C_D\) assembly | observation with the `DRAG_TIP` / `DRAG_SURFACE` / `DRAG_TAIL` curves (§1.4.2) held fixed |
| Q5c | Why 9 of 155 clean `PartDatabase.cfg` entries are off by a uniform scale factor | open. Stale-cache hypothesis **[H]**; no `.cfg` scale key accounts for the factors (0.600 … 2.150) | trust level of the shipped table | compare against a cube recomputed in-engine, or an older install's `PartDatabase.cfg` |
| Q6 | Co-rotating vs inertial atmosphere velocity | open | reentry accuracy | observation |
| Q7 | SOI boundary hysteresis | open | transition chatter | observation at moon flybys |
| Q8 | Situation token ↔ `VesselRanges` name mapping | open (`ORBITING` vs `orbit`, etc.) | streaming | small mapping table + observation |
| Q9 | Numeric joint break and docking capture tolerances | open | structural / docking | observation |
| Q10 | Match stock body catalogue vs design independent system | open product choice | M3/M4 scope | decision; matching still needs Q1 extraction path |

Until Q1 yields numbers (or Q10 chooses independence), orbital mechanics unit-tests use
**synthetic bodies**. Stock-flight acceptance waits on a catalogue source.

---

## 6. Implementation order (documentation → code)

Matches plan §3 and §10 velocity model: maths first, observation where data is silent.

1. **Frames + projection boundary + precision suite** (synthetic positions at three regimes).
2. **Kepler elements ↔ state + universal-variable propagator** (closed-form fixtures).
3. **Patched-conic domain state machine** (synthetic two-body hierarchy).
4. **`Physics.cfg` + resource definition loaders** (reuse `01` parser).
5. **Atmosphere curve sampler + aero pure functions** with recorded fixtures.
6. **Thermal integration skeleton** honouring warp/analytic thresholds from data.
7. **Resource request allocator** with explicit mode table (document decisions for Q4).
8. **Structural prototype** (ADR-008) behind a part-count gate — do not couple to orbital
   release criteria.
9. **Body catalogue ingestion** when Q1 is answered.
10. **Behavioural observation set** (plan §6): known Δv, terminal velocity, time-to-apoapsis,
    heating rates — become acceptance tests for the above.

---

## 6b. Facility contact model (plans 042, 042b, 044)

### Shape: Unity detects, sim decides

The vessel has no `Rigidbody` and no Unity-side physics presence — it is a display transform only.
Facility collision geometry exists on a dedicated Unity layer (`FacilityCollision`). Each frame,
`VesselCollisionProbe` measures the vessel's collision spheres (from `VesselCollisionShape.Derive`)
against that layer and reports contacts to `DemoFreePlaySession.ReportFacilityContacts`.

**Detection (plan 044).** The probe uses `Physics.SphereCast` from the vessel's **last known-clear
pose** to the current pose — the craft never enters geometry, so there is no penetration to recover
from. The previous overlap-and-recover approach (`ComputePenetration` + 1 mm filter + probe sphere)
was the root cause of the roof-fall-through and resting-surface-not-recorded defects. The last-clear
pose is per-craft (one pose the whole shape was clear at), advanced only when every sphere sweeps
clear. A teleport (discontinuous jump > 50 m) re-seeds the pose.

**Support query (plan 044).** Each frame the probe also casts a short downward `SphereCast` from the
craft's lowest collision sphere along local up, reporting what it finds as a **supporting surface**:
its body-fixed radius, or nothing. This answers "is something under me?" whether or not the craft is
moving — fixing the defect where a stationary craft never recorded a resting surface because it had
zero penetration.

**Ordering (plan 042b).** Reporting is not applying. Contacts are measured against the pose the step
just produced and **stored**; `Step` consumes them at its head, ahead of `ApplySurfaceHold`, so the
surface hold sees the corrected pose instead of overwriting it. One frame of latency, the same the
ground contact path has. `DemoFreePlayHost` calls `MeasureAndReport()` explicitly after `Session.Step`
rather than leaving it to the probe's own `LateUpdate` — the ordering is the correctness argument and
belongs where it can be read.

### Seam contract

Everything crossing the Unity↔sim seam is **body-fixed (rotating) sim metres**:

- `GetVesselCollisionSpheres()` returns spheres with centres relative to the vessel's CoM, in
  vessel-body frame. Unity converts to world space for the sweep.
- `ReportFacilityContacts(contacts, ready)` accepts contacts with `PointBodyFixed`, `NormalBodyFixed`
  (pointing *out of* the obstacle), and `OverlapDepth` (push-back distance along the normal), all in
  body-fixed metres. An **empty** report is meaningful: it is how the session learns the craft has
  left a surface it was resting on.
- `ReportSupportingSurface(radius?)` accepts the body-fixed radius of the supporting surface, or null
  when nothing was below. Not calling this (map view, geometry not built) leaves the surface untouched.
- `PhysicsState` holds position/velocity in *inertial* axes. Conversion happens at the seam via
  `BodyFixedFrame.FromInertial` / `ToInertial` with the body's rotation angle at the current UT.

### Response rules

1. **Separating** (`v · n ≥ 0`): no-op.
2. **Closing**: push position out along `n` by the push-back distance; zero normal velocity component
   (no bounce); preserve tangential component.
3. **Classification**: closing speed along `n` above `LandSpeedThresholdMetresPerSecond` → crashed.
   Below it → resting (latched `IsLanded` if normal is within ~30° of local up).
4. **Rovers take the tangential component only** (plan 042b). A grounded wheeled vessel's vertical axis
   belongs to `ApplyWheelDriving`, which holds ride height every step; a facility contact that also
   corrected the surface normal would give that axis two owners, which reads as a rover climbing walls
   or oscillating against them.

### Resting surfaces (plan 044)

`IsLanded` means "resting", not "terrain owns the altitude". What the craft is resting *on* is a value:

- `TryContactRadius` returns the **greater** of the terrain contact radius and the resting surface's
  radius, so `PinToRadius` holds a craft on the surface it actually landed on.
- The launch pad is the first instance of that rule, not a special case. It is resolved live from
  `PadRestBodyFixedPosition` rather than recorded, because that property depends on `AftClearance` and
  the two are not assigned in the same order on every spawn path — a snapshot would be stale on one.
- A facility surface is set from the **support query** — the probe's downward cast reports what is
  directly below the craft each frame. The surface is whatever the cast currently finds; leaving it
  needs no timer (the cast simply stops finding it). "Did not measure" (probe not running) leaves the
  surface untouched — opening the map must not drop a roof-resting craft.
- A rover records no resting surface — its wheels hold it up, not a recorded plane.

### Readiness

`FacilityCollisionReady` must be true before contacts are applied. While the collision tree is
still being built progressively, "no hit" and "not built yet" are different answers — the probe
reports nothing until the tree is complete, preventing the vessel from flying through a half-built
site and then being found inside a building.

### Frame caveat

Map view sets `WorldScale.Factor` to `1e-6`. The probe does not run while `Factor != 1`. Collision
is meaningless there; the correct handling is *not running*, not scaling.

---

## 7. Corrections

| When | What changed | Why earlier reasoning failed |
|---|---|---|
| rev.2 | Q2 angle units promoted **[P]→[C]** from 138 scenario orbits | Sample of five files was enough for field *presence* but under-claimed unit evidence already available in the full scenario set |
| rev.2 | Q1 storage narrowed; GameData / plaintext-asset hypotheses refuted | Assumed body tables would look like part configs or embed field-name strings beside values |
| rev.2 | `REF=0` promoted to star **[C]**; several body indices locked via SMA+scenario | Single-scenario table was incomplete; full scenario cross-plot settles the common indices |
| rev.2 | Drag-cube arity 787/787 = 24 **[C]** | First draft only inspected one sample line |
| rev.3 | Drag-cube layout promoted **[P]→[C]** for grouping, opposite-face pairing, axis mapping and fields 18–23 (§1.5.1) | The `[P]` was never tested against anything outside the `cube =` line itself. It read one line, saw six plausible triples and two plausible vectors, and stopped — the same "sampling a handful invites confident error" failure `05` §6 records. The mesh bounding box was available as an independent oracle the whole time |
| rev.3 | Third slot of a face triple: `depth` reading **refuted** (§1.5.1) | The published `[P]` attached a *name* to a slot on the strength of the slot's position, not of a measurement. Once measured, it is not bounded by the axis extent (710 of 870), so no depth-like reading survives. The lesson is narrower than "we guessed": a plausible label inside an otherwise-correct structure is the part of a layout claim least likely to be checked |
| rev.3 | Q5 split into Q5/Q5a/Q5b/Q5c | The single question conflated four independent unknowns of very different difficulty; three are now closed or sharply narrowed and lumping them together hid that |
| rev.4 | §1.4.2 "arity 2 in the file body" corrected to "every key in the shipped file is 4-field" | The original claim was never checked against the whole file — the implementation phase's `Physics.cfg` parser counted every key across all 7 `DRAG_*` nodes and all 4 `LIFTING_SURFACE_CURVES` sub-curves and found zero 2-field lines |
| rev.4 | §1.4.3 `LIFTING_SURFACE_CURVES` nesting made explicit (`LIFTING_SURFACE` × 4, each with `name`/`lift`/`liftMach`/`drag`/`dragMach`) | Not previously written down; the implementation phase needed to parse it and confirmed the shape against the real file |
| rev.5 | §1.4.5: control torque made conditional on a stability-assist toggle | Unconditional rate-nulling is not a neutral simplification — it silently removes aerodynamic departure from the game, and reads to a player as "inertia is too high" rather than as a control-law choice |
| rev.5 | Moment-of-inertia shape term corrected from `(2/9)·m·Σe²` to `(1/18)·m·Σa²` | The implementation applied the half-extent form to `DragCube.Extent`, which §1.5.1 Result 1 establishes is the full bounding-box size — a 4× overstatement. Its unit test hard-coded the same constant rather than deriving the expected value from the box formula, so it agreed with the error instead of catching it |
| rev.5 | §1.5.1 note added: drag cubes must be read from `PartDatabase.cfg`, not from part `.cfg` files | Only 33 of the 358 stock parts carry an inline `DRAG_CUBE` node; `PartDatabase.cfg` covers 498 parts and joins 351 of the 358. A live session built from the inline source alone had drag data for under 10% of any craft — which in-game is indistinguishable from an aero model that is merely weak |
| rev.5 | §1.4.5 added; part-module node shape made explicit (`MODULE { name = <type> }`) | Three readers written during 021b/021d matched `ConfigNode.Name` against the module type and so resolved **0 parts corpus-wide** while their tests passed — the tests asserted only on what was found, never on the denominator. The shape had never been written down here because nothing had needed to parse a part module before |
| rev.5 | §1.4.5 reaction-wheel and RCS units recorded as kN·m / kN | Both were initially consumed as N·m / N, understating rotational authority by 1000×. Confirmed against `advSasModuleLarge` (`PitchTorque = 30` = 30 kN·m, matching the stock UI) |
| rev.4 | §1.5.1 two `PartDatabase.cfg` malformations documented (orphaned `DRAG_CUBE` for `SP-10C`; missing brace before `MpoProbe`) | The 787/787 arity figure was already recorded, but *how* a loader reaches it — recovering from two genuine file defects rather than a clean per-`PART` walk — was not; found when the implementation phase's naive walk landed on 783 |
| rev.6 | §1.6 flowMode counts (37 / 11 / 3 / 2 / 2) corrected: they include saved game files; the tokens are definitions and part overrides, not tank data | The survey's population was not partitioned by file kind, so save files were counted with part and definition files, and the table was labelled as part and definition data without checking that. The counts reproduce only with a save file included |
| rev.6 | §1.5 plan 068 wheel-suspension formula `k = springRatio × maxLoad / travel / 18` recorded as not supported (negative result) | The reason the formula was adopted is not recorded in the sources consulted. The census of the 14 `ModuleWheelSuspension` parts shows `springRatio × maximumLoad / travel` varies 77×, and `springRatio` is uncorrelated with load or mass |
| rev.6 | §2.7 item 6: `maxTemp` unit given as kelvin **[P]**, from one comment; the 421 and 424 counts reconciled as different parse rules | Item 5 left the unit open; the shipped comments had not been matched against known constants. The §2.7 table counts only the literal `// = N` form, so the comment count depends on the rule used |

When a claim here is overturned, amend in place with the reason the earlier reasoning failed
(`04` §5).

---

## 8. Summary for Team A compliance

| Domain | Result |
|---|---|
| **I/O boundary** | Frames, body schema, `ORBIT` eight-field contract, `Physics.cfg` scalars/curves, drag cubes, resources, projection DTO — all as abstract data contracts |
| **Business principles** | Two-body ODE, element algebra, SOI state machine, rails/physics modes, atmosphere/aero/thermal/resource/structure invariants as equations and state names |
| **Resiliency** | Defined failure table; float64 extent; thermal/orbit-drift/range/part-count bounds from data or plan |
| **Ecosystem** | SI, textbook Kepler, Hermite curves, config container `01`; explicitly zero dependence on original program text |

**Provenance statement recap:** every numeric table in §1 was read from shipped files or counted
across them; every differential equation in §2 is public-domain orbital mechanics or a direct
restatement of a formula shape already written in `Physics.cfg` comments; nothing was
transcribed from decompiled source.
