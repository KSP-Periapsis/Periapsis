# 1759 task: KPBS fuel cell, corridor front mesh, harness check

Plan: `1759-mod-kpbs-power.md`.

## Steps
- [x] Copy of the reference install with KPBS 1.6.16, CCK, CRP and ModuleManager 4.2.3 in `C:\tmp\kpbs5-install` (archives from `C:\tmp\mod-kpbs-dl`, SHA-256 checked against plan 1752).
- [x] Fuel cell: the converter's view of the craft (vessel totals correct) and the request path (own tank only: the bug). `KpbsConverterTests`.
- [x] Fix: `NativeModuleProvider.RequestPartResource` takes the own tank first, the rest from the vessel pool; the flow mode reaches the host (NO_FLOW stays in the part).
- [x] Tests: no room above the fill; draws and fills with room; own tank full, charge goes to the pod.
- [ ] Corridor front mesh: attachment feed from the sim to the host's nodes, stock neighbours included; per-part hidden model objects in the render snapshot; hidden by name on the head. Not started (see the plan's Outcome 2).
- [x] Harness `-mods-kpbs-power`: the pod's charge drained first; charge rises 243.50 to 247.00 and stops at the fill line; window picture.
- [ ] Corridor screenshots with and without an attachment: waits for the item above.
- [x] Known-bugs: fuel cell entry deleted; corridor entry rewritten with the measured causes. Compatibility row updated.
- [x] Quick tier (three `Passed!`), Godot head 0 warnings.
