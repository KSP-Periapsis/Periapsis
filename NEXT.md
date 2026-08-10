# NEXT — implementer brief (clean-room)

**Audience:** implementer working **only** in this `Periapsis` git repository.  
**Orchestrator:** separate session.  
**Previous:** free-play sandbox F5 — **accepted** (`STATUS.md`; 98 data + 261 sim green). F1–F5 complete.

**Direction:** Unity integration track — see **`UNITY.md`**.  
This brief is **U1: content root service** (engine-agnostic). **No Unity Editor project required this brief.**

**Policy already recorded:** ADR-015 + `UNITY.md` U0 (read install **in place**; no wholesale copy).

**No stretch goals** — required tasks only.  
**No** missions, career, science, or GameData copy/extract wizards.

---

## Hard constraints

1. Work **only** inside this repository. Do not browse parent directories for decompiled sources.
2. Use existing projects, `docs/`, `content/`, `UNITY.md`, `SANDBOX.md`, this file, `README.md`, `STATUS.md`.
3. No decompiled / reconstructed game sources.
4. **No hardcoded** machine-specific install paths.  
5. **Never write** into a reference install.  
6. **Never commit** game bytes or a copied GameData tree.  
7. Naming: `docs/06-terminology.md` — UI/docs strings say “reference install” / “game data folder,” not trademarks.  
8. Keep **all existing tests green**.  
9. Prefer small commits.

---

## Gaps this brief targets

| Gap | Deliverable |
|---|---|
| Install path only ad hoc CLI | Shared **content root** API + user settings file |
| No validate-before-use | `GameData` (or documented markers) check |
| Demo vs install unclear | Explicit **demo-only** vs **install+demo** modes |
| Headless can’t use saved path | Optional `--install` + settings load |

---

## Already done (reuse)

| Area | Location |
|---|---|
| Path-as-argument tooling | Validate, Headless content walk-up |
| Synthetic `content/` | demo bodies/parts/craft/resources |
| ADR-015 / `UNITY.md` | policy + phase table |
| Free-play Headless | complete F1–F5 |

---

## Primary task A — content root model **[required]**

Add an engine-agnostic API (prefer `data/` or a small new project under `data/` / `host/` — keep **zero** Unity references), e.g.:

```text
ContentRootSettings  // paths + mode
ContentRootResolver  // resolve demo dir, optional install dir
InstallValidator     // read-only checks
```

Requirements:

1. **Demo root:** resolve committed `content/` (walk-up from cwd/assembly like Headless already does, or explicit).  
2. **Install root (optional):** absolute path to reference install; must not be required for demo-only.  
3. **Validation** (install present):  
   - path exists and is a directory;  
   - contains a `GameData` directory (case sensitivity: document OS behaviour; on Windows accept `GameData`).  
   - clear error codes/messages if missing (no throw of opaque exceptions for “wrong folder”).  
4. **Read-only:** API must not offer write helpers into install; document “install is read-only.”  
5. **No copy/extract** methods in this API.

**Tests** (use temp dirs; never require a real game install on the machine):

1. Demo root resolves when `content/demo-bodies.cfg` is findable.  
2. Temp dir **without** GameData → validation fails with clear reason.  
3. Temp dir **with** empty `GameData/` → validation succeeds (structure only this brief).  
4. Null/empty install → demo-only mode OK.

---

## Primary task B — user settings persistence **[required]**

1. Store optional install path in a **user-local** settings file (not under the git repo).  
   - Prefer OS app-data style path, e.g. `%AppData%/Periapsis/content-root.json` (Windows) / equivalent via `Environment.GetFolderPath(ApplicationData)`.  
2. Schema (JSON is fine): install path string, maybe schema version.  
3. Load/save API; missing file = demo-only defaults.  
4. **Never** write settings into the reference install.  
5. Tests: save to a **temp** settings path (inject path for testability); reload round-trip.

---

## Primary task C — Headless wiring **[required]**

```text
dotnet run --project tools/Headless -- --steps 3 --dt 1
# demo-only (unchanged default)

dotnet run --project tools/Headless -- --install "C:\path\to\reference-install" --steps 1
# if install invalid → clear error, non-zero exit (need not load stock craft yet)

dotnet run --project tools/Headless -- --clear-install-settings
# optional but useful: delete saved path
```

| Flag | Meaning |
|---|---|
| `--install <path>` | Use this install root for this run; optionally **save** to settings (document: save by default **or** `--save-install` — pick one, test it). |
| `--demo-only` | Ignore saved install for this run. |
| `--print-content-roots` | stderr: demo path, install path or `(none)`, validation result. |

Rules:

1. Default free-play demos stay working with no install.  
2. Invalid `--install` → fail fast (this brief does **not** require loading stock parts).  
3. Valid install → print roots OK; stock load is **U4**, not this brief.

**Tests:**

1. `--print-content-roots` in demo-only shows demo path and no install (or none).  
2. Temp fake install with GameData + `--install` validates OK.  
3. Existing Headless smoke tests still pass without new flags.

---

## Primary task D — docs + roadmap **[required]**

1. Short `data/README.md` or content-root section: settings location, flags, read-in-place policy.  
2. Root `README.md`: one paragraph + link to `UNITY.md`.  
3. `UNITY.md`: mark **U1** done when finished; U0 already done.

---

## Acceptance

```powershell
cd Periapsis
dotnet test Periapsis.sln
dotnet run --project tools/Headless -- --print-content-roots --steps 0
# or --steps 1 if steps 0 disallowed
dotnet run --project tools/Headless -- --demo-only --steps 2 --dt 1
```

---

## Out of scope

- Unity Editor project (U2)  
- Path picker GUI (U3)  
- Loading stock PART/mu from install (U4)  
- Derived cache (U5)  
- Copy/extract GameData  
- Missions / career / science  

---

## When finished

Update **`STATUS.md`**. Update **`UNITY.md`** U1 row. Stop for a new `NEXT.md`.

---

## Human hand-off

```text
Working directory: Periapsis repo root
Instruction: Follow NEXT.md only. Plan: UNITY.md (U1 content root). Free-play sandbox is complete; do not add missions.
git log -1 --oneline
```
