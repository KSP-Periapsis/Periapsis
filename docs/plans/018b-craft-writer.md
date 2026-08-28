# 018b-craft-writer.md — Turn a draft into bytes the game would recognize

**Status: SKETCH.** Not a ready-to-implement plan. No task doc. Depends on 018
(needs `EditorAssemblyDraftEntry.Stage` to have something to emit as `istg`).
Part of the family `018-editor-staging.md` split into — see that file's Family
table.

## Goal

Given a finished `EditorAssemblyDraft`, produce a `.craft` file byte stream that
round-trips through `data/Craft`'s existing parser (`CraftDocument`,
`CraftAssembly.Build`) and is structurally indistinguishable from a stock file:
same header key set, same per-`PART` key set including symmetry
(`sym`/`symMethod`/`mir`) and the six staging fields (`istg`/`dstg`/`sidx`/
`sqor`/`sepI`/`attm`), full stock-shaped file (confirmed product decision,
2026-08-27 — not the leaner Periapsis-only partial format the original sketch
left open).

## Why this is its own plan

No writer of any kind exists in `data/Craft` today — only parsing
(`CraftDocument`, `CraftPart`, `CraftMassEstimate`, `CraftCorpus`) and read-side
bookkeeping (`sim/Craft/CraftAssembly.cs`). `01` §12.6–§12.9 already fully
specifies the write rules (this is the best-specified format in the whole
project — W1–W11 acceptance tests are already written down), so this plan is
mostly implementation against an existing spec, not new reverse-engineering —
but it's real, testable, corpus-validated work on its own, independent of any UI.

## Likely contains

- A `CraftDocumentWriter` (or similarly named) in `data/Craft`, following `01`
  §12.9's recommendation of one shared `ConfigTreeWriter` the craft writer sits
  on top of — check whether such a generic tree writer already exists anywhere
  in `data/` before building a second one.
- A mapping from `EditorAssemblyDraftSnapshot`/`EditorAssemblyDraftEntry` (pose,
  parent/node links, mass, symmetry group, stage) to the full per-`PART` key
  set: `part`/`pos`/`rot`/`link`/`attN`/`srfN` (already had a reader), plus
  newly-written `symMethod`/`sym`/`mir` (`01` §12.6.1) and
  `istg`/`resPri`/`dstg`/`sidx`/`sqor`/`sepI`/`attm` (`01` §12.6.2.9's writer
  rule table — `istg` and `attm` stored, the other four derived on write).
- File-scope header emission (`ship`, `version`, `description`, `type`, `size`,
  `steamPublishedFileId`, `persistentId`, `rot`, `missionFlag`, `vesselType` —
  `01` §12.6). `version`/`versionFull` policy is `01` §12.8 open question 2 —
  resolve it here (a Periapsis marker string, not a claimed stock version, is
  the safe default; confirm before implementing).
- Round-trip acceptance tests per `01` §12.7 (W1–W11), run against synthetic
  drafts built in-test (not against the reference install's own files — this
  project never ships or reads-back install content in CI).

## Depends on

- 018 (stage data to emit `istg` from).
- 017b (symmetry group data to emit `sym`/`symMethod` from).
- 017c is not a dependency: offset is just another `AssemblyPose`, already
  covered by existing pose emission.
- `01` §12 (the write spec) — read §12.6–§12.9 in full before writing task
  blocks; do not re-derive anything it already states.

## Open questions (for the real plan)

- Part `uid`/`persistentId` generation (`01` §12.8 open question 3) — corpus
  alone doesn't fix a uniqueness rule. Simplest workable choice: a per-draft
  monotonic counter seeded from a random 32-bit base, matching the shape of
  observed `persistentId` values without claiming to reproduce the stock
  generator.
- Module subtree completeness (`01` §12.8 open question 4) — how many `MODULE`
  keys a written `PART` needs before this project's own reader
  (`CraftAssembly`/`CraftSpawn`) treats it as complete. Distinct from whether
  the *reference install* would accept it, which is out of scope (no
  interoperability requirement — Activity A never targets loading Periapsis
  output back into the original game).
- Whether `ConfigTreeWriter` (or equivalent) already exists in `data/` in some
  form by the time this plan starts — check before assuming greenfield.

## Out of scope here

Reading a `.craft` file back into an editable draft (that's 018d). Any UI —
this is a data-layer plan, consumed by 018c's Launch control. `.sfs`
(save-file) writing — `01` §12.4's schema differences mean a save writer is a
related but separate future plan, not implied by this one even though §12.9
recommends they eventually share `ConfigTreeWriter`.
