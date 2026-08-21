# Configuration Container Format

**Status:** draft 5 — lexical and structural layers complete, vocabulary census complete, semantics partial;
**read path validated** across `.cfg` / `.craft` / `.sfs` / `.loadmeta`; **write path specified** in §12;
reader tolerances for authored mistakes expanded in §10.2–§10.3 after a clean-room implementer trial
(`clean-room-implement/GAPS.md` G1–G5). Consumer-level completeness of every `SCENARIO` subtree is not claimed.
**Draft 5** narrows §9 item 2 (`attachRules`) from "not inferable from the values alone" to a structural
correlation across all 544 five-value parts — three of the five positions correlate cleanly with attach-node
presence, two do not — recorded at `[P]`, since correlation with a structural fact is not behavioural
confirmation of what a position *gates*. **Draft 5 also adds §12.6.1**: `.craft`-only symmetry keys
(`symMethod`, `sym`, `mir`) are real, corpus-validated, and were previously undocumented — corrects an
assumption made elsewhere (a Periapsis plan sketch) that symmetry has no stored representation at all.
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
`attachRules`, `category`, `title`, `description`, and so on — 22 keys appear on essentially every part).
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

Reproduce the `attachRules` rows with `python3 format-docs/attachrulescorr.py <GameData-path>`.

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

### 12.9 Implementation notes (non-normative)

Prefer a single `ConfigTreeWriter` used by save, craft, and debug dumps. Keep schemas (GAME/VESSEL/craft
header) in data-layer modules that only know string trees — no engine types. Validate with W1–W7 in CI
against the reference install path supplied by the user (never ship save bytes in the repo).
