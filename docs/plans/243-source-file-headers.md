# 243-source-file-headers.md — Copyright and licence line in every source file

**Status:** DONE (2026-10-14). Every project-authored source file carries the two-line header; a test enforces it.
Decisions were all settled in the backlog stub (2026-10-13): header text, fixed year 2026, analysis tools excluded,
enforcement by test plus the `AGENTS.md` hard rule. Not a licence change: Apache-2.0 stays (ADR-005).

## What changed

- **Header** `// SPDX-License-Identifier: Apache-2.0` and `// Copyright 2026 Onack and the Periapsis contributors`
  (`#` for `.ps1`/`.sh`/`.py` and `.githooks/*`), on line 1; after a UTF-8 BOM (kept) and after a `#!` line; above any
  existing top comment or `#pragma`; line endings follow each file.
- **Scope:** tracked `.cs`/`.shader`/`.cginc`/`.hlsl`/`.ps1`/`.sh`/`.py` and `.githooks/*` under `sim/`, `data/`,
  `tests/`, `tools/`, `unity/`, `.githooks/`; excluding `bin/`, `obj/`, `unity/Library/`, `unity/Temp/`,
  `unity/Assets/TextMesh Pro/` and `docs/analysis-tools/`.
- **Counts (re-measured on `main`, 2026-10-14):** 856 files in scope; 48 already headed (new files since 2026-10-13
  follow the rule); 808 headed by this pass (806 UTF-8, 2 in a legacy single-byte encoding prefixed as ASCII bytes:
  `sim/Aero/VesselAeroSampler.cs`, `tests/Periapsis.Sim.Tests/DecouplerSplitTests.cs`). A second run changed 0 files.
- **Test** `tests/Periapsis.Data.Tests/SourceHeaderTests.cs`: walks up to `Periapsis.sln`, checks every in-scope file
  past BOM and shebang, and reports `N of M files lack the header` with the paths.
- **`NOTICE`:** a line on the per-file header, and the bundled third-party content (TextMesh Pro package content under
  the Unity Companion License, Liberation Sans under the OFL, EmojiOne sprites under their attribution file).
- **Living docs:** the six `file.cs:NNN` citations in `00-project-plan.md` and `19-camera-and-origin-contracts.md`
  moved down by 2. Citations in finished plans record their time and were left alone.
- **`.git-blame-ignore-revs`:** added in a follow-up commit naming this plan's squash commit on `main` (the squash
  creates the hash, so it cannot be named in the same commit).

## Verification (2026-10-14)

| Check | Result |
|---|---|
| Diff shape | 808 files, 1,620 insertions; the 4 "deletions" are BOM lines re-shown with the header after the BOM |
| TextMesh Pro untouched | 0 files under `unity/Assets/TextMesh Pro/` changed |
| Header test passes; fails without a header | Passes (1/1); with the header removed from `sim/Bodies/BodyRecord.cs` it failed, then the file was restored |
| Unity compiles (comments before `Shader "…"` and `#pragma`) | 13 project shaders, 0 errors; C# recompiled without errors |
| Tests | Data 816/816, Sim 2,389/2,389 |

The insert script was kept out of the product (scratch only), as the stub asked.
