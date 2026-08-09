# STATUS — implementer report

**Brief:** `NEXT.md` (localization dictionary + format)  
**Date:** 2026-08-09  
**Prior:** simple thermal heating accepted  
**Orchestrator:** primary acceptance **OK** (2026-08-09) — 76 data + 161 sim green; next brief is minimal config patch engine.

## 1. Paths added/changed

### Added

| Path | Role |
|---|---|
| `data/Localization/LocalizationDictionary.cs` | Load, lookup, Format, Resolve, Unescape |
| `tests/.../LocalizationDictionaryTests.cs` | keys, escapes, multi-lang, format, resolve |

### Changed

| Path | Change |
|---|---|
| `data/README.md` | localization section |
| `README.md` | status row |

### Policies

- Missing key: `TryLookup` → false + return key; `Lookup` → null.
- Escapes on load: `\n`, `\t`, `\"`, `\\`, `\uXXXX`.
- `<<n>>` 1-based positional; grammar tags left unchanged.
- Missing arg index → leave `<<n>>` placeholder.
- No Lingoona evaluation.

## 2. How to test

```powershell
cd Periapsis
dotnet test Periapsis.sln
```

No install.

**Counts:** data 76 + sim 161 = **237** (prior 65 data + 11 loc tests).

## 3. Doc gaps

| Topic | Doc ref | Note |
|---|---|---|
| Lingoona grammar | docs/01 §4.5 / 10 | Explicitly out of scope. |
| Multi-file dict merge | — | Single text load only. |

## 4. Skipped

- Stretch A (CLI `--mode loc`)  
- Stretch B (sit from OrbitSituation)  
- Stretch C (thermal solar)  

Primary acceptance only.
