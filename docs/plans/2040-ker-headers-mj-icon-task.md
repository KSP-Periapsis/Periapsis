# 2040 task: Kerbal Engineer's cut title toggles; MechJeb's rail picture

Plan: `docs/plans/2040-ker-headers-mj-icon.md`.

- [x] Find the cause of the cut KER toggles: the mod's fixed widths measured in the original's font, clipped by the head at the element edge (run `ker3`, `kerElements`).
- [x] Fix in the head: a single line wider than its room is drawn smaller to fit, down to 7 px (`ExternalGuiLayer.FitTextSize`).
- [x] Harness: `GuiControlChecks.CutText` and `kerCutText` for the KER window (run `ker4`: no cut text).
- [x] MechJeb's rail picture: the mod registers `MechJeb2/Icons/MJ2`, loaded and drawn (`railPictures-*` drawn); the picture is the letters, left as the mod's art (owner decision).
- [ ] Owner decision: keep MechJeb's letters picture or use a generic glyph.
- [ ] KER window overlapped by MechJeb's window at the top (plan 2036's placement).
- [ ] Title-strip check of plan 2034 still flags KER's toggles at y 5 (pre-existing).
