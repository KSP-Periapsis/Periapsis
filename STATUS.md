# STATUS — implementer report

**Brief:** `NEXT.md` (`forbidsMod` + Headless `--thermal`)  
**Date:** 2026-08-10  
**Prior:** undock + SOI report accepted  
**Orchestrator:** awaiting acceptance

## 1. Paths added/changed

### Added

| Path | Role |
|---|---|
| `content/fixtures/forbidsmod-patch.cfg` | `forbidsMod = StockLikePack` fixture |
| `tests/.../HeadlessThermalTests.cs` | thermal requires physics; finite temp |

### Changed

| Path | Change |
|---|---|
| `data/Patch/PatchDocument.cs` | parse `forbidsMod` (same rules as needsMod) |
| `data/Patch/PatchEngine.cs` | skip when any forbidden mod is present |
| `data/README.md` | forbidsMod + interaction with needsMod |
| `tools/Headless/Program.cs` | `--thermal`; synthetic profile; `temp=` lines |
| `tests/.../PatchEngineTests.cs` | forbids present/absent + needs+forbids matrix |
| `README.md`, `content/README.md` | thermal CLI + profile constants |

### Policies

**forbidsMod:** repeated keys and/or comma-list (same as needsMod). Any listed mod in `presentMods` → skip whole patch. With needsMod: all needs present AND no forbid. Empty `presentMods`: needs still skip; forbids-only still apply.

**thermal:** physics-only (`--thermal` without `--physics` → error). Synthetic profile: C=5e4 J/K, Arad=2 m², ε=0.8, Tmax=5000 K, T0=300 K. Sticky overheat: stderr once `thermal: failed T=… max=…` (no crash). Sample lines include `temp=` when enabled.

## 2. How to test

```powershell
cd Periapsis
dotnet test Periapsis.sln
dotnet run --project tools/Headless -- --steps 20 --dt 1 --physics --no-handoff --atmosphere --alt 15000 --thermal --burn-seconds 0
dotnet run --project tools/Headless -- --steps 10 --dt 1 --physics --burn-seconds 5
```

**Counts:** data 98 + sim 231 = **329**.
