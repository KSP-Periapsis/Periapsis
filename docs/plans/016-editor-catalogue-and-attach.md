# 016-editor-catalogue-and-attach.md — Pick a part, snap it on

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
assemble loop: catalogue + placement + snap. Save/reload is 017. Rendering the
result is 015.

## Likely contains

- Editor scene and a mode that is **not** on rails (camera origin = craft root,
  `docs/10` §1.1). Reuse 013's Factor policy so a 2 m tank is not a speck on the
  hangar floor.
- Catalogue UI grouped by the stock `category` literals already inventoried
  (`10` §1.6). Demo catalogue works without an install.
- Placement: pick a part, hover a legal node, click to attach. `attachRules`
  behaviour is still `[H]` (`observations/QUEUE.md` Q-01-02) — the real plan
  must either run that observation or document a temporary explicit rule.
- Symmetry: at least mirror-2 and radial-4, applied as extra instances of the
  same attach, not as a second craft.

## Depends on

- 015 (multi-part display).
- 013's Factor policy (reuse, do not invent a hangar scale).
- Soft: P0 attach observations (`01` §9). Can ship a documented temporary
  rule and replace it when the queue is run.

## Open questions (for the real plan)

- New scene vs a mode inside FreePlay.
- Surface-attach vs stack-only for v1.
- How much of `attachRules` / size-class we guess vs observe.
- Whether symmetry is this plan or a 016b.

## Out of scope here

Staging list, `.craft` write, tweakables, fuel-line / strut tools, launch from
the editor (that returns to FreePlay / 011).
