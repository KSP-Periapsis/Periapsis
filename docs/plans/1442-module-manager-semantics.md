# Plan 1442: ModuleManager semantics (row F11 of plan 1387)

**Branch:** `1442-module-manager-semantics`
**Builds on:** plans 659, 660 (dialect reader and applier), 669 (oracle), 1388 (comma name lists). Spec: `docs/40-patch-dialect.md`.

## Problem

`docs/40` §8 listed constructs the applier read and skipped: a path across levels in a header, `#` node copy, `|` rename, value copy (`+key`, `$key`), numeric `:HAS` compares,
and an indexed insert was ignored (the index was dropped, the item appended). Any mod that uses them lost the statement or item.

## Decisions (sources: the public syntax page, https://github.com/sarbian/ModuleManager/wiki/Module-Manager-Syntax, read 2026-11-03; no DLL read)

- **Path** `@PART[a]/MODULE[b]/RESOURCE[c] { }`: first step picks top-level nodes, each later step the first matching child (`,*` all, `,N` the Nth), the operator acts on the last step
  inside the node reached (edit, delete, copy appended there, `%`/`&` create there). Same inside a body (`@MODULE[M]/SUB[x]`). `..` in `#$..$` inside such a body counts from the last node only (documented limit).
- **`#`** `#@TYPE[name]/A/B { }` copies the node from a top-level node, `#/A/B { }` relative to the node being edited, appended to it, the body then edits the copy. Missing source: `NotApplied:HashSourceMissing`.
- **Rename** `|_ = New` renames the node holding it; on a top-level node `NotApplied:RenameTopLevel` (the page forbids it). `ConfigNode.Name` became settable for this.
- **Value copy** `+k op= v` / `$k`: as an edit (index, arithmetic, regex, list element), but the result is appended as a new pair and the original stays.
- **Numeric `:HAS`** `#key[>n]`, `#key[<n]` (and `~`): invariant doubles; a value that is not a number never matches.
- **Indexed insert** `MODULE,0 { }` and `key,1 = v` go in front of the Nth node/pair of that type/key (negative from the end, past the end appends). `[P]` from the page's insert-index rule.
- **Still unsupported:** negated names `[!x]` and `!=` (the page does not define them), unknown directives, malformed text.
- **Ordering:** unchanged. The oracle (plan 669) held every patched part equal; nothing in this plan alters pass or file order.

## Results

Modded copy (Near Future pack, `ksp-nf`): 653 top-level statements, 317 run (82 matched nothing), 336 gated off, 0 skipped, 0 inner skipped, 599 nodes changed, before and after
(identical): the pack uses none of the constructs above (census: 653 of 653 statements fully supported before and after; 0 uses of path, `#`, `|`, value copy, numeric compare).
So the work is for packs this copy lacks; correctness is held by unit tests per operator. The oracle (`ModuleManager.ConfigCache`) is not present in that copy, so the oracle tests return early there;
the stale cache of the older modded copy is the one plan 669 compared (630 of 630 equal) and nothing in the paths it exercises changed. One file of the copy (`Near Fu...` text, a pack typo) fails
to parse, as before; two corpus tests that assert no failed files fail on this copy before and after.
