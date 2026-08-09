# NEXT — implementer brief (clean-room)

**Audience:** implementer working **only** in this `Periapsis` git repository.  
**Orchestrator:** separate session.  
**Previous brief:** localization dictionary — **accepted** (`STATUS.md`; 76 data + 161 sim green).

---

## Hard constraints

1. Work **only** inside this repository. Do not browse parent directories.
2. Use only existing projects, `docs/`, this file, `README.md`, `STATUS.md`.
3. No decompiled / reconstructed game sources.
4. No hardcoded install paths.
5. Naming: `docs/06-terminology.md`, `docs/CONTRIBUTING.md`.
6. Patch syntax is **Periapsis-owned** (see below). Do **not** copy third-party patcher source or claim ModuleManager compatibility.
7. Keep **all existing tests green**.
8. Prefer small commits.

---

## Already done

Config tree, PART/craft catalogues, localization, full sim.  
This brief: **in-memory config patch apply** for moddability (`docs/12` §2 capabilities — subset).

### Read

1. `docs/12-moddability.md` §2 (patch capabilities — implement a **minimal subset** only)  
2. `docs/01` config tree model  
3. Existing `ConfigParser` / element types  

---

## Primary task — minimal patch engine

### Design (normative for this brief)

Patches are config-container documents. Use this **simple Periapsis syntax** (document in `data/README.md`):

```text
@PATCH
{
	id = example-patch
	// optional: after = other-id   (ordering hint; may ignore if single-pass sorted by id)
	@EDIT
	{
		// select first node with this name at any depth (document: depth-first)
		selectName = PART
		// optional: require pair name = value
		whereKey = name
		whereValue = testPod
		// edits:
		set:mass = 1.25
		// or use pair: set_mass = 1.25  if colon awkward — prefer keys:
		// set_mass = 1.25
	}
}
```

**Actually use only valid config pair/node syntax** (no `set:mass` if `:` breaks keys). Prefer:

```text
@PATCH
{
	id = example-patch
	EDIT
	{
		selectName = PART
		whereKey = name
		whereValue = testPod
		op = set
		key = mass
		value = 1.25
	}
	EDIT
	{
		selectName = PART
		whereKey = name
		whereValue = testPod
		op = insertPair
		key = category
		value = Pods
	}
	EDIT
	{
		selectName = PART
		whereKey = name
		whereValue = gone
		op = deleteNode
	}
}
```

### Required operations

| `op` | Behaviour |
|---|---|
| `set` | Find matching nodes; set **all** values of `key` to single `value` (replace value list with one entry), or add pair if missing |
| `insertPair` | Append a new pair `key`/`value` (allows duplicates) |
| `deletePair` | Remove all pairs with `key` on match |
| `deleteNode` | Remove matching node from its parent |

**Select:** nodes whose **name** equals `selectName`, and if `whereKey` present, have a pair `whereKey` with any value equal to `whereValue`.

**Apply:**

```text
PatchEngine.Apply(baseTree, patchTextsInOrder) → new tree
```

- Non-destructive: do not mutate input tree (copy-on-write or deep copy).  
- Multiple EDIT blocks in order.  
- Multiple patches: apply in given list order.  
- Zero matches for an EDIT: **warn** (collect messages), do not throw (default).

### Tests (fixtures only)

1. `set` mass on named PART.  
2. `insertPair` adds category.  
3. `deletePair` removes description.  
4. `deleteNode` removes PART.  
5. Original tree unchanged after apply.  
6. Zero-match EDIT produces warning, tree unchanged for that op.  
7. Two patches sequential: second sees first’s edits.

### Placement

`data/Patch/` preferred. Update `data/README.md` with syntax.

### Acceptance

```powershell
cd Periapsis
dotnet test Periapsis.sln
```

No install.

---

## Stretch (at most one)

**A.** `op = multiply` numeric value (parse double, multiply, write back invariant).  
**B.** CLI `--mode loc` key count from install dictionaries.  
**C.** `needsMod = id` skip patch if id not in a provided enabled-mod set.

---

## Out of scope

- Full ModuleManager dialect  
- Wildcard select / regex  
- Plugin DLL loading  
- Unity  
- Stock body catalogue  
- Residual `.mu`  

---

## When finished

Update **`STATUS.md`**. Stop for a new `NEXT.md`.

---

## Human hand-off

```text
Working directory: Periapsis repo root
Instruction: Follow NEXT.md only.
git log -1 --oneline
```
