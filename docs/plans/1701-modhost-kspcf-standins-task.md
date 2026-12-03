# 1701 task: modhost KSPCommunityFixes stand-ins

Plan: `1701-modhost-kspcf-standins.md`.

## Blocks
- [x] `NativeLoadCensus.MethodGaps` (per-method missing references, signature and generic-method aware).
- [x] `ModLoadCensusTests.Kspcf_stand_in_gaps_ranked_per_method` (greedy ranking, `PERIAPSIS_GAPS_OUT`).
- [x] Before census and ranking on the minimal corpus: 1312/1860 compiled, 548 uncompiled.
- [x] Stand-ins: `modhost/Stubs/Assembly-CSharp/CommunityFixes.cs` (new), `UnityEngine.CoreModule/Objects.cs` (`m_CachedPtr`).
- [x] After census: 1359/1860 compiled, 501 uncompiled.
- [ ] Remaining top ranks (existing-class members) - next slice.

## Runs
- Corpus: `C:/tmp/p1701/corpus` (copy of the owner's install GameData folders listed in the plan; read-only source).
- `PERIAPSIS_MOD_CORPUS=C:/tmp/p1701/corpus PERIAPSIS_CENSUS_OUT=... PERIAPSIS_GAPS_OUT=... dotnet test modhost/Tests/Periapsis.ModHost.Native.Tests.csproj --filter "FullyQualifiedName~ModLoadCensusTests"`.
- Known: `Census_sees_base_type_uses_and_the_static_flag` fails over this minimal corpus (no `B9PartSwitch.dll`); it passes on the full corpus.

## Checks
- Quick tier: see the hand-back.
- Build warnings: `modhost/Runtime` no-incremental build reported 0 `warning CS`.
