# NEXT — implementer brief (clean-room)

**Audience:** implementer working **only** in this `Periapsis` git repository.  
**Orchestrator:** separate session.  
**Previous brief:** F4 multi-body free flight — **accepted** (`STATUS.md`; 98 data + 257 sim green).

**Direction:** **Sandbox = free flight** (`SANDBOX.md`). No missions, scenarios, career, science.  
This brief is **F5: session status block** (telemetry only) — **last free-play sandbox row**.

**Unity:** deferred.  
**No stretch goals** — required tasks only.

---

## Hard constraints

1. Work **only** inside this repository. Do not browse parent directories.
2. Use only existing projects, `docs/`, `content/`, `SANDBOX.md`, this file, `README.md`, `STATUS.md`.
3. No decompiled / reconstructed game sources.
4. No hardcoded install paths. Do not write under a game install.
5. Naming: `docs/06-terminology.md`, `docs/CONTRIBUTING.md`.
6. Demo content stays **synthetic** (not stock).
7. Keep **all existing tests green**.
8. Prefer small commits. No Unity.
9. **Do not** add missions, scenarios, career, science, objectives, or “checklist complete” win states.

---

## Gaps this brief targets

| Gap | Deliverable |
|---|---|
| Session facts scattered across flags/samples | One **status** block at start and end |
| Hard to see free-play state at a glance | UT, body, sit, orbit, mass, vessels, mode |
| Sandbox “definition of done” item 7 open | Telemetry-only summary (no objectives) |

---

## Already done (reuse)

| Area | Location |
|---|---|
| `FormatLine` / sample fields | Headless session |
| Mass, body id, situation, SMA/ecc prints | various Headless paths |
| Multi-vessel count, warp, thermal temp | existing flags |
| `SANDBOX.md` definition of done | item 7 = session status |

---

## Primary task A — status snapshot API **[required]**

Add a small pure helper (e.g. `SessionStatus` / `HeadlessSession.FormatStatusBlock`) that builds a multi-line **telemetry** string from the current session, for example:

```text
status:
  ut=12.000 vessels=1 mode=Rails warp=1
  body=2 sit=BoundEllipse
  sma=800000 e=0.0001 alt=200000
  mass=5.9 prop=0.4
```

Required fields (when available):

| Field | Notes |
|---|---|
| `ut` | sim UT |
| `vessels` | World vessel count |
| `mode` | Rails / Physics |
| `warp` | rate (1 if unused) |
| `body` | primary dominant body id |
| `sit` | Landed / BoundEllipse / Escaping / … |
| `sma`, `e` | when on rails / orbit meaningful; omit or `n/a` on pad if cleaner |
| `alt` | above surface when radius known |
| `mass` | wet if known |
| `prop` | optional propellant mass or units if cheap |

Rules:

1. **No objectives, scores, stars, or “mission complete.”** Telemetry only.  
2. Stable key=value (or indented) format for tests.  
3. Does not throw if optional mass/orbit missing — show what you can.

**Tests:**

1. Orbit demo session status contains `ut=`, `body=`, `vessels=`, `mode=`.  
2. After `--decouple-at`, status shows `vessels=2` (or end status after steps).  
3. Surface session shows `sit=Landed` (or Surface) when still on pad.

---

## Primary task B — Headless print at start and end **[required]**

```text
dotnet run --project tools/Headless -- --steps 5 --dt 1
# stderr (or stdout — document): status block once at start, once after last step
```

| Flag | Meaning |
|---|---|
| `--no-status` | Suppress status blocks (default = **print** status). |

Rules:

1. Default **on** for free-play readability.  
2. Start status after session create (and after one-shot placements like `--near-body` / impulsive dv at 0 if those run before the loop).  
3. End status after all steps (and end-of-run actions like save).  
4. Sample `--every` lines can stay as they are; status is the summary envelope.  
5. Document stream: prefer **stderr** for status (keep machine sample lines on stdout) unless you already mix — be consistent and document.

**Tests:**

1. Default run: status formatter called / string non-empty (unit test on helper is enough; optional capture of session method).  
2. `--no-status` path does not require printing (if you expose a flag on session).  
3. Existing tests that parse stdout samples still pass (status on stderr helps).

---

## Primary task C — docs + close free-play list **[required]**

1. README: note start/end status telemetry; `--no-status`.  
2. `SANDBOX.md`: mark **F5 done**; set free-play list header or footer to **sandbox free-play complete** (F1–F5).  
3. Definition of done: check that items 1–7 are satisfied by existing work + F5 (short confirmation blurb in SANDBOX.md).  
4. Do **not** invent career/mission next steps in SANDBOX — “after” rows stay stock µ / joints / Unity etc.

---

## Acceptance

```powershell
cd Periapsis
dotnet test Periapsis.sln
dotnet run --project tools/Headless -- --steps 5 --dt 1
dotnet run --project tools/Headless -- --steps 5 --dt 1 --decouple-at 2
dotnet run --project tools/Headless -- --surface --steps 3 --dt 1
```

Expect status blocks (unless `--no-status`) with coherent telemetry; no objective language.

---

## Out of scope

- Missions, scenarios, science, career, contracts  
- GUI / Unity HUD  
- JSON status file (unless trivial and you want it — not required)  
- Stock body µ, joints, full flowMode  

---

## When finished

Update **`STATUS.md`**. Update **`SANDBOX.md`** F5 + definition-of-done note. Stop for a new `NEXT.md`.

---

## Human hand-off

```text
Working directory: Periapsis repo root
Instruction: Follow NEXT.md only. Sandbox = free flight (SANDBOX.md); no missions/scenarios.
git log -1 --oneline
```
