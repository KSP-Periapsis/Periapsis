# 1701: modhost KSPCommunityFixes stand-ins, ranked by the methods each member blocks

Branch `1701-modhost-kspcf-standins` from `origin/experimental-native-modssupport` (ADR-020, experimental branch only). Follows plan 1691,
which found KSPCommunityFixes' uncompiled methods but ranked nothing. Task doc: `1701-modhost-kspcf-standins-task.md`.
Harmony is out of scope (no patching here); MechJeb and SCANsat map files belong to other agents and are not touched.

## Goal
Rank the stand-in members KSPCommunityFixes' methods need by how many methods each one blocks, add the top ones, and show the
uncompiled count before and after.

## Method
- `NativeLoadCensus.MethodGaps(path)` (new): for every method body of a DLL, the game-side references its IL names (member, field,
  type, generic-method specification, type specification) and the game-side types in its signatures (parameters, return, locals,
  a member's signature), each checked by the census's own `Present` test. Metadata and IL tokens only, no bodies kept.
- `ModLoadCensusTests.Kspcf_stand_in_gaps_ranked_per_method` (new): ranks the missing members greedily. Each pick is the member
  that would compile the most methods alone (the methods whose only missing member it is), then the most methods it appears in.
  Harmony members (`0Harmony`) are left out of the ranking. Rows to `PERIAPSIS_GAPS_OUT`.
- Ground truth stays the census (`ModLoadCensusTests`, `census` rows: `UNCOMPILED` lines from the JIT). `MethodGaps` is an
  approximation of what the JIT needs: it blocks 556 methods against the census's 548 (see Outcome for the disagreements).

## Corpus
Minimal copy, read from the owner's install and kept under `C:/tmp/p1701/corpus` (not in the repo): `GameData/KSPCommunityFixes`,
`000_Harmony`, `DMagicOrbitalScience`, `NearFutureElectrical`, `NearFutureSolar`, `ContractConfigurator`, `ModuleManager.4.2.3.dll`.
The census over it gives the same KSPCommunityFixes row as the full corpus did in plan 1691 (321/321 types, 548 uncompiled).

## Stand-ins added
New file `modhost/Stubs/Assembly-CSharp/CommunityFixes.cs` (topic: the members KSPCommunityFixes names): types `Expansions.Serenity.BaseServo`
(`servoInitComplete`), `KSP.UI.Screens.CraftSearch`, `KSP.UI.Screens.Editor.PartListTooltip` (`partRef`),
`KSP.UI.Screens.DebugToolbar.DebugScreenConsole`, `PDebug.Log`, `BaseGameEvent` (`eventName`, `debugEvent`, `eventsByName`,
`EventName`), `UIPartActionGroup`, `OrbitTargeter`, `CollisionManager`, `ManeuverTool`, `PQSCache`, `ModuleSpaceObjectInfo`,
`PartGeometryUtil.disabledVariantGOs`. Plus `UnityEngine.Object.m_CachedPtr` (`UnityEngine.CoreModule/Objects.cs`).
Types are empty classes where only the type name is read; no stock behaviour is run.

## Outcome
Numbers from the census over the minimal corpus (same run settings before and after):

| | before | after |
|---|---|---|
| KSPCommunityFixes methods compiled (census) | 1312 / 1860 | 1359 / 1860 |
| uncompiled | 548 | 501 |
| `MethodGaps` blocked methods (approximate) | 594 incl. 71 Harmony-only | 556 incl. 80 Harmony-only |
| members still missing, not Harmony (ranked) | 523 methods | 476 methods |

Net: 47 more KSPCommunityFixes methods compile. The member ranking's top entries (before) were `UnityEngine.Object::m_CachedPtr`
(7 methods alone), `Expansions.Serenity.BaseServo` (6 alone, 13 in total), `PartListTooltip` (4 alone, 11 in total),
`GameDatabase::flagSwaps`, `PDebug.Log`, `Collider::set_isTrigger`. This slice took the simpler ones that were whole missing types
or one field; `PDebug`, `BaseGameEvent`, `CraftSearch`, `UIPartActionGroup`, `OrbitTargeter`, `PartListTooltip`, `BaseServo` and
`m_CachedPtr` are in. `Collider::set_isTrigger`, `GameDatabase` members, `ConfigNode._values`/`_nodes` and `Part` members were not
taken (they sit on existing stand-in classes in other files, a second slice).

## Not done
- The uncompiled count is 501 after this slice. The ranking has 1495 entries; the top 60 are listed in the gap test output, and
  most of the rest sit on one or two methods. Next: the existing-class members (`GameDatabase`, `ConfigNode`, `Part`, `Collider`, `GameSettings`, `GameEvents`) in their own files.
- `MethodGaps` differs from the census on some methods: 30 the census lists and the analysis misses (a `System.IO.MonoIOStat`-type
  core-library miss, and some runtime-resolved member shapes), 74 the analysis lists and the census does not (mostly Harmony
  transpilers and `ApplyPatches`, where Harmony's stand-in shape differs). The census is the ground truth; the ranking is a guide.
- Harmony (0Harmony) IL-emit members: out of scope by the owner's rule for this plan.
- `Census_sees_base_type_uses_and_the_static_flag` fails over the minimal corpus only because `B9PartSwitch.dll` is not in that
  copy (it passes on the full corpus, which plan 1691 used). Not a regression.
