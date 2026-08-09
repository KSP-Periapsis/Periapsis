# NEXT — implementer brief (clean-room)

**Audience:** implementer working **only** in this `Periapsis` git repository.  
**Orchestrator:** separate session.  
**Previous brief:** minimal `.craft` document — **accepted** (`STATUS.md`; 53 data + 124 sim green).

---

## Hard constraints

1. Work **only** inside this repository. Do not browse parent directories.
2. Use only existing projects, `docs/`, this file, `README.md`, `STATUS.md`.
3. No decompiled / reconstructed game sources.
4. Install path only via `--root` for corpus modes; never hardcode.
5. Naming: `docs/06-terminology.md`, `docs/CONTRIBUTING.md`.
6. Keep **all existing tests green**.
7. Prefer small commits.
8. No Unity / editor UI.

---

## Already done

| Area | Notes |
|---|---|
| `CraftDocument` / `CraftPart` | `data/Craft/` — structure only |
| Config, textures, `.mu` | `data/` |
| Full sim stack | `sim/` |

---

## Primary task — PART catalogue snippet + craft CLI

### Read

1. `docs/01` §5.1 / §7 (`PART` keys: `name`, `mass`, …), §12.6 craft  
2. `docs/13-validation-harness.md` (CLI reporting spirit)  
3. Existing `tools/Validate/Program.cs` modes  

### 1) Minimal part definition **[required]**

From a config **string** or tree representing one `PART { … }`:

```text
PartDefinition
  Name      // required (key name)
  Mass      // dry mass if present (double); optional
  Title     // optional string
  Category  // optional
  // retain full node for later
```

```text
PartDefinition.TryParse(ConfigNode/PART text) → PartDefinition
PartCatalogue.FromConfigFile(text) → all PART nodes in a multi-part cfg file or directory walk helper
```

**Tests (fixtures, no install):**

1. Parse `name` + `mass`.  
2. Missing `name` → fail/empty skip (document).  
3. Multiple PART in one text → list count.  
4. `title = #autoLOC_…` kept as raw string (no localization expand).

### 2) Craft dry-mass estimate **[required]**

Using a `Dictionary<string, PartDefinition>` keyed by **part name** (not instance id):

```text
EstimateDryMass(craft, catalogue) → (totalMass, missingNames[])
```

- For each craft part, resolve `GetPartName(part)` → catalogue.  
- Sum `Mass` when present; collect names missing from catalogue.  
- Do **not** add resource mass unless resource amounts exist on the craft part and you already have densities — optional bonus, not required.

**Tests:** two-part craft + catalogue → expected sum; unknown part listed in missing.

### 3) Validator CLI **[required]**

Extend `tools/Validate`:

```text
--mode craft --root <install>
```

- Find `**/*.craft` under install (at least `Ships/` tree; also GameData if present).  
- Parse each with `CraftDocument`.  
- Report: total, pass, fail (path + message).  
- Exit 0 if fail == 0.  

Optional second mode:

```text
--mode parts --root <install>
```

- Walk `GameData/**/*.cfg`, parse PART nodes (best-effort: may skip non-part cfgs).  
- Report count of PART definitions found + parse errors.  
- Do not fail entire run on a single bad cfg if you can isolate; document policy.

**Unit tests** for CLI optional; **manual acceptance** when human provides `--root` is enough if you document the command. Prefer automated tests with temp craft files for craft mode without full install.

### Acceptance

```powershell
cd Periapsis
dotnet test Periapsis.sln
```

Primary unit tests green without install.  
Document install commands in `tools/Validate` help or README:

```text
dotnet run --project tools/Validate -- --root "<install>" --mode craft
```

---

## Stretch (at most one)

**A.** On `--mode craft`, also report total parts across all crafts + histogram of part counts.  
**B.** Load resource amounts from craft PART `RESOURCE` child nodes into mass estimate using `ResourceDefinitionConfig`.  
**C.** Spawn a single-part `RailsVessel` on a circular orbit from catalogue mass only (smoke) — still synthetic body.

---

## Out of scope

- Attachment rules / editor snapping  
- Full module behaviour  
- Localization dictionary  
- Unity  
- Patch language  
- Closing residual `.mu`  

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
