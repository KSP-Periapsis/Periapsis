# Engine Part Data — mounting topology, shroud/jettison, and gimbal

**Status:** draft 1. Mounting-node topology, the shroud/fairing mechanism (`ModuleJettison`), the editor
size-variant mechanism (`ModulePartVariants`) as it interacts with shrouds, and gimbal (`ModuleGimbal`) are
specified and corpus-validated across every engine part in the reference install. What is **not** established:
which side of a `ModuleJettison`'s occupancy check actually shows the shroud (`[H]`, needs a behavioural
check), and whether the named gimbal/shroud transforms exist in the corresponding `.mu` mesh hierarchy (no
tool anywhere in this project currently keeps object-name strings when reading a `.mu` file — see §6).
**Corrects a scope gap in its own immediate predecessor.** A same-topic research note
(`Periapsis/docs/plans/research-engine-shroud-gimbal.md`) was produced by the implementer working from the
same reference install and reached compatible conclusions on every claim it made — independently re-checked
here and confirmed exact on every specific claim tested (the transform-name reuse pattern, the two exceptions
to the bottom-node/shroud rule, the LV-N's twin lateral jettison panels). But that note scoped its search to
`Squad/Parts/Engine/*/` only, which finds 38 of the 58 engine parts that actually exist in the corpus — missing
every deprecated Squad engine (10), every Making History expansion engine (8), and two engines that don't live
under an `Engine/` directory at all (`launchEscapeSystem`, and one fuel-tank part with an embedded engine
module, §1.1). The corrected, exhaustive count changes several of its "N of 38" figures; the shroud mechanism
turns out to have a size-variant dimension the smaller sample didn't surface (§4).
**Derived from:** every `.cfg` file under the reference install's `GameData/` (Steam build `03190`) whose text
contains an active (uncommented) `MODULE { name = ModuleEngines }` or `MODULE { name = ModuleEnginesFX }`
declaration — **58 files**, found by a corpus-wide text search, not by walking a directory name. `01-config-
container-format.md` already specifies the container syntax this document reads (key/value pairs, `MODULE`/
`VARIANT`/`NODES`/`GAMEOBJECTS`/`PROPELLANT` nested nodes, `//` comments) and is not re-derived here.
**Deliberately not consulted:** the game's own loader or module implementation. Every field's *presence* and
*value* is read directly from the shipped `.cfg` text; where this document states what a field is *for*
(§3.2's occupancy-gates-visibility reading, §4's per-variant node override), that is an inference from the
field's own name and structure, labelled `[H]`/`[P]` accordingly, not a decode of engine behaviour.

Confidence labels as in `04-specification-standard.md`. Part, module, and field names are data literals
(`06-terminology.md` §2); no celestial body name, the game's title, its abbreviation, or the crew species name
appears anywhere below. Common engine nicknames are mentioned parenthetically, the same way `14`/`15` already
do for shader and body names, purely as an orientation aid for a reader who knows the reference game.

---

## 1. The engine-part corpus, and the scope correction **[C]**

### 1.1 Finding every engine part, not just the ones under an `Engine/` directory

A directory-name search for `**/Engine/*.cfg` is not a safe way to enumerate engines — three real
counterexamples exist in this corpus. The reliable method is a text search for the module that actually makes
a part an engine: an active `MODULE { name = ModuleEngines }` or `MODULE { name = ModuleEnginesFX }` block
(active meaning not commented out — `//` before `name =` disqualifies it, the same discipline §2.2's gimbal
check already needs).

**58 files corpus-wide**, by location:

| Location | Count |
|---|---|
| `Squad/Parts/Engine/*` (current, non-deprecated) | 37 |
| `Squad/zDeprecated/Parts/Engine/*` | 10 |
| `SquadExpansion/MakingHistory/Parts/Engine/*` | 8 |
| Outside any `Engine/` directory | 3 |

**The three outside any `Engine/` directory, each confirmed by reading the file:**

1. `Squad/Parts/Utility/launchEscapeSystem/part.cfg` — the launch escape tower. A single-use solid motor,
   `ModuleEnginesFX` with `EngineType = SolidFuel`. Genuinely thrust-producing, genuinely an engine by this
   document's test, but structurally unlike every staged engine below: no `node_stack_top`, no `node_attach`
   (§2), and (confirmed) no `ModuleJettison` and no `ModuleGimbal`.
2. `SquadExpansion/MakingHistory/Parts/FuelTank/Size1p5_Tank_05.cfg` — titled (data literal) "FL-C1000 Fuel
   Tank." Carries ordinary `RESOURCE { name = LiquidFuel }` / `RESOURCE { name = Oxidizer }` entries **and** an
   active `MODULE { name = ModuleEngines }` block whose own `PROPELLANT` is `SolidFuel`. Recorded as an
   observed fact, not explained: a part titled and catalogued as a fuel tank contains a fully-formed solid-fuel
   engine module. No `ModuleJettison`, no `ModuleGimbal`. Flagged as an open item (§7) rather than reasoned
   away.
3. Not an engine at all despite the name, and excluded correctly: `SquadExpansion/Serenity/Parts/Robotics/
   RotorEngine_02.cfg`/`RotorEngine_03.cfg` (rotor/propeller parts, no `ModuleEngines`/`ModuleEnginesFX`
   anywhere in either file) and `SquadExpansion/MakingHistory/Parts/Coupling/EnginePlate_*.cfg` (structural
   decouplers that *shroud* engines mounted beneath them, §3.4 — not engines themselves).

**Falsification check that this list is exhaustive, not merely large:** the same text search re-run with no
directory restriction at all, across every `.cfg` in `GameData/`, returns exactly these 58 files and no others
— the count is not sensitive to where in the tree a match happens to live.

### 1.2 What the corpus-wide correction changes

The predecessor note's per-combination counts (jettison-only, gimbal-only, both, neither) were computed over
the 38-file subset. Recomputed over the full 58:

| Combination | Count (of 58) | Predecessor's count (of 38) |
|---|---|---|
| Active `ModuleJettison` **and** active `ModuleGimbal` | **19** | 9 |
| Active `ModuleJettison` only | **10** | 9 |
| Active `ModuleGimbal` only | **16** | 13 |
| Neither | **13** | 7 |
| **Total with active `ModuleJettison`** | **29** | 18 |
| **Total with active `ModuleGimbal`** | **35** | 22 (+1 disabled) |
| Shipped with `ModuleGimbal` present but fully commented out | **2** | 1 |

The two "commented-out gimbal" instances are the same part across two shipped versions: `liquidEngineLV-1_v2`
(current) and its deprecated predecessor `liquidEngineLV-1_v1` both ship an identical disabled block. This is
one design decision persisted across a part revision, not two independent occurrences.

**Cross-check that this partition is exhaustive:** `(jettison-only) + (both) = (jettison total)` and
`(gimbal-only) + (both) = (gimbal total)` both hold exactly (10+19=29, 16+19=35), and every one of the 58 files
falls into exactly one of the four combination rows, with none left over. This document's own extraction
script asserts both identities and refuses to print a result if either fails.

---

## 2. Mounting topology: inline, radial, and bottom-of-stack-only **[C]**

Three attach-node kinds determine how an engine can be placed, and every combination that occurs is a real,
recurring pattern, not noise:

| `node_stack_top` | `node_stack_bottom` | `node_attach` (radial) | Count | What it means |
|---|---|---|---|---|
| yes | yes | no | **21** | Pure inline — stacks above and below, no radial mount |
| yes | yes | yes | **18** | Stackable **and** radial — mostly solid boosters, usable either way |
| no | no | yes | **9** | Radial-only — no stack node at all |
| yes | no | no | **5** | Top-of-stack-only — jet engines and the engine cluster (§2.1) |
| yes | no | yes | **3** | Top-mount **or** radial, no bottom node |
| no | yes | yes | **1** | Bottom-mount **or** radial, no top node — the fuel-tank-with-engine outlier (§1.1) |
| no | yes | no | **1** | Bottom-mount only, no top, no radial — the launch escape tower (§1.1) |

All seven rows sum to 58 with nothing left over.

### 2.1 The "top-of-stack-only, no bottom" row is airbreathing engines, not a coincidence

The five members of the `top=yes, bottom=no, attach=no` row are `jetEngineAfterburning`, `jetEngineBasic`,
`jetEngineTurbo`, `SmallJetEngine` (all air-breathing jets), and `Size3EngineCluster` (a multi-nozzle liquid
engine, nicknamed the "Mammoth"). A jet engine's intake/exhaust geometry makes a `node_stack_bottom` the wrong
shape to expose; the cluster engine's four merged nozzles occupy the space a bottom node would sit in. Neither
of the other two rows without a bottom node (`top=yes,attach=yes` and the two single-outlier rows in §1.1) is
a jet — this row is specifically the airbreathing family plus one structurally analogous liquid engine, not
an arbitrary bucket.

### 2.2 Radial-only engines never carry a base shroud — corroborated two ways

Every one of the 9 pure-radial engines (no stack node at all) has **no** active `ModuleJettison`. This is
exactly what §3's occupancy-gated-shroud mechanism predicts structurally (there is no `bottomNodeName`-
matching node to key off), and it is independently corroborated by the module itself: not one of the 9 radial
engines' `.cfg` text contains the string `ModuleJettison` at all, active or commented.

---

## 3. The shroud/fairing mechanism: `ModuleJettison` **[C] for structure, [H] for which side shows the shroud**

### 3.1 Field layout, corpus-wide

**29 of 58** engines carry at least one active `MODULE { name = ModuleJettison }` block (one part, the "LV-N"
nuclear engine, carries **two** — §3.3). Fields observed, verbatim, across every instance:

```
jettisonName            -- comma-separated mesh object name(s) to hide/detach, e.g. "fairing",
                           "Shroud1,Shroud2", "Shroud2x2,Shroud2x3,Shroud2x4"
bottomNodeName          -- almost always "bottom" (matches a node_stack_bottom line); two exceptions, §3.3
isFairing               -- True (27 of 30 blocks) or False (3 of 30) — see §3.3 for the False cases
jettisonedObjectMass
jettisonForce
jettisonDirection       -- a vector, e.g. "0 0 1", "1 0 0", "-1 0 0", "0 0 -1"
actionSuffix            -- only on the nuclear engine's two panels
useProceduralDragCubes  -- only on the nuclear engine's two panels
```

`jettisonName` values across the corpus, by shape:

| Shape | Count | Example |
|---|---|---|
| Single mesh name | 18 | `fairing`, `Shroud`, `obj_fairing` |
| Two comma-separated names | 6 | `ShortShroud,TallShroud`, `fairingL` / `fairingR` (two separate blocks) |
| Three or more comma-separated names | 6 | `Shroud2x2,Shroud2x3,Shroud2x4` |

The three-or-more-name group is not "a shroud with several parts" — every one of those 6 instances corresponds
exactly to a part that also carries `ModulePartVariants` with one differently-sized shroud mesh active per
variant (§4). `ModuleJettison`'s comma list simply names *every* shroud mesh that might currently be the
active one, so that whichever variant is selected, plugging something into the bottom node hides the right
one.

**Mechanism, confirmed from the data:** `bottomNodeName` names the attach node (matching a `node_stack_bottom`
line) whose occupancy state the module reacts to. Every one of the 30 `ModuleJettison` blocks found carries a
`bottomNodeName` value.

### 3.2 Which occupancy state shows the shroud — held at `[H]`

Not read from any code or observed behaviour — inferred only from field naming. The natural reading of a field
named `isFairing`, gated on whether a specific node is occupied, is that the shroud dresses up an otherwise-
bare engine base: **the shroud shows when the named node is empty (engine is bottom-most) and disappears once
something attaches there (inline mounting).** This is a hypothesis about a runtime behaviour this document
cannot check — it needs a `11-behavioural-observation.md`-style record (attach something to the node in the
actual editor/game and watch what happens) before anything depends on it.

### 3.3 Not every `ModuleJettison` is a base shroud — two confirmed exceptions

- The nuclear engine (`liquidEngineLV-N`) carries **two** `ModuleJettison` blocks, `jettisonName = fairingL`
  and `jettisonName = fairingR`, both `isFairing = False`, with opposite lateral `jettisonDirection` (`1 0 0`
  and `-1 0 0`). Both still reference `bottomNodeName = bottom`. Two side radiation-shield panels ejected
  outward, not a base skirt — confirmed directly against the file: both blocks present exactly as described,
  independently re-checked for this document.
- `jetEngineBig` (nicknamed the "Goliath") sets `bottomNodeName = top` — not `bottom` — and `isFairing =
  False`, and (§2.1) has **no `node_stack_bottom` at all**, only `node_stack_top` plus a radial `node_attach`.
  This jettison is a cosmetic intake-cowl panel keyed to the *top* node, unrelated to inline/bottom stacking.
  Confirmed directly against the file.

**Both exceptions are `isFairing = False`, and no `isFairing = True` instance departs from the base-shroud
pattern** — of the 3 `isFairing = False` blocks in the whole corpus, these two account for two of them (the
nuclear engine contributes both of its blocks). The third `isFairing = False` instance was not separately
traced for this draft (§7).

### 3.4 A related but distinct part family: engine plates are shrouds for the engine *below* them

`SquadExpansion/MakingHistory/Parts/Coupling/EnginePlate_{1p5,2,3,4,5}.cfg` are not engines (no `ModuleEngines`/
`ModuleEnginesFX`) and are excluded from every count above, but they use the *identical* multi-size
`jettisonName` convention (`Shroud2x2,Shroud2x3,Shroud2x4`-style lists) to shroud whatever engine is mounted
underneath the plate rather than a shroud built into the engine part itself. Worth knowing about as the same
mechanism applied one structural layer up, not a new one — not decoded further here since the part carrying
it is not an engine by this document's own scope test.

---

## 4. `ModulePartVariants` interacts with the shroud mechanism — a mechanism the predecessor note did not check

**20 of 58** engines carry an active `ModulePartVariants` block. This module is the editor-time size/appearance
variant selector already known from other parts in the corpus; on engines with a multi-size shroud (§3.1), it
does more than swap a colour — it changes which shroud mesh is visible **and can override the part's own
attach-node position per variant.**

**Full example** (`LiquidEngineKE-1.cfg`, nicknamed the "Mastodon" — every field below read directly from the
file, no interpretation needed on the structure itself):

- Three `MODEL` blocks beyond the base engine mesh, one per shroud size (`Shroud2x2`, `Shroud2x3`,
  `Shroud2x4`), each with its own `position`/`scale`.
- A `ModulePartVariants` block with three `VARIANT`s (`Full`, `Mid`, `Bare`), each specifying, inside a
  `GAMEOBJECTS` block, which one of the three shroud meshes is `true` (visible) — exactly one per variant,
  confirmed for all three.
- **Two of the three variants also carry a `NODES` block that moves `node_stack_bottom` (and, for one variant,
  `node_stack_top`) to a different local position** — e.g. `Mid`'s `node_stack_bottom` sits at `y = -2.5`
  versus `Full`'s `y = -2.95`. Selecting a size variant in the editor is not purely cosmetic: it relocates
  where the next part downstream actually attaches.
- The part's own `ModuleJettison` lists all three shroud names (`Shroud2x2,Shroud2x3,Shroud2x4`) so that
  whichever variant is currently selected, its shroud is the one hidden if the bottom node is occupied.

**This pattern recurs on all 6 of the 6 engines whose `jettisonName` lists three or more meshes** (§3.1) —
every one of them also carries `ModulePartVariants` with a matching per-size `GAMEOBJECTS` selection. That is
not a coincidence needing further checking; it is one mechanism (pick a mount diameter, get the matching
shroud and the matching node position) expressed through two cooperating modules, confirmed structurally on
every instance that has it.

---

## 5. Gimbal: `ModuleGimbal` **[C] for structure**

### 5.1 Field layout, corpus-wide

**35 of 58** engines carry at least one active `MODULE { name = ModuleGimbal }` block (**34** carry exactly
one; **1** — `LiquidEngineLV-TX87`, a twin-nozzle engine — carries **two**, one per nozzle, confirmed directly
against the file). A further 2 instances (§1.2) ship the block fully commented out.

```
gimbalTransformName = <name>     -- e.g. Gimbal, gimbal, thrustTransform, obj_gimbal, Nozzle,
                                     gimbal_1, gimbal_2 (the last two on the twin-nozzle engine)
gimbalRange = <degrees>          -- uniform cone half-angle; no per-axis range keys (no
                                     gimbalRangeXP/XN/YP/YN, no gimbalLock) occur anywhere in this corpus
gimbalResponseSpeed = <n>        -- present on newer "_v2"-suffixed and Making History parts only
useGimbalResponseSpeed = true    -- present on newer "_v2"-suffixed and Making History parts only
```

**`gimbalRange` is a single uniform cone on every one of the 36 active blocks in the corpus** — no asymmetric
or per-axis case exists among the stock roster.

### 5.2 The gimbal transform is frequently the same transform as thrust origin and exhaust FX

Confirmed directly against `Size3EngineCluster/part.cfg` (the "Mammoth"): the identical transform name
(`obj_gimbal`) is used as `ModuleEnginesFX.thrustVectorTransformName`, `ModuleGimbal.gimbalTransformName`, **and**
`ModuleSurfaceFX.thrustTransformName` — all three lines read directly from the file. This recurs on several
other engines in the corpus (not separately enumerated in this draft — §7). Rotating that one transform for
gimbal necessarily carries the thrust-origin and exhaust-FX anchor along with it; whether that is the intended
mechanism or an artefact of shared naming is a design question for whoever implements gimbal, not something
these bytes resolve.

### 5.3 A gimbal block can be shipped present but inactive

`liquidEngineLV-1_v2` (and, identically, its deprecated predecessor `liquidEngineLV-1_v1`) ships a fully
commented-out `ModuleGimbal` block (`gimbalTransformName = engine`, `gimbalRange = 5`). A loader that treats
structural presence of a `MODULE` name as sufficient, without checking for a leading `//` on each line, will
wrongly conclude this part gimbals.

---

## 6. Not independently confirmed: whether the named transforms exist in the `.mu` mesh **[H]**

Every transform name quoted above (`obj_gimbal`, `thrustTransform`, `Gimbal`, `fairing`, `Shroud2x2`, …) is a
**cfg-only** string — a value this document read from `.cfg` text, not a name independently confirmed to exist
in the corresponding part's `.mu` model hierarchy. Checked for an existing way to do this and found none in
either tool this project has:

- `format-docs/muprobe`'s `walk` mode (`02-mu-model-container.md`'s own chunk-table validator) does not
  capture or print per-object name strings anywhere in its source.
- The product repo's `data/Model/MuReader.cs` reads and **discards** the object name string
  (`_ = r.ReadString(); // name`), confirmed by inspection.
- `data/Model/MuMeshExtractor.cs` does the same — the object name is read and thrown away at parse time;
  `ModelExtract`/`MeshData` retain material names only, never per-object transform names.

**This is a real, closable gap, not a hard problem.** `02`'s chunk format has no open question about *where*
an object's name string sits in a `.mu` file — it is fully decoded and corpus-validated already. What is
missing is only that no existing tool bothers to keep the string once it has read it. Settling §3.2/§5.2's
open questions with actual mesh evidence needs a small addition (to either `muprobe` or the product's own
reader) that keeps the name, not new reverse-engineering.

---

## 7. Not yet decoded

1. **Which occupancy state shows the shroud** (§3.2) — `[H]` only, needs a behavioural-observation record.
2. **The third `isFairing = False` instance** (§3.3) was not individually traced for this draft — the two
   confirmed exceptions (nuclear-engine side panels, the intake-cowl cosmetic panel) account for two of the
   three; the third's identity and reason are unstated here.
3. **Whether named gimbal/shroud/thrust transforms actually exist in the `.mu` mesh hierarchy** (§6) — blocked
   on no tool currently keeping `.mu` object-name strings, not on any remaining format question.
4. **The fuel-tank part with an embedded solid-fuel `ModuleEngines` block** (§1.1, `Size1p5_Tank_05.cfg`) —
   recorded as an observed fact, not explained. Whether this is a deliberate multi-role part, a leftover from
   an earlier design, or a cfg authoring error is not decidable from the bytes alone.
5. **Full enumeration of every engine sharing one transform across gimbal/thrust-origin/exhaust-FX** (§5.2) —
   confirmed on one example; not yet tallied corpus-wide.
6. **Whether the `EnginePlate_*` shroud mechanism (§3.4) is byte-identical to the engine-internal one** or
   merely uses the same field vocabulary — not compared field-by-field.

---

## 8. Measurements

| Measurement | Value |
|---|---|
| Engine parts corpus-wide (active `ModuleEngines`/`ModuleEnginesFX`) | **58** |
| — found outside a directory named `Engine` | 3 of 58 |
| Active `ModuleJettison` | 29 of 58 (30 blocks — one part has two) |
| Active `ModuleGimbal` | 35 of 58 (36 blocks — one part has two) |
| `ModuleGimbal` shipped fully commented out | 2 (same part, two shipped versions) |
| Both jettison and gimbal active | 19 of 58 |
| Neither | 13 of 58 |
| `isFairing = True` / `= False`, of 30 `ModuleJettison` blocks | 27 / 3 |
| `bottomNodeName` present, of 30 `ModuleJettison` blocks | 30 of 30 |
| `jettisonName` with ≥3 comma-separated mesh names | 6 of 30 blocks |
| Of those 6, also carrying a matching per-size `ModulePartVariants` | 6 of 6 |
| Active `ModulePartVariants` | 20 of 58 |
| `gimbalRange` expressed as anything other than a single uniform cone | 0 of 36 blocks |
| Radial-only engines (no stack node) with any `ModuleJettison` | 0 of 9 |
| Mounting-topology partition sums to corpus total | 58 = 58 (7 buckets, §2) |

---

## 9. Tooling

```
python3 format-docs/enginecfgscan.py <GameData-path>
```

This document's counts were produced by that corpus-wide text scan over `.cfg` files, not the binary-asset
`assetprobe`/`muprobe` tools `14`–`17` use — engine data is plain-text config, already fully covered by
`01-config-container-format.md`'s container syntax. The script:

- Walks every `.cfg` file under a given `GameData` root.
- Flags a file as an engine part by regex-matching an active, line-anchored
  `name = ModuleEngines` / `name = ModuleEnginesFX` (rejecting a leading `//`).
- For each engine file, checks active/commented status of `ModuleJettison` and `ModuleGimbal` the same way,
  and extracts `node_stack_top`/`node_stack_bottom`/`node_attach` presence, `isFairing`/`jettisonName`/
  `gimbalTransformName` values via brace-depth-aware `MODULE { … }` block extraction (not a flat regex over
  the whole file, which would misattribute a field to the wrong module on multi-module parts).
- Asserts its own partition identities (`jettison-only + both == jettison total`, etc.) and fails loudly
  rather than printing a silently-wrong total.

No install path is hardcoded; the script takes the `GameData` root as an argument, consistent with `05`'s
and `12`'s requirements for corpus tooling.
