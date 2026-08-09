# NEXT — implementer brief (clean-room)

**Audience:** implementer working **only** in this `Periapsis` git repository.  
**Orchestrator:** separate session.  
**Previous brief:** relative phase + Hohmann wait + sibling SOI — **accepted** (`STATUS.md`; 124 sim + 44 data green).

---

## Hard constraints

1. Work **only** inside this repository. Do not browse parent directories.
2. Use only existing projects, `docs/`, this file, `README.md`, `STATUS.md`.
3. No decompiled / reconstructed game sources.
4. No hardcoded install paths. Optional `--root` only for stretch A.
5. Naming: `docs/06-terminology.md`, `docs/CONTRIBUTING.md`.
6. Keep **all existing tests green** (data + sim).
7. Prefer small commits.
8. This brief is **data-layer craft structure**, not full editor UI or flight spawning.

---

## Context

Orbital/physics sim is in good shape. Next product gap toward **M2 (editor / craft)** is reading vessel files.

### Read

1. `docs/01-config-container-format.md` §3 (tree), §10.1 (`.craft` root pairs + depth), §12.6 (`.craft` header + PART shape)
2. Existing `data/Config/*` parser/writer — **reuse**, do not fork

---

## Primary task — minimal `.craft` document model

### 1) DTOs **[required]**

```text
CraftDocument
  Header: ordered list of file-scope pairs (or typed fields you document)
  Parts: ordered list of CraftPart

CraftPart
  PartName / raw `part` value (e.g. mk1pod.v2_4292451412)
  Pairs: all key → ordered values (or retain full element list)
  Child nodes: MODULE, RESOURCE, etc. as opaque ConfigNode subtrees if easy
```

Minimum typed conveniences (parse from pairs when present):

| Key | Use |
|---|---|
| `part` | required identity string |
| `pos` / `rot` | optional Vec3 / quaternion doubles if present |
| `link` | **ordered list** of linked part id strings (duplicate keys) |
| `attN` | ordered list of raw strings (do not fully parse attachment math yet) |

Header: preserve at least `ship`, `version`, `type`, `size` when present; keep unknown header pairs.

### 2) Parse API **[required]**

```text
CraftDocument.Parse(text) → CraftDocument
CraftDocument.Parse(ConfigFile/tree) → CraftDocument
```

- Uses existing config parser.  
- File-scope pairs then `PART` nodes (`docs/01` §12.6).  
- Empty values preserved.  
- Round-trip optional but valuable: write back via ConfigWriter to a tree that re-parses with same part count and link multiset.

### 3) Graph helpers **[required]**

```text
GetPartName(part) → name without trailing _id if pattern is name_digits (document heuristic)
BuildLinkGroups / adjacency: part index → list of linked part tokens
```

**Tests (string fixtures only — no install for primary):**

1. Minimal craft: header + one PART with `part = foo_1` → count 1.  
2. Two PARTS with mutual or one-way `link` lines → ordered links preserved.  
3. Duplicate `link` keys all kept.  
4. Empty `stateString = ` does not drop key.  
5. Malformed: zero PART → empty list or clear error (document).  
6. All prior data + sim tests still green.

### 4) Library placement

Prefer `data/Craft/` (config loaders belong in `data/`).  
`sim` must **not** be required for craft parse tests.

Add `data/README.md` (short) describing craft support level: **structure only**, no flight spawn.

### Acceptance

```powershell
cd Periapsis
dotnet test Periapsis.sln
```

Primary needs **no** `--root`.

---

## Stretch (at most one)

**A.** CLI: `--root <install> --mode craft` — parse all `Ships/**/*.craft` + `GameData/**/*.craft` if any; report pass/fail counts (expect 220 stock ships if path matches docs). Exit 0 if zero parse failures.  

**B.** Write `CraftDocument` → text with `ConfigWriter` and structural equality after re-parse.  

**C.** Extract `PART` `name` from save-style part nodes (different schema) — only if cleanly separated from craft schema.

---

## Out of scope

- Editor UI, attachment snapping rules, symmetry  
- Spawning `RailsVessel` from craft (later brief)  
- Running stock modules / animations  
- Unity  
- Sim feature work (unless a one-line fix)  
- Residual `.mu`  

---

## When finished

Update **`STATUS.md`**. Stop for a new `NEXT.md`.

---

## Human hand-off

```text
Working directory: Periapsis repo root
Instruction: Follow NEXT.md only.
git log -1 --oneline   # should mention craft brief
```
