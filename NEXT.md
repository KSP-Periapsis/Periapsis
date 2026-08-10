# NEXT — implementer brief (clean-room)

**Audience:** implementer working **only** in this `Periapsis` git repository.
**Previous:** U2 thin Unity 6 host + sim adapter — **done** (`STATUS.md`; 376 tests green).
**Direction:** Unity integration track — see **`UNITY.md`**.
**This brief:** **U3: first-run path UI + install validation**. Demo free-play fallback; no stock load (U4), no derived cache (U5).

**Policy already recorded:** ADR-001–003, ADR-015, `UNITY.md` U0–U2 (engine = presentation; sim owns float64; install read-in-place).

**No stretch goals** — required tasks only.
**No** missions, career, science, stock PART/mu load, GameData copy/extract.

---

## Hard constraints

1. Work **only** inside this repository. Do not browse parent directories for decompiled sources.
2. Use existing projects, `docs/`, `content/`, `UNITY.md`, `SANDBOX.md`, this file, `README.md`, `STATUS.md`, `data/Content/`.
3. No decompiled / reconstructed game sources.
4. **No hardcoded** machine-specific install paths.
5. **Never write** into a reference install.
6. **Never commit** game bytes or a copied GameData tree.
7. Naming: `docs/06-terminology.md` — UI/docs strings say "reference install" / "game data folder," not trademarks.
8. Keep **all existing tests green** (Headless free-play must not regress).
9. Prefer small commits.
10. **ADR-002:** zero `UnityEngine` types in `sim/` or `data/`. CI/tests must not require the Unity Editor.
11. **ADR-003:** record the exact Unity 6 version string in the project; upgrades are deliberate.

---

## Gaps this brief targets

| Gap | Deliverable |
|---|---|
| No path picker UI in Unity | First-run scene with browse / validate / save / skip |
| No native folder dialog | Windows `FolderBrowserDialog` wrapper (document cross-platform gap) |
| No settings screen | In-game settings to change/clear install path |
| Demo-only fallback not surfaced | UI shows current mode; "Continue Demo-Only" always available |

---

## Already done (reuse)

| Area | Location |
|---|---|
| Content root service | `data/Content/` (`ContentRootResolver`, `ContentRootSettings`, `ContentRootSettingsStore`) |
| Install validation | `data/Content/InstallValidator.cs` (structure check: `GameData` present) |
| Validation result + codes | `InstallValidationResult`, `InstallValidationCode` |
| Headless CLI flags | `--install`, `--demo-only`, `--print-content-roots`, `--clear-install-settings` |
| Unity host + adapter | `unity/`, `sim/Presentation/` (U2) |

---

## Primary task A — native folder picker wrapper **[required]**

Add a cross-platform-aware folder picker under `unity/Assets/Periapsis/Scripts/`:

```text
FolderPicker            // static helper: OpenFolderPanel(title, defaultPath) → string?
```

Requirements:

1. **Windows:** use `System.Windows.Forms.FolderBrowserDialog` (runtime, not Editor).
2. **Other platforms:** return null + log warning (document gap; future: native plugin or third-party package).
3. **No `UnityEngine` in `data/` or `sim/`** — this lives in Unity scripts only.
4. Must work in built player (not just Editor). `System.Windows.Forms` is available in Mono/IL2CPP on Windows.

**Tests:** none (UI glue; manual check in Unity).

---

## Primary task B — first-run path picker scene **[required]**

Unity scene + scripts under `unity/Assets/Periapsis/Scenes/` and `unity/Assets/Periapsis/Scripts/`:

```text
PathPickerUI          // MonoBehaviour: canvas with path display, browse, validate, save, skip
ContentRootService    // MonoBehaviour: loads settings on Start, exposes current roots to other scripts
```

Requirements:

1. **First-run detection:** on Start, load `ContentRootSettingsStore.Load()`. If `InstallPath` is empty → show picker scene. If set and valid → skip to FreePlay.
2. **UI elements (uGUI):**
   - Title: "Periapsis — Reference Install"
   - Current path label (or "Demo-only mode")
   - "Browse..." button → `FolderPicker.OpenFolderPanel`
   - Path input field (editable text, shows selected path)
   - Validation status text (green "Valid" / red error code + message)
   - "Validate" button → `InstallValidator.Validate(path)`
   - "Save & Continue" button → `ContentRootSettingsStore.Save(settings)` → load FreePlay scene
   - "Continue Demo-Only" button → skip to FreePlay without saving
   - "Clear Settings" button → `ContentRootSettingsStore.Clear()` → reset to demo-only
3. **Validation feedback:** auto-validate when path changes (or on "Validate" click). Show `InstallValidationCode` + `Message`.
4. **Scene flow:** PathPicker is the initial scene. After save/skip, `UnityEngine.SceneManagement.SceneManager.LoadScene("FreePlay")`.
5. **No stock load** — this scene only configures the path; it does not read GameData contents (U4).

**Tests:** none (UI scene; manual check in Unity).

---

## Primary task C — in-game settings screen **[required]**

Add a settings overlay accessible from FreePlay (e.g. ESC menu or dedicated button):

```text
SettingsUI            // MonoBehaviour: pause menu with install path config
```

Requirements:

1. **Accessible from FreePlay** — add a "Settings" button to `DebugOverlay` or create a simple pause menu.
2. **Same controls as PathPicker** — browse, validate, save, clear, demo-only fallback.
3. **Apply changes** — after save, reload `ContentRootService` roots (or prompt to restart).
4. **No mission/career UI** — settings is path-only for U3.

**Tests:** none (UI; manual check).

---

## Primary task D — docs + roadmap **[required]**

1. `unity/README.md`: add section on path picker (first-run flow, settings screen, Windows-only folder picker).
2. Root `README.md`: one sentence update on U3 (path picker now available).
3. `UNITY.md`: mark **U3** done when finished; U2 already done.
4. `STATUS.md` when finished.

---

## Acceptance

```powershell
cd Periapsis
dotnet test Periapsis.sln
# plugins sync (no Unity Editor required)
powershell -File unity/sync-plugins.ps1
# Headless still green
dotnet run --project tools/Headless -- --demo-only --steps 2 --dt 1 --no-status
```

Optional (Editor installed): open `unity/` with recorded Unity 6 version → Play PathPicker scene → browse/select folder → validate → save → FreePlay loads.

---

## Out of scope

- Stock PART / `.mu` / texture load from install (U4)
- Derived cache (U5)
- Cross-platform folder picker (Windows-only for U3; document gap)
- Missions / career / science
- Physics mode, warp UI, staging UI (Headless already covers free-play depth)

---

## When finished

Update **`STATUS.md`**. Update **`UNITY.md`** U3 row. Stop for a new `NEXT.md` (likely U4 stock-in-place load).

---

## Human hand-off

```text
Working directory: Periapsis repo root
Instruction: Follow NEXT.md (U3 first-run path UI). Plan: UNITY.md. No orchestrator. No missions.
git log -1 --oneline
```

**Commit policy:** commit + push once at the end (all tasks done, acceptance green), not incrementally.
