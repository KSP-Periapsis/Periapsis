# 018b-craft-writer.md — Turn a draft into bytes the game would recognize

**Status: READY.** Full plan, ready to delegate. See companion
`018b-craft-writer-task.md`. Part of the family `018-editor-staging.md` split
into — see that file's Family table. Depends on 018 (stage data) and 017b
(symmetry group data), both already merged (commits `9554b4b`, `c6950fa`).

## Goal

Given a finished `EditorAssemblyDraft`, produce a `.craft` file byte stream
that round-trips through `data/Craft`'s existing parser (`CraftDocument`,
`CraftAssembly.Build`) and is structurally indistinguishable from a stock
file: same header key set, same per-`PART` key set including symmetry
(`sym`/`symMethod`/`mir`) and the six staging fields (`istg`/`dstg`/`sidx`/
`sqor`/`sepI`/`attm`) — full stock-shaped file (confirmed product decision,
2026-08-27).

## Correction to the original sketch

The sketch assumed no writer infrastructure existed and proposed building a
`ConfigTreeWriter` in `data/Craft`. Both assumptions were wrong, found during
this plan's own investigation:

1. **The generic tree writer already exists**: `data/Config/ConfigWriter.cs`
   emits `ConfigFile`/`ConfigNode`/`ConfigPair` trees per §12.2/§12.3 exactly
   as §12.9 recommends, and `CraftDocument.ToConfigFile()` /
   `.ToConfigString()` (`data/Craft/CraftDocument.cs:174-184`) already turn a
   `CraftDocument` back into text through it. Nothing new is needed at that
   layer.
2. **A craft writer cannot live in `data/Craft`.** `sim/Periapsis.Sim.csproj`
   references `data/Periapsis.Data.csproj`, not the other way around
   (`sim → data`, one direction, confirmed by reading both `.csproj` files).
   `EditorAssemblyDraft` lives in `Periapsis.Sim.Craft`
   (`sim/Craft/EditorAssemblyDraft.cs`). A type that maps
   `EditorAssemblyDraft` → `CraftDocument` must therefore live in `sim/Craft`,
   which can see both `Periapsis.Sim.Craft` and `Periapsis.Data.*` — `data`
   cannot see `sim` types at all.

So the actual scope of this plan is narrower than the sketch implied: **the
draft→document mapping, id generation, and the §12.6.2 derived-field math** —
not a serializer.

## Solution

### New type: `EditorAssemblyDraftCraftWriter` (`sim/Craft`)

A static class (matching `EditorAssemblyDraftCraftWriter.Write(...)`, no
instance state) that takes an `EditorAssemblyDraft`, a `PartCatalogue`
(`data/Parts/PartCatalogue.cs`, needed to classify decoupler/stage-action
modules per part — see below), and a small set of file-scope metadata
(ship name, description; `type` defaults to `"VAB"` — no `SPH` mode exists
anywhere in the codebase yet, confirmed by search), and returns a
`CraftDocument`. Callers needing text call the existing
`document.ToConfigString()`; callers needing a file call the existing
`ConfigWriter.WriteFile` path via `document.ToConfigFile()`. This plan does
not add a second file-write entry point — 018c's Launch control composes
this writer's `CraftDocument` output with the existing `ConfigWriter` itself.

### Header emission (`01` §12.6)

Emit, in stock order: `ship`, `version`, `description`, `type`, `size`,
`steamPublishedFileId`, `persistentId`, `rot`, `missionFlag`, `vesselType`.

- `version`/`versionFull`: a Periapsis marker string, not a claimed stock
  version (resolves `01` §12.8 open question 2, per the sketch's already-
  confirmed product decision). Exact string is an implementation detail for
  the task doc, not an architectural choice — pick one, document it in the
  new type's own doc comment.
- `size`: not computed from real bounds by this plan (draft entries carry no
  bounding-box data today) — emit a fixed placeholder value and note the gap
  in the type's doc comment. Nothing downstream in this codebase reads it.
- `steamPublishedFileId`: emit `0` (stock convention for non-Workshop craft).
- `persistentId`: a per-file random 32-bit seed, same generation scheme as
  per-part ids below.
- `rot`: the root entry's assembly-space orientation (`AssemblyPose.Rotation`
  as a quaternion, §12.3 vector format).
- `missionFlag`, `vesselType`: fixed defaults (`""` and `"Ship"`) — no editor
  state backs either yet; out of scope to add that state here.

### Per-part id generation (`01` §12.8 open question 3)

A per-draft monotonic counter seeded from a random 32-bit base (the sketch's
proposed answer, now locked in): `persistentId(n) = seed + n` for the `n`-th
part written, formatted as `<partName>_<persistentId>` for the `part` key.
No uniqueness claim beyond "does not collide within one written file," which
is all a fresh Periapsis-authored craft needs (`01` §12.8 item 3 is explicit
that corpus alone doesn't fix a rule — this is a reasonable implementation
choice, not a derived fact).

### Per-part key emission

- `part = <partName>_<id>`, `pos`, `rot` from `EditorAssemblyDraftEntry`
  (already in assembly space, matching how `CraftAssembly`/`CraftPart`
  already read them — no conversion).
- `link`: for each entry, one `link` line per **child** entry attached to it
  (the inverse of `ParentEntryId` — walk `draft.Entries` once to build a
  parent→children map, matching `01` §12.6.2.3's "link is directional, a
  part lists its children" oracle).
- `attN` / `srfN`: one line naming the *parent* connection, keyed by
  `ParentNodeKey` — `attN` when the node is a stack node
  (`AttachmentNode.IsSurfaceKey(ParentNodeKey)` is false), `srfN` when it is
  a surface key. The root entry emits neither (no parent).
- `attm`: `1` if the entry's parent link is a surface attachment, `0`
  otherwise — directly derived from the same `ParentNodeKey` check used for
  `attN`/`srfN` (`01` §12.6.2.4's writer rule: store, derived from the
  parent-attachment mode, not independently tracked).

### Symmetry keys (`01` §12.6.1)

`sym`/`symMethod`/`mir` per grouped part. `EditorAssemblyDraftEntry` already
carries `SymmetryGroupId`; `sym` lines are every *other* entry sharing that
group id (`draft.GetGroupMembers(entryId)` already returns exactly this
set). `mir` is always `1,1,1` — this plan does not author deliberate
per-axis mirror flips (`01` §12.6.1 confirms `mir` is `[H]`, observed-only,
and 2,571 of 2,578 stock parts already carry the identity value; no
Periapsis feature produces the flipped case).

`symMethod` needs a small **additive** change to `EditorAssemblyDraft`
(`sim/Craft/EditorAssemblyDraft.cs`): today only a single draft-wide
`ToolMethod` exists, capturing "last tool selected," not which method
formed a given group. Add an internal `Dictionary<string /*groupId*/,
EditorSymmetryMethod>` populated by `FormGroup`, defaulting to the current
`ToolMethod` at the moment the group is formed, with a new optional
parameter on `FormGroup` (default value = current behavior) so none of the
dozen existing call sites (`PlacementController.cs`, `EditorAssemblyDraftTests.cs`,
`PresentationAdapterTests.cs`) need to change. Ungrouped parts (no
`SymmetryGroupId`) still need a `symMethod` value per corpus fact (every
`PART` carries one, grouped or not) — emit the draft's current `ToolMethod`
for those, matching the corpus's own "last tool selected, not proof of
membership" character (`01` §12.6.1).

### Derived staging fields — `dstg`, `sepI`, `sqor`, `sidx` (`01` §12.6.2.9)

`istg` is stored directly from `EditorAssemblyDraftEntry.Stage` (`-1` when
`null`, matching the existing doc-comment convention at
`EditorAssemblyDraft.cs:9-11`). The other four are **derived on write**, per
the write-rule table already fully specified in §12.6.2.9 — this plan
implements that table, it does not re-derive it:

- `dstg`: walk the tree from the root (first entry, index 0 — the draft
  already keeps the root there, so no proxy/heuristic is needed the way a
  reader parsing an arbitrary file would). `dstg(root) = 1` if the root
  itself is a decoupler else `0`; each child adds `+1` for a decoupler
  parent and `+1` for a decoupler child, per §12.6.2.6's differential form.
- `sepI`: the same tree walk, applying §12.6.2.8's four-case rule
  (`root`/`decoupler-or-clamp` reset to `istg`, `docking node` = parent + 1,
  everything else inherits unchanged).
- `sqor`: `istg` if the part carries a stage-action module and `istg >= 0`,
  else `-1` (§12.6.2.7).
- `sidx`: number the symmetry groups (or lone ungrouped parts) with
  `sqor >= 0` inside each stage `0..k`, in any consistent order — this plan
  orders by first appearance in `draft.Entries` (simplest, and §12.6.2.10
  item 2 confirms order is a free writer choice).

**Module classification** (decoupler set, stage-action set) is read from
`PartCatalogue`, not from the draft — `EditorAssemblyDraftEntry` carries only
a part *name*, no module inventory. For each entry, resolve
`catalogue.TryGet(entry.PartName, out var def)` and scan
`def.SourceNode.Nodes` for `MODULE` children whose `name` value matches one
of the two sets fixed by §12.6.2.6 / §12.6.2.7:

```
decoupler set    = ModuleDecouple, ModuleAnchoredDecoupler, ModuleProceduralFairing, ModuleServiceModule
stage-action set  = ModuleEngines, ModuleEnginesFX, MultiModeEngine, ModuleDecouple,
                    ModuleAnchoredDecoupler, LaunchClamp, ModuleParachute,
                    ModuleProceduralFairing, ModuleServiceModule
```

(`LaunchClamp` is itself a `MODULE` name in the corpus, not a part
category — matches the module scan uniformly.) An unresolvable part name
(not in the supplied catalogue) is treated as neither a decoupler nor a
stage-action part — it contributes no boundary, same as any other passive
part; this is a graceful degradation, not an error, since the writer's job
is to always produce a structurally valid file.

Docking-node detection for `sepI`'s `+1` case needs the same catalogue
lookup, keyed on the presence of a docking-port module — `ModuleDockingNode`,
confirmed against the reference install
(`GameData/Squad/Parts/Utility/dockingPort/dockingPort.cfg:31`).

### What this plan does not attempt

- `.sfs` writing (`01` §12.9 recommends eventual sharing but this plan is
  `.craft` only, per the original sketch's scope).
- Reading a `.craft` back into a draft (018d).
- Any UI (018c's Launch control is the consumer).
- Module subtree completeness for spawn/flight (`01` §12.8 open question 4)
  — this writer never claims interoperability with the reference install and
  emits no `MODULE` children on written `PART` nodes at all; `CraftAssembly`/
  `CraftSpawn` (the only readers in this codebase) already tolerate parts
  with no module subtree, since they read pose/mass/staging, not module
  state. If that stops being true, it is 018d's/CraftSpawn's problem, not
  this writer's.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Craft/EditorAssemblyDraft.cs` | Modify | Add per-group `symMethod` tracking (optional `FormGroup` parameter, backing dictionary, accessor) |
| `sim/Craft/EditorAssemblyDraftCraftWriter.cs` | New | Draft → `CraftDocument` mapping: header, per-part keys, symmetry, derived staging fields |
| `tests/Periapsis.Sim.Tests/EditorAssemblyDraftCraftWriterTests.cs` | New | Round-trip acceptance tests (W1–W11 subset, synthetic drafts only) |
| `tests/Periapsis.Sim.Tests/EditorAssemblyDraftTests.cs` | Modify (minor) | One or two tests for the new `FormGroup` parameter / symmetry-method accessor |

## Implementation Order

1. `EditorAssemblyDraft.cs`: add symmetry-method tracking to `FormGroup` and
   a read accessor. Existing tests must still pass unmodified (additive
   only).
2. `EditorAssemblyDraftCraftWriter.cs`: header emission, id generation, plain
   per-part keys (`part`/`pos`/`rot`/`link`/`attN`/`srfN`/`attm`), symmetry
   keys. Build against synthetic drafts constructed the same way
   `EditorAssemblyDraftTests.cs` already does.
3. Derived staging fields (`dstg`/`sepI`/`sqor`/`sidx`) — the tree walk and
   catalogue-driven module classification. This is the highest-risk step;
   build it against hand-worked small trees (a 2–3 part chain with one
   decoupler and one engine) before trusting it on anything larger.
4. Round-trip acceptance tests: write a synthetic draft, parse the writer's
   own output back through `CraftDocument.Parse`, assert the mapped fields
   match (W2, W4, W5, W8, W9 directly apply; W10/W11 apply in spirit against
   synthetic staged/subassembly-shaped drafts since this plan never touches
   the reference install's own files per project rules).

## Verification

**Functional tests**

- A single-part draft (root only, no children) writes a valid `.craft` with
  one `PART`, `istg = -1`, `sqor = -1`, `sepI = istg(root)`, `dstg` per
  whether the root itself is a decoupler.
- A staged chain (root → decoupler → engine, engine staged) writes `istg`
  matching the draft's stage assignment, `dstg` incrementing across the
  decoupler edge, `sepI` resetting at the decoupler, `sqor == istg` on the
  engine only.
- A symmetry group of 3 (Radial) writes `sym` as a fully-connected reference
  set (2 lines per member) and identical `symMethod = Radial` on all three.
- Round-tripping the writer's own output through `CraftDocument.Parse` and
  `CraftAssembly.Build` reproduces the same part count, pose list, and
  connectivity as the source draft.

**Regression tests**

- Existing `EditorAssemblyDraftTests.cs` suite passes unmodified except the
  one or two tests added for the new `FormGroup` parameter.
- Existing `CraftDocumentTests.cs`/`CraftCorpusTests.cs` (reader-side)
  untouched and passing — this plan adds no reader changes.

**Unit tests** (per `01` §12.7, adapted to synthetic drafts)

| ID | Adapted meaning here |
|---|---|
| W2 | Written tree round-trips through `ConfigParser`/`ConfigWriter` with tree equality |
| W4 | A part with an empty header value (e.g. `missionFlag = `) survives |
| W5 | A part with 2+ `link` children round-trips all of them, in order |
| W8 | Every `sym` line on every grouped part present after round-trip |
| W9 | `istg`/`attm` identical after round-trip; `dstg`/`sepI`/`sqor`/`sidx` recomputed and self-consistent |
| W10/W11 | Recomputed fields match hand-verified expected values on a hand-built subassembly-shaped draft (non-zero-based `istg`) |

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Module classification depends on the caller supplying a real `PartCatalogue`; a test using a minimal/fake catalogue could silently produce all-zero derived fields | Medium | Cover at least one test with the real `GameData` catalogue loaded via `PartCatalogue.FromDirectory`, guarded the same way other tests gate on an install-path argument, so CI without the reference install still passes on synthetic-catalogue tests |
| Docking-node module name for `sepI`'s `+1` case is asserted but not independently re-verified in this investigation pass | Low | Flagged explicitly above; task doc should have the implementer grep the `.cfg` corpus for `ModuleDockingNode` before relying on it, or fall back to "no docking bonus" if the module name search comes up empty |
| `symMethod`-per-group is new derived state with no UI to inspect it yet | Low | Covered by unit tests directly against `EditorAssemblyDraft`, independent of any UI |
| `size`/`missionFlag`/`vesselType` are placeholders with no real backing data | Low | Explicitly out of scope; documented in the writer's own doc comment so a future plan knows these are stubs, not derived facts |

## Future Enhancements (optional)

1. Real bounding-box `size` computation, once part mesh bounds are available
   to `sim/Craft`.
2. `.sfs` writer sharing `EditorAssemblyDraftCraftWriter`'s derived-field
   logic (`01` §12.9's long-term recommendation).
3. Emitting minimal `MODULE` subtrees so Periapsis-written craft become
   loadable by the reference install (currently explicitly out of scope,
   `01` §12.8 open question 4).
