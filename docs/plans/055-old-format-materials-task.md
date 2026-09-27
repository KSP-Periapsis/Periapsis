# 055 task — old-format material decode

Plan: `055-old-format-materials.md`. Read it first. Branch: `055-old-format-materials`. Stop before
committing. C# 9 in `unity/Assets/**`. No float `==`. Report counts with denominators. Record refuted
readings in place, with the reason. Never tune a mapping to make a part "look right" without evidence.

Read before starting: `docs/02-mu-model-container.md` §7 and §9; `data/Model/MuMeshExtractor.cs`
(`TryReadMaterial`, the index-9 branch from 054); `data/Model/ModelExtract.cs` (`MaterialData`,
`MaterialProperty`); `unity/.../MaterialBuilder.cs` (including `ApplyAlphaCutout`);
`tests/Periapsis.Data.Tests/MuAnimationCorpusTests.cs` (the corpus-test pattern and the index-9 test).

### Block 1 — table-driven decode
- [ ] One layout table: shader index → ordered list of (block kind: slot / colour / scalar, Unity
      property literal). Use the plan's layout table. Index 9 moves into it; remove the hand-written
      branch.
- [ ] Words read must equal the payload size for that index. A mismatch is a decode error, never a
      silent skip.
- [ ] Texture index `0xFFFFFFFF` → no texture (null index), not −1 leaking into lookups.
- [ ] `MaterialData` gains a material family (opaque / cutout / transparent / additive / unlit),
      derived from the index (old) or shader name (new).
- [ ] Corpus test: "N of N old-format payloads decoded, 0 unconsumed". Expect 370 of 370.

### Block 2 — falsification
- [ ] Slot validity: every slot index is none or below the file's texture count; scale/offset finite.
      Print counts per index.
- [ ] Bump-slot check: for each slot read as `_BumpMap`, decode its texture's mean RGB (DXT1/DXT5;
      reuse or extract the DXT decode used in the 054 investigation) and count how many look like a
      normal map (blue-dominant near (0.5, 0.5, 1), or DXT5nm). Also count `_MainTex` slots that look
      like normal maps. Print both with denominators.
- [ ] If a role fails a large share, change the reading or mark it refuted in `docs/02`. Do not keep
      a failing reading.
- [ ] Chute test: for Mk25, Mk16-XL, Mk2-R and Mk12-R, the canopy material's `_MainTex` differs from
      the casing material's.

### Block 3 — Unity main texture and family
- [ ] `MaterialBuilder`: bind `_MainTex` by decoded index for both formats. Keep the first-texture
      fallback only when no main slot exists, and log how often it still fires.
- [ ] Family modes: cutout (054 path), transparent (Standard fade), additive/unlit (an unlit shader
      that exists in the project).
- [ ] `powershell -File unity/sync-plugins.ps1`. Unity console clean.
- [ ] **Stop. Ask the user** to check the four chute canopies.

### Block 4 — normal map and emissive
- [ ] Bind `_BumpMap` as a normal map (mind the DXT5nm swizzle; say which convention was used and
      why) and `_Emissive` / `_EmissiveColor` into Standard's emission.
- [ ] **Stop. Ask the user** to check the plan's sample parts (chutes, an index-3 tank, an index-7
      engine, an index-10 window) and a stock new-format rocket for regressions.

### Block 5 — docs
- [ ] `docs/02` §7.2: every index's layout with confidence labels and the measured counts; replace
      "mapped by size only". Any refuted role, in place with its measurement.
- [ ] `docs/00-project-plan.md`: the "shader index → name" item, with evidence.
- [ ] `known-bugs.md`: close "Chute canopy texture wrong on four chutes" once the user confirms.
- [ ] Stop before commit. Hand off with the decode denominator, the slot and bump counts, and what
      the user should look at.
