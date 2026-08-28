# 018b-craft-writer-task.md — Implementation task

Read `docs/plans/018b-craft-writer.md` for full architectural context before
starting. Read `docs/01-config-container-format.md` §12.6–§12.9 in full —
this task implements the write rules that section already specifies; do not
re-derive them, do not change them, cite section numbers in doc comments
where useful.

Read for context (do not modify unless listed below):
- `sim/Craft/EditorAssemblyDraft.cs` — the source type this writer consumes.
- `data/Craft/CraftDocument.cs`, `data/Craft/CraftPart.cs` — the target type
  and existing round-trip machinery (`ToConfigFile`/`ToConfigString`).
- `data/Config/ConfigElement.cs`, `data/Config/ConfigWriter.cs` — the tree
  types and the existing generic emitter. Do not add a second emitter; build
  `ConfigPair`/`ConfigNode` values and hand them to `CraftDocument`.
- `data/Parts/PartDefinition.cs`, `data/Parts/PartCatalogue.cs` — module
  classification source (`SourceNode.Nodes` gives `MODULE` children; each
  has `GetValues("name")` for the module type string).
- `sim/Craft/AttachmentNode.cs` — `AttachmentNode.IsSurfaceKey(string)`,
  used to decide `attN` vs `srfN` and the `attm` value.
- `sim/Craft/EditorSymmetry.cs` — `EditorSymmetryMethod` enum (`Mirror` /
  `Radial` / `Off`).
- `tests/Periapsis.Sim.Tests/EditorAssemblyDraftTests.cs` — existing test
  conventions for building synthetic drafts (part placement, attach, groups).

## Block 1 — `EditorAssemblyDraft.cs`: per-group symmetry method

File: `sim/Craft/EditorAssemblyDraft.cs`.

- Add a private backing field mapping group id (`string`) →
  `EditorSymmetryMethod`.
- Add an optional parameter to `FormGroup(IReadOnlyList<string> entryIds, ...)`
  for the symmetry method, defaulting to the current `ToolMethod` value at
  call time, so every existing call site (`PlacementController.cs:1928,1945`
  and the dozen `FormGroup` calls across the test files) compiles and
  behaves unchanged without modification.
- Record the method for the returned group id.
- Add a public accessor, e.g. `TryGetGroupSymmetryMethod(string groupId, out
  EditorSymmetryMethod method)`, returning `false` for an unknown or
  ungrouped id.
- `DissolveSmallGroups` (called from `DetachTakingIds`/`DetachTaking`) already
  clears `SymmetryGroupId` back to `null` when a group drops below 2
  members — when that happens, also remove the now-orphaned entry from the
  new backing dictionary so it doesn't leak stale groups.
- `Clear()` must also clear the new dictionary.

**Acceptance:**
- All existing tests in `EditorAssemblyDraftTests.cs` and
  `PresentationAdapterTests.cs` pass unmodified.
- New test: forming a group with `ToolMethod = Radial` then reading it back
  via the new accessor returns `Radial`; forming with the optional method
  argument overrides the ambient `ToolMethod`.
- New test: dissolving a group below 2 members removes it from the
  accessor (`TryGetGroupSymmetryMethod` returns `false` afterward).

## Block 2 — `EditorAssemblyDraftCraftWriter.cs`

New file: `sim/Craft/EditorAssemblyDraftCraftWriter.cs`, namespace
`Periapsis.Sim.Craft`. Static class, no instance state — matches the style
of `EditorSymmetry` in the same folder.

### Public surface

One method, roughly:

```
public static CraftDocument Write(
    EditorAssemblyDraft draft,
    PartCatalogue catalogue,
    string shipName,
    string description = "",
    string type = "VAB")
```

Throw `ArgumentNullException` for null `draft`/`catalogue`/`shipName` and
`ArgumentException` for an empty draft (`draft.Entries.Count == 0` — nothing
to write). Do not validate connectivity here (`IsConnectedToRoot` etc.) —
that is 018c's concern before calling this writer, not this writer's job.

### Header pairs

Build the `IReadOnlyList<ConfigPair>` in this exact order (§12.6):
`ship`, `version`, `description`, `type`, `size`, `steamPublishedFileId`,
`persistentId`, `rot`, `missionFlag`, `vesselType`. Values:

- `ship` = `shipName`.
- `version` = a fixed Periapsis marker string constant on this class (pick
  one, e.g. `"Periapsis 0.1"` — document the choice in a doc comment citing
  `01` §12.8 open question 2).
- `description` = `description` parameter.
- `type` = `type` parameter.
- `size` = a fixed placeholder constant (e.g. `"1,1,1"`, §12.3 vector
  format) — document as a stub, not a real bounding box.
- `steamPublishedFileId` = `"0"`.
- `persistentId` = the per-file random 32-bit seed (see id generation
  below), formatted per §12.3 integer rules.
- `rot` = the root entry's `AssemblyPose.Rotation` formatted as a
  comma-separated quaternion, no spaces (§12.3).
- `missionFlag` = `""`.
- `vesselType` = `"Ship"`.

### Id generation

One `System.Random` seeded however is convenient (no reproducibility
requirement stated anywhere in this plan — do not thread a seed parameter
through the public API unless a test needs determinism, in which case add
an internal-only overload for tests, not a public parameter). Draw one
32-bit base value per `Write` call; part `n` (0-indexed, in `draft.Entries`
order) gets `base + n`. Use this same value for both the header
`persistentId` and part ids — draw the header value first, then a separate
base for parts (they must not collide with each other in the corpus's own
convention, but nothing here requires them to be related; simplest is two
independent draws).

### Per-part mapping

For each `EditorAssemblyDraftEntry` in `draft.Entries` order (this order is
already the document order and already has the root at index 0 — no
re-rooting logic needed):

- `part` = `<entry.PartName>_<generated id>`.
- `pos`, `rot` from `entry.AssemblyPose` (§12.3 vector/quaternion format,
  no spaces after commas).
- `link`: build a parent→children map by one pass over `draft.Entries`
  before the main per-part loop (`children[e.ParentEntryId].Add(e.EntryId)`
  for every entry with a non-null `ParentEntryId`); emit one `link` line per
  child, resolving the child entry id to its own `part` value string (you
  will need the id-generation pass to happen before or interleaved with
  this, e.g. generate all `part` values first into a lookup keyed by
  `EntryId`, then emit `link`/`attN`/`srfN` using that lookup).
- `attN` or `srfN` (exactly one, omitted for the root which has no parent):
  keyed by `entry.ParentNodeKey`. If
  `AttachmentNode.IsSurfaceKey(entry.ParentNodeKey)` is true, emit
  `srfN = srfAttach,<parent part value>` (match the stock value shape
  described in `01` §7.1/§12.6.2.4's `Gull.craft` example — the exact
  node-name token in the `srfN` payload is `srfAttach` per that example);
  otherwise emit `attN = <parentNodeKey>,<parent part value>`.
- `attm` = `"1"` if the entry used `srfN`, `"0"` if `attN` (root: `"0"`,
  matching §12.6.2.4's "root part has `attm == 0` in 220 of 220").
- `istg` = `entry.Stage ?? -1`, formatted as an integer.
- `resPri` = `"0"` (§12.6.2.10 item 6 — not investigated, corpus dominant
  value).
- Symmetry keys: if `entry.SymmetryGroupId` is set, emit `sym` lines for
  every other member of `draft.GetGroupMembers(entry.EntryId)` (resolve
  each to its own generated `part` value via the same lookup), and
  `symMethod` from `draft.TryGetGroupSymmetryMethod` (Block 1). If ungrouped,
  emit `symMethod = <draft.ToolMethod>` and no `sym` lines. Always emit
  `mir = 1,1,1`.
- `dstg`, `sepI`, `sqor`, `sidx`: see Block 3.

Field order within a `PART` body: `part`, `pos`, `rot`, `link`* (all of
them, in child order), `attN`/`srfN`, `symMethod`, `sym`* (all of them),
`mir`, `istg`, `resPri`, `dstg`, `sidx`, `sqor`, `sepI`, `attm` — matching
§12.6.2.1's confirmed contiguous run for the last seven. Exact placement of
`link`/`attN`/`srfN`/symmetry relative to that run is not corpus-fixed
elsewhere in the spec; keep them together and before the staging run for
readability, there is no test that pins this ordering beyond the staging
run's own internal order.

### Block 3 — Derived staging fields

Build these once per `Write` call, not once per part — they are properties
of the whole tree:

1. **Classify every entry** as decoupler / stage-action / docking-node /
   none, by resolving `catalogue.TryGet(entry.PartName, out var def)` and
   scanning `def.SourceNode.Nodes.Where(n => n.Name == "MODULE")` for a
   `GetValues("name")` match against:
   - decoupler set: `ModuleDecouple`, `ModuleAnchoredDecoupler`,
     `ModuleProceduralFairing`, `ModuleServiceModule`.
   - stage-action set: `ModuleEngines`, `ModuleEnginesFX`, `MultiModeEngine`,
     `ModuleDecouple`, `ModuleAnchoredDecoupler`, `LaunchClamp`,
     `ModuleParachute`, `ModuleProceduralFairing`, `ModuleServiceModule`.
   - docking-node: `ModuleDockingNode` — confirmed against the reference
     install (`GameData/Squad/Parts/Utility/dockingPort/dockingPort.cfg:31`,
     read for this investigation only, not copied into any spec or shipped
     content). An entry whose `catalogue.TryGet` fails classifies as
     none/none/false.
2. **Build the root→entry path structure** (a simple parent-pointer walk is
   enough, root = `draft.Entries[0]`, i.e. `draft.RootEntryId`).
3. **`dstg`**: `dstg(root) = decoupler(root) ? 1 : 0`. For every other
   entry in a top-down walk (BFS/DFS from root, following the same
   parent→children map built for `link`):
   `dstg(child) = dstg(parent) + (decoupler(parent) ? 1 : 0) + (decoupler(child) ? 1 : 0)`.
4. **`sepI`**: same top-down walk. `sepI(root) = istg(root)` (i.e.
   `entry.Stage ?? -1`). For each other entry: if the entry is a decoupler
   or launch clamp, `sepI(entry) = istg(entry)`; else if it's a docking
   node (and the docking classification above is implemented),
   `sepI(entry) = sepI(parent) + 1`; else `sepI(entry) = sepI(parent)`.
   Note "launch clamp" here reuses the `LaunchClamp` module check from the
   stage-action set — §12.6.2.8 lists clamps as anchoring on themselves,
   same as a decoupler, even though `LaunchClamp` is not in the *decoupler*
   set for `dstg` purposes. Keep these two classifications (`dstg`'s
   decoupler set vs `sepI`'s anchor set) as two distinct sets/checks, do
   not merge them.
5. **`sqor`**: `istg(entry) >= 0 && isStageAction(entry) ? istg(entry) : -1`.
6. **`sidx`**: group entries with `sqor >= 0` by `istg`; within each `istg`
   group, further group by `SymmetryGroupId` (entries with no group id are
   their own singleton group); number those sub-groups `0..k` in order of
   first appearance in `draft.Entries`; every entry in a sub-group gets the
   same `sidx`. Entries with `sqor == -1` get `sidx = -1`.

Write all four as `ConfigPair`s using `ConfigWriter.FormatInt` for
consistency with the rest of the codebase's integer formatting.

### `CraftDocument` assembly

Build each `PART`'s pairs list in the order specified above, wrap in a
`CraftPart` (constructor takes `partValue`, `pairs`, `childNodes` — pass an
empty list for `childNodes`, this writer emits no `MODULE` subtrees per the
plan's explicit scope cut — and `elements`, which for a pairs-only PART is
just the pairs list cast to `IReadOnlyList<ConfigElement>`). Construct the
final `CraftDocument(headerPairs, parts)` and return it.

**Acceptance:**
- A one-entry draft (root only) produces a `CraftDocument` with one `PART`,
  header keys in the exact order listed, `istg = -1`, `sqor = -1`,
  `sepI` equal to `istg` (i.e. `-1`), `dstg` = `0` or `1` depending on
  whether the root part classifies as a decoupler in the supplied
  catalogue.
- A 3-entry chain (root → decoupler part → engine part, engine assigned to
  a stage) produces `dstg` incrementing by 1 across the decoupler edge,
  `sepI` resetting to the decoupler's own `istg` at and below the
  decoupler, `sqor` equal to `istg` on the engine and `-1` elsewhere.
- A 3-member Radial group all emit `symMethod = Radial` and `sym` listing
  the other two members' part values.
- `document.ToConfigString()` produces text that `CraftDocument.Parse(...)`
  re-parses into an equal structure (same header pairs, same parts, same
  per-part pairs) — this is the round-trip check, implement as a test, not
  as writer-internal validation.

## Block 3 (test file) — `EditorAssemblyDraftCraftWriterTests.cs`

New file: `tests/Periapsis.Sim.Tests/EditorAssemblyDraftCraftWriterTests.cs`,
following the existing test project's conventions (see
`EditorAssemblyDraftTests.cs` for synthetic-draft construction patterns and
`CraftDocumentTests.cs`/`CraftCorpusTests.cs` for parse-side assertion
style).

Build a small synthetic `PartCatalogue` in-test (a handful of hand-written
`PART { name = ... MODULE { name = ModuleEngines } ... }` config text blocks
parsed via `PartCatalogue.FromText`), covering at minimum: a plain
structural part, a decoupler part, and an engine part. Do not depend on the
reference install's `GameData` — this project never reads install content
in CI (per `CLAUDE.md`).

Cover, at minimum, the acceptance criteria listed in Blocks 1 and 2 above,
plus:
- W2: write → parse round-trip preserves tree structure for a multi-part
  draft with at least one symmetry group and one staged part.
- W4: an entry attached via `attN`/`srfN` at the "root" position (i.e. the
  root's own emitted `missionFlag = ""`) survives as an explicit empty
  value after round-trip, not a dropped key.
- W5: a part with 2+ `link` children round-trips all of them in order.
- W8: every `sym` line on a 3+ member group present, in either order, after
  round-trip (compare as sets per member, not exact line order, since
  `sym` line order is not specified).
- W9/W10/W11-flavored: a hand-built subassembly-shaped draft (stage
  indices starting above 0, e.g. entries with `Stage = 3, 4, 5`) round-trips
  those `istg` values unrenumbered, and the derived fields recomputed from
  the writer's own output are self-consistent (re-run the same derivation
  logic conceptually, or simply assert the documented expected values for
  the specific hand-built tree).

## Notes on conventions

- Match existing doc-comment density and citation style (see any file under
  `sim/Craft/` — cite `docs/01-config-container-format.md §N.N` inline where
  a value or rule traces to the spec, the way `EditorAssemblyDraft.cs`
  already does throughout).
- No code comments beyond doc comments unless a non-obvious constraint
  needs explaining (repo-wide convention).
- `sim/` targets both `net8.0` and `netstandard2.1` — do not use anything
  outside C# 9-safe / netstandard2.1-safe surface in `EditorAssemblyDraftCraftWriter.cs`
  (this project's own README already governs this for `sim/`; check
  `sim/README.md` if unsure — this file lives in `sim`, not `unity/Assets`,
  but still targets `netstandard2.1` as one of its two TFMs per the
  `.csproj`).
- Stop before committing. Do not run `git add`/`git commit`. Report which
  acceptance criteria pass and which don't, and leave the working tree for
  review.
