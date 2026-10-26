# 40. The patch dialect (third-party config patches)

**Provenance.** Written from (a) the patcher's public syntax page, https://github.com/sarbian/ModuleManager/wiki/Module-Manager-Syntax
(also the ordering page, https://github.com/sarbian/ModuleManager/wiki/Patch-Ordering, named by that page), read 2026-10-26, and (b) a census of every
patch line in the modded test copy (plan 659). The patcher's source and binary were not read. Labels: `[P]` taken from the public page, `[C]` observed in
the corpus with the census run (docs/04), `[H]` a hypothesis phase 5 must check. Corpus: five mod folders under `GameData` (B9PartSwitch,
CommunityResourcePack, FuelTanksPlus, Mk2Expansion, ModuleManager's DLL): 225 non-stock cfg files. Phase 4 of plan 623; the reader is
`data/Patch/Dialect` and applies nothing.

## 1. Container

A patch file is an ordinary config file (docs/01): top-level nodes whose names carry the dialect, bodies of pairs and nodes. The container parser needs
nothing special `[C]`: 225 of 225 non-stock files parse. A top-level node is a **statement** when its name starts with an operator or has a `:DIRECTIVE`
outside brackets (`PART:NEEDS[X]` is a gated plain node, none in the corpus); a plain `PART` is data. 386 plain top-level nodes in the corpus.

## 2. Statement header

`[op] TYPE[name]?(,index)?(:HAS[...])?  ( / next-step )*  (:NEEDS[...])? (:pass)?` , directives in any order, names case-insensitive `[C]` (`:Final`
occurs). Brackets nest; `:`, `/`, `,` inside brackets do not split. A `/` splits steps (a path across levels). A body node whose name starts with `#`
copies a node from another place `[P]`.

## 3. Operators on nodes and values `[P]`

| Op | Meaning | Corpus uses (node / value) |
|---|---|---|
| none | insert (append) | 679 / 2,362 |
| `@` | edit in place | 345 / 182 |
| `+` `$` | copy (appended) | 3 / 0 |
| `-` `!` | delete (an unindexed value delete removes all matches) | 99 (`!`) / 55 (`!`) |
| `%` | edit if present, else create | 82 / 293 |
| `&` | create only if absent | 0 / 0 |
| `|` | rename the containing node (`|_ = New`) | 0 |
| `#` | copy a node from another location | 31 |

## 4. Values

`@key = v` sets. `@key *= x`, `/=`, `+=`, `-=` do arithmetic on a number `[P]` (corpus: `*=` 35, `+=` 11). `^=` is a regex replace whose value is
`<sep>pattern<sep>replacement<sep>` `[P]` (0 in the corpus). `!=` is listed among the arithmetic operators and its meaning is unclear on the page; it
is read and not applied (0). Indexes: `key,N` picks the Nth duplicate (zero based, `-1` last, out of range clamps) `[P]`; `key,*` all (nodes only
`[P]`; one node use `[C]`); `key[N]` or `key[N,sep]` picks an element of a delimited list `[H]` (0 in corpus). A directive may follow a key
(`name:NEEDS[X] = Y`, 37 uses `[C]`). A reference `#$path$` inside a value reads another value: steps `/`, `..`, `NODE[name]`, `@TOPNODE[name]`
`[P]`; 101 uses in 3 files `[C]`, not applied before phase 5 decides.

## 5. Selectors

`NODE[name]` is shorthand for a name test `[P]`. The name takes `*` and `?` wildcards and `|` alternatives (`[a|b*]`) `[P]` (85 wildcard, 14
alternative `[C]`). `,N` and `,*` index among matches. `NODE[!x]` negation is not in the public page and not in the corpus: read, not applied.
`:HAS[...]` is a list of clauses joined by `,` or `&` (and) and `|` (or) `[H]` for precedence: `@NODE[name]` has a child node (25), `!NODE[name]` has
none (91), `#key[value]` has a value (5; `*` wildcards), `~key[value]` has not; a clause may carry its own `:HAS[...]` (2). `#key[>n]` and `#key[<n]` are
numeric compares (3, one file) and are deferred. A clause with no prefix is malformed (0 `[C]`). The page says `:HAS` cannot combine with an index.

## 6. `:NEEDS` and passes

`:NEEDS[A,B&!C|D]`: `&` and `,` and, `|` or, `!` not `[P]`; matched against a loaded assembly name, a `GameData` folder name (spaces removed), or a
`:FOR` name `[P]` (plan 623: a DLL counts by file name only, never loaded). 288 uses, 35 with a negation, 7 with `|`, 37 on a value key. Pass
directives `:FIRST`, `:BEFORE[m]`, `:FOR[m]`, `:AFTER[m]`, `:LAST[m]`, `:FINAL`, and no directive for the default pass (order from the ordering page;
`:LAST` has no corpus use `[C]`). Corpus top-level statements by pass: default 145, `:FOR` 23, `:AFTER` 14, `:FINAL` 77.

## 7. Reader (what exists)

`DialectParser.ParseFile` turns a parsed file into `DialectNode`s (operator, selector steps, `:HAS` tree, `:NEEDS` alternatives, pass and mods,
children in order) and `DialectValue`s (operator, name, assignment, index, array index, regex parts, references). Every statement lists its constructs
and its issues (construct, text, line). It never throws; text it cannot read is `Malformed`.

## 8. Classification

Supported (phase 5 applies them): all operators `@ + $ - ! % &` and plain insert on nodes and values, exact, wildcard and alternative names, `,N` and
`,*`, `:HAS` clauses of the four kinds with equality or wildcard and nested `:HAS`, `:NEEDS`, all passes, `* / + - ^=`, `key,N`, `key[N]`.
Unsupported (read, reported, patch skipped): `#$...$` references, numeric `:HAS` compares, a path across levels, `#` node copy, `|` rename, `!=`,
negated names, unknown directives, malformed text.

## 9. Corpus census (plan 659)

Run: the test `Corpus_every_patch_file_parses` with `PERIAPSIS_MOD_CORPUS` (or the real install) pointing at the modded copy.

- 225 non-stock cfg files, 0 failed to parse as containers; **28 patch files, 28 parsed, 0 malformed text** (B9PartSwitch 1, FuelTanksPlus 44,
  Mk2Expansion 214 top-level statements).
- 259 top-level statements, 1,208 node statements and 2,892 value statements in all. **216 of 259 top-level statements use only supported constructs;
  43 use at least one unsupported one.**

| Construct | Class | Uses | Files (of 28) |
|---|---|---|---|
| NodeAdd / NodeEdit / NodeCopyPlus / NodeDeleteBang / NodeEditOrCreate | supported | 679 / 345 / 3 / 99 / 82 | 19 / 27 / 2 / 8 / 3 |
| ValueAdd / ValueEdit / ValueDeleteBang / ValueEditOrCreate | supported | 2,362 / 182 / 55 / 293 | 20 / 16 / 2 / 8 |
| NameExact / NameWildcard / NameAlternatives | supported | 423 / 85 / 14 | 22 / 16 / 8 |
| NodeIndex / NodeIndexAll | supported | 18 / 1 | 2 / 1 |
| HasNode / HasNoNode / HasValue / HasValueWildcard / HasNested | supported | 25 / 91 / 5 / 1 / 2 | 7 / 6 / 1 / 1 / 1 |
| Needs / NeedsNegated / NeedsOr / NeedsOnValue | supported | 288 / 35 / 7 / 37 | 25 / 7 / 2 / 2 |
| PassDefault / PassFor / PassAfter / PassFinal | supported | 145 / 23 / 14 / 77 | 22 / 3 / 5 / 3 |
| ArithMultiply / ArithAdd | supported | 35 / 11 | 4 / 3 |
| VariableReference | unsupported | 101 | 3 |
| NodePath, HashNode (the same 31 statements) | unsupported | 31 each | 1 |
| HasCompare | unsupported | 3 | 1 |

Not in the corpus (unit-tested only): `+`/`$` and `-` on values, `&`, `|`, `^=`, `/=`, `-=`, `!=`, `:FIRST`, `:BEFORE`, `:LAST`, `key,N`, `key[N]`, `HasNoValue`,
`HasOr`, negated names.

Statements using unsupported constructs by cause: the 31 `#@TWEAKSCALEBEHAVIOR[..]/MODULE[..] { }` nodes sit inside patches gated on a mod the
copy lacks (`:NEEDS[TweakScale]`); the references and compares are in the modular-fuel-tanks compatibility file and the fuel-switch patches.
Whether their gates are open on a given install decides if skipping them matters; phase 5 measures that.
