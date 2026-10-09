# Air Intake Data — `ModuleResourceIntake`, the `IntakeAir` resource, and saved intake state

**Status:** draft 1 (2026-10-09). **Specified and corpus-validated:** the `ModuleResourceIntake` block (every key,
its value shape, its one child node), the three authored Mach-curve shapes, the `IntakeAir` resource definition, every
reference to `IntakeAir` in the shipped part configs, and the form in which intake state is saved in `.craft` / `.sfs`.
**Not established — and not in the data:** how much air an intake yields per second as a function of density and speed
(the *supply law*), the units of `area` and `intakeSpeed`, what the Mach curve's axes are, whether oxygen gates supply.
All of that is §7, with what would settle each.

**Derived from:** the bytes of the shipped text files of the reference install (Steam build 03190), read by
`analysis-tools/intakedatacensus.py <install-root>` (stdlib Python; no hardcoded path): **753** `.cfg` under `GameData/`
(**565** `PART` nodes: **489** live, **76** under a `zDeprecated` directory, counted separately), the two `.cfg` at the
install root, **220** `.craft`, **75** `.sfs`, **234** `.loadmeta`; and a byte-pattern search of the **12** `.mu` model
files the intake parts reference (§2.3). Denominators below are the live `PART` nodes unless stated.

**Deliberately not consulted:** the original's loader or any decompilation of it; community documentation of the
original's intake behaviour; any behavioural observation of the original (none has been run for this document, so every
statement about *behaviour* below is labelled `[H]` or listed in §7). The implementer-side plan 091 and its own census
tool (`docs/plans/091-air-intakes.md`, `docs/analysis-tools/intakecensus.py`) were read before this census was run; **none
of their hypotheses is used as evidence here**. Their counts are used only as an independent cross-check, and they agree
(§6). §8 is a non-normative physical background drawn from published aerodynamics, not from the corpus.

Rerun: `python analysis-tools/intakedatacensus.py <install-root>` (about 20 s). The committed output is
`analysis-tools/intakedatacensus-output.txt`; the run is deterministic.

---

## 0. Corpus health, and the acceptance bar

The census parses every `.cfg`, `.craft`, `.sfs` and `.loadmeta` under the install root with the rules of `01` §2–§3
(braces are tokens; value = text after the first `=`, cut at the first `//`; duplicate keys kept in order).

| Result | Value |
|---|---|
| Files parsed | 753 `.cfg` (GameData) + 2 root `.cfg`; 220 `.craft`; 75 `.sfs`; 234 `.loadmeta` |
| **Parse anomalies** | **0** |
| Documented reader tolerances hit | 3 counted — `01` §10.3 empty key (`RotorEngine_02.cfg`), `01` §10.3 orphan bare token (`liquidEngineMainsail_v2.cfg`), `01` §10.2 surplus `}` at end of file (`saves/training/J_Asteroid2.sfs`); plus the `01` §10.3 comma-as-trivia rule (fires in `CometDefs.cfg`), which the census applies on every non-pair line and does not count |
| Occurrences of the letters `ntake` (case-insensitive) in any scanned file | **794**, every one assigned to a category in §6; **0 unexplained** |
| ModuleManager patch nodes (`@PART`, `+PART`, …) | none |

**The zero-anomaly result is this document's main correctness claim**: the rules in `01` §2–§3 plus the three closed
tolerances parse every scanned file and every intake-related line is accounted for. `[C]`

Two scope notes. First, the root-level `PartDatabase.cfg` is a cache the game writes; it carries one unbalanced `}` and
is **excluded** from every count that makes a claim about shipped data (its 7 intake-named lines are listed in §6).
Second, **14 of 220 `.craft` files are not valid UTF-8** (first bad byte at offsets 164–287, inside header text;
7 under `Ships/VAB` and their 7 copies under the expansion folder). `01` §2.1 says the container is UTF-8. This is not an
intake matter; it is recorded here because the census had to decode those files with replacement, and it belongs in
`01` §2.1. `[C]` for the count; the byte value was examined in one file only.

---

## 1. Where intakes occur

**12 parts of 489 live** carry `ModuleResourceIntake`; **0 of 76** deprecated parts do. Exactly **one module per part**
(12/12). `[C]`

| Part | Folder | `area` | `intakeSpeed` | Mach curve | Own `IntakeAir` | Notes |
|---|---|---|---|---|---|---|
| `miniIntake` | `Squad` | 0.001 | 15 | B | 0.5 | |
| `IntakeRadialLong` | `Squad` | 0.001 | 10 | A | 0.5 | model file named by `mesh` is absent (§2.3) |
| `airScoop` | `Squad` | 0.0031 | 15 | B | 2 | |
| `radialEngineBody` | `Squad` | 0.005 | 30 | A | 5 | structural body, no engine module |
| `nacelleBody` | `Squad` | 0.005 | 40 | B | 5 | structural body, no engine module |
| `CircularIntake` | `Squad` | 0.006 | 15 | B | 2 | |
| `MK1IntakeFuselage` | `Squad` | 0.0061 | 12 | C | 2 | |
| `ramAirIntake` | `Squad` | 0.0074 | 10 | A | 2 | |
| `shockConeIntake` | `Squad` | 0.0075 | 5 | **none** | 2 | the only part with no curve |
| `RotorEngine_02` | `SquadExpansion` | 0.005 | **75** | A | 3 | rotor part (§4.2) |
| `RotorEngine_03` | `SquadExpansion` | 0.02 | **75** | A | 3 | rotor part (§4.2) |
| `turboFanSize2` | `Squad` | **0.03** | 30 | B | 3.4 | the only engine-integrated intake; `occludeNode = top` |

Ten of the twelve are in `Squad/Parts`; two (the rotor parts) are in an expansion folder. `[C]`

**11 of 12 are dedicated intake or body parts; 1 of 12 (`turboFanSize2`) also carries an engine module** (`ModuleEnginesFX`).
`[C]` Of the engine modules that burn `IntakeAir` (§4.1), only that one sits on a part with its own intake: **1 of 7**.

---

## 2. The `ModuleResourceIntake` block

### 2.1 Keys `[C]`

Over the 12 modules. No key is repeated within a module (0). The only child node is `machCurve` (11/12).

| Key | Present | Shape | Values |
|---|---|---|---|
| `name` | 12/12 | string | `ModuleResourceIntake` ×12 |
| `resourceName` | 12/12 | string | `IntakeAir` ×12 |
| `checkForOxygen` | 12/12 | boolean literal | `true` ×12 (lowercase on all) |
| `area` | 12/12 | number | 0.005 ×3, 0.001 ×2, then 0.0031, 0.006, 0.0061, 0.0074, 0.0075, 0.02, 0.03 (range 0.001–0.03, 9 distinct) |
| `intakeSpeed` | 12/12 | integer | 15 ×3, 10 ×2, 30 ×2, 75 ×2, 12, 40, 5 (range 5–75, 7 distinct) |
| `intakeTransformName` | 12/12 | string | `Intake` ×12 |
| `occludeNode` | 1/12 | string | `top` ×1 (`turboFanSize2`) |

Key order within the module takes only two forms, so a writer may emit either:
`name resourceName checkForOxygen area intakeSpeed intakeTransformName` (11/12) and the same followed by
`occludeNode` (1/12). `[C]`

### 2.2 Meanings

| Claim | Label | Evidence |
|---|---|---|
| `resourceName` names the resource the intake produces; every value resolves to a `RESOURCE_DEFINITION` | `[C]` for the resolution (12/12 → 1 definition, §4); `[P]` for "produces" | the name is not any other resource, and the part carries a store of that resource (12/12) |
| `area` is a capture-size factor and `intakeSpeed` a speed-like factor; **neither unit is stated** | `[H]` | names only; see §7 Q-24-2 |
| `intakeTransformName` names a transform in the part's model | `[P]` | a transform named exactly `Intake` is present in the model of **12/12** parts (§2.3) |
| `occludeNode` names one of the part's own attach nodes | `[C]` for the single instance | `turboFanSize2` declares `node_stack_top` (1/1). What "occlude" does is `[H]`, §7 Q-24-6 |
| `checkForOxygen` makes supply depend on the atmosphere's oxygen | `[H]` | the name only; `15`/`16` (body and atmosphere data) record no oxygen field, §7 Q-24-4 |

### 2.3 The named transform exists in every model `[P]`

For each of the 12 parts the census finds the `.mu` file(s) the part references and searches for the 7-bit-prefixed
string `06 'Intake'` (`02` §2: strings are length-prefixed). A byte-pattern search, **not** a container parse, so
`[P]`: 12 of 12 parts have at least one exact match. **11** resolve through the part's `MODEL`/`mesh` entry; **1**
(`IntakeRadialLong`, `mesh = model.mu`, no such file) resolves through the sole `.mu` in its directory — the
fallback `21` §2.3 already records `[P]` for 14 parts. `miniIntake`'s model contains **two** exact matches (every other model one);
which transform the module uses there is open (§7 Q-24-5).

---

## 3. The Mach curve — `machCurve`

### 3.1 Form `[C]`

A child node of the module holding only repeated `key` pairs (no other pair, no child node, 11/11). Every keyframe has
**four fields**, `time value inTangent outTangent` (**50/50**; no two-field keyframes). Properties that hold on every
curve, each falsifiable by a single counterexample and run over all 11:

| Test | Result |
|---|---|
| `time` strictly ascending | **11/11** |
| `value` at `time = 1` exists and equals exactly 1 | **11/11** |
| `value` non-increasing for `time ≥ 1` | **11/11** |
| `inTangent == outTangent` | **50/50** keyframes |
| first and last keyframe have both tangents 0 | **22/22** |
| `value` stays within [0.01, 1] | 11/11 |

Interior tangents (28 keyframes) are **authored, not derived**: none equals either adjacent secant slope or the
spacing-weighted mean of the two; one equals their arithmetic mean (1 of 28, so not a rule); 11 of 28 lie *outside*
the range spanned by the two secants. A reader must therefore use the stored tangents, not re-infer them. `[C]` (negative
result). Evaluation between keys is the cubic-Hermite form of `01` §6; that the intake consumer evaluates it that way is
`[H]`.

### 3.2 The three shapes `[C]`

Three distinct curves exist; parts share them exactly.

| Family | Keys (`time value`, tangents rounded to 4 d.p. where non-zero) | Parts |
|---|---|---|
| **A** | `0 0.85` · `1 1` · `2 0.95` (−0.0875) · `4 0.5` (−0.4034) · `8 0.01` | `IntakeRadialLong`, `radialEngineBody`, `ramAirIntake`, `RotorEngine_02`, `RotorEngine_03` (5) |
| **B** | `1 1` · `1.5 0.9` (−0.4313) · `2.5 0.45` (−0.5275) · `3.5 0.1` | `miniIntake`, `airScoop`, `CircularIntake`, `nacelleBody`, `turboFanSize2` (5) |
| **C** | `0 0.9` · `1 1` · `1.5 0.95` (−0.1609) · `3 0.6` (−0.4034) · `5 0.01` | `MK1IntakeFuselage` (1) |
| *(none)* | no `machCurve` node | `shockConeIntake` (1) |

The shipped file for the curve-less part carries a comment stating it is "Isentropic, so left at default efficiency (1.0)
at all Mach". Read as the authors' intent that **an absent curve means a constant factor of 1** `[P]` (one part, and the
statement is a comment, not a value).

### 3.3 Reading the axes `[P]` / `[H]`

- `time` is the airspeed in Mach numbers `[P]`: every curve peaks at exactly 1.0 at `time = 1` and never rises after
  (11/11), the transonic point; ranges reach 8 (A), 5 (C), 3.5 (B).
- `value` is a dimensionless factor in (0, 1] `[P]`: maximum exactly 1 on 11/11, minimum 0.01.
- Families A and C start below 1 at `time = 0` (0.85, 0.9): a subsonic penalty. Family B has **no key below `time = 1`**;
  its value for `time < 1` is not given by the data (§7 Q-24-3).
- None of the three shapes is the empirical recovery rule of §8 (e.g. at Mach 2: A 0.95, rule 0.925; at Mach 4: A 0.5,
  rule 0.669; B at 2.5: 0.45, rule 0.870). They are authored shapes. Whether the factor multiplies intake *flow* or models
  pressure recovery is not decidable from the data. `[C]` that they differ; the rest `[H]`.

---

## 4. The `IntakeAir` resource `[C]`

One `RESOURCE_DEFINITION` (`GameData/Squad/Resources/ResourcesGeneric.cfg`):

| Key | Value |
|---|---|
| `name` | `IntakeAir` |
| `density` | `0.005` |
| `unitCost` | `0` |
| `hsp` | `10` |
| `flowMode` | `ALL_VESSEL` |
| `transfer` | `PUMP` |
| `isTweakable` | `false` |
| `isVisible` | `false` |
| child `RESOURCE_DRAIN_DEFINITION` | `isDrainable = false`, `showDrainFX = false` |
| `displayName`, `abbreviation` | localization references |

**Every intake part carries its own store** — a part-level `RESOURCE { name = IntakeAir … }` on **12/12**, with
`amount == maxAmount` on **12/12** (capacities 0.5 ×2, 2 ×5, 3 ×2, 3.4, 5 ×2). `[C]` A part's store is full as authored.
`09` already tabulates this definition row and the meaning of `ALL_VESSEL`; this document only adds that the value is
read from the single definition above and that every intake part's store is one such part-level node.

**All references to the name `IntakeAir` in the part configs, by node role** (live parts):

| Role | Nodes | Parts |
|---|---|---|
| `RESOURCE_DEFINITION` | 1 | — |
| part-level `RESOURCE` | 12 | 12 (the intake parts) |
| `PROPELLANT` inside an engine `MODULE` | 7 | 6 |
| `RESOURCE` inside a `MODULE` (rotor servo, `rate`) | 2 | 2 (the rotor parts) |

Closure: no part names `IntakeAir` in any other role. `[C]`

### 4.1 Consumers: engines `[C]`

**7 engine modules** name `IntakeAir` as a `PROPELLANT`, all `ModuleEnginesFX`, all `EngineType = Turbine`, all with
`useVelCurve = True`, `useAtmCurve = True`, `atmChangeFlow = True`, and each with `atmosphereCurve`, `velCurve` and
`atmCurve` nodes (7/7). The `IntakeAir` propellant carries exactly `name`, `ratio` and `ignoreForIsp = True` (7/7).
The other propellant of all 7 is `LiquidFuel`.

| Part | `engineID` | `maxThrust` | `IntakeAir` `ratio` | Isp (single key) | `velCurve` `time` | `atmCurve` `time` |
|---|---|---|---|---|---|---|
| `RAPIER` | `AirBreathing` | 105 | 6 | 3200 | 0–6 (8 keys) | 0–1 (5) |
| `turboFanEngine` | *(no `engineID` key)* | 130 | 8 | 4000 | 0–5.5 (8) | 0–1 (5) |
| `turboJet` | `Wet` | 130 | 12 | 4000 | 0–3.35 (7) | 0–1 (4) |
| `miniJetEngine` | `Cruise` | 20 | 22 | 6400 | 0–2.4 (6) | 0–1 (5) |
| `turboJet` | `Dry` | 85 | 40 | 9000 | 0–2.5 (6) | 0–1 (5) |
| `JetEngine` | `Cruise` | 120 | 127 | 10500 | 0–2.5 (5) | 0–1 (4) |
| `turboFanSize2` | `Cruise` | 360 | 227 | 12600 | 0–2.1 (5) | 0–1 (4) |

(`maxThrust` as authored, unit not restated here; Isp is the single `atmosphereCurve` value, at `time = 0`.) What these curves multiply, and how
`ignoreForIsp` enters the flow, is the engine side of the contract — see `09` and `18`; this document only fixes that
**the data on the supply side and the demand side are separate, and nothing in the configs relates them**.

### 4.2 Consumers: rotor servos `[C]`

`RotorEngine_02` and `RotorEngine_03` carry a `RESOURCE { name = IntakeAir; rate = … }` inside
`ModuleRoboticServoRotor`: `rate` **0.5** and **0.6** respectively. These are the only non-engine consumers, and the
only two parts that pair a `rate` of `IntakeAir` with their own intake.

---

## 5. Saved state — `.craft` and `.sfs` `[C]`

A saved part that has the module carries:

```
MODULE
{
    name = ModuleResourceIntake
    isEnabled = True
    intakeEnabled = True
    stagingEnabled = True
    EVENTS { }
    ACTIONS { ToggleAction { actionGroup = None … } }
    UPGRADESAPPLIED { }
}
```

| Measurement | `.craft` (220 files) | `.sfs` (75 files) |
|---|---|---|
| `PART` nodes | 9,474 | 16,885 |
| Saved modules | 134 on 99 parts in 33 files | 4 on 4 parts in 2 files |
| Key sequence | `name isEnabled intakeEnabled stagingEnabled` on **134/134** | same on **4/4** |
| `isEnabled` / `stagingEnabled` | `True` on 134/134 each | `True` on 4/4 each |
| `intakeEnabled` | `True` ×133, **`False` ×1** | `True` ×4 |
| Child nodes | `EVENTS`, `ACTIONS` (holding `ToggleAction`), `UPGRADESAPPLIED` on 134/134 | same on 4/4 |
| `ToggleAction` keys | `actionGroup = None` 134/134; `wasActiveBeforePartWasAdjusted = False` on 99 | `actionGroup = None` 4/4 |
| Part's own `IntakeAir` store | `amount == maxAmount` on **97/97**; 12 distinct capacities | **`amount = 0`** on **4/4** (`maxAmount = 2`) |

- **`intakeEnabled` is a player-togglable flag** (a `ToggleAction` exists and one saved module has it `False`). `[P]`
  Whether it gates supply is `[H]` (§7 Q-24-7).
- **The saved flight states hold the store empty** (4/4 `amount = 0`, two files — a small sample), whereas a craft file
  stores it full (97/97). `[C]` for the counts; a loader should not assume a flight part's store is full.
- **Closure.** Over `.craft` + `.sfs`, every part instance whose name (with `.` mapped to `_`, the form a craft uses for
  part names that contain `_`) is one of the 12 intake parts carries the saved module: **82 of 82** (78 + 4). No saved
  module sits on a part that resolves against `GameData` and lacks one in its config (**0**). `[C]`
- **Name mapping.** In `.craft` 7,807 of 9,474 part names match a `GameData` `PART` name exactly, 1,291 more after
  mapping `.`→`_`, and 376 do not resolve (third-party prefixes such as `M2X.*`, `M3X.*`). `[C]`
- **Stock-only files carry exactly one module per part** (61/61 parts in the 20 `.craft` files whose every part name
  resolves; 4/4 in `.sfs`). The 35 parts with **two** saved modules all occur in `.craft` files that also reference
  unresolved third-party parts (13 files, 38 parts: 35 with two, 3 with one) — a patched or modded part set, outside the
  shipped corpus; a loader should accept a repeated module. `[C]` for the counts, `[H]` for the cause.
- The `.loadmeta` summaries list module names: `partModules` names `ModuleResourceIntake` on 20 lines (`08`).

---

## 6. Cross-checks

Every line of the 794 containing `ntake` is classified, with 0 left over (tool §9). By category:

| Category | Count (file type) |
|---|---|
| keys inside an intake `MODULE` | 48 `.cfg` (4 keys × 12); 134 + 134 `.craft`; 4 + 4 `.sfs` |
| `name = IntakeAir` | 22 `.cfg` (1 definition + 14 `RESOURCE` + 7 `PROPELLANT`); 97 `.craft`; 4 `.sfs` |
| localization dictionary entries | 36 `.cfg` |
| part identifiers and part-instance references | `.cfg` 12; `.craft` 231; `.sfs` 24 |
| heat-animation clip names (`ThermalAnim`) | 4 `.cfg` (the four parts with a heat animation, `21`) |
| `.loadmeta` module / part name lists | 33 |
| game-written cache (`PartDatabase.cfg`, excluded) | 7 |

Agreement with plan 091's independently written census: **12 live intake parts, 0 deprecated, 10 in `Squad/Parts`;
`area` 0.001–0.03; `intakeSpeed` 5–75; `machCurve` on 11/12; `occludeNode` on 1/12; 7 live air-burning modules, all
`ModuleEnginesFX`, ratio 6–227.** The two tools were written separately: this one applies `01` §2.4's brace-token rule
and the §10.2/§10.3 tolerances, scans `.craft`/`.sfs` and the models as well, and counts every occurrence of the word.

---

## 7. Open questions — what this specification does not establish

Each: what is unknown · why the data cannot settle it · what would.

**Q-24-1 — The supply law.** How many units of `IntakeAir` an intake adds per second as a function of `area`,
`intakeSpeed`, air density, airspeed and the Mach factor. *Why the data cannot:* the configs give the inputs and no
formula; nothing relates supply keys to the engine-side `ratio`. A scale tension shows the data underdetermines it: if
supply at rest were `area · ρ · intakeSpeed` with ρ = 1.225 kg/m³ (a hypothesis, not a finding), the two rotor parts would
get **0.459** and **1.838** units/s against a stated `rate` of 0.5 and 0.6 (supply/demand 0.92 and 3.06 — the same
order), whereas the jets' air demand at full thrust is a few units/s *per engine* (the `ratio` times the fuel flow
F/(Isp·g₀), taking `ignoreForIsp` as excluding air from the Isp mass flow, `[P]`; e.g. `turboFanEngine`: ≈ 5.3 units/s
at 130 thrust units, Isp 4000, ratio 8, fuel density 0.005) from an intake of `area` 0.0075 and `intakeSpeed` 5, which
that form cannot meet at rest by a factor of order 100. One law with one scale cannot satisfy both unless supply has a
term the keys do not show. *What would settle it:* **behavioural observation** — one intake part, a fixed store, measure
units/s at several (altitude, airspeed) points on a level run, then repeat with a part of different `area`/`intakeSpeed`
(`11` method).

**Q-24-2 — Units of `area` and `intakeSpeed`.** Not stated. *Settled by:* the same measurements as Q-24-1 (the ratio
between two parts' supply fixes the exponent of `area`; the speed at which supply stops growing with airspeed bounds
`intakeSpeed`).

**Q-24-3 — Meaning and range of the Mach curve.** Whether `time` is the Mach number (the data suggest it, §3.3), whether
`value` multiplies flow or recovery, and what is returned **outside the key range** (family B has no key below 1;
family B ends at 3.5 with value 0.1; family A reaches 0.01 at 8). *Settled by:* observation of supply at two Mach numbers
at the same density, including one below 1 with a family-B part and one above its last key.

**Q-24-4 — Oxygen gating.** `checkForOxygen = true` on 12/12, but `15` and `16` record no oxygen field for any body.
Whether any atmosphere yields no intake air, and which, is unknown. *Settled by:* observation on each atmosphere-bearing
body type (a jet run in each); if every atmosphere supplies air, a data source for the flag does not exist and "all
breathable" is the answer.

**Q-24-5 — Orientation and angle of attack.** Whether supply depends on the angle between the `Intake` transform's axis
and the airstream, and which of two same-named transforms `miniIntake` uses. *Why undecidable here:* a transform's
direction is model data, but its use is behaviour. *Settled by:* flying the same craft pitched and sideways at constant
speed and reading supply.

**Q-24-6 — `occludeNode`.** One instance (`top` on `turboFanSize2`). Probably "supply is cut or reduced when another
part is attached at that node" `[H]`. *Settled by:* observation with and without a part on `top`.

**Q-24-7 — The saved flags.** What `intakeEnabled` and `stagingEnabled` gate, and whether `wasActiveBeforePartWasAdjusted`
is saved only to restore an editor state. *Settled by:* toggling the action and reading supply; saving and reloading.

**Q-24-8 — Capacity and overflow.** Supply beyond a part's `maxAmount` is presumably discarded `[H]`; whether an intake
that is full still contributes to other parts' stores (`ALL_VESSEL`), and whether the store persists across a save
(saved flight state shows 0). *Settled by:* observation, and the pooling rule in `09`.

---

## 8. Physical background (non-normative; not derived from the corpus)

Used only to frame §7. Standard compressible-flow material; sources at the end.

- **Capture is continuity.** Mass flow through a capture streamtube is ṁ = ρ₀ V₀ A_c, so at fixed geometry it falls with
  density (ISA: ρ ≈ 1.225, 0.736, 0.364, 0.089 kg/m³ at 0, 5, 11, 20 km) and rises with speed until the throat chokes.
- **The engine sets the demand.** An inlet is sized for the engine's maximum airflow and spills the rest at other
  conditions; engines match on corrected flow ṁ√θ/δ with θ, δ the total temperature and pressure relative to sea-level
  standard.
- **Speed buys pressure.** Total pressure is P₀ = P(1 + 0.2M²)^3.5 (γ = 1.4), about 7.8 × static at Mach 2. The inlet's
  job is to keep as much as possible; the figure of merit is total-pressure recovery p_t2/p_t0.
- **Recovery.** Subsonic: ≈ η_i (a duct and boundary-layer factor). Supersonic empirical rule:
  p_t2/p_t0 = η_i · (1 − 0.075 · (M − 1)^1.35). A single normal shock loses far more at speed; real inlets use several
  weak oblique shocks or a cone to approach the rule.

| Mach | empirical rule (η_i = 1) | single normal shock (γ = 1.4) |
|---|---|---|
| 1.5 | 0.971 | 0.930 |
| 2.0 | 0.925 | 0.721 |
| 2.5 | 0.870 | 0.499 |
| 3.0 | 0.809 | 0.328 |

- **Spillage and ram drag.** Excess captured flow spills round the cowl and adds drag; the momentum of ingested air is
  ram drag ṁV₀ = ρ₀V₀²A. Oversized intakes cost drag; undersized ones starve the engine at altitude.

How this bears on the data: the authored curves of §3.2 are **not** the empirical recovery rule (§3.3), and the
supply-side keys carry no density term of their own — density can only enter through whatever consumes them (§7 Q-24-1).

Sources: [NASA Glenn — inlet efficiency and the Mil. Spec. recovery rule](https://www.grc.nasa.gov/www/k-12/airplane/inleth.html) ·
[NACA inlet / engine matching, NTRS 19930088549](https://ntrs.nasa.gov/api/citations/19930088549/downloads/19930088549.pdf) ·
[NASA supersonic inlet reports, NTRS 19930084405](https://ntrs.nasa.gov/api/citations/19930084405/downloads/19930084405.pdf) ·
[NTRS 19930085672](https://ntrs.nasa.gov/api/citations/19930085672/downloads/19930085672.pdf) ·
[NTRS 19930087106](https://ntrs.nasa.gov/api/citations/19930087106/downloads/19930087106.pdf). The "Mil. Spec." revision
letter could not be confirmed from these pages; ISA densities are standard values, not taken from these sources.

---

## 9. Measurements

All numbers regenerate with `python analysis-tools/intakedatacensus.py <install-root>`; output committed as
`analysis-tools/intakedatacensus-output.txt`.

| Measurement | Value |
|---|---|
| `.cfg` under `GameData/` / root | 753 / 2 |
| `.craft` / `.sfs` / `.loadmeta` | 220 / 75 / 234 |
| Parse anomalies; documented tolerances hit | **0**; 3 |
| Non-UTF-8 `.craft` files | 14 of 220 |
| `PART` nodes: live / deprecated | 489 / 76 |
| Parts with `ModuleResourceIntake`: live / deprecated | **12** / 0 (12 of 489) |
| Modules per intake part | 1 on 12/12 |
| Distinct module key orders | 2 |
| `area` distinct values; range | 9; 0.001–0.03 |
| `intakeSpeed` distinct values; range | 7; 5–75 |
| Modules with `machCurve` | 11/12 |
| Keyframes; arity-4 | 50; 50/50 |
| Curves: ascending `time` / `value(1) = 1` / non-increasing after 1 | 11/11 each |
| Keyframes with `inTangent == outTangent` | 50/50 |
| End keyframes with zero tangents | 22/22 |
| Interior tangents outside the two adjacent secants | 11 of 28 |
| Distinct curves | 3 (A ×5, B ×5, C ×1) |
| Intake parts whose model has an exact `Intake` transform | 12/12 (11 direct, 1 via sole-`.mu` fallback) |
| `IntakeAir` definitions | 1 |
| Intake parts with a full own `IntakeAir` store | 12/12 |
| Air-burning engine modules; parts | 7; 6 |
| `ignoreForIsp = True` on the `IntakeAir` propellant | 7/7 |
| Saved modules `.craft` / `.sfs` | 134 / 4 |
| Intake-part instances carrying the saved module | 82/82 |
| `intakeEnabled = False` saved | 1 of 138 |
| `IntakeAir` lines classified; unexplained | 794; **0** |
