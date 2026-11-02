# Configuration Container Format

**Status:** draft 8 — lexical and structural layers complete, vocabulary census complete, semantics partial;
**read path validated** across `.cfg` / `.craft` / `.sfs` / `.loadmeta`; **write path specified** in §12;
reader tolerances for authored mistakes expanded in §10.2–§10.3 after a clean-room implementer trial
(`clean-room-implement/GAPS.md` G1–G5). Consumer-level completeness of every `SCENARIO` subtree is not claimed.
**Draft 5** narrows §9 item 2 (`attachRules`) from "not inferable from the values alone" to a structural
correlation across all 544 five-value parts — three of the five positions correlate cleanly with attach-node
presence, two do not — recorded at `[P]`, since correlation with a structural fact is not behavioural
confirmation of what a position *gates*. **Draft 5 also adds §12.6.1**: `.craft`-only symmetry keys
(`symMethod`, `sym`, `mir`) are real, corpus-validated, and were previously undocumented — corrects an
assumption made elsewhere (a Periapsis plan sketch) that symmetry has no stored representation at all.
**Draft 6 adds §12.6.2**: the six per-part staging fields (`istg`, `dstg`, `sidx`, `sqor`, `sepI`, `attm`)
present on every `PART` block, previously undocumented. Four are decoded as caches over the part tree, one
(`attm`) turns out not to be a staging field at all, and `istg` is the only primary value among them. The
subsection is scored against **all 220** `.craft` files rather than §12.6.1's stock 59, because several
rules fit the stock subset exactly and the wider corpus only to 92–99% — a gap §12.6.2.8 attributes to
authored staleness, with a controlled near-duplicate as evidence. Draft 6 also **corrects §12.4** in place
(§12.6.2.2): save and craft `PART` schemas are not disjoint, they share this seven-key run.
**Draft 7 adds §12.6.3**: the geometry of `sym` groups' `pos`/`rot` values, closing the gap left by §12.6.1
(*that* symmetry is stored) with *what the stored values actually satisfy*. `pos`/`rot` are shown to be
literal values in one shared per-vessel frame — composing them through the part tree as parent-relative
offsets is refuted (16.5% fit vs. 100% for the raw values, on an identical test). `Mirror` reflects `pos`
through a plane at the root part's own coordinate on a per-craft axis (not through zero — refuted at 25.7%
first), and `Radial` groups rotate `pos`/`rot` by an exact `k·360/N` about a per-group axis. `rot`'s exact
transform under `Mirror`/2-way-`Radial` is left with a fully-characterised but uninterpreted 180° residual
(`[H]` for cause, `[C]` for the residual's shape).
**Draft 8 amends §12.6.2** (the six per-part staging fields) from a corpus re-study on 2026-11-02. Corrections are recorded in place at §12.6.2.3, §12.6.2.5, §12.6.2.6, §12.6.2.7, §12.6.2.9 and §12.6.2.10. The `link` tree has exactly one parentless part in all 220 files, so the derivation root is the `link` root, not the first `PART` (the first `PART` fails in 7 files). The `stagingEnabled` claim of §12.6.2.7 was too broad: 663 of 29,492 `MODULE` blocks are `False`. The `dstg` edge count depends on the orientation of the tree (9,204 of 9,254 rooted at the link root, 9,193 rooted at the first `PART`), so the 9,193 figure needs re-check. Engine direction is re-measured at 728 of 737. Discriminating hand-edited variants (root R1–R3, cache C0–C4, order S1, `stagingEnabled` E1–E3) and an owner procedure are prepared; their in-game results are pending, so behavioural claims stay `[H]` or `[P]`. The draft-8 figures come from `analysis-tools/craftstaging/` (`corpus_stats.py` and the three `verify_*.py`, each taking the corpus path as its argument; output in `corpus_stats_out.txt`).

**Derived from:** the shipped data files only — `GameData/**/*.cfg` (753 files), `**/*.craft` (220),
`saves/**/*.sfs` (75), `.loadmeta` files under the install, plus stock `Ships/**/*.craft` and
`saves/scenarios/*.sfs` formatting censuses for §12. Steam build 03190. Draft 4 also incorporates
implementation feedback from a blind build against this document alone (no decompiled sources).
**Deliberately not consulted:** the game's own loader or saver implementation. Everything below is inferred
from the byte content of the data corpus (and, for §10.3, from parse behaviour required to accept that
corpus without false failures). Where the data cannot settle a *consumer* question, the question is left
open in §9 / §12.8 rather than guessed at.

---

## 1. Scope

The original game stores nearly all of its non-binary content in a single generic container format. It
appears under three extensions — `.cfg` for game data, `.craft` for vessels, `.sfs` for saves — which are
the same format throughout (§10). The format is a plain-text tree of named nodes containing key/value pairs. It carries part
definitions, resource definitions, science experiments, agencies, control bindings, interior prop
placements, localization dictionaries, and strategy definitions — all with the same syntax and no
per-domain syntactic variation.

The important consequence for an independent implementation: **the container is one parser, and the
vocabulary is many schemas.** Nothing in the syntax distinguishes a part definition from a keybinding.
The node's name at depth 0 selects which consumer interprets it.

---

## 2. Lexical layer

### 2.1 Encoding

UTF-8. A byte-order mark is present on some files and absent on others, inconsistently, including within
the same directory. A parser must tolerate and discard a leading BOM.

Line terminators are CRLF throughout the shipped corpus. Parsers should accept LF as well; nothing in the
format depends on which is used.

### 2.2 Comments

`//` begins a comment that runs to end of line. There is no block comment form. There is no other comment
introducer — in particular `#` is **not** a comment character, because it opens a localization reference
(§4.3) and appears as the first character of legitimate keys in the localization dictionary.

Comments may follow a value on the same line, and frequently do. Comment text very often contains `=` and
`//` characters of its own, so **on a pair line**, comment stripping applies to the **value** (after the
first `=`), not to the raw line before the separator is found:

```
title = #autoLOC_500442 //#autoLOC_500442 = LV-T45 "Swivel" Liquid Fuel Engine
maxTemp = 2000 // = 3600
```

**Order of operations for a candidate pair line [C — load-bearing for mods]:**

1. Find the first `=` on the line (if any). That `=` is the key/value separator (§3.1).
2. Key = text before that `=`, trimmed. **Do not** treat `//` inside the key as a comment.
3. Value = text after that `=`, then strip from the first `//` in the value to end of line, then trim.

Keys in the wild can contain the substring `//` — notably modded `.sfs` `LoaderInfo` entries whose keys
are assembly identifiers or URLs such as `https://…`. A parser that strips comments before locating `=`
will truncate those keys and fail or corrupt the tree.

No *value* in the stock corpus contains a literal `//` that is intended as data. After the separator,
stripping on the first `//` in the value is therefore safe for stock content, but it is an unquoted format
with no escape for the sequence, so a writer must avoid emitting `//` inside values.

On a **non-pair** line (no `=`), a trailing `//` comment after a bare node name is allowed; strip from
`//` before treating the remainder as a name.

### 2.3 Whitespace and indentation

**Indentation carries no structural meaning.** Nesting is determined solely by brace balance. The corpus
contains nodes indented with tabs, with spaces, with inconsistent mixtures, and — in the case of some
nested nodes — at column zero while logically nested several levels deep. Any parser that infers structure
from leading whitespace will misread the shipped data.

Leading and trailing whitespace around keys and around values is insignificant and must be trimmed.
Whitespace *inside* a value is significant and is preserved: 61 values in the corpus contain embedded tab
characters, used as visual column alignment inside comma-separated numeric lists.

### 2.4 Braces as tokens

Braces are tokens, not lines. They may share a line with each other and with other content. The `.cfg`
corpus contains three such lines — none occur in `.craft` or `.sfs` — including this form, which closes two
nodes at once:

```
                        }		}
```

and one node opening on the same line as its name:

```
	MODEL {
```

A line-oriented parser that matches `^\s*\}\s*$` will silently lose a nesting level on those files. This is
the single most likely source of a subtle loader bug; it was the only defect in the first pass of the
census used to produce this document.

---

## 3. Structural layer

### 3.1 Grammar

```
file        := element*
element     := node | pair
node        := NAME '{' element* '}'
pair        := KEY '=' VALUE
NAME        := any run of characters excluding '{', '}', '=', trimmed, non-empty
KEY         := any run of characters excluding '=', trimmed, non-empty
VALUE       := remainder of line after the first '=', comment-stripped, trimmed
```

A node's name and its opening brace are usually on separate lines but need not be (§2.4).

### 3.2 Nesting depth

Maximum depth is 4 in `.cfg`, 5 in `.craft`, and **9** in `.sfs` (§10.1). Example of the deepest `.cfg` path:

```
PART → EFFECTS → <effect name> → AUDIO
```

Nothing in the format implies a depth limit, and the three corpora disagree about how deep content actually
goes — so a recursive parser must not carry a limit tuned to any one of them.

### 3.3 Key/value pairs at file root

Pairs may appear outside any node, at file scope. 56 occur in `.cfg` (all in interior prop definitions) and
**2,619 in `.craft`**, where vessel metadata sits at file scope. In `.cfg` a `proxy` pair follows the closing
brace of the `PROP` node:

```
PROP
{
  name = AltimeterThreeHands
  ...
}

proxy = 0, 0, 0, 	0.06, 0.01, 0.06, 	1.0, 0.5, 0
```

A parser must therefore model the file as a node-like container in its own right, not as a bare list of
nodes.

### 3.4 Duplicate keys are normal, not exceptional

**715 of the corpus's nodes contain at least one repeated key.** Repetition is the format's only mechanism
for expressing a sequence of scalars, and it is used pervasively:

| Repeated key | Node | Meaning |
|---|---|---|
| `key` | curve nodes | one keyframe per occurrence (§6) |
| `cube` | `DRAG_CUBE` | one drag cube variant per occurrence |
| `texture` | `MODEL` | one texture substitution per occurrence |
| `model` | `MODEL` | additive model reference |

A key/value store that maps key → single value will silently discard data on the majority of nodes. The
correct model is key → ordered list of values, and **document order must be preserved**, because keyframe
sequences and drag-cube variants are positionally meaningful.

Duplicate *node* names within one parent are likewise normal and ordered — a part carries many `MODULE`
nodes, and at least one consumer refers to them by index rather than by name (`thrustProviderModuleIndex`
appears as a value in engine surface-effect nodes, and its integer plainly indexes the sibling `MODULE`
sequence). Node order is therefore load-bearing and must survive a round trip.

### 3.5 Empty values

Empty values (`key =` with nothing following) must parse as a present key bound to the empty string, distinct
from an absent key. This is easy to dismiss from the `.cfg` corpus alone, where there are 8 — but there are
1,423 in `.craft` and **48,735 in `.sfs`** (§10.1). Getting it wrong corrupts saves rather than configs.

---

## 4. Value layer

Values are untyped text. Typing is entirely a consumer concern; the container makes no distinction between
`3`, `3.0`, `True`, and `size1, srf`.

### 4.1 Observed value shapes

| Shape | Example | Notes |
|---|---|---|
| integer | `subcategory = 0` | |
| real | `mass = 0.075` | plain and scientific (`1.192E-07`) both occur |
| boolean | `fuelCrossFeed = False` | mixed case throughout: `True`, `true`, `False`, `false` all appear |
| enumeration | `flowMode = STACK_PRIORITY_SEARCH` | consumer-defined token sets |
| free text | `author = NovaSilisko` | |
| comma-separated list | `attachRules = 1,1,1,1,1` | whitespace after commas optional and inconsistent |
| space-separated list | `jettisonDirection = 0 0 1` | both separators occur, sometimes for similar data |
| mixed list | `cube = Clean, 0.9307,0.7168,...` | leading label then numbers |
| asset path | `model = Squad/Parts/.../Size3LargeTank` | forward slashes, no extension, rooted at `GameData` |
| asset filename | `mesh = model.mu` | relative to the containing directory |
| hex colour | `primaryColor = #ffffff` | `#` here is a colour sigil, not a localization reference |
| localization ref | `title = #autoLOC_500442` | §4.3 |

Boolean parsing must be case-insensitive. Numeric list parsing must accept both `,` and ` ` as separators,
optionally surrounded by arbitrary whitespace including tabs.

### 4.2 Values are not quoted

There is no quoting mechanism and no escape mechanism at the container level. A value extends from the
first `=` to the comment introducer or end of line. Consequently a value cannot contain `//`, and a key
cannot contain `=`. Free-text values containing apostrophes, commas, parentheses and non-ASCII characters
occur unescaped and unremarkably.

### 4.3 Localization references

A value consisting of `#` followed by an identifier is a reference into the localization dictionary rather
than literal text. The shipped tag namespace is `#autoLOC_<digits>`, with a secondary block in the
`#autoLOC_6…`/`#autoLOC_8…` ranges used for UI and part-variant display names.

By near-universal convention the authored file follows such a reference with a comment repeating the tag
and its English text. This is redundant with the dictionary and is presumably an authoring aid; it is not
part of the data.

### 4.4 The localization dictionary

`Squad/Localization/dictionary.cfg` uses the same container format, with an outer node keyed by language
code:

```
Localization
{
	en-us
	{
		#autoLOC_18287 = Maneuver Hold\nTarget Tracking
	}
}
```

Two structural notes: node names may contain hyphens (`en-us`), and keys may begin with `#`.

Unlike ordinary values, dictionary values **do** carry escape sequences. Measured across the 12,040-line
shipped dictionary:

| Escape | Occurrences | Meaning |
|---|---|---|
| `\n` | 2367 | line break |
| `\"` | 160 | literal quote |
| `\t` | 97 | tab |
| `\u` | 62 | Unicode code point escape |
| `\c` | 1 | unresolved — single occurrence, see §9 |

Whether these escapes are processed by the container parser or by the localization consumer cannot be
determined from the data. Since no non-dictionary value in the corpus contains a backslash followed by a
letter, the two hypotheses are observationally equivalent on this corpus and the choice is free.

### 4.5 Placeholder and grammar markup in localized text

Dictionary values contain `<<…>>` markup. The simple form is a positional argument (`<<1>>` … `<<7>>`,
2682 occurrences). Beyond that there is a substantial inflection grammar:

| Form | Occurrences | Apparent role |
|---|---|---|
| `<<g:2,1>>` | 22 | gender agreement between two arguments |
| `<<n:1>>` | 11 | number/plural agreement on argument 1 |
| `<<1^n>>` | 10 | inflected form of argument 1 |
| `<<P:1>>` | 8 | plural form of argument 1 |
| `<<m:2>>` | 6 | case or gender marking |
| `<<C:1[none/$s/$s]>>` | 6 | conditional selection with substitution |
| `<<n:2[has/has/have]>>` | 2 | count-driven variant selection |

This is **not** an internal invention. It is the markup of the Lingoona Grammar Engine, a commercial
third-party localization library, whose presence is independently corroborated by a `Lingoona`
directory in the game's own managed assemblies. This is an ecosystem dependency, and the most significant
one this document surfaces: see §8.

---

## 5. Node vocabulary census

149 distinct node names occur at depth 0 across the corpus. The format does not restrict this set, and
control-binding files in particular use the bound action's own name as the node name, which is why the tail
of the distribution is long and open-ended.

### 5.1 Depth-0 node types with five or more instances

| Count | Node | Domain |
|---|---|---|
| 565 | `PART` | part definitions |
| 62 | `MEBASICNODE` | mission editor content |
| 56 | `PROP` | interior prop definitions |
| 56 | `EXPERIMENT_DEFINITION` | science experiments |
| 34 | `ROC_DEFINITION` | surface features |
| 27 | `AGENT` | in-game agencies |
| 27 | `INTERNAL` | crew interior spaces |
| 13 | `FIREWORKFX_DEFINITION` | effects |
| 13 | `VARIANTTHEME` | part colour themes |
| 11 | `STRATEGY` | administration strategies |
| 10 | `RESOURCE_DEFINITION` | resource types |
| 9 | `KEYBOARD_LAYOUT` | input layout metadata |
| 9 | `KEY_MAP` | input binding container |
| 6 | `EXPERIENCE_TRAIT` | crew specialisations |
| 5 | `PHYSICMATERIAL_DEFINITION` | collision materials |

The remainder are per-action input binding nodes (`CAMERA_RESET`, `FOCUS_NEXT_VESSEL`, `TIME_WARP_STOP`,
`Editor_partSearch`, …), each appearing once per shipped keyboard layout.

### 5.2 Naming convention

Two conventions coexist and appear to be meaningful:

- `SCREAMING_SNAKE_CASE` for structural/collection nodes: `PART`, `MODULE`, `RESOURCE`, `VARIANT`, `EFFECTS`.
- `camelCase` for curve nodes: `atmosphereCurve`, `alphaCurve`, `redCurve`, `greenCurve`, `blueCurve`.

The distinction is not enforced by the container but is consistent enough across the corpus to be worth
preserving in any new content.

### 5.3 The `PART` subtree

| Count | Path |
|---|---|
| 2038 | `PART/MODULE` |
| 1711 | `PART/MODULE/CONSTRAINT` |
| 438 | `PART/MODEL` |
| 425 | `PART/MODULE/VARIANT` |
| 381 | `PART/NODE` |
| 283 | `PART/MODULE/VARIANT/TEXTURE` |
| 250 | `PART/RESOURCE` |
| 152 | `PART/MODULE/VARIANT/GAMEOBJECTS` |
| 127 | `PART/MODULE/RESOURCE` |
| 107 | `PART/MODULE/PROPELLANT` |
| 100 | `PART/MODULE/CONSTRAINLOOKFX` |
| 80 | `PART/MODULE/MESH` |
| 75 | `PART/MODULE/NODE_SET` |
| 71 | `PART/MODULE/VARIANT/NODES` |
| 70 | `PART/MODULE/atmosphereCurve` |
| 69 | `PART/EFFECTS` |
| 65 | `PART/DRAG_CUBE` |

Note that `RESOURCE` occurs both as a direct child of `PART` (a quantity the part holds) and as a child of
`MODULE` (a rate a module consumes or produces). Same node name, different schema, disambiguated only by
parent. Any schema representation must be path-keyed, not name-keyed.

---

## 6. Curve nodes

A curve node contains a repeated `key` pair, one per keyframe, in ascending order of the first field:

```
atmosphereCurve
{
	key = 0 320
	key = 1 250
	key = 6 0.001
}
```

Two arities occur, and both appear within the same corpus:

- **2 fields** — `time value` (118 occurrences in atmosphere curves)
- **4 fields** — `time value inTangent outTangent` (11 occurrences)

```
key = 1.5 0.9 -0.4312553 -0.4312553
```

This is the standard cubic-Hermite keyframe form used by Unity's animation curve type: a keyframe with
explicit in and out tangents, or a keyframe leaving tangents to be inferred. An independent implementation
needs a curve evaluator that matches Unity's tangent inference for the 2-field case to reproduce authored
values faithfully; this is a numerical-compatibility requirement, and it is testable against the shipped
values without reference to any implementation.

Fields are space-separated here, whereas structurally similar numeric lists elsewhere are comma-separated.

---

## 7. Dynamic key namespaces on `PART`

Most `PART` keys are drawn from a fixed set (`name`, `mass`, `cost`, `maxTemp`, `crashTolerance`,
`attachRules`, `category`, `title`, `description`, and so on — 22 keys appear on essentially every part;
the thermal keys and their counts are in `09` §2.7.1).
But three key families are **prefix-namespaced and open-ended**, where the suffix is data rather than
vocabulary. A parser keyed to a fixed list of key names will drop these.

### 7.1 `node_stack_*` and `node_attach`

Attachment points. The suffix names the node and is author-chosen: `top`, `bottom`, `left`, `front`,
`bottom01`, `bottom2`, `topleft`, `righttop`, `leftbottom`, … Observed suffix count is well into the
dozens, and the naming is clearly compositional rather than enumerated.

```
node_stack_top    = 0, 0.0275, 0, 0, 1, 0, 0
node_stack_bottom = 0,-0.0275, 0, 0, -1, 0, 0
node_attach       = -0.5, 0, 0, -1, 0, 0, 0
```

Six or seven comma-separated numbers. The first three are a position and the next three a direction, both
in the part's local frame. The seventh field, where present, is a small non-negative integer that
correlates strongly with the part's diameter class (parts tagged `bulkheadProfiles = size3` carry `3`,
`size1` parts carry `1`, and `0` is common on small structural parts) — consistent with an attachment
size/compatibility class. **The precise compatibility rule is a behavioural question, not a format
question, and is left to §9.**

Some parts also carry a parallel `NODE` node (381 occurrences) which appears to be a longer-form
expression of the same concept. Whether the two forms are equivalent, or one supersedes the other, is
unresolved.

#### Units of a node position **[C]** (plan 093)

A node position in the config is **not** in metres for every part. A part's position in metres is

    position_m = position_config x scale x rescaleFactor        (scale absent -> 1, rescaleFactor absent -> 1.25)

and the direction is unscaled. Evidence: every `attN = <node>,<id>|<y>|...` line of every `.craft` under the install's
`Ships/` records the node position a part was actually joined at; `analysis-tools/nodescalecensus.py` compares that
number with the part config's node y (tolerance 1e-3 m + 1e-4 relative). Output in
`analysis-tools/nodescalecensus-output.txt`. Denominator: 1,184 `attN` lines, of which 1,037 resolve to a config node and
147 do not (craft whose part names, mostly `M2X.*` / `M3X.*` expansion parts, have no config in the install).

| Key group (joints) | raw | x rescaleFactor (absent 1.25) | x scale x rescaleFactor (absent 1) | **x scale (absent 1) x rescaleFactor (absent 1.25)** |
|---|---|---|---|---|
| no `scale`, `rescaleFactor` present (701) | 692 | 692 | 692 | **692** |
| `scale` present, no `rescaleFactor` (170, all `scale = 0.1`) | 0 | 0 | 0 | **170** |
| both present (166) | 156 | 160 | 166 | **166** |
| **Total (1,037)** | 848 | 852 | 858 | **1,028** |

The 9 misses are all `bottom` nodes of parts carrying `ModulePartVariants` (`liquidEngine3.v2` -0.83 saved as -0.818 or
-0.8, `liquidEngine2-2.v2` -1.5 saved as -2.677): the variant moves the node, a separate mechanism not covered here.
`nodescalecensus.py` is the whole-corpus run; it reports the other hypotheses and the 9 misses with that flag.
The 9 misses all sit in the first row (692 of 701). Only the 170 `scale = 0.1`, no-`rescaleFactor` joints separate the
last column from the others, and they fix the "absent -> 1.25" reading for nodes, which agrees with docs/09's drag-cube rule.

**Model rule [P].** The drawn model is scaled by `rescaleFactor` (absent -> 1.25) and **not** by `scale`. One part
measured live: the LV-T45 mesh's top is at 0.720 m = 7.21461 x 0.1, so its mesh is already in `scale` units, and
x 1.25 gives both the saved top node 0.9018 and the 1.25 m diameter. One part plus the drag-cube rule (docs/09), so `[P]`.

### 7.2 `fx_*`

Legacy inline effect bindings, superseded by but coexisting with the `EFFECTS` node:

```
fx_exhaustFlame_blue = 0.0, -0.574338, 0.0, 0.0, 1.0, 0.0, running
```

Six numbers — position then direction, as with attachment nodes — followed by a state name. The suffix
after `fx_` names a shared effect prefab; `fx_gasBurst_white` alone appears on 44 parts.

### 7.3 `sound_*`

```
sound_vent_medium = engage
sound_rocket_hard = running
sound_vent_soft = disengage
sound_explosion_low = flameout
```

Key suffix names a shared sound asset; the value is the state that triggers it. The state vocabulary
(`engage`, `running`, `disengage`, `flameout`) is shared with the `fx_*` family and with `EFFECTS` child
node names, which suggests a single underlying state-name space across all three mechanisms.

---

## 8. External and ecosystem dependencies

These are dependencies of the *data*, and any independent implementation inherits them.

| Dependency | Purpose | Notes for reimplementation |
|---|---|---|
| **Lingoona Grammar Engine markup** (§4.5) | gendered/plural/case agreement in localized strings | Commercial third-party library. The shipped dictionary contains ~120 uses of its non-positional markup. An independent engine must either license it, implement a compatible subset, or preprocess the dictionary to strip inflection markup — the last being lossy for the inflected languages but harmless for English. This is a licensing decision, not just a technical one. |
| **Unity animation curve semantics** (§6) | interpretation of 2-field keyframes | Numerical compatibility requirement; tangent inference for tangent-less keyframes must match or authored engine performance curves will evaluate differently. |
| **Unity mesh/asset path conventions** | `model =` and `mesh =` values | Paths are `GameData`-rooted, extensionless, forward-slashed. Resolution rules for the extensionless form are not determinable from the data alone. |
| `.mu` model container | referenced by `mesh` and `MODEL/model` | Separate format; see forthcoming document 02. |
| `.wav` audio | referenced by `AUDIO/clip` | Standard, no special handling expected. |

No cryptographic, network, or compression protocol is referenced anywhere in the configuration corpus.
The container is plain text end to end.

---

## 9. Open questions

Questions the data corpus alone cannot settle. Each needs either behavioural observation of the running
game or an explicit design decision; none should be answered by guessing. Ready-to-run procedures for these
items live in `observations/QUEUE.md` (ids `Q-01-01` … `Q-01-09`); method in `11-behavioural-observation.md`.

1. **Attachment node size classes.** The seventh field of `node_stack_*` correlates with diameter class,
   but the compatibility rule — whether mismatched classes are forbidden, merely visually mismatched, or
   ignored entirely — is behavioural. Observable by attempting mismatched attachments in the editor.
2. **`attachRules` field semantics.** **Narrowed (draft 5), not closed — three of five positions correlate
   cleanly with a structural fact, two do not, and correlation is not behavioural confirmation.** 550 parts
   carry the field; 544 as a 5-tuple, 6 (all `Wheel/LandingGear` parts) as an 8-tuple not analysed here.
   Corpus-wide correlation against attach-node presence (`node_stack_*`, `node_attach`, §7.1), all 544
   five-value parts:

   | Position | Correlates with | When `1` | When `0` |
   |---|---|---|---|
   | 0 | has any `node_stack_*` | 389/391 (99.5%) | 1/153 (0.7%) |
   | 1 | has `node_attach` | 330/343 (96.2%) | 5/201 (2.5%) |
   | 2 | has any `node_stack_*` | 356/358 (99.4%) | 34/186 (18.3%) |
   | 3 | no clean single-fact correlation | — | — |
   | 4 | no clean single-fact correlation | — | — |

   Positions 0 and 1 are independent of each other (present together on 206 parts, 0-only on 185, 1-only on
   137, neither on 16 — not the fixed pairing a single combined flag would produce), consistent with gating
   two different capabilities rather than one. Positions 0 and 2 mostly agree (357 both-`1`, 152 both-`0`)
   but diverge on 35 of 544 parts (34 with `0`=`1`,`2`=`0`; 1 the reverse) — a real minority, not smoothed
   into the majority reading, and not examined further here. Position 3 is `1` on the large majority of
   almost every `category` value tried (structural, aero, fuel tank, pods, coupling, engine, propulsion,
   payload, robotics) with no category standing out as the `0` case; position 4 shows a similar lack of a
   clean split. Neither 3 nor 4 has a structural-correlation lead worth reporting as more than "no fact this
   project has already decoded discriminates it."

   **What this narrows, and what it doesn't.** A part's *presence of a stack or surface-attach node* is a
   structural fact already fully decoded (§7.1); a strong one-sided correlation between that fact and one
   `attachRules` position is evidence about what the position plausibly gates, at `[P]`. It is not proof:
   correlation with "this part has the right kind of node to support capability X" is consistent with the
   position *meaning* "supports X," but also with both being independent downstream consequences of the
   part's design intent, with no causal or gating relationship between them at all. Settling which is true —
   and positions 3 and 4 in any form — is exactly `05`'s behavioural-observation channel: compare parts that
   differ in exactly one position and attempt the corresponding attachment in the editor. Still queued as
   `Q-01-02`, not run.
3. **`NODE` versus `node_stack_*`.** Whether these are alternative spellings of one concept, and which
   wins if both are present on one part.
4. **Duplicate-key precedence.** For keys that are semantically single-valued yet appear twice — which
   does the consumer honour, first or last? Not exercised by the shipped corpus, but mods will exercise it,
   and the answer is a compatibility commitment.
5. **Escape processing layer.** Whether `\n` and friends are handled by the container parser or the
   localization consumer (§4.4). Free choice on this corpus; worth deciding deliberately and documenting.
6. **`\c`.** One occurrence in the dictionary. Either a real escape with a single use or an authoring typo
   that renders literally. Resolvable by reading the string in-game.
7. **Ordering guarantees.** Node order is load-bearing for at least index-referenced modules (§3.4). Whether
   it is load-bearing for anything else — resource draw order, effect layering — is unknown.
8. **Case sensitivity.** Keys and node names appear consistently cased throughout the corpus, so the
   corpus cannot reveal whether the consumer compares case-sensitively. A compatibility commitment either
   way.
9. **Unknown-key policy.** Whether unrecognised keys are ignored silently, warned about, or fatal. Matters
   enormously for mod tolerance and is directly observable.

---

## 10. The same container carries vessels and saves **[C]**

Vessel files (`.craft`) and save files (`.sfs`) are **the same format**, not related formats. The parser
specified above reads them with no changes.

Validated by running the same census against both corpora:

| Corpus | Files | Anomalies | Max depth | Empty values | Root-level pairs | Nodes with duplicate keys |
|---|---|---|---|---|---|---|
| `.cfg` (§1–§9) | 753 | **0** | 4 | 8 | 56 | 715 |
| `.craft` | 220 | **0** | 5 | 1,423 | 2,619 | 5,776 |
| `.sfs` | 75 | **1** (§10.2) | **9** | **48,735** | 0 | 11,886 |
| `.loadmeta` | many | 0 | 0 — file scope only | yes | all pairs | yes (`partNames`, `partModules`) |

**`.loadmeta` [C]:** same grammar as everything else; in practice **file-scope pairs only** (depth 0), no
wrapping node. Used as per-craft or per-file sidecar metadata (repeated keys such as `partNames`,
`partModules` are normal). A parser that only accepts depth-0 *nodes* and rejects root pairs will fail here
the same way it fails on `.craft` headers.

This collapses formats that were planned as separate specifications into one already-complete
specification. It also means the save writer an independent engine needs is a writer for *this* container.

### 10.1 What the extended corpora stress that `.cfg` does not

Three properties are marginal in the `.cfg` corpus and heavily exercised here, so a parser tested only
against `GameData` will look correct and then fail on real player data:

- **Empty values are the norm, not an edge case.** 8 occurrences in `.cfg`; **48,735** in `.sfs`. A parser
  that treats `key =` as absent rather than as present-and-empty will silently corrupt saves.
- **Nesting runs far deeper.** Depth 9 in `.sfs` against 4 in `.cfg`. Nothing in the grammar caps depth
  (§3.2), but a recursive parser with a hard-coded limit tuned to `GameData` will fail on saves.
- **Root-level key/value pairs matter for `.craft`.** 2,619 of them — vessel metadata (`ship`, `version`,
  `type`, `size`) sits at file scope, outside any node, exactly as §3.3 describes. `.sfs` by contrast wraps
  everything in a single root node and has none.

Duplicate keys remain pervasive throughout: `.craft` uses repeated `link` keys to express part connectivity,
so the ordered-list model of §3.4 is load-bearing for reconstructing a vessel.

### 10.2 A shipped save file is malformed, and the format tolerates it

One file in 75 fails to balance: `saves/training/J_Asteroid2.sfs` carries **414 closing braces against 413
opening braces**. The surplus `}` sits at **end of file** (line 2979 of 2979) in the stock file. An excerpt
of the surrounding structure (not necessarily the final lines) looks like:

```
			idx = 0
		}
		}          <- surplus relative to opens in this excerpt
		APPLICANTS
		{
		}
	}
}
```

This ships with the game and is loadable in practice, so **the original parser tolerates an unmatched
closing brace.** An independent implementation should do likewise rather than reject the file: log a
**warning**, ignore the surplus, continue. Rejecting it would make a stock tutorial save unloadable.

**Normative reader rule for surplus `}` [C for intent, P for edge placement]:**

- When a `}` is encountered and the open-node stack is **empty** (parser is at **file scope**), **ignore**
  that `}` and emit a warning. Do not go to negative depth; do not fail the file.
- When a `}` is encountered with a non-empty stack, it closes the current node as usual.
- Writers must **not** emit surplus braces (§12.7 W7). This tolerance is **reader-only**.

The stock specimen places the surplus at EOF after the logical document is already closed (empty stack).
Implementations should not require “EOF only” as a special case if the empty-stack rule already covers it;
they also should not ignore a `}` that legitimately closes a still-open node.

### 10.3 Other authored mistakes in stock data (reader tolerances) **[C]**

Worth generalising: the corpus is authored data, and authored data contains mistakes. A parser that is
strictly correct about the ideal grammar can still be wrong about the *format*, because the format is
defined in practice by what must load.

The following ship in stock content. An independent reader should **warn and continue**, not fail the file:

| Quirk | Example location (data path) | Reader behaviour |
|---|---|---|
| Empty key (`==` or `= value` with empty key text) | `GameData/SquadExpansion/Serenity/Parts/Robotics/RotorEngine_02.cfg` | Accept as a pair with empty key string **or** skip the line after warning; do not abort the file |
| Orphan bare token (text with no `=` and no following `{`) | `GameData/Squad/Parts/Engine/liquidEngineMainsail_v2/…cfg` — e.g. stranded `fxOriginalOffset` | Warn and skip the token; do not treat as a fatal syntax error |
| Trailing `,` after `}` (or comma as trivia between elements) | `GameData/Squad/Resources/CometDefs.cfg` | Treat `,` as ignorable trivia outside values (same class as whitespace) |

These are **not** an invitation to accept arbitrary garbage. They are a closed list of patterns observed in
the reference install; new failure modes should be measured before being added to the tolerance set.

A clean-room implementer building only from draft 3 of this document hit all three plus §10.2 and still
reached **753/753** `.cfg`, **220/220** `.craft`, **75/75** `.sfs`, and **234/234** `.loadmeta` with
warnings only (`clean-room-implement` trial). Draft 4 records the rules so the next implementer does not
have to rediscover them.

---

## 11. Corpus measurements

Reproducible against a stock install by the census script accompanying this document.

| Measurement | Value |
|---|---|
| `.cfg` files scanned | 753 |
| `.craft` files scanned | 220 |
| `.sfs` files scanned | 75 |
| Parse anomalies under the rules above | 0 |
| Maximum nesting depth | 4 |
| Distinct depth-0 node names | 149 |
| Distinct node paths | 551 |
| Nodes containing at least one duplicate key | 715 |
| Lines carrying more than one brace | 3 |
| Key/value pairs at file root | 56 |
| Values containing embedded tabs | 61 |
| Empty values | 8 |
| Parts carrying `attachRules` | 550 (544 five-value, 6 eight-value on `Wheel/LandingGear` parts) |
| `attachRules` position 0 vs any `node_stack_*` present, agreement | 541 of 544 (99.4%) |
| `attachRules` position 1 vs `node_attach` present, agreement | 526 of 544 (96.7%) |

Reproduce the `attachRules` rows with `python3 analysis-tools/attachrulescorr.py <GameData-path>`.

Per-part staging fields (§12.6.2), over **all 220** `.craft` files / **9,474** `PART` blocks, with the
stock `Ships/VAB` + `Ships/SPH` subset (59 files / 2,578 blocks) shown where it differs materially:

| Measurement | All 220 | Stock 59 |
|---|---|---|
| `PART` blocks carrying all six of `istg` `dstg` `sidx` `sqor` `sepI` `attm` | 9,474 of 9,474 | 2,578 of 2,578 |
| Blocks emitting the run `istg resPri dstg sidx sqor sepI attm` verbatim | 9,471 of 9,474 | 2,578 of 2,578 |
| `GameData` `.cfg` files carrying any of the six | 0 of 753 | — |
| Save `PART` occurrences per key (`.sfs`, 75 files) | 16,885; `sepI` 16,850 | — |
| Files whose inverted `link` graph has exactly one parentless part | 220 of 220 | 59 of 59 |
| Files whose `link` + `srfN` graph is connected | 220 of 220 | 59 of 59 |
| `attm` vs mode of the edge to the `link` parent (decidable edges) | 3,042 of 3,044 | 1,901 of 1,902 |
| Parts carrying both an `srfN` and an `attN` line (where `attm` is the tiebreaker) | 927 | 189 |
| `dstg` differential rule (per edge) | 9,193 of 9,254 | 2,515 of 2,519 |
| `dstg` absolute value, rooted at the first `PART` (per part) | 8,715 of 9,474 | 2,574 of 2,578 |
| `sepI` propagation rule (per edge) | 8,475 of 8,574 | 2,386 of 2,386 |
| `sepI` absolute value from the tree (per part) | 9,029 of 9,474 | 2,578 of 2,578 |
| `sepI` constant within a separation group | 960 of 981 | 221 of 221 |
| `sepI(anchor) == istg(anchor)` | 644 of 688 | 29 of 29 files, offset 0 |
| Files whose `sepI − istg` anchor offset is a single constant | 111 of 120 | 29 of 29 |
| `sqor == istg` on stage-action parts, `-1` elsewhere | 9,219 of 9,474 | 2,518 of 2,578 |
| `sqor >= 0` implies `sidx >= 0` | 1,829 of 1,829 | 427 of 427 |
| `sidx` contiguous `0..k` per `(file, istg)` over `sqor >= 0` parts | 618 of 622 | 160 of 161 |
| `sidx` constant per symmetry group / distinct between groups | 618 of 622 / 613 of 618 | 129 of 132 shared |
| `istg` non-negative values contiguous `0..max` | 160 of 161 | 57 of 57 |
| Engine `istg` >= nearest ancestor decoupler `istg` (direction argument) | 730 of 732 | 124 of 124 |
| Launch clamp `istg` at `max` / at `max − 1` / lower | 144 / 48 / 0 | 26 / 10 / 0 |

Reproduce every row with `python3 analysis-tools/craftstagingfields.py <install-root> all`, and the stock
column with `... <install-root> subtree=program/Ships all`.

Symmetry geometry (§12.6.3), over the same stock **59** `Ships/**/*.craft` files / **2,578** `PART` blocks
§12.6.1 audited:

| Measurement | Value |
|---|---|
| Real symmetry groups (union-find over `sym`) | 829 (576 `Mirror`, 253 `Radial`) |
| Groups not fully connected (member's `sym` != group − self) | 0 of 829 |
| Groups with mixed `symMethod` across members | 0 of 829 |
| `Mirror`/`Radial` groups sharing one immediate parent | 206 of 576 / 123 of 253 |
| `pos` reflects through the shared origin (naive, best axis) | 148 of 576 (refuted) |
| `pos` reflects through the plane at the root part's own coordinate, per-craft axis | 576 of 576 |
| Same test, `pos`/`rot` composed through the part tree (parent-relative hypothesis) | 95 of 576 (refuted) |
| `rot` mirror formula, best single global (sign-only / perm+sign) | 218 of 576 / 285 of 576 (both refuted) |
| `rot` mirror formula, per-axis best (permutation + sign) | 334 of 576 exact |
| `rot` mirror residual angle (all 242 non-exact pairs) | 180° in 242 of 242 |
| `Radial` in-plane radius spread (max−min)/mean, across groups | mean 0.00015, worst 0.0119 (n=253) |
| `Radial` `pos` angular gaps vs exact `k·360/N` | median dev. 0.000000°, p90 0.00012°, worst 0.68° |
| `Radial` `rot` matches axis+angle, by group size | N≥3: 356 of 356 ; N=2: 234 of 326 |

Reproduce every row with `python3 analysis-tools/craftsymmetrygeometry.py <install-root> all`.

The zero-anomaly result (under a strict reading of ideal grammar) was the main correctness claim of early
drafts: the rules in §2 and §3 are sufficient to parse the shipped corpus **once** §10.2–§10.3 reader
tolerances are applied. With those tolerances, a clean-room parser reports **zero failures** across the
four extensions above; remaining diagnostics are **warnings** on known authored mistakes, not unexplained
constructs.

### 11.1 Corrections (draft 4)

| From | Change | Why earlier text failed |
|---|---|---|
| §2.2 | Comment strip only after first `=` on pair lines | Assumed `//` never appears before `=`; false for URL-like **keys** in modded saves |
| §10.2 | Empty-stack rule for surplus `}` | Example looked mid-snippet while prose said EOF; implementers need a single mechanical rule |
| §10.3 | New | Stock quirks beyond surplus `}` were unlisted; “zero anomalies” under-claimed warn-and-continue cases |
| §10 / `.loadmeta` | Explicit depth-0 pairs | Table mentioned it; prose did not |
| §12.2 empty values | Recommend `key = ` with one space | “Trailing spaces optional” left writers without a preferred form |

### 11.2 Corrections (draft 5)

| From | Change | Why earlier text failed |
|---|---|---|
| §9 item 2 | `attachRules` narrowed from "not inferable from the values alone" to a corpus-wide structural correlation, three of five positions | The earlier text checked whether the *values themselves* fixed the meaning (they don't) but never checked them against a structural fact this project had already separately decoded (attach-node presence, §7.1) — a correlation the data can supply even though full semantic confirmation still can't. |

### 11.3 Corrections (draft 6)

| From | Change | Why earlier text failed |
|---|---|---|
| §12.4 "`PART` inside saves vs `.craft`" | Corrected in place at §12.6.2.2: the two schemas share a seven-key run (`istg resPri dstg sidx sqor sepI attm`) rather than being wholly disjoint | The earlier text established "different schemas" by listing the *leading* keys of each and observing they differed. It never scanned for keys present in both, so a shared block occurring on 16,885 save `PART` nodes was invisible. Listing the head of two vocabularies does not test disjointness. |
| §12.6 `.craft` schema | Six per-part fields that appear on every `PART` block were previously undocumented; now §12.6.2 | They were structurally invisible: five of the six are *caches* over the part tree, so each looks like uncorrelated noise when read as a standalone value. Nothing was wrong, but the section read as complete while omitting a quarter of every `PART` block's scalar keys. |
| §12.6.2 (during derivation) | The "has a stage entry" marker is `sqor >= 0`, **not** `sidx >= 0` | An intermediate reading of this subsection took `sidx >= 0` as the marker, because on `Ships/VAB/Kerbal X.craft` the two coincide exactly. `Ships/SPH/Aeris 3A.craft` refutes it: five parts there carry `sidx` values `0, 5, 7, 8, 9` with `sqor == -1`. The failure mode is the one §5 of `05-reverse-engineering-method.md` names — a rule read off one closely-inspected file, generalised before the corpus was scanned. |
| §11 measurements | `.craft` denominator for §12.6.2 is 220 files / 9,474 `PART` blocks, not the 59 / 2,578 used by §12.6.1 | §12.6.1 quietly scoped itself to `Ships/**` and several §12.6.2 rules that fit the stock 59 exactly fit only 92–99% of all 220. Reporting only the stock subset would have published the rules as `[C]`. |

---

## 12. Writing the container — saves and vessels **[C / P]**

Reading is specified by §2–§4. This section specifies **emission**: how an independent engine should
serialise trees so that (a) its own loader accepts them under §2–§4, and (b) stock-shaped `.sfs` / `.craft`
files are structurally familiar for tooling and, where desired, for interoperability with the reference
install.

**Byte-identical round-trips of stock files are a non-goal.** Float formatting, comment placement, and
optional empty keys will differ. **Structural round-trip** is the bar: parse → in-memory tree → write →
parse yields an equivalent tree (same node/pair multiset with order preserved where §3.4 requires it).

ADR-012 (native save format vs stock-compatible) remains open at product level. The rules below define the
**stock-compatible writer**. A native format may still use this container with a different root schema.

### 12.1 Encoder model

The writer consumes the same abstract tree the reader produces:

```
File = ordered list of Element
Element = Pair(key, value) | Node(name, ordered list of Element)
```

- **Duplicate keys and duplicate child node names are lists**, not maps (§3.4).
- **Empty string values are first-class** (§3.5): emit them; do not drop the key.
- **File-scope pairs** are allowed (required for `.craft` metadata).

### 12.2 Lexical emission rules **[C — matches dominant corpus style]**

Measured on all 16 stock scenario `.sfs` files (**128,291** pairs) and 40 stock `.craft` files
(**79,083** pairs):

| Rule | Corpus evidence | Writer requirement |
|---|---|---|
| Encoding | UTF-8; BOM inconsistent on read | Emit **UTF-8 without BOM** |
| Newlines | CRLF throughout scenarios sampled | Emit **CRLF** (`\r\n`) |
| Pair punctuation | **100%** of pairs use ` = ` (space-equals-space) | Always emit `key = value` |
| Empty values | e.g. `landedAt = `, `flag = `, `craftFileToLoad = ` | Emit **`key = `** — exactly one space after `=`, then end of line (stock visual style). Reader trims, so extra spaces are harmless; the single-space form is **recommended** and matches §12.8 item 5 |
| Booleans | `True` / `False` only in these corpora (`true`/`false` count **0**) | Emit **Title case** `True`/`False` |
| Comments | Optional; often `//#autoLOC_… = English` after localised values | Writer **may omit** all comments; must not put `//` inside a value (§2.2) |
| Indentation | Tabs common in `.sfs`; not structural (§2.3) | Emit **one tab per nesting depth** for readability; never rely on it when reading |
| Braces | Name and `{` on separate lines in almost all save/craft content | Emit `NAME`, `{`, body, `}` each on its own line (see layout sketch below) |
| `#` keys / values | localization | Preserve `#autoLOC_…` keys and values as written; do not expand at write time |

**Layout sketch:**

```
GAME
{
	version = 1.12.0
	Title = #autoLOC_1200000
	PARAMETERS
	{
		preset = Normal
	}
}
```

### 12.3 Numeric and vector formatting **[P]**

| Kind | Observed practice | Writer rule |
|---|---|---|
| Integers | decimal, no trailing `.0` | Emit invariant-culture integer form |
| Floats | decimal with many fractional digits; scientific rare but present (`-8.34465027E-07`) | Use a round-trip-safe general format (e.g. enough digits to recover float64); scientific allowed for magnitudes ≲1e−5 or ≳1e+15 |
| Culture | `.` decimal separator only | **Invariant culture** — never `,` as decimal |
| Vectors / quaternions | usually `x,y,z` or `x,y,z,w` **without spaces** after commas (`rot = -0.66…,-0.35…,…`) | Prefer comma-separated **no spaces**; parentheses forms appear rarely and need not be emitted |
| Angles in `ORBIT` | see §12.5 and `09` §1.3 | `INC`/`LPE`/`LAN` in **degrees**, `MNA` in **radians** |

Exact digit strings need not match the reference install. **Semantic** equality after re-parse is required
for ids, enums, and discrete fields; for floats, tolerance is an acceptance-test parameter (suggest
relative 1e−9 or absolute 1e−6 depending on magnitude).

### 12.4 `.sfs` document schema (stock-compatible) **[C structure / P completeness]**

#### Root

- Exactly one depth-0 node named `GAME` on **all 75** `.sfs` files scanned **[C]**.
- No file-scope pairs outside `GAME` in the `.sfs` corpus (unlike `.craft`).

#### `GAME` header pairs (scenario corpus)

Dominant order on **15 / 16** scenarios:

```
version, Title, Description, linkURL, linkCaption, Mode, Status, Seed,
scene, editor, flag, launchID, modded
```

One scenario inserts extra keys (`defaultVABLaunchSite`, `defaultSPHLaunchSite`, `envInfo`,
`versionFull`, `versionCreated`). Writers of **new** saves should emit at least:

| Key | Notes |
|---|---|
| `version` | game version string the save claims compatibility with |
| `Title` | display / localization ref |
| `Mode` | e.g. `SCENARIO_NON_RESUMABLE`, career modes **[P tokens]** |
| `Status`, `Seed`, `scene`, `editor`, `flag`, `launchID`, `modded` | present on stock scenarios |

Unknown future keys: preserve on load-edit-save **[P — recommended]**; first-class support for only the
keys the engine understands is acceptable for greenfield saves.

#### `GAME` child nodes (scenario corpus)

With consecutive `SCENARIO` nodes collapsed to one label, **13 / 16** scenarios use:

```
PARAMETERS → SCENARIO* → FLIGHTSTATE → LoaderInfo → ROSTER → MESSAGESYSTEM
```

**3 / 16** omit `SCENARIO` entirely (still have `PARAMETERS`…`MESSAGESYSTEM`).

Career `persistent.sfs` files add further siblings (e.g. repeated `SCENARIO`, `CometNames`,
`RemovedROCs`, `VMSNode`, …). A writer for **flight quicksaves** must emit a coherent `FLIGHTSTATE`;
full career meta is a larger schema and is only partially charted here.

#### `FLIGHTSTATE` **[P — partial]**

Contains mission clock and vessel list. Stock vessels are `VESSEL` child nodes. A minimal flight-capable
save needs:

- Universal time / similar clock pairs as present in stock (`UT` appears on vessels and elsewhere — preserve
  names exactly as data literals when echoing stock)
- One or more `VESSEL` nodes

#### `VESSEL` emission order (observed prefix) **[P]**

Stock vessels begin with a stable prefix of pairs, then `ORBIT`, then `PART` children. Example prefix keys
from `Mun Orbit.sfs` (order preserved):

```
pid, name, type, sit, landed, landedAt, splashed, met, lct, lastUT, root,
lat, lon, alt, hgt, nrm, rot, CoM, stg, prst, ref, ctrl, cPch, cHdg, cMod
```

Then:

```
ORBIT { … }
PART { … }   // repeated, document order = vessel part list
```

`sit` tokens include `ORBITING`, `LANDED`, `ESCAPING`, `SUB_ORBITAL`, `FLYING` (`09` §1.3).
`landedAt` is frequently **empty** when not landed — still emit the key.

#### `PART` inside saves vs `.craft`

Save `PART` nodes use keys such as `name`, `uid`, `parent`, `position`, `rotation`, `attN` (repeatable),
module subtrees `MODULE`, `RESOURCE`, `ACTIONS`, …  
Craft `PART` nodes use `part = <name>_<id>`, `pos`, `rot`, `link` (repeatable), `attN`, etc.

**These are different schemas under the same container.** Do not mix key vocabularies. A craft→flight
spawn path maps craft schema → vessel/part flight schema in engine code; that mapping is behavioural and
not fully specified here.

#### 12.4.1 Crew in saves — `ROSTER`, `KERBAL`, `crew =`, EVA and flag vessels **[C structure / P meaning]**

*Added 2026-10-04 (Periapsis plan 071a).* **Derived from:** the bytes of the **75** `.sfs` files under the
reference install's `saves/` tree, by `analysis-tools/savecrewcensus.py <install-root>`. No loader or program
text consulted. Literals below (`ROSTER`, `KERBAL`, `crew`, `kerbalEVA`, `EVA`, `Flag`, enum values) are
matched strings a stock-compatible reader/writer must byte-match, quoted as code.

**Location.** `ROSTER` is a child of `GAME`: **75 of 75** files, one each **[C]**. Its children are `KERBAL`
nodes, **2,069** in total.

**`KERBAL` pairs** (KERBAL nodes carrying the key, of 2,069):

| Present on all 2,069 | Present on most |
|---|---|
| `name`, `gender`, `type`, `state`, `brave`, `dumb`, `badS`, `veteran`, `idx`, `ToD` | `trait` 2,059; `tour` 2,049; `inactive`, `inactiveTimeEnd`, `gExperienced`, `outDueToG`, `extraXP` 2,008; `suit`, `hero` 1,866; `hasHelmetOn`, `hasNeckRingOn`, `hasVisorDown`, `lightR/G/B`, `completedFirstEVA` 1,850 |

Child nodes: `CAREER_LOG` 2,062, `FLIGHT_LOG` 2,062, `INVENTORY` 1,850, `EVACHUTE` 260 (of 2,069). The
presence gradient tracks file age (older saves carry fewer keys); a reader must treat every key outside the
first column as optional **[C]**.

**Enumerated values** **[C]** (as written):
`gender` — `Female` 1,044, `Male` 1,025. `type` — `Unowned` 1,359, `Crew` 547, `Applicant` 154, `Tourist` 9.
`trait` — `Pilot` 724, `Scientist` 544, `Engineer` 472, `Tourist` 319. `state` — `Assigned` 1,446,
`Available` 575, `Dead` 30, `Missing` 11, and the numerals `1` ×4, `0` ×3 (3 files under `saves/training/`
only — an older encoding; a reader should accept both). `suit` — `Default` 1,866.

**Occupancy.** A `PART` inside a `VESSEL` lists who is aboard as repeated `crew = <KERBAL name>` pairs, one
per occupant **[C]**: 51 of 13,185 PARTs carry them, with 1 (×28), 2 (×12), 3 (×9) or 4 (×2) lines.
Falsification tests, both run on the whole set:
- (a) every `crew =` value resolves to a `KERBAL` `name` in the same file's `ROSTER`: **87 of 87** **[C]**.
- (b) state against occupancy, for `type = Crew`: aboard ⇒ `Assigned` in **85 of 85** (string states);
  `Available` ⇒ not aboard **412 of 412**; `Dead` 30 and `Missing` 11 never aboard; `Assigned` ⇒ aboard
  **85 of 87** — two `Assigned` crew are aboard nothing, so `Assigned` does not strictly imply a seat
  **[C for the counts / P for "Assigned means aboard"]**. The 1,359 `type = Unowned` entries are all
  `Assigned` and none is aboard: they are not player crew and are preserved, not interpreted **[P]**.

**EVA and flag vessels.** `VESSEL type` takes `EVA` on **2** vessels, each with exactly one PART, named
`kerbalEVA` and `kerbalEVAfemale` **[C]** (n = 2: the structure is confirmed, the vocabulary of EVA part names
beyond these two is not). That part carries the person outside as one `crew = <name>` pair, and their
`KERBAL` `state` is `Assigned` — **2 of 2** **[C, n = 2]**: an EVA is a one-seat vessel, not a separate state. `type = Flag` on **98** vessels, every one a single PART named `flag` **[C]**.

**What is not specified here.** The meaning of `brave`, `dumb`, `badS`, `veteran`, `tour`, `idx`, `ToD`, the
inactivity/g-force keys and every child node is not derived; a writer that keeps a `KERBAL` it read must
re-emit them verbatim. How seats map to positions inside a part is not recorded in saves at all (the order
of `crew =` lines is the only seat information).

### 12.5 `ORBIT` node writer **[C]**

All **138** scenario `ORBIT` nodes use this field set **in this order**:

| Order | Key | Unit | Notes |
|---|---|---|---|
| 1 | `SMA` | m | may be negative (hyperbolic) |
| 2 | `ECC` | — | ≥ 0 |
| 3 | `INC` | **degrees** | |
| 4 | `LPE` | **degrees** | |
| 5 | `LAN` | **degrees** | |
| 6 | `MNA` | **radians** | |
| 7 | `EPH` | s | epoch, same time base as `UT` |
| 8 | `REF` | int | body index (`09` §1.2) |

Emit all eight keys every time. Do not invent alternate angle units.

### 12.6 `.craft` document schema **[C structure]**

- **File-scope pairs first**, then one or more `PART` nodes (no wrapping `GAME` node).
- Observed header keys (stock VAB sample order):

```
ship, version, description, type, size, steamPublishedFileId, persistentId,
rot, missionFlag, vesselType
```

- `type` is `VAB` or `SPH` for stock ships folders.
- Each `PART` starts with `part = <partName>_<persistentId>` and includes repeatable `link` / `attN`
  pairs — **order of `link` lines is the connectivity list** (§3.4).

Empty values appear (e.g. `stateString = `, `moduleID = `) — emit when the in-memory model has empty
string.

#### 12.6.1 Symmetry keys **[C for structure and cardinality; `[H]` for `mir`]**

Three `.craft`-only `PART` keys record symmetry, corpus-wide across the 59 stock `Ships/**/*.craft` files
(2,578 `PART` blocks) — none of the three appears in a `GameData` `.cfg` `PART` definition, since symmetry
is editor session state, not a part's own catalogue data:

```
symMethod = Mirror | Radial     -- present on every PART, 2,578 of 2,578, no other value observed
sym       = <partName>_<id>     -- zero or more per PART; each line names one OTHER part in the same group
mir       = 1,1,1 | 1,1,-1      -- present on every PART; 2,571 of 2,578 are 1,1,1
```

**`symMethod` is not proof of group membership — it is closer to "last symmetry tool selected."** 744 of
2,578 parts carry **zero** `sym` lines (not in any group by the test below) yet still carry a `symMethod`
value (421 `Radial`, 323 `Mirror`) — confirming the field persists per-part regardless of whether that part
currently has any symmetric siblings.

**`sym` is the actual group-membership signal, and it is a fully-connected reference set, not a
leader/follower pointer.** A part with `sym` lines names every *other* member of its own symmetry group,
one line each — not a single "root" part. Confirmed directly: in `Ships/SPH/Aeris 3A.craft`, part
`R8winglet_4294820038` carries `sym = R8winglet_4294820000` and that named part carries `sym =
R8winglet_4294820038` back; every mirror pair checked is symmetric this way. Corpus-wide line-count
distribution on the 1,834 of 2,578 parts that carry at least one `sym` line:

| `sym` lines on a part | Count | Implied group size (member + N others) |
|---|---|---|
| 1 | 1,478 | 2 (a mirror pair) |
| 2 | 48 | 3 |
| 3 | 280 | 4 |
| 5 | 12 | 6 |
| 7 | 16 | 8 |

Every count is `N − 1` for a plausible stock symmetry count `N` (2, 3, 4, 6, 8), and no count falls outside
that pattern — consistent with "list every other member," not a chain or a count field. Largest instance
found: an 8-way radially-symmetric part (`solarPanels5_4294459998` in `Ships/SPH/Crater Crawler.craft`, 7
`sym` lines). `symMethod` on grouped parts is 1,152 `Mirror` / 682 `Radial` — both mechanisms are genuinely
represented, not just declared.

**Plan 638 (implementation choice, not a spec claim):** Periapsis reads `mir` as "the part's own geometry is negated along the one axis whose component is `-1`" (`CraftPart.MirrorAxis`) and writes it for a Radial twin, which the editor draws as a true reflection (a flipped part); a part with `1,1,1`, or with no `mir`, is not flipped. The reading is the natural one for a scale vector and is still `[H]` as the original's meaning.

**`mir` is observed, not decoded — `[H]`.** Only 7 of 2,578 parts carry `1,1,-1` rather than `1,1,1`, which
does not track `symMethod == Mirror` (1,475 parts) at all, so it is not "this part is a mirror instance."
Plausibly a per-axis authored mirror flag independent of the symmetry-tool bookkeeping above (e.g. a
part deliberately flipped once, unrelated to whether it currently has symmetric siblings), but that is a
hypothesis about *meaning*, not a structural claim, and nothing here forces a reader to interpret it before
round-tripping the literal value.

**Practical consequence for an editor/writer**, since this is exactly what motivated the check: a symmetry
tool that reads a stock craft and drops `sym`/`symMethod` on the floor will still render every part in its
saved pose (position/rotation are independent, baked-in values per §3.4's node data, not derived from
symmetry at load time) but will lose the *editability* of the group — the original game re-derives "these N
parts move together" from `sym`, not from re-detecting geometric symmetry after the fact. A writer that
wants stock craft to remain editable as symmetry groups after a Periapsis round-trip needs to preserve
`sym`'s fully-connected reference set exactly as read, not merely reproduce final part poses.

#### 12.6.2 Per-part staging fields — `istg`, `dstg`, `sidx`, `sqor`, `sepI`, `attm`

Six integer keys appear on **every** `PART` block in the corpus and are all staging-adjacent by name.
None had been examined before this subsection. They are treated together because five of them turn out to
be **derived caches** over the same two inputs — the part tree and the per-part stage assignment — and
reading any one of them in isolation invites the wrong conclusion.

**Corpus for this subsection:** all **220** `.craft` files in the reference install, **9,474 `PART`
blocks** — deliberately not just the 59 stock `Ships/VAB` + `Ships/SPH` files that §12.6.1 used, because
the wider set is where the interesting failures live:

| Corpus area | Files |
|---|---|
| stock `Ships/VAB` + `Ships/SPH` | 59 |
| `saves/*/Ships/**` (includes modded saves) | 61 |
| `GameData/Squad/Contracts/PrebuiltCraft/**` | 48 |
| `GameData/**/Missions/**/Ships/**` | 34 |
| `GameData/SquadExpansion/*/Ships/**` | 13 |
| `saves/*/Subassemblies` | 4 |
| `GameData/Squad/Tutorials` | 1 |

Several rules below hold **exactly** on the 59 stock files and **only approximately** on all 220. That gap
is the single most useful finding here, and §12.6.2.8 argues it is authored staleness rather than an
incomplete rule.

Reproduce every number with:

```
python3 analysis-tools/craftstagingfields.py <install-root> all
python3 analysis-tools/craftstagingfields.py <install-root> subtree=program/Ships all   # stock subset
```

##### 12.6.2.1 Field layout and emission order **[C]**

```
istg   = <int>       -- -1, or 0..N
resPri = <int>       -- NOT part of this family (resource priority); always emitted between istg and dstg
dstg   = <int>       -- >= 0
sidx   = <int>       -- -1, or 0..N
sqor   = <int>       -- -1, or equal to istg
sepI   = <int>       -- -1, or 0..N
attm   = 0 | 1
```

All six present on **9,474 of 9,474** `PART` blocks. The contiguous run `istg resPri dstg sidx sqor sepI
attm` occurs verbatim on **9,471 of 9,474**; the remaining **3** omit `resPri` and are otherwise identical
in order. No other ordering occurs. Falsification test: scan every `PART` body for the ordered
subsequence — zero blocks deviate beyond the three `resPri` omissions.

##### 12.6.2.2 Correction to §12.4 — these keys are *not* `.craft`-only **[C]**

§12.4's "`PART` inside saves vs `.craft`" says the two are "different schemas under the same container"
and instructs a writer not to mix key vocabularies. **That remains right about `part`/`pos`/`rot`/`link`
versus `name`/`uid`/`parent`/`position`, and wrong about this family.** The earlier text was written by
listing the *first few* keys of a save `PART` and a craft `PART` and noting they differed; it never
scanned for keys common to both, so a shared block of seven consecutive keys went unnoticed. All six
appear in save `PART` nodes at two distinct node paths, across the 75-file `.sfs` corpus:

| Node path | Occurrences per key |
|---|---|
| `GAME/FLIGHTSTATE/VESSEL/PART` | 12,846 |
| `GAME/ROSTER/KERBAL/INVENTORY/STOREDPARTS/STOREDPART/PART` | 3,700 |

**Total 16,885 per key — except `sepI`, at 16,850.** The 35-key shortfall is not noise: `sepI` is absent
from **all 34** `PART` nodes of `saves/training/G_Docking.sfs`, and from exactly one `PART` of
`saves/training/I_Asteroid1.sfs` (68 `attm`, 67 `sepI`). **`sepI` is therefore an optional key on save
`PART` nodes and a reader must supply a default** — see §12.6.2.9 for which default.

Like the symmetry keys, none of the six occurs in a `GameData` `.cfg` `PART` definition (**0 of 753**
`.cfg` files carry any of them), confirming they are per-instance editor/flight state rather than a part's
catalogue data.

##### 12.6.2.3 The oracle: an independent part tree **[C]**

Every claim below is scored against a tree built *without* reference to the six fields, using only
connectivity already specified in §3.4 / §7.1 / §12.6:

- `link` is **directional** — a part lists its children, never its parent. Inverting it leaves exactly
  **one** parentless part in **220 of 220** files. A file with a cycle, a forest, or a re-used child
  reference would not produce exactly one; this is the same shape of check §12.6.1 used on `sym`
  reciprocity.
- Adding the undirected edges implied by `srfN` makes the graph **connected in 220 of 220** files, so no
  part is unreachable and the tree spans the whole craft.
- Rooting that tree at the **first `PART` node in the file** matters. The first `PART` is the `link`-tree
  root in **58 of 59** stock files; the exception, `Ships/SPH/Prospector Rover.craft`, has a decoupler as
  its `link` root and only makes sense rooted at the first `PART`. Corpus-wide, the first `PART` satisfies
  the root condition of §12.6.2.6 in **209 of 220** files. **`.craft` does not record the root part
  explicitly** (unlike `.sfs`'s `VESSEL/root`), and "first `PART`" is the best available proxy — see
  §12.6.2.10.

**Correction (draft 8): the root is the `link` root, not the first `PART`.** The draft-6 text above treated the first `PART` as the root and called it "the best available proxy". The earlier pass asked whether the first `PART` was the parentless node, found that in 213 of 220 files, and stopped. It did not first check whether a parentless node exists in every file. It does: inverting `link` leaves exactly one parentless part in **220 of 220** files (9,474 `PART` blocks), with no multi-parent part, no cycle, and every part reachable from it. **[C structural]** The falsification test (indegree-0 count per file, then reachability from that node) was run on the whole corpus. The first `PART` is that root in **213 of 220** files. The seven exceptions, with the root's index in file order, are: `Ships/SPH/Prospector Rover.craft` (18 of 19; the only stock exception); `GameData/SquadExpansion/MakingHistory/Ships/VAB/Acapello.craft` and `.../Missions/Acapello 13/Ships/VAB/Apollo 11.craft` (41 of 158 each); `GameData/Squad/Contracts/PrebuiltCraft/RoverContract/Contract Rover 10a.craft` (2 of 47) and `10b.craft` (2 of 43); `GameData/Squad/Missions/ESA-Rosetta/Ships/VAB/Ariane5-Rosetta.craft` (62 of 112); and `saves/Hard-/Ships/VAB/4 tourist orbit.craft` (1 of 26). In `Prospector Rover.craft` the link root is a decoupler whose stored `dstg` is `1`, while all 18 other parts store `0`, which is what a writer that roots the staging tree at the link root would produce. **[P]** The first-`PART` figures elsewhere in this section (58 of 59 stock, 209 of 220 for the base case) are superseded by the link-root figures in §12.6.2.6. The absolute `dstg` counts in §12.6.2.6 were measured on the first-`PART` root and have not been re-measured. Which part the game itself treats as root is not established by the file and remains **[H]** behaviourally (§12.6.2.10, item 1).

##### 12.6.2.4 `attm` — attach mode. Not a staging field at all **[C]**

`attm` is binary (**1** on 6,007 parts, **0** on 3,467) and records **how the part is attached to its
parent**: `0` = by an attach node (an `attN` line, §7.1's `node_stack_*` mechanism), `1` = surface
attachment (an `srfN` line, `node_attach`). It has no relationship to staging and belongs with §7.1, not
with the other five.

Three independent framings, strongest last:

| Test | Result |
|---|---|
| (a) `attm == 1` iff the part carries *any* `srfN` line | 9,409 of 9,474 |
| (b) restricted to parts carrying exactly one of `srfN` / `attN` (unambiguous) | 8,518 of 8,547 |
| (c) `attm` vs the mode of the edge to the **`link` parent** specifically | **3,042 of 3,044** |

Test (c) is the falsification test and it is decisive: where the child names its own `link` parent in an
`srfN` line, `attm == 1` in **2,862 of 2,864**; where it names it in an `attN` line, `attm == 0` in **180
of 180**; and the root part has `attm == 0` in **220 of 220**. The two exceptions are both instances of
`Space Station Core.craft` (the file occurs twice in the corpus), i.e. one authored craft.

Test (a) is weaker *because* of the case that makes `attm` load-bearing: **927 parts carry both an `srfN`
line and an `attN` line** (891 with `attm = 1`, 36 with `attm = 0`). Such a part touches two neighbours by
two different mechanisms and the file alone does not say which one is the parent link — `attm` is the
tiebreaker. `Ships/SPH/Gull.craft`'s `miniFuselage_4293542344` is the clean example: it carries
`srfN = srfAttach,Mk1FuselageStructural_4293569732` *and* `attN = bottom,miniFuselage_4293553784`, with
`attm = 0` selecting the node attachment as the parent. A reader that infers the parent geometrically, or
by preferring `srfN`, gets this part's parent wrong. **`attm` is the field that disambiguates it.**

The remaining 617 parts fall in neither bucket of test (c): their edge to the `link` parent is recorded on
neither endpoint, so `link` is the only evidence of the connection and the test is silent. This is a
property of `attN`/`srfN` being written on one side only, not a failure of the rule.

##### 12.6.2.5 `istg` — the stage a part is assigned to **[C structure / P direction]**

`istg` is the **stage index**, user-assigned, and it is the only one of the six that is genuinely primary
input: nothing in the file derives it.

- `-1` means **not assigned to any stage** (4,288 of 9,474 parts). Non-negative values run `0..11` in this
  corpus.
- **The non-negative values form a contiguous `0..max` with no gaps in 160 of 161** files that have any
  staged part. The single exception, `saves/LunaMultiplayer/Subassemblies/x to orbit.craft`, uses
  `{3, 4, 5}` — and it is a **subassembly**, which is the systematic carve-out described below. **[C]**
- **Every stage `0..max` contains at least one part with `sqor >= 0`** (§12.6.2.7, "does something when
  the stage fires") in **155 of 161** files. Four of the six exceptions are subassembly files; the other
  two (`Rover 1.craft`, `Hopper.craft`) are player craft with a stage of purely passive parts. This is a
  strong tendency, not a rule — do not rely on it. **[P]**
- **Subassembly `.craft` files keep the stage indices the parts had in the craft they were cut from; they
  are not renumbered to start at 0.** All 4 `saves/*/Subassemblies` files show this, and it accounts for
  every contiguity and coverage exception above. A loader that assumes `0..max` will mis-render a
  subassembly. **[P — 4 of 4 files, small denominator]**

**Direction: higher `istg` activates earlier; stage 0 activates last. [P]** This cannot be read off a
single field, but the tree settles it. For **730 of 732** engines that sit anywhere below a decoupler,
`istg(engine) >= istg(nearest ancestor decoupler)`. Under the opposite convention every one of those 730
engines would be jettisoned by its decoupler *before* its own ignition stage was ever reached — 730
non-functional stock craft. The two exceptions are the same authored craft twice (`Apollo 11.craft` /
`Acapello.craft`, `liquidEngine3.v2_4293169344` at `istg` 4 under a decoupler at 6). Corroborating: launch
clamps, which must release at the first activation, sit at `max` in **144 of 192** cases and at `max − 1`
in the other **48** — never lower.

**Re-measured (draft 8). [P]** Over the wider engine set `ModuleEngines`, `ModuleEnginesFX` and `MultiModeEngine`, with ancestors taken from the link-root tree, `istg(engine) >= istg(nearest ancestor decoupler)` holds for **728 of 737** engines that have a decoupler ancestor. The draft-6 figure of 730 of 732 used a narrower engine set; that filter is not recorded in draft 6, so the difference is not attributed here. The direction conclusion stands on the wider count, but the counterexample count is now 9 and their distribution across craft has not been examined. The reasoning below is unchanged, and the `[P]` label stays because it still rests on stock craft being functional.

This is held at `[P]` and not `[C]` because it rests on stock craft being *functional*, which is a
behavioural premise, not a byte fact. Promoting it to `[C]` needs the observation queued as
`Q-01-stage-order`.

##### 12.6.2.6 `dstg` — the ordinal of the part's decoupler-delimited segment **[P]**

Cut the root→part path at every **decoupler**, treating each decoupler as a segment of its own. `dstg` is
the index of the segment the part lands in. Equivalently:

```
dstg(part) = 2 * (decouplers on the root->part path, inclusive) - (1 if the part is itself a decoupler)
```

The consequence visible in the raw census is the parity split: **`dstg` is odd on decouplers and even on
everything else** — 507 decouplers odd vs 24 even, 8,663 non-decouplers even vs 280 odd.

**The differential form is the real claim, because it is root-independent:**

```
dstg(child) - dstg(parent) = [parent is a decoupler] + [child is a decoupler]
```

| Edge class | Expected delta | Count |
|---|---|---|
| neither endpoint a decoupler | 0 | 7,896 of 7,916 |
| child only | +1 | 469 of 476 |
| parent only | +1 | 783 of 815 |
| both | +2 | 45 of 47 |

**9,193 of 9,254 edges (99.34%)**; on the stock subset, **2,515 of 2,519**. The base case is
`dstg(root) = [root is a decoupler]`, which the first `PART` satisfies in **59 of 59** stock files and
**209 of 220** corpus-wide; rooting there gives the absolute value on **8,715 of 9,474** parts
corpus-wide and **2,574 of 2,578** on the stock subset.

The absolute score is much worse than the edge score for a structural reason worth stating plainly: **one
stale edge shifts every descendant.** `Apollo 11.craft`'s 157 absolute failures come from **5** bad edges;
a single wrong value near the root of a 160-part craft fails the whole subtree. When measuring a cached
tree-derived field, **count edges, not parts** — a part-level score double-counts the same defect once per
descendant.

**The decoupler set was derived, not assumed.** Starting from the parity observation, the modules that
occur *only* on odd-`dstg` parts across the whole corpus are exactly:

```
ModuleDecouple  ModuleAnchoredDecoupler  ModuleProceduralFairing  ModuleServiceModule
```

(plus `ModuleStructuralNode` / `ModuleStructuralNodeToggle`, which never occur except alongside
`ModuleProceduralFairing`, and `ModuleRestockModifyFairingMaterials`, a mod module from one modded save).
Enlarging the set further or dropping any member lowers the edge score. Note the two shroud-like entries:
a procedural fairing and a service-module bay **do** open a new segment for `dstg`, even though
§12.6.2.7's separation logic treats them differently — which is exactly why the two fields are not
redundant.

The four stock-subset residuals are one construct twice over: `parachuteLarge` node-attached to the top of
a radial booster in `Ships/VAB/M2X Stork.craft` and `Ships/VAB/M3X Transtar.craft` (a symmetry pair in
each). Each parachute carries the `dstg` of the *decoupler* rather than of the booster it is attached to,
i.e. one less than its parent — see §12.6.2.8.

**Re-check (draft 8): the edge count depends on orientation.** Re-running the edge rule with the same `link` edges oriented by the link-root tree gives **9,204 of 9,254** (99.46%), not 9,193. Oriented from the first `PART` instead, the same undirected edges give 9,193, which reproduces the draft-6 figure exactly. The two orientations differ only on the path between the first `PART` and the link root, which is non-empty in the 7 files of §12.6.2.3. Both numbers are reported. The 9,193 figure needs re-check against the link root, and the scoring script should fix its root before either number is treated as settled. Link-root split, by (parent is a decoupler, child is a decoupler), with the expected delta from the rule:

| Edge class | Expected delta | Link-root count |
|---|---|---|
| neither endpoint a decoupler | 0 | 7,906 of 7,926 |
| child only | +1 | 473 of 475 |
| parent only | +1 | 778 of 806 |
| both | +2 | 47 of 47 |

Only the total was verified for the first-`PART` orientation; the draft-6 per-class split (7,896/7,916, 469/476, 783/815, 45/47) was not recomputed. The base case `dstg(root) = [root is a decoupler]` holds in **212 of 220** files with the link root (draft 6's 209 is the first-`PART` figure). **[C, count]**

##### 12.6.2.7 `sqor` and `sidx` — the stage's action list **[P]**

These two are the staging **UI/ordering** pair, and they are not interchangeable.

**`sqor` carries one bit of information and duplicates `istg` for the rest.** It is `-1` on 7,645 parts
and, where non-negative, equal to `istg`. The bit is *"this part does something when its stage fires"*:

```
sqor = istg   if istg >= 0 and the part carries a stage-action module
sqor = -1     otherwise
```

**9,219 of 9,474** corpus-wide; **2,518 of 2,578** on the stock subset. The stage-action module set is
derived the same way as §12.6.2.6's — modules that occur only on parts with `sqor >= 0`, never on a staged
part without it:

```
ModuleEngines  ModuleEnginesFX  MultiModeEngine      -- 471 / 447 / 19 occurrences, 0 counter-examples
ModuleDecouple  ModuleAnchoredDecoupler              -- 252 vs 6 / 215 vs 0
LaunchClamp                                          -- 192 vs 0
ModuleParachute                                      -- 152 vs 1
ModuleProceduralFairing  ModuleServiceModule         -- 29 vs 0 / 6 vs 0
```

Engine satellites (`ModuleGimbal`, `ModuleAlternator`, `ModuleSurfaceFX`, `FXModuleAnimateThrottle`) also
show zero counter-examples but only because they never occur off an engine; they are not independent
evidence. Modules that look staging-related but are **not** discriminating, given as
(parts with `sqor >= 0`) vs (staged parts with `sqor == -1`): `ModuleGenerator` 212 vs 4,
`ModuleAnimateGeneric` 46 vs 48, `ModuleRCSFX` 20 vs 164, `ModuleLiftingSurface` 13 vs 251,
`ModuleReactionWheel` 1 vs 63, `ModuleDeployableSolarPanel` **0 vs 118**.
**Reaction wheels, solar panels, antennas, lights, and science experiments do not earn a stage entry**,
even though every one of them carries `stagingEnabled = True` in its `MODULE` block. Whatever
`stagingEnabled` gates, it is not this.

**Correction (draft 8): `stagingEnabled = True` is not universal among non-earning modules.** The sentence above holds only for the modules it names. The earlier pass checked those modules and generalised to "modules that earn no stage entry carry `stagingEnabled = True`", without a census of `MODULE` blocks cross-tabulated by `stagingEnabled`. That census, over all **29,492** `MODULE` blocks in the 220 files, finds **663 `False`** (28,829 `True`). `False` counts, with totals: `ModuleRCSFX` 473 of 473; `ModuleDockingNode` 75 of 79; `ModuleDecouple` 53 of 281; `ModuleJettison` 38 of 560; `ModuleTestSubject` 9 of 1,975; `ModuleToggleCrossfeed` 8 of 446; `ModuleAnchoredDecoupler` 2 of 215; and one each in `ModuleAblator`, `ModuleColorChanger`, `ModuleLiftingSurface`, `ModuleDynamicNodes` and `ModulePartVariants`. Blocks that are `True` throughout include engines (`ModuleEngines` 471, `ModuleEnginesFX` 466, `MultiModeEngine` 19), launch clamps (`LaunchClamp` 192), parachutes (`ModuleParachute` 153), reaction wheels, lights, solar panels, data transmitters and science experiments. **[C, census]** The flag is therefore not a switch for "earns a stage entry" in either direction: it is `False` on all RCS blocks, which never earn one, and on some decouplers, which do. Of the 53 `False` `ModuleDecouple` blocks, **24** sit on parts with `sqor >= 0`. Either the flag is stale on those parts (compare §12.6.2.8) or it is not the gate for `sqor` on decouplers. Undetermined. **[P]**

**`sidx` is a per-stage index over the symmetry groups that act in that stage.** Restricted to the parts
that actually have a stage entry (`sqor >= 0`):

- the `sidx` values within one `(file, istg)` group form a **contiguous `0..k`** in **618 of 622** groups;
- `sidx` is **constant across a symmetry group** in **618 of 622** groups, and **distinct between groups**
  in **613 of 618** — i.e. a mirror pair or a 6-way radial set gets **one** entry, not six. In
  `Ships/VAB/Kerbal X.craft` stage 7 the ten acting parts carry `sidx` `0,0,1,1,2,2,3,3,3,4`: three
  symmetric booster-engine pairs, a three-clamp radial set, and the central engine — five entries.

**`sqor >= 0` implies `sidx >= 0`, in 1,829 of 1,829 parts, with zero counter-examples.** The converse
fails: **101 parts** carry `sidx >= 0` with `sqor == -1`, and they are concentrated in **6 files**
(`Super-Heavy Lander.craft` 52, `Ravenspear Mk1.craft` 22, `Ravenspear Mk3.craft` 17, `Aeris 3A.craft` 7,
`Albatross 3.craft` 2, `Hopper.craft` 1). In `Ships/SPH/Aeris 3A.craft` the cockpit and four wing parts
carry `sidx` values `0, 5, 7, 8, 9` while `sqor == -1` on all of them — values with no live stage entry to
index. **This is the trap in this field family**: reading `sidx` alone suggests it is not an index at all,
and the pattern only resolves once `sqor` is used as the gate. An earlier pass at this subsection took
`sidx >= 0` as the "has a stage entry" marker and had to be corrected; the marker is `sqor`.

**What determines the *order* of `sidx` within a stage is not established.** It is not file order (in
`Kerbal X` stage 7 the first-listed acting part has `sidx = 4`), and it is not `sepI` order — the
hypothesis "`sidx` indexes the separation groups acting in this stage" is **refuted**: `sidx` is a
function of `sepI` within the stage in only **489 of 622** groups. Since `sidx` is a display ordering,
a writer is free to choose one (§12.6.2.9).

##### 12.6.2.8 `sepI` — which piece of the craft the part leaves with **[C structure / P value]**

`sepI` is the field that pays for the whole exercise, and it splits cleanly into a structural claim that
holds and a value claim that does not.

**Structure — one value per separation group, and this is exact. [C]** Walk the tree from the root:

```
sepI(root)             = istg(root)
sepI(decoupler|clamp)  = istg(that part)              -- resets: a new piece starts here
sepI(docking node)     = sepI(parent) + 1             -- also a new piece, but not a staged one
sepI(anything else)    = sepI(parent)                 -- inherited unchanged
```

On the stock subset this reproduces `sepI` on **2,578 of 2,578** parts — every part of every file, no
exceptions — and the per-edge form holds on **2,386 of 2,386** edges. Corpus-wide the per-edge form holds
on **8,475 of 8,574**. Supporting measurements:

- `sepI` is **constant within every separation group**, in **221 of 221** groups on the stock subset (960
  of 981 corpus-wide).
- `sepI(docking node) − sepI(parent) == +1` in **79 of 81** cases corpus-wide, **29 of 29** on the stock
  subset. The docking increment is not decoration: `Ships/SPH/Aeris 4A.craft` has no decoupler at all, yet
  splits `0` / `1` exactly at `dockingPortLateral_4294811182`, and `Ships/SPH/Crater Crawler.craft`'s four
  docked sub-assemblies come out `0, 0, 1, 0` — the `1` being the one docked *behind another* docking
  port.
- The anchor set for `sepI` is **narrower than `dstg`'s**: `ModuleProceduralFairing` counts as a segment
  boundary for `dstg` but **not** as a separation anchor here. Falsification, run: adding fairings to the
  anchor set drops the stock-subset fit from **2,578/2,578 to 2,537/2,578**.
  `Ships/VAB/ComSat Lx.craft` shows it directly — `fairingSize1_4291772426` has `istg = 2` and
  `dstg = 3`, but its `sepI` is `1`, inherited from the decoupler above it. **A fairing shrouds a
  sub-assembly; it does not separate one.**
- `ModuleServiceModule`, the other `dstg` boundary module, is **undetermined for `sepI`** and is left out
  of the anchor set above. It occurs on only 6 parts, none of them in the stock 59-file subset (so the
  stock fit is 2,578/2,578 either way), and on the full corpus the two scores disagree in sign: including
  it raises the part fit (9,029 → 9,077 of 9,474) and lowers the edge fit (8,475/8,574 → 8,471/8,568).
  With a denominator of 6 that is not evidence for either reading. **[H]**
- Launch clamps anchor on **themselves only** (they have no sub-assembly below them). In `Kerbal X` the
  clamps carry `sepI = 7`, their own `istg`, while the tank they hang off carries `sepI = 3`.

**Value — `sepI` is a cached copy of the anchor's `istg`, and it goes stale. [P]** The reset value
`sepI(anchor) == istg(anchor)` holds on **644 of 688** anchor parts. The residual is not scattered: per
file, the offset `sepI(anchor) − istg(anchor)` is a **single constant in 111 of the 120 files** that have
any anchor at all, and that constant is `0` in **106** of them, `−1` in 3 and `+1` in 2. Only **9** files
mix offsets.

A whole-file constant offset is the signature of a cached value that was correct when written and was not
recomputed after the stage numbering shifted. **The corpus contains a controlled near-duplicate that
demonstrates exactly this**, which is much stronger evidence than the aggregate:
`saves/LunaMultiplayer/Ships/VAB/Orbit+.craft` and
`saves/LunaMultiplayer/Subassemblies/1000kg 6000dV.craft` share **the same parts with the same
`persistentId` values** — the subassembly was cut from the craft. For `Decoupler.1_4294533238`:

| File | `istg` | `sepI` | offset |
|---|---|---|---|
| `Orbit+.craft` | 1 | 2 | `+1` |
| `1000kg 6000dV.craft` | 1 | 0 | `−1` |

Same part, same tree beneath it, `sepI` off by `+1` in one file and `−1` in the other — and in the
subassembly the offset is explained by §12.6.2.5's finding that a subassembly keeps its parent craft's
stage numbers. **`sepI` is not recomputed on save.** The same explanation covers §12.6.2.6's four
`parachuteLarge` residuals and §12.6.2.7's six `sidx`-without-`sqor` files: all five of the derived fields
are written once and can be left behind by a later edit. This is the same class of finding as §10.3 —
authored data contains mistakes, and the format is defined by what must load.

##### 12.6.2.9 What this means for a writer

| Field | Writer rule |
|---|---|
| `istg` | **Authoritative — store it.** `-1` for unstaged parts, otherwise a contiguous `0..max`. Stage `max` activates first, stage `0` last. |
| `attm` | **Authoritative — store it.** `1` if the part's parent attachment is a surface attachment, `0` if it is a node attachment. Needed to round-trip parts with both (§12.6.2.4). |
| `dstg` | **Derive on write** from the tree and the decoupler module set; do not store. |
| `sepI` | **Derive on write** by §12.6.2.8's walk; do not store. |
| `sqor` | **Derive on write**: `istg` if the part carries a stage-action module and `istg >= 0`, else `-1`. |
| `sidx` | **Derive on write**: number the symmetry groups acting in each stage `0..k`. Any consistent order is acceptable — the corpus does not fix one, and the value is a display ordering. |

**Root for every derivation above is the `link` root (draft 8, §12.6.2.3), not the first `PART`.** The first-`PART` rule fails in 7 of 220 files. When a writer or reader needs a root, it should take the unique parentless part of the `link` tree.

On read, prefer recomputing `dstg` / `sepI` / `sqor` / `sidx` over trusting the stored values, and treat a
mismatch as a diagnostic about the source file rather than an error: **on the wider corpus the stored
values are wrong on 3–8% of parts** and the recomputed ones are self-consistent. Where a save `PART`
omits `sepI` entirely (§12.6.2.2), recompute it; there is no need for a literal default.

An engine whose own staging model is a single integer per part — which is what
`Periapsis/sim/Resources/Staging.cs` implements — maps onto `istg` directly and can treat the other five as
projections. Nothing here requires the sim model to grow. What *does* need to grow is the editor's part
tree: `dstg`, `sepI`, `sqor`, and `sidx` are all functions of the tree plus module inventory, so a staging
UI cannot be built from a flat part list.

##### 12.6.2.10 What this still does not establish

*Draft 8 amendments to items 1 and 3 below.* **Item 1:** the derivations are now well defined, because the `link` tree has a unique parentless part in 220 of 220 files. What remains open is only which part the game treats as root. Prospector Rover's stored values are **[P]** evidence that writers root at the link root. Settling the behaviour is `Q-01-craft-root`, and the discriminating variants R1–R3 are prepared for it. **Item 3:** `stagingEnabled` is `True` on most non-earning modules but `False` on all 473 `ModuleRCSFX` blocks and on some decouplers that do earn a stage entry (§12.6.2.7 correction). It is therefore not the gate for `sqor` in any simple form. Still open; the variants E1–E3 are prepared for it, and in-game results are pending.



1. **Which part is the root.** `.craft` records no equivalent of `.sfs`'s `VESSEL/root`. "First `PART` in
   the file" satisfies the `dstg` root condition in 209 of 220 files but is a proxy, not a stated rule,
   and `dstg`/`sepI` both depend on it. Settling it needs behavioural observation (queued as
   `Q-01-craft-root`) or a construct in the file nobody has spotted.
2. **The ordering of `sidx` within a stage.** Refuted candidates: file order, `sepI` order. Free choice
   for a writer; matters only for byte-comparison against the reference install.
3. **What `stagingEnabled` in a `MODULE` block does.** It is `True` on modules that demonstrably do not
   earn a stage entry (§12.6.2.7), so it is not the gate for `sqor`. Needs observation.
4. **Whether the docking `+1` in `sepI` is meaningful or an artefact** of one counter serving both a stage
   index and a piece counter. The rule is exhaustively fitted; the *semantics* of mixing an `istg` with a
   `parent + 1` in one field is not explained by the data.
5. **Whether a reader is required to honour these fields at all**, or whether the original recomputes them
   on load and the stored values are advisory. §12.6.2.8's staleness makes "recomputed on load" plausible,
   and if it is true a writer may emit anything self-consistent. Distinguishing them requires loading a
   deliberately-inconsistent craft in the reference install — queued as `Q-01-staging-cache`.
6. **`resPri`** (resource priority), which sits inside the run but was not investigated. It is `0` on the
   overwhelming majority of parts and is a resource-flow field, not a staging one.

#### 12.6.3 Symmetry geometry — what `sym` groups actually share in `pos` / `rot`

§12.6.1 established *that* `sym` records group membership and *that* `symMethod` is a per-part tool flag, not
group-membership proof. It said nothing about geometry. This subsection asks: given a real group, what is the
mathematical relationship between members' `pos` (§12.6, comma-separated `x,y,z`) and `rot` (`x,y,z,w`
quaternion, §12.3) values — and is `pos`/`rot` parent-relative or vessel-relative in the first place?

**Corpus: the same 59 stock `Ships/**/*.craft` files / 2,578 `PART` blocks §12.6.1 audited** — the right
starting point since these are exactly the keys §12.6.1 already validated on this subset. Every finding below
was checked corpus-wide on this set; nothing here needed the wider 220-file corpus. Reproduce every number
with `python3 analysis-tools/craftsymmetrygeometry.py <install-root> all`.

```
pos       = x,y,z          -- per-part position, comma-separated floats
rot       = x,y,z,w        -- per-part orientation quaternion, comma-separated floats
sym       = <partName>_<id> -- group-membership reference (§12.6.1)
symMethod = Mirror | Radial -- per-part tool-selection flag (§12.6.1)
```

##### 12.6.3.1 Real groups, built by union-find over `sym` **[C]**

§12.6.1 checked reciprocity on individual pairs. Closing `sym` under union-find recovers **829 real groups**
across the 59 files (576 `Mirror`, 253 `Radial`). Every group is **fully connected in the strict sense**: for
all 829 groups, every member's own `sym` list equals exactly (group − itself) — **0 of 829 groups** have a
member whose `sym` list disagrees with the transitive closure. `symMethod` is unanimous within a group in
**829 of 829** cases (no group mixes `Mirror` and `Radial` members). Group sizes by winning `symMethod`:

| `symMethod` | Sizes observed | Groups |
|---|---|---|
| `Mirror` | 2 only | 576 |
| `Radial` | 2, 3, 4, 6, 8 | 163, 16, 70, 2, 2 (253 total) |

This confirms §12.6.1's aggregate `{2,3,4,6,8}`-shaped size table holds when broken out by `symMethod`
specifically, and sharpens it: **`Mirror` groups are always exactly pairs**; every larger group is `Radial`.

**Refuted in the process: group members sharing an immediate parent.** It would be a reasonable assumption
that a symmetry group hangs off one shared attachment point. It doesn't, in the majority of cases: using the
same `link`/`srfN`-reciprocity parent oracle as §12.6.2.3, only **206 of 576 (35.8%) `Mirror`** groups and
**123 of 253 (48.6%) `Radial`** groups share one immediate parent. A typical counter-example:
`Aeris 3A.craft`'s `R8winglet_4294605330` / `R8winglet_4294815680` mirror pair sits on two *different*
`deltaWing` parts (`_4294605372` and `_4294815718`) — themselves a mirror pair one level up. Whatever frame
`pos`/`rot` are expressed in, it cannot be "relative to a shared symmetry anchor," because most groups have no
such anchor at all.

##### 12.6.3.2 The frame: one shared per-vessel frame, not parent-relative composition **[C]**

Two hypotheses were tested against every one of the 576 `Mirror` pairs (common parent or not — 12.6.3.1 rules
out restricting to the minority that share one):

1. **Naive: `pos` reflects through the shared coordinate origin** (other two axes equal, the mirrored axis's
   two values sum to zero). **Refuted**: on the best single axis this fits only **148 of 576 (25.7%)** —
   nowhere near the corpus-wide bar, and not even a majority.
2. **Corrected: `pos` reflects through a plane anchored at the first `PART` node's own coordinate on that
   axis** (the two mirrored values sum to `2 × root.pos[axis]`, not zero). Testing this **per file**, since
   the discriminating axis turns out to be a property of the craft, not a corpus-wide constant (below): **576
   of 576 (100%) fit at tolerance 0.001** (one part in a thousand of a metre) — every stock `Mirror` pair,
   with zero exceptions, once each craft's own root coordinate is used as the plane's anchor instead of zero.

The winning axis is per-craft, not fixed: of the 39 stock files with any `Mirror` pairs, **33 mirror across
local X** (32 `SPH`, 1 `VAB`) and **6 mirror across local Z** (all `VAB`) — no file needs Y, and no file's
pairs are explained by more than one axis. This tracks the file's own `type` key loosely (SPH craft are built
lying along one horizontal axis, VAB craft stand along a different one) but not exactly — the one `VAB`/X file
carries only a single `Mirror` pair, too small a sample to say whether `type` predicts the axis or the axis
is simply per-craft.

**This settles the parent-relative-vs-vessel-relative question, and refutes the parent-relative
hypothesis.** Composing `pos`/`rot` up the part tree from the first `PART` — the standard scene-graph
convention (`worldPos = parentPos + parentRot × localPos`, `worldRot = parentRot × localRot`) — and re-running
the *identical* per-file-axis, root-anchored-plane test on the composed values scores only **95 of 576
(16.5%)**, worse than even the refuted naive hypothesis on the raw values. **`pos`/`rot` are stored directly
in one frame shared by the whole vessel** (the frame in which the first `PART`'s own literal `pos`/`rot`
values already sit), not as a chain of parent-local offsets that must be composed to be compared. This holds
regardless of whether a group's members share a parent (12.6.3.1) — the shared vessel frame is exactly why
they don't need to.

##### 12.6.3.3 What a mirror does to `rot` **[C] for the residual's shape, [H] for its cause**

No single fixed formula on `rot`'s four components explains the whole corpus. Brute-forcing every sign
pattern alone (16 candidates) against all 576 pairs: best is **218 of 576 (37.8%)**. Brute-forcing every
component permutation combined with every sign pattern (384 candidates): best is **285 of 576 (49.5%)**.
Both are refuted by the same corpus-wide-fit bar `05` §4 sets — under half the corpus is not a rule with
exceptions.

Conditioning on the file's own winning position axis (12.6.3.2) and re-running the 384-candidate search
**separately per axis** does better:

| Axis | Pairs | Best formula (`x,y,z,w` → permuted, signed) | Exact fit |
|---|---|---|---|
| X | 456 | `(z, w, x, y)`, no sign changes | 267 of 456 (58.6%) |
| Z | 120 | `(z, w, x, y)`, signs `(+,−,+,−)` | 67 of 120 (55.8%) |

Applying each file's own axis-specific formula corpus-wide: **334 of 576 (58.0%) exact**, still short of the
corpus-wide bar on its own.

**The residual is not noise — it is a single discrete value.** For every one of the **242 pairs** that miss
the formula's exact prediction, the quaternion that separates the predicted `rot` from the actual `rot` (the
relative rotation `q2 × conj(predicted)`) has an angle of **exactly 180°, in 242 of 242 residual cases** — the
entire residual-angle histogram is one bucket. Combining the exact matches and the always-180°-off cases: 334
+ 242 = **576 of 576 pairs are explained up to a single, discrete 180° ambiguity in `rot`**, with **zero**
pairs falling anywhere else. This is a genuine structural finding at `[C]`: the *shape* of the residual (a
spike at exactly 180°, not a spread) is measured, not assumed.

**What causes the ambiguity is not settled by this data, and is held at `[H]`.** The natural candidate is that
some parts have a mesh with 180°-rotational symmetry about their own mounting axis (a cylindrical fuel tank,
gear bay, RCS block, or engine bell looks identical after an extra half-turn), so two literal quaternions are
equally valid placements and whichever one the tool happened to keep is arbitrary. This is plausible but
**not verified here** — doing so needs the part's mesh geometry (`.mu`, out of scope for this document; see
`02`) the way item 31/35's drag-cube cross-reference used mesh data to verify a `.cfg`-only claim. A quick,
inconclusive check was run against `mir` (§12.6.1, itself only `[H]`): of the 7 corpus-wide `mir = 1,1,-1`
parts, 3 fall inside a `Mirror` pair tested here, and the pattern is not consistent — 2 of the 3 pairs fit the
axis formula exactly (0° residual) despite `mir` *differing* between the two members, while the 1 pair with a
180° residual has *matching* `mir` on both sides. Three data points cannot decide this either way; it is
recorded so the next pass does not repeat the check expecting a different denominator.

##### 12.6.3.4 Radial groups: axis, centre, and the `k·360/N` rotation **[C]**

For every `Radial`-majority group, the candidate rotation axis is chosen from the three local basis axes by
which one keeps each member's coordinate along that axis most nearly constant relative to the group's
in-plane radius (a radial fan is planar, perpendicular to its axis) — centred on the group's own centroid.
This is decisive: **mean in-plane radius spread across all 253 groups is 0.015%** of the mean radius (worst
group 1.19%), i.e. these are near-exact circles, not an approximate pattern.

**Axis is per-group, weighted toward Y**: `Y` wins in 217 of 253 groups (85.8%), `Z` in 27, `X` in 9. Like
the `Mirror` axis, this correlates loosely with the file's `type` (`VAB` is 190 of 196 `Y`; `SPH` splits
across all three) without being fully predicted by it.

**Angular position confirms `k·360/N` at a level far tighter than a pass/fail tolerance would suggest.**
Sorting each group's members by angle around the chosen axis and measuring the gap between angular neighbours
against the expected `360°/N`: **253 of 253 groups fit within ±15°**, but the actual spread is far smaller —
**median deviation from the exact value is 0.000000°** (floating-point noise) and the **90th percentile is
0.00012°**; even the single worst group in the whole corpus deviates by only **0.68°**. This is an exact
result, not a loose one. It also confirms, for `Radial` specifically, the legal size set `{2, 3, 4, 6, 8}`
already given in the table at 12.6.3.1.

**`rot` matches the same axis and the same `k·360/N` angle between angularly-adjacent members, with the
identical N-dependent split seen for `Mirror`.** Measuring the relative rotation between each pair of
angular neighbours (682 edges total across 253 groups): groups of size **N ≥ 3 fit 356 of 356 (100%)** —
`N=3` 48/48, `N=4` 280/280, `N=6` 12/12, `N=8` 16/16, no exceptions anywhere. Groups of size **N = 2 fit only
234 of 326 (71.8%)**. This is the same phenomenon as 12.6.3.3: a 2-member `Radial` group is geometrically a
180° pair, indistinguishable in shape from a `Mirror` pair, and the residual is consistent with the same
axisymmetric-mesh ambiguity (not independently re-verified here at the per-part level — see 12.6.3.3's
caveat).

##### 12.6.3.5 What this means for a writer

- **`pos`/`rot` are literal, vessel-frame values — never compose them through the part tree.** A writer
  placing a new part, symmetric copy, or subassembly must express `pos`/`rot` directly in the same frame the
  rest of the vessel's parts already use (12.6.3.2); composing from a parent transform produces the wrong
  answer even for parts that share a parent, because the frame is not parent-local to begin with.
- **To generate a `Mirror` copy of a placed part**: determine the craft's own mirror axis (not a fixed global
  choice — measure it from any existing `Mirror` group in the file, or default to `X` for a new `SPH`-type
  craft and `Z` for `VAB`, per 12.6.3.2's correlation), reflect `pos` through the plane at the *root part's*
  coordinate on that axis (not through zero), and apply this subsection's per-axis `rot` formula (12.6.3.3).
  For a visually axisymmetric part, either of the two quaternions 180° apart is a legitimate placement; for
  an asymmetric part (a wing, an antenna, anything with a visible "front"), the formula's exact prediction is
  the one a stock-compatible writer should reproduce.
- **To generate a `Radial` fan of N copies**: rotate `pos` around the chosen axis through the group's own
  centroid by `k·360/N` for `k = 1..N−1`, and apply the identical rotation to `rot` via quaternion composition
  about the same axis. This is exact for `N ≥ 3`; for `N = 2` the same 180°-ambiguity note applies.
- **`sym`, not geometry, is still what the reader must preserve** (§12.6.1) — none of the above changes that a
  round-trip must keep the fully-connected `sym` reference set intact; this subsection only supplies the
  geometry a writer needs to *compute* new poses, not a substitute for storing group membership.

#### 12.6.4 Per-part launch settings — deploy state, thrust limit, resource fills **[C]**

Measured by `docs/analysis-tools/craftmodulescensus.py` over 59 stock `.craft` files (2,578 PART blocks).
Keys a writer must emit and a reader must recognise for per-part launch state.

**Deploy state — `deployState` key [C]**

| MODULE name | Parts found | `deployState` values |
|---|---|---|
| `ModuleDeployableSolarPanel` | 102 of 2,578 | `EXTENDED` (82), `RETRACTED` (20) |
| `ModuleDeployableAntenna` | 31 of 2,578 | `RETRACTED` (26), `EXTENDED` (5) |
| `ModuleDeployableRadiator` | 0 of 2,578 | not present in stock craft |

The key is `deployState`; values are the uppercase strings `EXTENDED` and `RETRACTED`. Other MODULE keys
(`currentRotation`, `storedAnimationTime`, `storedAnimationSpeed`, `wasActiveBeforePartWasAdjusted`) are
runtime state or boilerplate — not written by a craft editor.

**Engine thrust limit — `thrustPercentage` key [C]**

| MODULE name | Parts found | `thrustPercentage` distribution |
|---|---|---|
| `ModuleEngines` | 98 of 2,578 | `100` (69), `50` (10), `60` (9), `37.5` (4), others (6) |
| `ModuleEnginesFX` | 152 of 2,578 | `100` (141), `0` (4), `66.5` (2), `42` (2), `74` (2), others (1) |

The key is `thrustPercentage`; values are numeric strings representing 0–100. Default (unset) is `100`.

**Instance resource fills [C]**

957 of 2,578 PART blocks carry instance `RESOURCE` nodes. 187 of 957 have `amount < maxAmount`.
Keys per `RESOURCE` node:

| Key | Unique values | Notes |
|---|---|---|
| `name` | 12 | Resource identifier (e.g. `LiquidFuel`, `ElectricCharge`) |
| `amount` | 87 | Current fill level (numeric) |
| `maxAmount` | 88 | Tank capacity (numeric) |
| `flowMode` | 1 | Always `Both` — not a per-instance setting |
| `flowState` | 2 | `True` (900), `False` (57) — whether flow is enabled |
| `hideFlow` | 2 | `False` (889), `True` (68) |
| `isTweakable` | 2 | `True` (760), `False` (197) |
| `isVisible` | 2 | `True` (811), `False` (146) |

A writer must emit `amount` and `maxAmount` per instance `RESOURCE` node. `flowState` is the only other
key with meaningful per-instance variation.

#### 12.6.5 Fuel lines — `PARTDATA` `tgt` **[C source and target; H flow direction]**

A fuel line is a part named `fuelLine` (the PART's own `partName` key reads `CompoundPart`; its modules are
`CModuleLinkedMesh` and `CModuleFuelLine`). Where it points is not in its `link`/`attN`/`srfN` values but in a
`PARTDATA` child node: `PARTDATA { tgt = <number> }`. Measured by a throwaway census through `KspCorpus` over every
`Ships/VAB` and `Ships/SPH` craft (59 files):

| Fact | Measured | Label |
|---|---|---|
| Fuel-line parts | 30 in 13 of 59 files | `[C]` |
| Each has a `PARTDATA` with a numeric `tgt` | 30 of 30 | `[C]` |
| `tgt` equals the `_<id>` suffix of exactly one other part's `part` value (tested before `persistentId`, so not a `persistentId` match) | 30 of 30 | `[C]` |
| The line is the `link` child of the part it is mounted on, and that part is its `srfN` parent | 30 of 30 | `[C]` |

So the two ends are: **source** = the line's parent part, **target** = the part whose id suffix is `tgt`. The
bytes carry the pair but not which way fuel runs. Source to target (the target's engines may burn the source's
tanks) is how the part is meant to be used, and is **`[H]`** until observed in play (docs/11).

`PARTDATA` with a `tgt` also appears on struts (`strutConnector`, module `CModuleStrut`), which move no fuel. A reader
keeps a fuel line's target as the line's fuel target (a `CModuleFuelLine` module, or the part name when no definition is
at hand) and a strut's as the strut's link target (plan 336: a `CModuleStrut` module, or the part name `strutConnector`);
only the first moves fuel. A writer emits `PARTDATA { tgt = <the target's written numeric id> }` for either, followed by
`pos`, `rot`, `dir` (section 12.6.5.1), when the target is on the craft; a line with no target, or one whose target is
no longer present, is written without `tgt` and is inert.

Strut census (plan 336, `FuelLinesStruts336Tests`, the same 59 stock craft): **107 struts in 19 files `[C]`**, 105 with a
`tgt` that is the id suffix of one part, **2 with `tgt = 0`** (the Ravenspear Mk4's two struts: never linked, `pos`, `rot`
and `dir` all zero, no part has id 0) `[C]`. Fuel lines and struts together are the 137 linked parts of section 12.6.5.1
(30 + 107).

A strut or fuel line is lost when its two ends end up on different pieces of a vessel (a decoupler fires between them) or
its target is destroyed `[H]`, as the original game removes a strut that crosses a staging cut; the sim has no joint
model (a craft is one rigid body), so a strut has no other effect than being drawn and carried.

##### 12.6.5.1 Where a compound part reaches — `PARTDATA` `pos`, `rot`, `dir` **[C keys; P frame; H render rule]** (plan 237)

The same `PARTDATA` node of a fuel line or strut carries three more keys, written in the order `tgt`, `pos`, `rot`,
`dir` (a strut has no `tgt` worth reading, §12.6.5). Measured by `LinkedMesh237Tests` over the same 59 stock craft:

| Fact | Measured | Label |
|---|---|---|
| Parts whose definition has `CModuleLinkedMesh` (`fuelLine`, `strutConnector`) | 137 | `[C]` |
| Each has `pos` (3 floats), `rot` (4 floats, xyzw) and `dir` (3 floats) | 137 of 137 | `[C]` |
| `dir` equals `pos` normalised (to 0.01), or `pos` is under 1 mm and `dir` is 0 or noise (zero-length struts) | 137 of 137 (5 zero-length) | `[C]` |
| `PARTDATA pos` on a part with no `CModuleLinkedMesh` | 0 | `[C]` |
| `rot` keeps the part's +Y axis fixed (a rotation about Y only) | 82 of 137 | `[C]` (the other 55 also turn the anchor out of that plane) |
| `rot` turns +X to point against `dir` (the anchor's cap faces back toward the mount) where that test is decidable (47 pass the 0.9 dot threshold, none the opposite) | 47 of 47 decidable | `[P]` |

`pos` and `dir` agree, so the line is a segment from the part's own origin along `dir` for `|pos|` metres: `pos` is
the far end, **`[P]`** in the part's own local frame (the frame its model is built in; same frame as the part's
`pos`/`rot` pose, raw, no handedness change). That frame is `[P]` until a live capture shows the line lying between
its two parts. A reader keeps the three values raw and the writer emits them back unchanged; a line placed in the
editor and not linked yet has no `PARTDATA pos` and keeps the model's rest pose.

Model rest pose (`fuelLine`, measured from the model's object tree, units as stored, all transforms scaled 0.1):
`obj_line` (origin at the main anchor's cap, long axis its local -Z, far end about 10 units, i.e. 1.0 m) runs from the
cap at (-0.089, 0, 0) to the target cap near (-1.03, 0.44, 0); `obj_targetAnchor` sits at (-1.113, 0.444, 0) with
identity rotation and `obj_targetCap` 0.087 m along its +X. The strut model has the same layout with `obj_strut`
(long axis the pivot's local X, mapped onto the line's Z).

**Render rule `[H]`** (chosen to make the line meet both caps; not observed in the original): the main anchor moves so
its cap is on the part origin; `obj_targetAnchor` goes to `pos` with rotation `rot`; `obj_line` is turned to run
from the origin to `pos` and stretched along its long axis (read once from its mesh bounds) until its far end is on `pos`.
A line under 1 mm long collapses to nothing.

**Correction (plan 336): `pos` is in metres in the part's own frame, not in the model's units `[C]`.** Plans 237 and 265 laid `pos` in
the part model's local units, under a root scaled by `RescaleFactor` (1.25 when the part has no `rescaleFactor` key), so every line was
drawn 1.25 times as long as its link and ran 25 % into the part it reaches (hidden inside the tank, but a 0.34 m overshoot on a 1.4 m
duct, visible on the editor's see-through ghost). The check that kept it wrong measured the drawn line against `|pos| x ModelScale`, i.e.
against itself. Measured against the target part's drawn surface, in metres, the stock links end on it: the Kerbal X's six fuel
lines within 0.021 m and the Rover + Skycrane's ten links within 0.010 m (a probe from 0.3 m outside the end, along each axis and along
the line, meets the target 0.30 m away); lines placed in the editor end on the clicked point to 0 m. The head converts `pos` into the model's
local units (the inverse of the root's rotation and scale) before laying the line, and the `linked` scenario's hand value is `|pos|`.
(The Ariane 5's three links are 5 to 10 m long and run parallel to the core: the same measure does not pick out a surface point for
them `[open]`.)

##### 12.6.5.2 Authoring a line in the editor — two clicks **[H]** (plan 336)

A line is placed in two clicks, as in the original. The first click is the ordinary surface mount on a part (the line's
`node_attach` on the surface, its `+X` axis into the surface), so the saved part pose is the start point. The second
click on another part's surface sets the end. The saved link is then the end seen from the part: `pos` = the end point in the part's
own frame, `dir` = `pos` normalised, `rot` = the rotation turning the end anchor's `+X` onto the surface's outward normal
at the end (the stock anchors face back toward the mount, section 12.6.5.1), `tgt` = the part the end lies on. The line may
run through the part it starts on but not through a third part, must be at most the part's `maxLength` (10 m for both
stock parts) and at least 5 cm. Symmetry copies of the start get the end carried by the same rigid motion, on whichever part is
there; a copy that cannot stand is dropped. The frame and the facing of `rot` are `[P]` (no craft authored in the original
was available to compare against); the rest is our design.

#### 12.6.6 Payload fairing shell — `ModuleProceduralFairing` **[C fields; P meaning]**

The craft's module holds the shell, as read from the stock Ariane 5, ComSat Lx and Z-MAP craft: `nArcs` (panel count, 2 in all three), `ejectionForce` (245 on the Ariane), `useClamshell`, `stagingEnabled`,
and one `XSECTION` node per cross-section with `h` (height above the part origin along its +Y, metres) and `r` (radius), plus `ATTACHEDFLAG` children that name flag parts on a panel. The file's `modMass`
(0.575 t on the Ariane) is the panels' mass: the shell's side area (47.2 m2 from the profile) times the part config's `UnitAreaMass` (0.012 t/m2) gives 0.567 t, within 1.4 % **[P]**.
The part model carries only the base ring and a catalogue picture (the node `icon`); the shell is drawn from the `XSECTION` list (plan 378). Panel ejection speed, the tumble and the texture half are
Periapsis's own choices **[H]**.

### 12.7 Round-trip acceptance tests

| ID | Test | Pass criterion |
|---|---|---|
| W1 | Parse any stock `.sfs` / `.craft` with §2–§4 rules | already required by §10 |
| W2 | Write tree with §12.2 style; re-parse | tree equality (ordered multiset of pairs/nodes) |
| W3 | Write synthetic `ORBIT` with known elements; re-parse | eight fields, units per §12.5; numeric tolerance per §12.3 |
| W4 | Empty values survive | `landedAt = ` present after round-trip |
| W5 | Duplicate keys survive | N `link` / `attN` / `key` lines remain N in order |
| W6 | Depth | writer accepts depth ≥ 9 without truncation |
| W7 | Malformed stock tolerance is **reader-only** | writer must emit balanced braces; do not emit surplus `}` |
| W8 | Symmetry keys survive (§12.6.1) | every `sym` line on every part in a group present after round-trip, not just final poses |
| W9 | Stage assignment survives (§12.6.2) | `istg` and `attm` identical per part after round-trip; the derived four (`dstg`, `sepI`, `sqor`, `sidx`) recomputed and self-consistent, not necessarily byte-equal to the source |
| W10 | Derived staging fields are recomputable (§12.6.2) | for any stock craft, the writer's computed `dstg` / `sepI` reproduce the stored values on the whole stock `Ships/**` subset (2,574 of 2,578 and 2,578 of 2,578 respectively — the four `dstg` residuals are the known `parachuteLarge` construct and are expected to differ) |
| W11 | Subassembly stage numbering preserved (§12.6.2.5) | a craft whose `istg` values do not start at 0 round-trips unrenumbered |
| W12 | A subassembly file is written as the install's are (plan 751) | the branch under a part is written root first with `pos`/`rot` as in the source craft (not re-centred), `istg` as it was (not renumbered), `vesselType = Debris`, `type` the building it was saved in (the install's own say `None`, read as the assembly building's), a description on one header line (a line break is the original's `¨`), and only the saved side of a symmetry set (no `sym` to a part that is not in the file); the install's 4 files load and rewrite with the same parts, places and highest stage (3 of 3 that load; the fourth names a mod part this install lacks and is refused with the notice) |

**Optional interoperability test (behavioural, not pure format):** reference install loads a minimal
Periapsis-written quicksave — procedure belongs in an observation record (§6 of the project plan).

### 12.8 Open questions (write path)

1. **Minimal career `persistent.sfs` surface** — which `SCENARIO` blocks are mandatory for the reference
   install to show a usable space centre. Needs observation or incremental testing.
2. **`version` / `versionFull` policy** — whether to claim a stock version string or a Periapsis marker.
   Product decision; affects reference-install load experiments.
3. **Part `uid` / `pid` generation** — uniqueness rules not fixed by corpus alone.
4. **Module subtree completeness** — how many `MODULE` keys a part needs before the reference install
   accepts a vessel (vs Periapsis-only loads).
5. ~~Whitespace after `=` on empty values~~ — **closed for writers:** always emit one space after `=`
   (§12.2). Whether any consumer treats that space as significant remains unobservable from the corpus
   alone and does not change the emission rule.
6. **Which part `.craft` treats as the vessel root** (§12.6.2.10 item 1). `.sfs` records `VESSEL/root`;
   `.craft` records nothing equivalent, and both `dstg` and `sepI` are defined relative to it. "First
   `PART` in the file" fits 209 of 220 files. Queued as `Q-01-craft-root`.
7. **Whether the derived staging caches are honoured or recomputed on load** (§12.6.2.10 item 5). If the
   reference install recomputes them, a writer may emit anything self-consistent and W10 can be relaxed.
   Queued as `Q-01-staging-cache`.
8. **What `stagingEnabled` in a `MODULE` block gates.** It is `True` on modules that demonstrably earn no
   stage entry (§12.6.2.7), so it is not the `sqor` predicate. Queued as `Q-01-staging-enabled`.

### 12.9 Implementation notes (non-normative)

Prefer a single `ConfigTreeWriter` used by save, craft, and debug dumps. Keep schemas (GAME/VESSEL/craft
header) in data-layer modules that only know string trees — no engine types. Validate with W1–W7 in CI
against the reference install path supplied by the user (never ship save bytes in the repo).
