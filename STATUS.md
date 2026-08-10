# STATUS — implementer report

**Brief:** `NEXT.md` (F5 session status block — telemetry only)  
**Date:** 2026-08-10  
**Prior:** F4 multi-body free flight accepted  
**Orchestrator:** primary acceptance **OK** (2026-08-10) — 98 data + 261 sim green.  
**Sandbox free-play:** **complete** (F1–F5).  
**Next track:** Unity / content root — see `UNITY.md`; brief **U1**.

## 1. Paths added/changed

### Added

| Path | Role |
|---|---|
| `tests/Periapsis.Sim.Tests/SessionStatusTests.cs` | orbit keys, vessels=2 after decouple, sit=Landed on pad, non-empty after steps |

### Changed

| Path | Change |
|---|---|
| `tools/Headless/Program.cs` | `HeadlessSession.FormatStatusBlock`; default start/end stderr print; `--no-status` |
| `SANDBOX.md` | F5 **done**; free-play complete blurb; definition-of-done 1–7 checked |
| `README.md`, `content/README.md` | status telemetry + `--no-status` docs |

### Policies

- **Telemetry only:** no objectives, scores, stars, or “mission complete.”  
- **Stream:** status on **stderr**; sample orbit lines stay on **stdout**.  
- **Default on:** print start (after create / one-shot placements) and end (after steps / save); `--no-status` suppresses.  
- **Format:** indented `key=value` under `status:`; omit/n/a when orbit not meaningful on pad.

## 2. How to test

```powershell
cd Periapsis
dotnet test Periapsis.sln
dotnet run --project tools/Headless -- --steps 5 --dt 1
dotnet run --project tools/Headless -- --steps 5 --dt 1 --decouple-at 2
dotnet run --project tools/Headless -- --surface --steps 3 --dt 1
dotnet run --project tools/Headless -- --steps 2 --dt 1 --no-status
```

**Counts:** data 98 + sim 261 = **359** (orchestrator re-ran: 0 failed).

## 3. Doc gaps

| Topic | Note |
|---|---|
| JSON status file | Out of scope. |
| GUI / Unity HUD | Deferred to UNITY track. |

## 4. Skipped

None required.

## 5. Free-play close-out

SANDBOX F1–F5 and definition of done items 1–7 are satisfied.
