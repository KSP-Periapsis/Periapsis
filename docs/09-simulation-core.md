# Simulation Core — Requirements and Contracts (Phase 2)

**Status:** requirements skeleton for Phase 2 (§3 of `00-project-plan.md`), revised once.
§3.1–§3.2 contracts include confirmed save-orbit angle units and a closed search for the stock
body catalogue location. §3.3–§3.5 remain data-contract level. **No simulation code is present.**
Implementation belongs in `sim/` during the implementation phase, written against this document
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

#### 1.1.1 Vessel body frame vs. assembly frame — and why they must not be conflated

Three distinct axis mappings exist in this project once a vessel has more than one part. Prose
that calls all of them "the Y↔Z swap" is how implementations drift — each has its own name below,
and only one of the three ("the world axis swap") is settled and tested today.

**The world axis swap** [C, implemented] — `unity/…/DisplayScale.cs`. Sim world state (bodies,
orbits, camera origin) is right-handed, `+Z` up. Unity is left-handed, `+Y` up. Position and
direction *vectors* convert by swapping components with no sign flip:
`Unity(x, z, y) = Sim(x, y, z)`. A bare component swap is enough here because swapping two axes of
a right-handed system is exactly a left-handed system with the same numbers — there is nothing
else to get right for a pure vector. This mapping has nothing to do with vessel parts; it is
listed here only so it stops getting confused with the next two.

**The vessel body frame** [C, implemented] — `sim/Physics/FlightControls.cs`. Right-handed:
`forward` (thrust axis) = `+Z`, `up` = `+Y`, `right` = `+X` = `up × forward`. This is the frame
`FlightControls.Attitude` rotates and the frame plan 010's flight model already depends on.

**The assembly frame** [C for the one axis corpus evidence actually covers; the other two are
open — see below] — the coordinate system a `.craft` file's own `pos` / `rot` values are written
in, read as-is by `CraftAssembly.ReadPose` with no conversion applied. `01-config-container-format.md`
§7.1 gives the corpus evidence for the one axis that is pinned: `node_stack_top`'s direction is
`0, 1, 0` and `node_stack_bottom`'s is `0, -1, 0` — the stack runs along assembly `+Y`, and by
convention `+Y` points toward the nose (`node_stack_top`). **What assembly `+X` and `+Z` mean
physically (which is "right," which is the reference roll/forward-facing direction in the
original editor) is not independently established anywhere in these specs.** Do not assume an
answer by picking whichever rotation "looks reasonable" — a rotation that only pins one axis
correspondence is one of an entire one-parameter family of rotations satisfying that constraint,
and different choices are visibly different for any asymmetric craft. Settle the other two axes
against corpus evidence (a second attach-node pair, or a known part's modelled orientation) before
writing the mapping below, and record the finding here, in this subsection, once done.

**The assembly→body change of basis** [decision needed before implementation; not yet settled] —
the mapping a multi-part renderer needs between the two frames above. This is a **passive change
of basis** (relabelling which stored axis means what), **not an active rotation of the craft**,
and the distinction is load-bearing, not stylistic:

- A position vector transforms as `p' = B.Rotate(p)` for the fixed quaternion `B` established
  above.
- A part's own orientation must be **conjugated**, `q' = B * q * B.Inverse` — never composed as
  `q' = B * q`.

The reason composition is wrong here: composing a non-identity `B` onto an identity orientation
returns `B`, not identity — a part with no local rotation in the craft file would come out rotated
in the vessel body frame, which is physically nonsensical (a part that "points the same way as its
parent" in one frame must still "point the same way as its parent" in any other frame the whole
assembly is re-expressed in). Conjugation is the operation with that property for *any* `B`,
because `B * I * B.Inverse = I` always. Any test asserting "identity rotation in → identity
rotation out" is, precisely, a test that the implementation conjugates rather than composes — a
green result on a composed implementation means the test was not actually independent of the
formula it was meant to check.

**The render orientation conversion** [not yet implemented anywhere] — the `render_orientation`
output named in the projection boundary above has never needed a concrete formula until now,
because every current renderer sidesteps it: single-part vessels build their Unity `Quaternion`
from `Quaternion.LookRotation(forward, up)` using converted direction vectors (the world axis
swap, applied to two vectors), never by converting a sim `Quat` object directly. A multi-part
renderer that positions siblings by their own local rotation needs an actual
sim-`Quat` → Unity-`Quaternion` conversion function, which must account for the same
right-handed → left-handed flip the world axis swap absorbs for vectors "for free" — a quaternion
does not convert between opposite-handedness systems by swapping components the way a vector does.
This conversion has no implementation and no test anywhere in the codebase yet; write and test it
as its own named function rather than inlining it at each call site.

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

Until one of those lands, sim unit tests use **synthetic bodies**. Stock-flight acceptance
cannot close on catalogue fidelity.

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

Nodes (each a list of `key = mach value` curve samples, arity 2 in the file body):

| Node | Shipped role summary |
|---|---|
| `DRAG_TIP` | face toward velocity |
| `DRAG_SURFACE` | face orthogonal to velocity |
| `DRAG_TAIL` | face away from velocity |
| `DRAG_MULTIPLIER` | overall mach multiplier |
| `DRAG_CD` | final Cd evaluation curve |
| `DRAG_CD_POWER` | exponent vs mach applied to Cd |
| `DRAG_PSEUDOREYNOLDS` | maps \((\rho \cdot v)\) to a Cd multiplier |

Curve evaluation rules follow `01` §6 (2-field keys dominant; cubic Hermite when 4-field).

#### 1.4.3 Lifting-surface curve sets **[C]**

Under `LIFTING_SURFACE_CURVES`, four named sets appear:

| `name` literal | Notes |
|---|---|
| `Default` | general lifting surfaces |
| `BodyLift` | body-lift path |
| `CapsuleBottom` | blunt-body family |
| `SpeedBrake` | speed-brake family |

Part modules select a set by name; missing name is a data error.

#### 1.4.4 Thermal / radiation scalars (selected) **[C]**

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

Full key list is the file itself; a loader must not drop unknown keys (forward compatibility with
mods).

#### 1.4.5 Vessel activation ranges **[C]**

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

#### 1.4.6 Orbit drift compensation thresholds **[C]**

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
| `PART/DRAG_CUBE` or `PartDatabase` | named cube variants, 24-float payloads | **787 / 787** `cube =` lines in `PartDatabase.cfg` have exactly **24** numerics after the variant label **[C]**. Layout **[P]:** six faces × `(area, Cd, depth)` = 18 values, then centre `(x,y,z)`, then size `(x,y,z)`. Face order and axis mapping still observation material. |
| `MODULE` with `atmosphereCurve` | Isp or thrust multiplier vs atmosphere parameter | 2-field keys dominate (118 of engine-curve keys surveyed); evaluator per `01` §6 |
| `MODULE/PROPELLANT` | resource name + `ratio` | mixture fractions |
| `maxThrust`, `heatProduction` | engine output and waste heat | pairs on engine modules |
| attachment `node_stack_*` / `node_attach` | position, direction, size class | joint anchors; size-class rule still behavioural (`01` §9) |

**Abstract part aero sample API:**

```
sample_drag_cube(cube, v_dir_part_frame, mach, density) → {F_drag, τ_drag}
sample_lift(curve_set, aoa, mach, density, area) → {F_lift, F_induced_drag}
```

Exact composition with the global multipliers in §1.4 is a formula to pin by observation once;
the **inputs and dimensional roles** are fixed by data.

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

#### `flowMode` vocabulary observed on parts + definitions **[C]**

| Token | Occurrences (part+definition survey) |
|---|---|
| `STAGE_PRIORITY_FLOW` | 37 |
| `STAGE_STACK_FLOW_BALANCE` | 11 |
| `NO_FLOW` | 3 |
| `ALL_VESSEL` | 2 |
| `STACK_PRIORITY_SEARCH` | 2 |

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

#### Mass coupling

\[
m_{\mathrm{part}}(t) = m_{\mathrm{dry}} + \sum_i \rho_i \, q_i(t)
\]

with \(\rho\) from definitions and \(q\) in resource units. `ElectricCharge` has \(\rho = 0\)
**[C]**, so it does not affect mass.

---

### 1.7 Outputs the simulation must expose

| Output channel | Contents | Consumer |
|---|---|---|
| Vessel state | \(r, v, q, \omega\) in body-inertial; situation; reference body | presentation, map, targeting |
| Part state | temperatures (skin/internal), resources, joint forces, failed flags | UI, shaders (`_TemperatureColor`, `_BurnColor` — data literals in materials, see `02`/`03`) |
| Environment sample | atmosphere \(\rho, p, T, c_s\); insolation; biome id **[H]** | aero, intake, science |
| Orbit predict | elements, Apoapsis/Periapsis radii, period, time-to-AN/DN | map view, manoeuvre tools |
| Impulsive Δv solve | burn vector in vessel frame, UT | manoeuvre nodes |
| Events | SOI enter/exit, stage, decouple, dock, splash, crash, overheat | systems / career later |

All outputs are plain data transfer objects. No engine types cross this boundary (ADR-002).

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
| Q5 | Drag-cube face order / axis map inside the 24 floats | arity closed (24 **[C]**); layout **[P]** | aero implementation | fixtures from known parts + observation |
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

## 7. Corrections

| When | What changed | Why earlier reasoning failed |
|---|---|---|
| rev.2 | Q2 angle units promoted **[P]→[C]** from 138 scenario orbits | Sample of five files was enough for field *presence* but under-claimed unit evidence already available in the full scenario set |
| rev.2 | Q1 storage narrowed; GameData / plaintext-asset hypotheses refuted | Assumed body tables would look like part configs or embed field-name strings beside values |
| rev.2 | `REF=0` promoted to star **[C]**; several body indices locked via SMA+scenario | Single-scenario table was incomplete; full scenario cross-plot settles the common indices |
| rev.2 | Drag-cube arity 787/787 = 24 **[C]** | First draft only inspected one sample line |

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
