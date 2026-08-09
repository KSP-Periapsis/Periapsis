# STATUS — implementer report

**Brief:** `NEXT.md` (minimal `.craft` document model)  
**Date:** 2026-08-09  
**Prior:** relative phase + Hohmann wait + sibling SOI accepted  
**Orchestrator:** primary acceptance **OK** (2026-08-09) — 53 data + 124 sim green; next brief is PART catalogue + craft CLI.

## 1. Paths added/changed

### Added

| Path | Role |
|---|---|
| `data/Craft/CraftDocument.cs` | parse header + PART list; link groups; write-back |
| `data/Craft/CraftPart.cs` | part id, pairs, links, attN, pos/rot, child nodes |
| `data/README.md` | data-layer craft support level |
| `tests/.../CraftDocumentTests.cs` | fixtures: 1-part, links, empty values, round-trip |

### Changed

| Path | Change |
|---|---|
| `README.md` | status row |

### Policies

- Reuses `ConfigParser` / `ConfigWriter` (no second parser).
- Zero `PART` → empty list (no error). Missing `part` key on a PART → throw.
- `GetPartName`: strip trailing `_` + digits only.
- Empty pair values preserved; duplicate `link` / `attN` kept in order.
- Structure only — no flight spawn, attachment math, or editor.

## 2. How to test

```powershell
cd Periapsis
dotnet test Periapsis.sln
```

No install.

**Counts:** data 53 + sim 124 = **177** (prior 44 data + 9 craft tests).

## 3. Doc gaps

| Topic | Doc ref | Note |
|---|---|---|
| Craft → flight spawn mapping | `docs/01` §12.6 | Behavioural; later brief. |
| Attachment / symmetry rules | — | Out of scope. |

## 4. Skipped

- Stretch A (CLI parse all stock Ships)  
- Stretch C (save-style PART schema)  
- Stretch B partially covered: structural write + re-parse tests included  

Primary acceptance only.
