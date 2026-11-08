# Engine Part Data — mounting topology, shroud/jettison, gimbal, and orientation

**Status:** draft 3. Mounting-node topology, the shroud/fairing mechanism (`ModuleJettison`), the editor
size-variant mechanism (`ModulePartVariants`) as it interacts with shrouds, and gimbal (`ModuleGimbal`) are
specified and corpus-validated across every engine part in the reference install.
**New in draft 2 (§10): engine orientation, read from the `.mu` model bytes for the first time in this
document.** Three things are now closed: every `.cfg`-named thrust and gimbal transform is confirmed present in
the corresponding model hierarchy (56 of 56 and 34 of 34 resolvable — this closes §6's `[H]`); the part-local
frame is proved invariant, so orientation is a convention rather than something to infer (`node_stack_bottom`
direction `(0,−1,0)` in **41 of 41**, `node_stack_top` `(0,+1,0)` in **47 of 47**, corroborated by legacy
`fx_*` exhaust anchors on −Y in **102 of 108**); and the model root's own position is shown to be
authoring-scene placement that a loader must discard (non-zero in **57 of 70**). One question was answered
**negatively and deliberately** in draft 2 — there is no corpus-wide rule linking the thrust transform's
authored rotation to the node direction (best single axis 19 of 40) — and **draft 3 overturns that**: the
negative result was about the model hierarchy, not the engine data. `02-mu-model-container.md` §8.9.1 now
establishes the parenting rule §10.6 identified as the blocker (a tag-1 chunk closes an object's chunk list),
and the same oracle recomputed over the corrected tree agrees on **38 of 40** engines. §10.6 carries the
correction in place; §10.9 item 7's "do not build on a composed rotation" advice is superseded accordingly.
Also **not** established: which side of a `ModuleJettison`'s occupancy check actually shows the shroud (`[H]`,
needs a behavioural check), and whether `jettisonName` mesh names exist in the model (the tooling now exists,
the pass was not run — §7 item 7).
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
**§10 additionally derives from the 70 binary `.mu` model files those 58 parts reference**, read under
`02-mu-model-container.md`'s object-record layout; that section carries its own derivation statement.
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

### 5.2 The gimbal transform is frequently the same transform as thrust origin and exhaust FX **[corrected — see §10.4]**

> **Corrected by the corpus-wide tally in §10.4. "Frequently" is wrong for gimbal.** The example below is real,
> but generalising from it was premature: `thrustVectorTransformName == gimbalTransformName` on only
> **7 of the 35** engines that declare both. The claim *is* right for exhaust FX —
> `thrustVectorTransformName == ModuleSurfaceFX.thrustTransformName` on **39 of 42**. The failure mode is the
> one `05-reverse-engineering-method.md` §6 names last: one file read closely, generalised without a count.
> The consequence for an implementer inverts — gimbal and thrust origin are usually *different* objects, so a
> gimbal rotation does **not** normally carry the thrust origin with it.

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

## 6. Not independently confirmed: whether the named transforms exist in the `.mu` mesh **[H — now resolved, see §10.3]**

> **Resolved.** This section's gap is closed by §10: `muprobe` gained a mode that keeps object names *and*
> transforms while walking, and every `thrustVectorTransformName` (**56 of 56** engines whose model resolves)
> and every `gimbalTransformName` (**34 of 34**) is present in the corresponding `.mu` hierarchy. The section
> is kept as written because its diagnosis — "a small addition, not new reverse-engineering" — turned out to be
> exactly right, and because the *rotation* half of the question it opened is **not** closed (§10.6).

Every transform name quoted above (`obj_gimbal`, `thrustTransform`, `Gimbal`, `fairing`, `Shroud2x2`, …) is a
**cfg-only** string — a value this document read from `.cfg` text, not a name independently confirmed to exist
in the corresponding part's `.mu` model hierarchy. Checked for an existing way to do this and found none in
either tool this project has:

- `analysis-tools/muprobe`'s `walk` mode (`02-mu-model-container.md`'s own chunk-table validator) does not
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
3. ~~**Whether named gimbal/shroud/thrust transforms actually exist in the `.mu` mesh hierarchy** (§6)~~ —
   **closed for thrust and gimbal transforms by §10.3** (56 of 56 and 34 of 34). Shroud/jettison mesh names
   were not checked by that pass and remain open (new item 7 below).
4. **The fuel-tank part with an embedded solid-fuel `ModuleEngines` block** (§1.1, `Size1p5_Tank_05.cfg`) —
   recorded as an observed fact, not explained. Whether this is a deliberate multi-role part, a leftover from
   an earlier design, or a cfg authoring error is not decidable from the bytes alone.
5. ~~**Full enumeration of every engine sharing one transform across gimbal/thrust-origin/exhaust-FX** (§5.2)~~
   — **closed, and it overturned the claim**: 7 of 35 for gimbal, 39 of 42 for exhaust FX (§10.4).
6. **Whether the `EnginePlate_*` shroud mechanism (§3.4) is byte-identical to the engine-internal one** or
   merely uses the same field vocabulary — not compared field-by-field.
7. **Whether `jettisonName` / `ModulePartVariants` `GAMEOBJECTS` mesh names exist in the `.mu` hierarchy** —
   the tooling to answer this now exists (§10.1) but the pass was not run; only thrust and gimbal names were
   checked.
8. **The composed (world) rotation of any named transform** (§10.6) — blocked on
   `02-mu-model-container.md` §10 item 2, not on anything in the engine data.

---

## 8. Measurements

Draft 1's `.cfg`-only measurements. Draft 2's model-side measurements are in **§10.10**.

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

Draft 1's tooling. Draft 2 adds a `muprobe` mode and a second script — **§10.11**.

```
python3 analysis-tools/enginecfgscan.py <GameData-path>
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

---

## 10. Engine orientation: what the model bytes fix, and what they cannot fix yet

**Added in draft 2.** Everything in §§1–9 was read from `.cfg` text. This section is the first material in
this document derived from the **binary model files**, and it exists to answer one question a renderer
actually has to answer: *given only the shipped data, which way does an engine point?*

**Derived from:** the 58 engine `.cfg` files of §1, plus the `.mu` model files they reference — read as bytes
under `02-mu-model-container.md`'s object-record layout (§4: `name : string`, then `position×3`,
`rotation quaternion x,y,z,w`, `scale×3`, then chunks) and its §8.9 termination rules. 702 `.mu` files in the
corpus; 70 of them are referenced by an engine part.
**Deliberately not consulted:** the game's own model reader or part loader. The quaternion algebra below is
this document's own, with its convention stated and self-tested (§10.1).

### 10.1 New tooling: a walker that keeps names *and* transforms **[C]**

`02` had already specified where an object's name and transform sit, and specified it at `[C]`; §6 above was
blocked only on the fact that no tool kept either. Closed by a new single-purpose `muprobe` mode:

```
dotnet run -c Release --project analysis-tools/muprobe -- <GameData-path> xforms "*"
dotnet run -c Release --project analysis-tools/muprobe -- <GameData-path> xforms Reliant_v2.mu thrust,Gimbal
dotnet run -c Release --project analysis-tools/muprobe -- <GameData-path> xforms --selftest
```

The mode recursively walks the object hierarchy (tag-0 children and `02` §8.9's un-prefixed "naked"
continuations alike, with the adaptive 40/44-byte transform tolerance) and emits one tab-separated row per
object: the `GameData`-relative model path, hierarchy depth, parent name, object name, local position /
rotation / scale, the composed rotation from the model root down, that rotation's three axes, and the composed
position. The second argument selects a file (basename or path suffix) or `"*"` for the whole corpus; the
third is a comma-separated list of case-insensitive name substrings, so `thrust,Gimbal` pulls the transforms
of interest out of a 300-object model without a wall of output. A per-file row reports whether that file's
root object consumed **exactly** `[rootStart, objectTreeEnd)`, so no number below is taken from a file the
walker did not fully account for.

Four further columns exist only to support §10.6's hypothesis testing and are not part of the format: a flag
recording whether the object was reached as a tag-0 child or as a naked continuation, and the depth / parent /
composed rotation under an **alternative parenting rule** ("rule B": reattach a naked continuation as a
*sibling* of the object holding the parse cursor rather than as its child). Byte consumption is identical
under either rule, which is precisely why the rules cannot be told apart by parsing and need the external
oracles of §10.6. Rule B is *not* the answer — §10.6 shows the over-nesting also affects tag-0 children, which
rule B leaves alone — and it is retained in the output because the next candidate rule will need the same
scaffolding.

**Quaternion convention, stated because everything below depends on it.** Components are used in the stored
order `(x, y, z, w)`; products are Hamilton products; a composed rotation is `parent ∘ child`, i.e. the root's
rotation applied outermost. `xforms --selftest` prints four hand-checkable cases (identity, ±90° about X and
Y, and a two-level composition) so the convention can be verified without reading the code: with this
convention a +90° rotation about X maps `+Z` to `(0,−1,0)`, which is what a left-handed Y-up frame requires.

**Two corrections to `02`'s reader fell out of getting this to zero anomalies**, both recorded in place in
that document rather than only here (`02` §8.10, §8.11):

| Symptom | Cause | Effect of the fix |
|---|---|---|
| 4 tag-2 (animation) chunks unparsed; 4 files not byte-exact | the reader rejected `keyCount == 0`, a constraint invented by the reader and not present in the data | those 4 files byte-exact, no regressions |
| 3 files stalling after a zero-vertex mesh | tag 32 sized as "cannot size when `vertexCount == 0`" instead of `4 + 4 × 0` | those 3 files byte-exact, no regressions |

With both, the walker used here reaches **701 of 702 files byte-exact**, with the single residual being
`decouplerRadialHDM/model.mu` — the *same count and the same file* as the independent clean-room reader of
`02` draft 9. That agreement, reached from different code, is the strongest available check that the walk
underlying every number below is sound.

### 10.2 Resolving a part to its model: 56 of 58 **[C]**

Each engine part names its model either with a `MODEL { model = <GameData-rooted, extension-less path> }`
block or with the older top-level `mesh = <file>` key relative to the part's own directory (`02` §1).

| Outcome | Count |
|---|---|
| Resolves to at least one shipped `.mu` | **56 of 58** |
| Dangling reference — the named `.mu` does not exist on disk | **2 of 58** |

Both failures are deprecated parts pointing at model paths that no longer ship, and both were confirmed by
listing the target directory rather than inferred:

- `Squad/zDeprecated/Parts/Engine/OMSEngine_v1/omsEngine.cfg` → `Squad/Parts/Engine/OMSEngine/NewModel`. The
  directory exists but contains only `Puff_v2.mu`, which is what the *current* part of the same name uses.
- `Squad/zDeprecated/Parts/Engine/solidBoosterRT-5_v1/solidBoosterRT-5.cfg` →
  `Squad/Parts/Engine/solidBoosterRT-5/SRB_RT5`. The whole directory is absent.

**One thing a loader must handle that `02` §1 does not currently say: the `mesh =` value may omit the `.mu`
extension.** Both engine parts in this corpus that use the `mesh` form spell it without one
(`mesh = liquidEngineMainsail_v2` for `liquidEngineMainsail_v2.mu`, `mesh = skipper_v2` for `skipper_v2.mu`).
Appending the extension when absent is what takes resolution from 54 to 56. This is the same class of trap as
`03`'s texture-extension substitution rule: the stored reference is a hint, not a filename.

### 10.3 The named transforms all exist, and none of them is the model root **[C]**

Closes §6.

| Measurement | Result |
|---|---|
| Engines declaring `thrustVectorTransformName` | **58 of 58** |
| — the named object present in the resolved `.mu` hierarchy | **56 of 56** resolvable (100%) |
| Engines declaring `gimbalTransformName` | 35 |
| — the named object present in the resolved `.mu` hierarchy | **34 of 34** resolvable (100%) |
| The thrust transform *is* the model's root object | **0 of 56** |
| `thrustVectorTransformName` value is the literal `thrustTransform` | **57 of 58** |
| — the sole exception | `Size3EngineCluster`, which uses `obj_gimbal` |

The one "not found" gimbal case is the deprecated `omsEngine` of §10.2, whose model does not exist at all —
so it is a resolution failure, not a naming failure.

**The thrust transform is always a named child, never the root** (0 of 56 at depth 0), sitting at depths 1
through 23:

| Depth | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9 | 10 | 11 | 12 | 23 |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| Engines | 1 | 6 | 6 | 5 | 10 | 7 | 10 | 2 | 2 | 2 | 3 | 1 | 1 |

Those depths are as-parsed, and §10.6 argues most of them are too large — but the *depth ≥ 1* conclusion is
robust to that, because the greedy rule can only ever over-nest, never place a real child at the root.

### 10.4 `thrustVectorTransformName` versus `gimbalTransformName`: usually different objects **[C]**

Corrects §5.2, which generalised from one file.

| Pair | Same name |
|---|---|
| `ModuleEngines(FX).thrustVectorTransformName` vs `ModuleGimbal.gimbalTransformName` | **7 of 35** engines declaring both |
| `ModuleEngines(FX).thrustVectorTransformName` vs `ModuleSurfaceFX.thrustTransformName` | **39 of 42** engines declaring both |

The 7 that do share a gimbal/thrust object are `Size3EngineCluster` (`obj_gimbal`, §5.2's example) and six
that reuse `thrustTransform` for both: `smallRadialEngine`, `liquidEngine2`, `engineLargeSkipper_v2`,
`liquidEngineMini`, `liquidEngine1-2`, `engineLargeSkipper`. Everything else names a distinct gimbal object
(`Gimbal`, `gimbal`, `obj_gimbal`, `Nozzle`, `gimbal_1`/`gimbal_2`). So the implementer's takeaway from §5.2
inverts: **gimballing the gimbal object does not, in general, move the thrust origin** — but it does move the
surface-FX anchor, which is nearly always the same object as the thrust origin.

### 10.5 The part-local frame is fixed, so engine orientation is not something to infer **[C]**

This is the most consequential result in the section, and it needs no model bytes at all.

| Measurement | Result |
|---|---|
| `node_stack_bottom` direction, normalised, across engines that have one | **`(0,−1,0)` in 41 of 41** |
| `node_stack_top` direction, normalised, across engines that have one | **`(0,+1,0)` in 47 of 47** |
| Legacy `fx_*` exhaust-anchor positions whose dominant component is on **−Y** | **102 of 108** entries, on 33 parts |
| — the remainder | 5 exactly at the origin, 1 dominant on `+X` |
| `node_attach` (radial) direction | `(0,0,+1)` ×18, `(0,+1,0)` ×7, `(0,0,−1)` ×4, `(+1,0,0)` ×2 |

**Falsification test that was actually run:** the direction triple of every `node_stack_bottom` and
`node_stack_top` line on all 58 engine parts was extracted and normalised; a single counter-example would
have refuted the invariance, and there is none in either set. The `fx_*` census is an *independent*
corroboration from a different key family (`01` §7.2), read with no reference to the node lines: the legacy
exhaust anchors sit below the part on −Y.

So the part-local frame of an engine is fixed by convention, not per-part data: **+Y is toward the top attach
node, −Y is toward the bottom attach node and out of the nozzle.** Note that the `node_attach` direction
*does* vary — that is the radial mounting face and it is genuinely per-part — but it is orthogonal to the
question of which way the engine fires.

The immediate consequence for a loader is negative and worth stating plainly: **any procedure that derives an
engine's thrust axis by inspecting the position or sign of its attach nodes is computing a constant.** With
`node_stack_bottom`'s direction invariant at `(0,−1,0)`, the "dominant axis and sign" of that field can only
ever come out as −Y; there is nothing there to discover, and a procedure that also consults mesh bounds to
decide which model axis to align to it can only introduce error.

### 10.6 The central question, answered negatively — **and then answered positively in draft 3, once the hierarchy was fixed** **[C]**

**Read the correction at the end of this section before using any number in it.** The measurements below are
correct as measurements and the negative result was correctly drawn from them; the tree they were computed
over was wrong. `02` §8.9.1 now establishes the parenting rule this section identified as the blocker, and
recomputing the same oracle over the corrected tree gives **38 of 40**, not 19 of 40. The original text is
kept because the diagnosis in it — *the cause is the hierarchy, and here is how to measure that* — is what
made the fix findable, and because a reader should be able to see how much the tree mattered.

The question this section set out to answer was whether the thrust transform's authored rotation bears a
single, corpus-wide geometric relationship to the attach-node direction — for instance whether its composed
`+Z` always points along `node_stack_bottom`'s direction. **It does not, and no other axis does either.**

Composed rotation (root → transform, convention per §10.1), tested against the invariant bottom-node
direction with a strict `|dot| ≥ 0.999`:

| Candidate axis | Agrees |
|---|---|
| composed **+Z** | **19 of 40** |
| composed −Z | 6 of 40 |
| composed −Y | 5 of 40 |
| composed +Y | 4 of 40 |
| composed ±X | **0 of 40** |

(40, not 41: one of the 41 engines with a bottom node is the deprecated part of §10.2 whose model is
missing.) Using the transform's *local* rotation alone instead does no better — +Z 17 of 40, −Y 13 of 40, +Y
8 of 40, +X 1 of 40. And the composed axes are not even axis-aligned in **13 of 56** engines: the composed
`+Z` distribution is `(0,−1,0)` ×26, `(0,+1,0)` ×8, `(0,0,−1)` ×5, `(0,0,+1)` ×4, then thirteen distinct
oblique one-offs such as `(−0.531,−0.718,−0.450)` and `(−0.402,+0.908,+0.116)`.

Per `05-reverse-engineering-method.md` §4, **a hypothesis that fits under half the corpus is refuted, not
partially right.** So the honest statement is that this document cannot supply an orientation rule keyed to
authored rotation.

**But the cause is identified, it is not in the engine data, and it is measurable.** The composition is being
performed over a hierarchy that `02` §8.9 already flags as unproven, and the flaw is now demonstrable rather
than merely suspected: an object's chunk-reading loop has no terminator, so a child's loop consumes the *next
sibling's* tag-0 marker and the sibling becomes a grandchild. Three lines of evidence, two of them new here:

1. **Structural absurdity, direct from the bytes.** `Squad/Parts/Engine/liquidEngineLV-T30_v2/Reliant_v2.mu`
   parses as one 12-deep chain — `Shroud → Col1 → Truss → Col2 → Engine → Col3 → Col4 → Col5 → Col6 → Col7 →
   thrustTransform → fairing` — in which every intermediate object sits at local position `(0,0,0)` with an
   identity rotation. Seven collider objects nested one inside the next is not an authored hierarchy. The
   same file's `Shroud` carries −90° about X, which the thrust transform's own +90° then exactly cancels,
   leaving a composed identity and a composed `+Z` of `(0,0,1)` — perpendicular to the part's own bottom-node
   direction. Read as siblings under the root, the thrust transform's composed rotation is +90° about X and
   its `+Z` is `(0,−1,0)`, which is the node direction.
2. **Position composes fine; rotation does not.** With the model root's own position subtracted (§10.8), the
   composed position of the thrust transform is implausible — further from the model origin than five times
   the part's own bottom-node offset — in **0 of 40** cases, against **1 of 40** for the raw local position.
   The spurious ancestors carry zero local offsets, so they cost nothing positionally. They are *mostly*
   identity rotations too, which is exactly why 25 of 40 engines still land on a ±Z axis; the failures are
   the models where one non-identity ancestor got inserted, and one is enough.
3. **`02` §8.9's own animation-path oracle already said so.** Hierarchy-relative animation target paths are
   consistent with the parsed tree at *immediate-child* strictness in only 1,560 of 10,531 (14.8%) cases,
   and at *any-descendant* strictness in 10,485 of 10,531 (99.6%) with zero contradictions. That signature —
   ordering always right, spacing almost always too large — is the signature of inserted levels.

This is therefore a **blocked** question rather than an unanswerable one, and it is blocked on `02` §10 item
2, which has been rewritten to say so. Byte consumption cannot discriminate between parenting rules (it is
invariant under re-parenting), so a candidate rule has to be scored against external oracles; there are now
two, and the engine corpus is a good test set for the second because the target value is a known constant.

#### Correction (draft 3): unblocked, and the rule is available after all **[C]**

`02` §8.9.1 identifies the terminator: **a tag-1 chunk closes an object's chunk list.** `02` had it in the
chunk table as a payload-less marker of unknown purpose. Re-running *this section's own oracle*, with no
change to the scoring code — `muprobe`'s new `xformsp` mode emits the same TSV schema under the corrected
rule, and `enginethrustaxis.py` is unchanged:

| | greedy tree (above) | corrected tree |
|---|---|---|
| composed `+Z` vs `node_stack_bottom` direction, \|dot\| ≥ 0.999 | 19 of 40 | **38 of 40** |
| composed `+Z` exactly `(0,−1,0)` | 26 of 56 | **52 of 56** |
| composed thrust axis not axis-aligned at all | 13 of 56 | **3 of 56** |
| the 17 engines with no bottom node: composed `+Z` = `(0,−1,0)` | 8 of 16 | **14 of 16** |

The three remaining non-axis-aligned cases are small, plausibly authored cants rather than errors —
`omsEngine` ≈10°, `smallRadialEngine` ≈5°, and `LaunchEscapeSystem` ≈8° (`|dot| = 0.9904`), all three
consistent with a deliberately canted nozzle on an escape or manoeuvring motor. The one outright
disagreement is `Size1p5_Tank_05`, whose thrust transform sits at depth 1 under a model root carrying a +90°
yaw (§10.8) and whose composed `+Z` comes out `(1,0,0)`; not examined further.

**So the negative result was a negative result about the hierarchy, not about the engine data**, exactly as
point 1 above suspected. Concretely, `Reliant_v2.mu`'s thrust transform now composes to +90° about X with
`+Z = (0,−1,0)` — the value this section derived from the part's own node geometry and could not obtain from
the model. Reproduce with `ptree Reliant_v2.mu` (and `ptree Reliant_v2.mu A` for the old 12-deep chain).

**What this does and does not license.** §10.9 item 3's advice — take the thrust direction as part-local
`(0,−1,0)` — is *still the right thing for a loader to do*, because it is a convention that holds for all 58
engines including the 17 with no bottom node, and it needs no hierarchy at all. What changes is that a
composed rotation out of a `.mu` hierarchy is now trustworthy enough to build on: see the revised item 7.

### 10.7 The engines with no bottom node: 17, not 14, and they show the same distribution **[C]**

§2's topology table already implies this, but it is easy to mis-add: the engines with **no**
`node_stack_bottom` are the `no/no/yes` row (9), the `yes/no/no` row (5) **and** the `yes/no/yes` row (3) —
**17 of 58**, not the 14 that reading only the first two rows gives.

For these there is no node direction to cross-check against, so the question is whether their thrust
transforms' authored rotations look like the other 41's. They do — with the same spread, and to the same
inconclusive extent. Composed `+Z` over the 16 with a resolvable model:

| Composed +Z | Count |
|---|---|
| `(0,−1,0)` | **8** |
| `(0,+1,0)` | 2 |
| `(0,0,+1)` / `(0,0,−1)` | 1 / 1 |
| oblique one-offs | 4 |

The oblique four are `omsEngine`, `smallRadialEngine`, `smallRadialEngine_v2` and `radialEngineMini_v2` —
all radial-mount engines, and all at parsed depths of 5, 5, 7 and 10, i.e. precisely the models most exposed
to §10.6's over-nesting. The three of these engines that carry legacy `fx_*` anchors put them on −Y, like
every other engine.

**So the answer to "do the no-bottom-node engines need a different rule" is: no, they need the same rule, and
the same rule is available to them.** Because §10.5's frame convention is a *convention* and not derived from
the node, it applies equally to a part with no bottom node: the jets and the radial engines fire along
part-local −Y just as the inline engines do. The absence of a bottom node removes a cross-check, not the
answer. That is the opposite of what a node-position heuristic implies, since such a heuristic has no input
at all for these 17 parts and must abstain.

### 10.8 The model root's own transform: rotation matters, scale is inert, position is authoring junk **[C]**

Across all 70 `.mu` files referenced by an engine part:

| Root object field | Result |
|---|---|
| rotation | identity in **67 of 70** |
| — the 3 exceptions | all pure rotations **about Y** (yaw): `Puff_v2.mu` 180°, `Size3AdvancedEngine.mu` ≈ −45.8°, `Size1_5_Tank_05.mu` +90° |
| scale | `(1,1,1)` in **70 of 70** |
| position | **non-zero in 57 of 70** |

Three separate consequences, and the third is a distinct bug risk worth flagging on its own:

- **Root rotation must be applied.** It is usually identity, but the three exceptions are real authored yaw
  and a loader that ignores the field renders those three parts turned. Note that all three are yaw-only, so
  none of them changes which way is "down" — the §10.5 convention survives them.
  **Corrected by plan 1588 (2026-11-08):** this was reasoned from 70 engine models, all yaw. Over every part model of the install and a modded copy a turned root is wrong to apply: the
  part's `MODEL` block places the model, and a turn about X or Z lays a part down or turns it over (a tank, an adapter), while the nodes in the config stay put. Parts whose root is turned and whose surface node
  says where the body lies fit without the turn 16 of 16, with it 9 of 16. A part loader does not apply the root rotation (`docs/plans/1588-part-root-rotation.md`).
- **Root scale can be applied but is currently a no-op** on every engine model in the corpus.
- **Root position must *not* be applied.** It is the model's placement in the authoring scene, not part
  geometry, and the proof is internal to the corpus: `SolidBoosterFM1.mu` and `SolidBoosterF3S0.mu` are two
  near-identical solid boosters whose roots sit at `(0,0,−2.33)` and `(0,0,−4.97)`; the four jet models sit
  at `(0,0,−5.0)`, `(−2.5,0,−5.0)`, `(−6.25,0,−6.25)` and `(−2.5,0,−7.5)`; `MassiveSRB.mu`'s root is at
  `(−29.204,−12.596,+21.125)`. These are studio-scene coordinates on a grid, not part-relative offsets, and
  applying them would displace every affected part by up to tens of metres. Once subtracted, the composed
  positions inside each model are consistent (§10.6 point 2).

### 10.9 What a loader should actually do

The point of the research, stated without hedging. Nothing here needs the unresolved question of §10.6.

1. **Do not apply an "orientation correction" of any kind.** The model is authored in the part frame already.
   The part frame is fixed — `node_stack_bottom` direction `(0,−1,0)` in 41 of 41, `node_stack_top`
   `(0,+1,0)` in 47 of 47 — so a heuristic that reads those fields to decide which way the engine faces is
   reading a constant, and one that additionally guesses a model axis from mesh bounds is inventing a
   rotation the data does not ask for. Delete the step; do not fix it.
2. **Instantiate the `.mu` root object with its stored rotation and scale, and with position zero.** Rotation
   is identity on 67 of 70 engine models but genuinely non-identity (yaw) on 3; scale is `(1,1,1)` on 70 of
   70; position is scene junk on 57 of 70 (§10.8).
3. **Take the thrust direction as part-local `(0,−1,0)`**, for every engine, including the 17 with no bottom
   node (§10.5, §10.7). Do not derive it from the thrust transform's rotation — that composition is not yet
   trustworthy (§10.6).
4. **Take the thrust *origin* from the named transform's position**, which *is* trustworthy: resolve
   `ModuleEngines(FX).thrustVectorTransformName` (the literal `thrustTransform` on 57 of 58 engines, but read
   it from the `.cfg` — `Size3EngineCluster` uses `obj_gimbal`) and use its composed position with the root
   offset removed. Present in 56 of 56 resolvable models, never the root object itself.
5. **Expect a gimbal object distinct from the thrust object** (§10.4): 28 of 35 gimballing engines name a
   different transform, so do not assume one drives the other. The surface-FX anchor, by contrast, is the
   thrust transform on 39 of 42.
6. **Tolerate dangling model references.** 2 of 58 engine parts (both deprecated) name a `.mu` that does not
   ship; skip the part, do not fail the load. And append `.mu` when the `mesh =` value omits it (§10.2).
7. ~~**Until `02` §10 item 2 is closed, do not build anything on a composed *rotation* read out of a `.mu`
   hierarchy**~~ — **superseded (§10.6 correction, draft 3).** `02` §10 item 2 is closed: tag 1 is the object
   close marker (`02` §8.9.1). Composed rotations agree with independently-fixed part geometry on **38 of
   40** engines, so plume alignment, gimbal axes and docking-port facing may now be driven from a composed
   `.mu` rotation — provided the reader implements the close-marker rule and the two byte-neutral sizing
   corrections it depends on (`02` §8.8.1, §8.10). A reader that is byte-exact but greedy will look correct
   and be wrong, which is the specific trap here: byte-exactness does not certify the tree.

### 10.10 Measurements

| Measurement | Value |
|---|---|
| Engine parts (§1's corpus) | 58 |
| Engine parts resolving to a shipped `.mu` | **56 of 58** |
| — resolution gained by appending an absent `.mu` extension to a `mesh =` value | 2 |
| Distinct `.mu` files referenced by an engine part | 70 |
| Those 70 files byte-exact under the `xforms` walker | **70 of 70** |
| Whole corpus byte-exact under the `xforms` walker | **701 of 702** (residual `decouplerRadialHDM/model.mu`) |
| Objects walked corpus-wide, with names and transforms retained | 6,296 |
| `thrustVectorTransformName` declared / found in the model | 58 of 58 / **56 of 56** resolvable |
| `gimbalTransformName` declared / found in the model | 35 / **34 of 34** resolvable |
| `thrustVectorTransformName` == `thrustTransform` literal | 57 of 58 |
| Thrust transform is the model root object | **0 of 56** |
| `thrustVectorTransformName` == `gimbalTransformName` | **7 of 35** |
| `thrustVectorTransformName` == `ModuleSurfaceFX.thrustTransformName` | **39 of 42** |
| `node_stack_bottom` direction `(0,−1,0)` | **41 of 41** |
| `node_stack_top` direction `(0,+1,0)` | **47 of 47** |
| `fx_*` exhaust anchors dominant on −Y | **102 of 108** (33 parts) |
| Engines with no `node_stack_bottom` | **17 of 58** |
| Best composed-axis agreement with the bottom-node direction (+Z), greedy tree | **19 of 40** — refuted as a rule |
| Same, over the corrected tree (`02` §8.9.1) | **38 of 40** — the rule holds (§10.6 correction) |
| Composed `+Z` exactly `(0,−1,0)`, greedy / corrected | 26 of 56 / **52 of 56** |
| Best local-axis agreement with the bottom-node direction (+Z) | 17 of 40 — refuted as a rule |
| Composed thrust axis not axis-aligned at all, greedy / corrected | **13 of 56** / **3 of 56** |
| Composed thrust-transform position implausible (root offset removed) | **0 of 40** |
| Model root rotation identity / non-identity (all yaw) | **67 of 70** / 3 |
| Model root scale `(1,1,1)` | **70 of 70** |
| Model root position non-zero | **57 of 70** |
| `.mu` reader constraints removed to reach zero anomalies | 2 (`02` §8.10, §8.11) |

### 10.11 Tooling

```
# .mu side -- object names, local transforms, composed rotations
dotnet run -c Release --project analysis-tools/muprobe -- <GameData-path> xforms "*" > xforms.tsv
dotnet run -c Release --project analysis-tools/muprobe -- <GameData-path> xforms --selftest

# same schema, corrected parenting rule (draft 3; 02 SS8.9.1) -- this is the one to use
dotnet run -c Release --project analysis-tools/muprobe -- <GameData-path> xformsp "*" > xformsP.tsv

# cross-check the two sides -- unchanged, and that is the point: the only difference is the input tree
python3 analysis-tools/enginethrustaxis.py <GameData-path> xforms.tsv     # greedy, draft 2 numbers
python3 analysis-tools/enginethrustaxis.py <GameData-path> xformsP.tsv    # corrected, draft 3 numbers
```

- `analysis-tools/muprobe/XformP.cs` — the `xformsp` mode, added in draft 3. Emits the identical schema under
  `02` §8.9.1's close-marker parenting rule, precisely so the cross-check below can be re-run with **no
  change to its scoring code**. `ptree <file> [A]` prints one model's tree either way for inspection.

- `analysis-tools/muprobe/Xform.cs` — the `xforms` mode. One new small file, no existing mode altered; the two
  `.mu` reader corrections of §10.1 are implemented locally in it so that the historical numbers `walk`
  produced for `02` remain reproducible. Prints one tab-separated row per object plus a per-file
  byte-exactness verdict, and a corpus summary line with denominators.
- `analysis-tools/enginethrustaxis.py` — the cross-check. Finds engine parts the same way
  `enginecfgscan.py` does (active line-anchored `ModuleEngines`/`ModuleEnginesFX`, corpus-wide, not by
  directory name), resolves `MODEL { model = … }` / `mesh = …` to a `.mu` path, extracts
  `thrustVectorTransformName` / `gimbalTransformName` / `ModuleSurfaceFX.thrustTransformName` with
  brace-depth-aware per-`MODULE` block extraction, extracts `node_stack_*` / `node_attach` / `fx_*`, and
  joins the two sides. Re-implements the same quaternion convention as `Xform.cs` independently, which is a
  weak but free cross-check on the algebra.

Neither tool hardcodes an install path; both take the `GameData` root as an argument, per
`05-reverse-engineering-method.md` §7 and `CONTRIBUTING.md` §4.

### 10.12 Open questions from this section

1. ~~**The parenting rule for `.mu` object records**~~ — **closed**, `02` §8.9.1: a tag-1 chunk closes an
   object's chunk list. Scored against both oracles simultaneously, as this item asked: animation target
   paths at immediate-child strictness go from 9.5% to 98.6% corpus-wide, and this section's
   composed-rotation test from 19 of 40 to 38 of 40. See the §10.6 correction.
2. **Whether the thrust transform's forward axis is the intended thrust direction at all.** §10.9 sidesteps
   this by taking the direction from the part frame, which is sufficient for a renderer and for
   non-gimballing thrust. Settling it needs either the resolved hierarchy (item 1) or a behavioural
   observation (`11-behavioural-observation.md`) of an engine's actual thrust vector under gimbal deflection.
3. **Why the `mesh =` key sometimes omits the extension** (§10.2) — recorded as an observed fact. It is
   consistent with `03` §3's finding that stored asset references are pre-conversion fossils, but only 2
   engine parts use the `mesh` form at all, so the sample cannot support a rule. Worth re-checking over the
   whole part corpus, not just engines.
4. **Whether the 3 non-identity root rotations are meaningful or authoring residue** (§10.8). All three are
   yaw-only, so nothing in this document depends on the answer; a loader should apply them either way.
