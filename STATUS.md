# STATUS — implementer report

**Brief:** `NEXT.md` (U1 content root service)  
**Date:** 2026-08-10  
**Prior:** F5 free-play close-out accepted; Unity track briefed  
**Sandbox free-play:** complete (F1–F5).  
**This brief:** **U1 done** — engine-agnostic content roots + settings + Headless flags.

## 1. Paths added/changed

### Added

| Path | Role |
|---|---|
| `data/Content/ContentRootMode.cs` | DemoOnly / InstallAndDemo |
| `data/Content/ContentRootSettings.cs` | Install path + schema version |
| `data/Content/ContentRootResolver.cs` | Demo walk-up + `ContentRoots` summary |
| `data/Content/InstallValidator.cs` | Read-only `GameData` structure check |
| `data/Content/InstallValidationCode.cs` | Clear error codes (no opaque exceptions) |
| `data/Content/InstallValidationResult.cs` | Validation result DTO |
| `data/Content/ContentRootSettingsStore.cs` | User-local JSON load/save/clear |
| `tests/Periapsis.Data.Tests/ContentRootTests.cs` | Demo resolve, validate, settings round-trip |
| `tests/Periapsis.Sim.Tests/HeadlessContentRootTests.cs` | CLI: print roots, install OK, invalid fail |

### Changed

| Path | Change |
|---|---|
| `tools/Headless/Program.cs` | `--install` (save by default), `--demo-only`, `--print-content-roots`, `--clear-install-settings`, `--settings-path`; demo candidates via resolver |
| `data/README.md` | Content roots section (settings path, flags, read-in-place) |
| `README.md` | U1 paragraph + sample commands |
| `UNITY.md` | U1 row **done**; checklist checked |

### Policies

- **Install is read-only** — no write/copy/extract API.  
- **No hardcoded** machine install path; settings under `%AppData%/Periapsis/content-root.json` (override via env or `--settings-path`).  
- **`--install` saves by default** so Headless and future Unity share the path.  
- **Demo-only** remains the default when no settings / `--demo-only`.  
- Structure validation only (`GameData` present); stock load is U4.

## 2. How to test

```powershell
cd Periapsis
dotnet test Periapsis.sln
dotnet run --project tools/Headless -- --print-content-roots --steps 0
dotnet run --project tools/Headless -- --demo-only --steps 2 --dt 1
# optional fake install:
# mkdir $env:TEMP\fake-install\GameData
# dotnet run --project tools/Headless -- --install "$env:TEMP\fake-install" --print-content-roots --steps 0 --settings-path $env:TEMP\periapsis-test-settings.json
```

**Counts:** data 106 + sim 265 = **371** (0 failed).

## 3. Doc gaps

| Topic | Note |
|---|---|
| Unity path picker UI | U3 |
| Stock PART/mu from install | U4 |
| Derived cache | U5 |

## 4. Skipped

None required. Optional `--clear-install-settings` and `--settings-path` included for operability/tests.

## 5. Stop

U1 complete. Stop for a new `NEXT.md` (likely U2 thin Unity host).
