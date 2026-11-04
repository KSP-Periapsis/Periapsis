# 1475 task - allowRoot

Plan: `1475-allow-root-attach-rule.md`. Done in one branch, `1475-allow-root`.

1. [x] Parse the eighth `attachRules` field (`PartDefinition.AllowRoot`, default true).
2. [x] Refuse such a part as the first part (`Pick`, `PickSubassembly`) with the status line.
3. [x] Refuse it as the new root (`WhyNotRoot`/`ReRoot` with a definition lookup; `VesselEditor.ReRootOn`).
4. [x] `#PERI_ed_cannot_be_the_first_part` in the seven languages (`data/Strings`).
5. [x] Tests: data parse, draft rule, harness `editor-tools` step `AddToolsAllowRoot`.
6. [x] `docs/00-project-plan.md` entry; counts in the plan (6 parts in the install, 6 in the mod copy).
