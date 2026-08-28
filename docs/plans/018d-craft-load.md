# 018d-craft-load.md — Open what you saved and keep building

**Status: SKETCH.** Not a ready-to-implement plan. No task doc. Depends on 018b
(shares field-mapping knowledge with the writer). Part of the family
`018-editor-staging.md` split into — see that file's Family table. Product
decision confirmed 2026-08-27: full round-trip is planned, delivered as this
separate, later step rather than bundled into 018b/018c.

## Goal

Open a previously-saved `.craft` file (Periapsis-written, from 018c, or a stock
file from the reference install) in the vessel editor and keep editing it:
attach more parts, restage, resymmetrize, save again. This is what makes the
craft round trip real rather than write-only.

## Why this is its own plan

`CraftAssembly.Build` (`sim/Craft/CraftAssembly.cs`) — the only existing reader
above raw `CraftDocument` parsing — produces a flat list of baked poses
(`CraftAssemblyPart`: instance id, part name, pose, mass) and nothing else. It
resolves `link` tokens only to flag unresolved references as warnings; it does
not retain which node a part is attached through, which parent it belongs to as
a *node relationship* (vs just a baked pose), or symmetry-group membership.
Reconstructing an `EditorAssemblyDraft` — which needs exactly that structure
(`ParentEntryId`, `ParentNodeKey`, `ChildNodeKey`, `SymmetryGroupId`, `Stage`) —
is a new importer, not a call to existing code.

## Likely contains

- A `CraftDocument`/`CraftPart` → `EditorAssemblyDraft` importer. Per-`PART`
  raw data needed is already reachable (via `CraftPart.GetValues`/`GetFirst` —
  no parser changes needed, just new call sites): `link`, `attN` (already has a
  typed accessor), `srfN` (not yet typed — read via `GetValues("srfN")`),
  `sym`/`symMethod` (`01` §12.6.1), `istg` (`01` §12.6.2.5).
- Attach-node resolution: for each `PART`, `attm` (`01` §12.6.2.4) picks which
  of a possibly-both `attN`/`srfN` pair is the actual parent link when a part
  carries both — the importer must implement this tiebreaker, not just prefer
  one field, or it will mis-root ~2% of parts the way a naive reader would
  (`01` §12.6.2.4's `miniFuselage` example).
- Root selection: no explicit root marker in `.craft` (`01` §12.6.2.10 item 1).
  "First `PART` in the file" is the corpus-wide proxy (209/220) and is the only
  option available — this plan should not try to improve on it, just apply it
  and accept the small residual as the format's known limitation.
- Symmetry group reconstruction from `sym`'s fully-connected reference set
  (`01` §12.6.1) into `EditorAssemblyDraft.FormGroup`-shaped groups.
- Stage reconstruction: `istg = -1` → `Stage = null`; non-negative → `Stage`.
  The other five staging fields (`dstg`/`sidx`/`sqor`/`sepI`, plus `resPri`
  which isn't part of the family) are derived-on-read per `01` §12.6.2.9 — do
  not attempt to import or preserve them; the editor recomputes what it needs
  from the tree, same as the spec recommends for any reader.
- Deciding what happens to a part the catalogue doesn't recognise (a modded or
  removed part in a loaded stock/user file) — likely a visible-but-unattachable
  placeholder, or an outright load failure with a clear message; needs a
  product decision during the real plan.

## Depends on

- 018b (the writer's field-mapping work is the mirror image of this plan's
  reader work — sequencing writer-then-importer lets the importer be tested
  against the writer's own known-good output first, before stock files).
- `01` §12.6.1, §12.6.2 in full.

## Open questions (for the real plan)

- Should this plan support opening arbitrary stock `Ships/**/*.craft` files
  from the reference install (read-only source, per this workshop's own
  read-only rule on the install), or only files this project itself wrote via
  018c? Opening stock files is strictly harder (handles the corpus's messier
  ~2–8% staging-field staleness noted throughout `01` §12.6.2) but is also the
  more valuable capability and was implicitly assumed by the original combined
  018 sketch's "Load" bullet.
- A file-picker UI for choosing what to open (reusing `PathPickerUI`'s
  browse-dialog approach) vs a fixed known location — likely the same
  `Application.persistentDataPath/Craft/` folder 018c writes into, listed
  rather than freely browsed, to avoid rebuilding install-path validation
  logic for a different purpose.
- Unrecognised/missing part handling (see Likely contains) — needs a decision,
  not just an implementation.

## Out of scope here

Editing a file in place while the reference install could also have it open
(no such concurrent-access concern exists — single-player, single-process).
Merging/diffing two drafts. Undo history across a load (loading replaces the
draft; existing undo, if any exists by this point, is out of scope to preserve
across that boundary unless a later plan asks for it).
