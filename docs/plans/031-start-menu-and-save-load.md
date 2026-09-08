# 031-start-menu-and-save-load.md — Start menu, and saving/loading a game

> **Status: skeleton.** Headings and seed material only. Whoever picks this up writes the plan
> proper — read `docs/plans/how-to-implement-a-plan.md` first, then fill the sections below and
> write the companion `031-start-menu-and-save-load-task.md` before any code.

## Goal

*(One paragraph, user-visible terms. Roughly: the game opens on a start menu rather than dropping
straight into a scene; from there a player starts a new game, resumes, or picks a saved game, and can
save their progress and come back to it later.)*

## Problem

*(What exists now. Seed observations, to be verified rather than trusted — they were noted in passing
during plan 030 and are not the product of investigation.)*

- Entry today goes `PathPicker → LoadingScene → WorldScene`, with `EditorLaunchHandoff` carrying a
  single `WorldEntryIntent` struct consumed once by `DemoFreePlayHost.Start()`. There is no menu and no
  notion of a *game* to resume — the loader always hands off to the space centre.
- `LoadingSceneManager.Start()` routes to `PathPicker` when no install root is configured. A start menu
  changes what "first run" means, so the relationship between menu, path picker and loader needs
  deciding rather than inheriting.
- The vessel editor already saves and loads **craft** (`EditorSaveLoadUI`), which is a different thing
  from saving a *game*. Worth reading for its conventions before inventing new ones.
- `docs/plans/006-async-loading-scene.md` records why the loading scene exists and what it promised;
  the entry-flow decisions there are the ones this plan revisits.

## Solution

*(Architectural level. Some questions this plan has to answer explicitly:)*

- What a save actually contains — vessels, universal time, orbits, craft files, career-ish state — and
  what the on-disk format is. The `.sfs`/`.craft`/`.loadmeta` format is already specified in `docs/`;
  decide whether Periapsis writes its own format or something compatible, and say why.
- Where saves live. They are **not** cache — they are the player's data and must never sit under the
  cache root, which advertises itself as safe to delete. Pick a separate, product-named location and
  state it.
- How the start menu, install-path picking and the loader compose. A save must be loadable without
  re-running work the loader already does.
- Whether the sim already exposes a serialisable session state, or whether that has to be built.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| *(to be filled)* | | |

## Implementation Order

*(to be filled)*

## Verification

*(to be filled. Note: anything visual or in-Editor cannot be delegated — see
`how-to-implement-a-plan.md`. A save/load plan also wants a round-trip invariant asserted against
something independent of the serialiser: load a saved game and compare state to what was saved, not to
what the loader recomputed.)*

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Save-format churn breaks a player's existing saves | **High** | A save is not reconstructible, unlike every cache in plan 030. Versioning and a refusal-to-guess policy on unknown versions belong in the design, not as an afterthought |
| *(to be filled)* | | |

## Future Enhancements

*(to be filled)*
