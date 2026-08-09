# NEXT — implementer brief (clean-room)

**Audience:** implementer working **only** in this `Periapsis` git repository.  
**Orchestrator:** separate session.  
**Previous brief:** simple thermal heating — **accepted** (`STATUS.md`; 65 data + 161 sim green).

---

## Hard constraints

1. Work **only** inside this repository. Do not browse parent directories.
2. Use only existing projects, `docs/`, this file, `README.md`, `STATUS.md`.
3. No decompiled / reconstructed game sources.
4. No hardcoded install paths (fixtures for primary; optional `--root` only for stretch).
5. Naming: `docs/06-terminology.md`, `docs/CONTRIBUTING.md`.
6. **Do not** implement commercial Lingoona grammar. Positional substitution only (`docs/10` / `docs/01` §4.5).
7. Keep **all existing tests green**.
8. Prefer small commits.

---

## Already done

Data + sim stack is broad (craft, world, thermal, aero, orbit).  
This brief is **localization data-layer** for UI/content strings — no Unity UI yet.

### Read

1. `docs/01-config-container-format.md` §4.3–§4.5 (autoLOC refs, dictionary structure, escapes, `<<n>>` markup)  
2. `docs/10-presentation-layer.md` §1.7 (localization contract)  
3. Existing `ConfigParser`

---

## Primary task — localization dictionary + format

### 1) Load dictionary **[required]**

From text (snippet or full file shape):

```text
Localization
{
	en-us
	{
		#autoLOC_1 = Hello
		#autoLOC_2 = Value <<1>> and <<2>>
	}
}
```

```text
LocalizationDictionary
  Load(text) → dictionary
  // languages: map lang code → (key → raw value string)
  Lookup(lang, key) → string?
  Format(template, args[]) → string
```

Rules:

- Language node names may contain hyphens (`en-us`).  
- Keys may start with `#`.  
- On load, apply value escapes from `docs/01` §4.4: at least `\n`, `\t`, `\"` (and `\uXXXX` if straightforward).  
- Missing key → return null or the key itself — **document**; prefer return key with a bool `found` or separate TryLookup.

**Tests:**

1. Lookup existing key.  
2. Missing key policy.  
3. Escape `\n` becomes newline in stored/display value.  
4. Multiple languages: only requested lang used.

### 2) Positional format **[required]**

`Format(template, args)`:

- Replace `<<1>>` … `<<n>>` with `args[0]` … (1-based index as in docs).  
- Leave unknown `<<…>>` (grammar tags like `<<g:…>>`) **unchanged** or strip to empty — **prefer leave unchanged** so English still readable.  
- No Lingoona evaluation.

**Tests:**

1. `Value <<1>>` + `["A"]` → `Value A`.  
2. Multiple placeholders.  
3. Grammar-like `<<g:2,1>>` remains in output.  
4. Missing arg index → leave placeholder or empty (document).

### 3) Resolve content strings **[required]**

Helper:

```text
Resolve(lang, valueOrAutoLoc, args?) 
// if value looks like #autoLOC_… lookup then format; else return value (then format if args)
```

**Test:** raw `#autoLOC_1` resolves; plain `Hello` passes through.

### 4) Placement

Prefer `data/Localization/` (data layer). No sim dependency required.

Update `data/README.md`.

### Acceptance

```powershell
cd Periapsis
dotnet test Periapsis.sln
```

No install for primary.

---

## Stretch (at most one)

**A.** CLI `--root --mode loc`: load `GameData/**/Localization/dictionary.cfg`, report language codes + key count (read-only).  
**B.** Wire export `sit` from `OrbitSituation` on world write-back.  
**C.** Solar term on thermal (prior thermal stretch).

---

## Out of scope

- Full Lingoona / gender agreement  
- Unity UI  
- Font rendering  
- Patch language  
- Stock body catalogue  
- Residual `.mu`  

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
