# 1463 task: EVA construction follow-ups

Branch `1463-eva-construction-followups`. Quick tier plus targeted tests, 0 new warnings, no plan number in file names.

- [x] Investigate the "placeholder box": harness reads what an attached part is drawn as (`ScienceCheck.Construction.cs`, `UseOtherNodes`, `DrawnAs`). No placeholder found (181 of 181 storable parts draw their model).
- [x] `ConstructionSurfaceKey`, `SurfaceHitTowardPerson`, surface routing in `AttachPart`, `PlanJoin` for place and move, part-window actions `attach:<slot>:surface`, `moveto:surface`.
- [x] 3 Sim tests in `EvaConstructionTests` (test part `test.patch`, drag-cube boxes on the test pod and tank).
- [x] Harness: strut on the cockpit's surface through the real window; all storable parts on a surface read back as drawn models.
- [x] Docs: 1460 plan, `00-project-plan.md`, `godot/README.md`, inventory step 9.
