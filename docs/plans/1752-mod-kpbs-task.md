# 1752 task: Kerbal Planetary Base Systems through the native layer

Plan: `1752-mod-kpbs.md`.

## Steps
- [x] Install KPBS 1.6.16 with ModuleManager, CCK and CRP into `C:\tmp\mod-kpbs-install` from the official release; hashes checked.
- [x] Census: plugin loads, 23 methods blocked, 26 stand-in members missing (`KpbsFromDllTests`).
- [x] Stand-ins for the blocked members (Part highlight, transfer dialog, GameEvents, PartCategorizer/Icon, SaveUpgradePipeline helpers); census now 0 blocked, 0 missing.
- [x] Harness: `editor-part-mods -mods-part-sweep` with the KPBS parts, `-mods` set and native folder enabled: all parts found, craft launched, 0 exceptions, Habitat MK2 window opened.
- [x] Compatibility rows in `sim/Docs/ModCompatibilityNotes.cs`.
- [x] "No part info" and "no external module" fixed (run4): the sweep read vessel index 0 after a Go EVA press; `VesselIndexOfPart` and `PartSweepVessel`; test `A_part_is_found_at_its_new_vessel_index_after_a_crew_member_goes_outside`. All 8 windows open; the habitat's toggle deploys it.
- [x] Known-bugs: the converter inert on the Fuel-cell tank and the landing leg's missing gear toggle are open (the solved entry is removed).
- [ ] Converter on a powered base on the pad, mesh/texture switches, the leg's and airlock's deploy: not run (see the plan's Outcome).
- [ ] `docs/43` table regeneration from a full copy of the mod set.
- [ ] Quick tier and warning count: see the plan's Outcome and the hand-back.
