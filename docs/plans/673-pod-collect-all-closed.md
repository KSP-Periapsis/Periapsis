# 673 - "Collect All" on a crewed pod: not done, the original has none

**Status:** closed without a feature. Picks up the backlog stub `pod-collect-all` (owner idea, 2026-10-23) and removes it.

## Finding

Open design choices default to the original's behaviour. The install's pods state `ModuleScienceContainer` with `evaOnlyStorage = True`,
`storageRange = 1.3` and the review and store action names, and no `showStatus`. In the original the pod therefore has no "Collect All"; a crew member
takes and stores data by hand on EVA. Only the experiment storage unit (`showStatus = True`) offers "Collect All" (plans 568, 569).
A pod "Collect All" gated by an Astronaut Complex level would be an invention with no counterpart in the install's data, so none is built.

## Already in place

- Plan 598: a storage unit's "Collect All" takes results stored in a pod.
- EVA take and store by hand work at every level.

## Change

Backlog stub and its README row removed. No code.

If the owner later wants the improvement, it is a new owner-labelled design choice: a plan that adds the action to containers with `evaOnlyStorage`,
gated by a building level.
