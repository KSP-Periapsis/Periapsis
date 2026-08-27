# 018-editor-staging-and-craft-io.md — Stage it, save it, fly what you saved

**Status: SKETCH.** Not a ready-to-implement plan. No task doc. Do not start this
while 014 is open. Assumes 015, 016, and 017.

## Goal

The craft you assembled in 017 can be staged (reorder, add/remove stage groups),
written to a `.craft` file, and reloaded into the editor or into FreePlay as the
session vessel. Round-trip is semantic, not byte-identical with stock files
(`01` §12 already says that).

## Why this is its own plan

`data/Craft` already parses `.craft`. There is no writer wired to an assembled
tree, and no editor staging UI. Headless staging is a different object (a live
vessel inventory). Closing M2 needs the write path and a way to hand the file
to flight. That is enough work to ruin 017 if it lives in the same plan.

## Likely contains

- Staging UI: list of stages, drag parts between them, matches what
  `sim/Resources/Staging` already understands at flight time.
- `.craft` writer per `01` §12 (W1–W7). Product writer is still open on the
  standing plan.
- Load: editor opens a file; FreePlay can spawn from the same file instead of
  the demo craft.
- Save location is user data, never the reference install.
- Return to FreePlay from the editor (launch or load). Moved from 017:
  there is no editor→flight path in 017, so the Factor-leak check lives
  here. After FreePlay's camera is active, `WorldScale.Factor` must be
  rewritten from `orbitMetres` (013 Locked decision 9) — nothing leaked
  from the editor's pin of Factor = 1.

## Depends on

- 017 (there is a craft to stage and save).
- 017b (draft group membership is what W8 / `01` §12.6.1 `sym` lines
  serialize; do not reinvent groups in the writer).
- 017c is not a writer dependency: offset is just another `AssemblyPose`.
- `01` §12 (write spec). Implementation of the writer may start in `data/`
  before the UI exists.

## Open questions (for the real plan)

- Does FreePlay grow a “load craft” picker, or does the editor have a Launch
  control that loads FreePlay with a path? Either way, verify Factor after
  that transition (see Likely contains).
- Partial saves (assembly only) vs full stock-shaped files.
- Action groups — almost certainly a later plan.

## Out of scope here

Career hangar, funds, unlocking parts, stock-byte identity, plugin parts.
