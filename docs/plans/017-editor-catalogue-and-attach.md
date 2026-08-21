# 017-editor-catalogue-and-attach.md — Pick a part, snap it on

**Status: SKETCH.** Not a ready-to-implement plan. No task doc. Do not start this
while 014 is open. Assumes 015 (you can already see a multi-part craft).

## Goal

A dedicated editor scene (not FreePlay) where you browse the part catalogue,
click a part onto another part, and it snaps to an attach node. Symmetry
(mirror / radial) is in this plan if the real write-up still wants it there;
otherwise it splits again. Function, not a reproduction of the original editor.

## Why this is its own plan

M2 in `docs/00-project-plan.md` is “assemble a multi-part craft, save and reload
it, read/write `.craft`.” That is three jobs. This one is the interactive
assemble loop: catalogue + placement + snap. Save/reload is 018. Rendering the
result is 015.

## Likely contains

- Editor scene and a mode that is **not** on rails (camera origin = craft root,
  `docs/10` §1.1). Reuse 013's Factor policy so a 2 m tank is not a speck on the
  hangar floor.
- Catalogue UI grouped by the stock `category` literals already inventoried
  (`10` §1.6). Demo catalogue works without an install.
- Placement: pick a part, hover a legal node, click to attach. The node data
  itself is fully decoded — position, direction, and a size-class integer,
  `docs/01` §7.1 — so "is this node here, and roughly what size" is not a gap.
  What *is* still open: **`attachRules`** (the 5-element boolean vector gating
  which attachment kinds a part allows) is narrowed but not closed — `docs/01`
  §9 item 2 (draft 5) has a corpus-wide correlation table: position 0 tracks
  "has a stack node" (99.4% agreement), position 1 tracks "has a surface-attach
  node" (96.7%), position 2 also tracks stack-node presence but less cleanly
  and disagrees with position 0 on 35 of 544 parts; positions 3 and 4 have no
  correlation with anything checked. That's usable as the "temporary explicit
  rule" this bullet already asks for — cite it rather than re-deriving or
  guessing. The **size-class compatibility rule** (can a size-1 node legally
  attach to a size-2 node?) is a separate, still-fully-open item, `docs/01` §9
  item 1 — no data-side lead exists for that one yet, only the observation
  queued as `Q-01-01`. `attachRules`' own remaining two positions are queued
  as `Q-01-02`. Neither has been run; `docs/11-behavioural-observation.md` is
  the method if this plan wants to run them instead of shipping a temporary
  rule.
- Symmetry: at least mirror-2 and radial-4, applied as extra instances of the
  same attach, not as a second craft. **No format-docs research exists for
  this and none is expected to** — symmetry is an editor-authoring concept
  (placing several real `PART` entries at computed poses), not a stored data
  format; `docs/10` §1.6 lists it only as a functional UI requirement. Don't
  go looking for a spec here.

## Depends on

- 015 (multi-part display).
- 013's Factor policy (reuse, do not invent a hangar scale).
- Attach-node fields (`docs/01` §7.1) — already decoded, not a dependency risk.
- Soft: P0 attach observations, `Q-01-01` (size-class) and `Q-01-02`
  (`attachRules`' remaining two positions) — `docs/01` §9. Can ship the
  already-narrowed three-position `attachRules` reading plus a documented
  temporary size-class rule, and replace either when its queue item is run.
- Forward reference only, not a dependency: whatever gets attached here
  eventually has to serialize as `.craft` `link`/`attN` entries (`docs/01`
  §12.6) — that's 018's job, but worth knowing the target shape now.

## Open questions (for the real plan)

- New scene vs a mode inside FreePlay.
- Surface-attach vs stack-only for v1.
- `attachRules` positions 3–4 and the size-class rule: guess (document a
  temporary rule, `docs/01` §9 items 1–2) or observe (`Q-01-01`/`Q-01-02`)
  before shipping.
- Whether symmetry is this plan or a 017b.

## Out of scope here

Staging list, `.craft` write, tweakables, fuel-line / strut tools, launch from
the editor (that returns to FreePlay / 011).
