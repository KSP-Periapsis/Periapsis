# Validation Harness — Contract (Phase 1 §2.4)

**Status:** design contract only. No unified harness binary is required to exist yet; `muprobe` and
`census.ps1` are precursors. Implementation should match this document.
**Derived from:** acceptance bars already proven on the config corpus (`01`), model walker goals (`02`),
project plan §2.4, and `CONTRIBUTING.md` (“zero anomalies across the whole shipped corpus”).
**Deliberately not consulted:** original game validators or decompiled loaders.

---

## 1. Purpose

One entry point that, given a **user-supplied path** to a reference install (or a `GameData` root),
reports whether Periapsis’s format understanding is complete for that tree.

**Success means:** every supported file class is accounted for — parsed cleanly, or explicitly skipped
with a reason — with **zero unexplained failures** for formats that claim corpus completion.

This is the gate for M1 (“data layer proven”) and the long-term CI/nightly check against a local install.

---

## 2. Non-goals

- Does not launch the original game or Periapsis gameplay.
- Does not redistribute or upload install content.
- Does not hardcode install paths.
- Does not require network access.
- Does not fail the run because optional DLC folders are absent — report coverage, don’t demand a
  specific DLC set unless the user passes a profile flag.

---

## 3. CLI contract

```text
periapsis-validate|--harness <command> --root <install-or-GameData> [options]
```

Illustrative command name; final binary may live under `tools/validate` or extend `muprobe`. Behaviour
matters more than argv spelling.

### 3.1 Required arguments

| Argument | Meaning |
|---|---|
| `--root <path>` | Reference install root **or** `GameData` directory. Resolved absolute; must exist. |

### 3.2 Global options

| Option | Default | Meaning |
|---|---|---|
| `--format <list>` | `all` | Subset: `cfg`, `craft`, `sfs`, `loadmeta`, `mu`, `mbm`, `dds-ref`, `ksp`, `audio`, … |
| `--out <dir>` | stdout + optional JSON | Write machine-readable report |
| `--json` | off | Emit summary JSON to stdout |
| `--strict` | off | Treat warnings as failures (e.g. zero-match class empty) |
| `--max-errors <n>` | unlimited | Stop walking a class after n failures (still report counts) |
| `--threads <n>` | host default | Parallel file parse where safe |

### 3.3 Exit codes **[C — contract]**

| Code | Meaning |
|---|---|
| `0` | All enabled format bars passed |
| `1` | One or more format bars failed (parse error, unknown construct, unconsumed bytes where barred) |
| `2` | Usage error (bad path, bad flags) |
| `3` | Internal harness crash (bug in tools, not in game data) |

CI should fail on non-zero.

---

## 4. Format modules and acceptance bars

Each module walks a file set, runs a parser **written from the specs**, and aggregates.

| Module | File set | Pass bar (when format is “complete”) | Spec |
|---|---|---|---|
| `cfg` | `GameData/**/*.cfg` | 0 parse fails, 0 unknown constructs | `01` |
| `craft` | `**/*.craft` under install | same | `01` |
| `sfs` | `saves/**/*.sfs` | 0 fails **except** documented tolerant cases (surplus `}` — `01` §10.2 counts as **pass with warning**) | `01` |
| `loadmeta` | `**/*.loadmeta` | 0 fails | `01` / `08` |
| `mu` | `GameData/**/*.mu` | 0 unknown tags, 0 unconsumed bytes, 0 overshoots — target **702/702**; current documented bar **701/702** with allowlist for `decouplerRadialHDM` only (`02` draft 9) | `02` |
| `mbm` | `**/*.mbm` | header + size close | `03` |
| `tex-ref` | all texture refs in `.mu` | stem-resolve 100% under part dirs | `03` |
| `ksp` | `**/*.ksp` | directory reader success; payload parse optional until `08` complete | `08` |
| `audio` | `**/*.{wav,ogg}` | container readable (standard libs) | `08` |
| `write-rt` | synthetic | optional: W2–W7 from `01` §12 against temp dir | `01` §12 |

### 4.1 Partial formats

If a module is **not** at corpus bar yet, the harness still runs it and prints:

```text
mu: PASS 701/702 byte-exact; FAIL 1 residual (decouplerRadialHDM); UNKNOWN_TAGS 0
```

Exit code `1` if any enabled module is below its **declared** bar in a machine-readable profile:

| Profile | Use |
|---|---|
| `ci-minimal` | `cfg` + `craft` only (fast) |
| `ci-data` | all text + `mu` + `tex-ref` |
| `nightly-full` | everything including `sfs`, `ksp`, `write-rt` |
| `m1-gate` | `cfg` + `mu` + `tex-ref` with mu bar = current known residual allowlist |

Residual allowlists are **explicit file lists** in repo (e.g. `tools/validate/allowlists/mu-residual.txt`),
not silent skips. Removing an allowlist entry is a celebrated event.

---

## 5. Report format

### 5.1 Human summary (stdout)

```text
root: D:\Games\...
profile: ci-data

cfg:      753/753 pass
craft:    220/220 pass
mu:       701/702 pass (1 allowlisted)
tex-ref:  1694/1694 resolved
ksp:      219/228 directory (9 open)

RESULT: FAIL (mu residual allowlist non-empty under profile m1-gate requires empty)
```

### 5.2 JSON summary (stable fields)

```json
{
  "root": "...",
  "profile": "ci-data",
  "ok": false,
  "formats": {
    "cfg": { "total": 753, "pass": 753, "fail": 0, "warn": 0 },
    "mu": {
      "total": 702,
      "pass": 690,
      "fail": 12,
      "allowlisted_fail": 12,
      "failures": [ { "path": "GameData/...", "reason": "unconsumed:28" } ]
    }
  }
}
```

Paths in reports are **relative to `--root`** where possible (portability, fewer accidental mark leaks in
logs).

### 5.3 Per-file detail

Optional `--verbose` or per-failure files under `--out`. Do not dump full mesh payloads by default.

---

## 6. Implementation architecture

```
tools/validate/          (or muprobe modes unified)
  Program → dispatch
  adapters:
    ConfigValidator     // 01
    MuValidator         // 02 / muprobe walk
    TextureRefValidator // 03
    BundleValidator     // 08
  Report.cs
  allowlists/
```

Rules:

- Validators depend on **shared parse libraries** that will become `data/` — avoid two divergent parsers.
- Analysis-only hacks in `muprobe` may remain, but the harness must call the **same** acceptance logic M1
  loaders use once those exist.
- No Unity editor required for `ci-data`.

---

## 7. CI wiring (when repo has builds)

| Pipeline | Command | Expect |
|---|---|---|
| PR | `validate --root $REF --profile ci-minimal` | exit 0; needs secret/path to install or skips with explicit “no root” |
| Nightly | `validate --root $REF --profile nightly-full --json` | artifact JSON |
| Local | developer runs with their install | documented in README |

**Important:** CI machines without a reference install must **skip** install-dependent jobs, not fake
pass. Unit tests on synthetic fixtures run always.

### 7.1 Synthetic fixtures (always-on CI)

Committed under `tools/validate/fixtures/` (project-authored only):

- minimal `.cfg` / `.craft` / tiny `.sfs` trees for parser smoke;
- hand-crafted broken files expecting **fail**;
- write round-trip temps (not committed outputs).

Never commit bytes copied from the copyrighted install.

---

## 8. Relationship to existing tools

| Tool | Role going forward |
|---|---|
| `census.ps1` | Exploratory key/node counts; may feed reports |
| `muprobe` | Deep `.mu` diagnosis; walk mode should become `MuValidator` backend |
| New harness | Orchestrates modules + exit codes + JSON |

Do not delete specialized modes when unifying — thin-wrap them.

---

## 9. Open questions

| # | Question | Settlement |
|---|---|---|
| V1 | Single `dotnet` tool vs PowerShell driver + engines | Prefer one `dotnet` tool for CI |
| V2 | Whether `sfs` surplus-`}` is warn or pass | Spec says pass with warning (`01` §10.2) |
| V3 | DDS decode depth (header only vs full surface) | Header + dimensions enough for harness |
| V4 | Body-catalogue validation module | After `09` Q1 extraction |

---

## 10. Done criteria

| Milestone | Harness bar |
|---|---|
| Spec complete | This document |
| Tooling v0 | `cfg`+`craft`+`mu` modules runnable locally with `--root` |
| M1 | `m1-gate` profile green on stock install (mu allowlist empty **or** explicitly accepted freeze) |
| Ongoing | Allowlist shrinks; never grows without a linked `02` residual entry |

---

## 11. What does *not* require the game running

Implementing and running this harness only needs **filesystem read access** to the reference install
(same as `muprobe` today). No interactive session, no observation runs, no logging injected into the
original game.
