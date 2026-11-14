# 1672 task: worktree install lookup, SolarPanelShade warm-up

- [x] Reproduce `ChuteWobble329Tests` 0/6 in a `C:\tmp` worktree with no variables set
- [x] Find the cause (walk-up scans `C:\tmp` siblings, takes a modded copy without `PartDatabase.cfg`)
- [x] `KspCorpus`: linked worktree walks from its main checkout; `Directory.Build.targets` note matches
- [x] `SolarPanelShadeTests`: warm up `BuildBoxes`; run the class alone 5 times
- [x] Class 6/6, quick tier two `Passed!` lines, 0 warnings
