# Task 1596: DMagic's anomaly, asteroid and seismic modules

- [x] `ScienceModuleRules` made partial; `ScienceModuleRules.World.cs`: `near-anomaly`, `chord-scan`, `seismic-*` rules, `SeismicScore`, `ChordShare`, `AnomalyKey`.
- [x] `DemoFreePlaySession.ScienceRules.cs` and the call sites in `ScienceViewFor`, `SituationRefusal` (vessel parameter), the run refusal, the preview and `RunExperiment`.
- [x] `DMagicScienceModules`: four definitions (a rule made from the module's node for the seismic pair), notes, compatibility note.
- [x] Tests: `ScienceWorldRulesTests` (3 quick), `DMagicScienceTests` (registration, census now 36 of 36, new install test: anomaly scanner refuses on the pad, hammer alone files 24 = 20 x 3 x 0.4).
- [x] `docs/43-mod-compatibility.md` and `docs/42-modding-surface.md` regenerated; stub and plan 1476 updated.
- Not built: see section 3 of the plan.
