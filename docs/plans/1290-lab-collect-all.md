# 1290-lab-collect-all.md — "Collect all" on the Mobile Processing Lab

**Status:** DONE (2026-11-01).
**Branch:** `1290-lab-collect-all`
**Fixes:** owner request 2026-11-01: the lab should have a collect all, since a result's Lab button already files data without an EVA.

## Problem
Each result's dialog has a Lab button (`FileIntoLab`), one result at a time. With many experiments aboard that is many dialogs.

## Solution
The lab's part window gets "Collect all" (`ActionScienceLabCollectAll`, `LabCollectAll`, in `DemoFreePlaySession.ScienceLab.cs`). It files every result held outside a lab (every experiment module's result, every other container's stored data) into that lab through the existing `FileIntoLab`/`LabTargetFor`, which gained an optional `onlyLab` so the clicked lab is the target. Same rules as the per-result button: a result the lab already holds or has processed, or that does not fit its storage, is skipped and stays where it is. Crew: like Clean experiments the lab needs its `crewsRequired` aboard (owner: "respect a crew requirement"; the per-result button itself has none, so this is stricter on purpose). A toast reports "N results taken into the lab; M skipped (reasons)". Disabled with the reason when nothing can be taken.

Not done: this is unrelated to the idea stub `backlog/pod-collect-all.md` (pods, not implemented).

## Tests
`Science405LabTests`: collect all files an experiment result, needs crew, reports, then says nothing left; refuses a result the lab already processed. Container-held data uses the same `FileIntoLab` path as the existing dialog test. Harness `science` scenario (lab check) also asserts the button exists; not run (no install here).
