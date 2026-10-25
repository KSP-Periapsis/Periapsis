# 640 - Contracts batch: first launch, explore order and stars, tourists in the editor, tracking harness

**Reports (owner, 2026-10-24):** (1) "Jumping off a craft at the launch pad counts as launching a craft for the first milestone mission." (2) "How is 'Explore Moho' a 1-star mission?" (3) "Explore Mun and Minmus should come before [Moho]." (4) "I have no way of assigning a tourist to a seat, it defaults to only the professions." plus "When you click a seat, a list would be better than clicking for each next item." (5) record that 2- and 3-star contracts stay unlocked at the first home orbit "for now". (6) the tracking harness reported five failures in plan 627's rename editing.

## Diagnosis and change

1. `ObserveMilestones` fired Launch for any vessel at home in flight, and a person on foot (`IsPerson`) that jumps is "flying". Now Launch needs a vessel (not a person) at home that was seen on the ground (pre-launch on the pad, landed on a runway) and is now flying, or one found in space. `ContractEngine._groundedAtHome` is not saved.
2. Explore contracts were all `Trivial`. `[H]` (the install has no per-body tier, only the reward factor the pay already uses): home 1 star, a moon of the home body 2, any other body 3 (`ContractEngine.ExplorePrestige`). `ContractBodyInfo` gained `ParentName`.
3. `ContractEngine.ExploreOrder`: the home body's moons first, then the others in the world's order `[H]`. Existing saves: `EnsureProgressOffers` (run by every tick) withdraws an unaccepted Explore offer for a step the chain is not at and offers the right one; accepted ones stay.
4. The editor's crew list was read from the saved roster; a tourist of an accepted tour lives only in the live roster until a save. `VesselEditor.LiveRoster` (the hub's session roster) is used first. The default fill no longer seats tourists (the original's default crew is the professions; a tourist sits only when chosen). A tourist cannot go outside (`EvaRefusal`) and does not count towards a command module's minimum crew for control. `EditorCrewAssignment.Options` and `Set`; `EditorCrewWindow`: pressing a seat shows a list (default, professions with trait and level, tourists, empty) in place of the seat list; a pick sets the seat.
5. The decision is in `docs/36` and plan 588.
6. `-harness tracking` failed five rename checks (and a flag one and three layout ones) on `origin/main` too: plan 627 turned the in-place rename edit into the shared dialog (`RenameDialog`), the checks still looked for the old edit field. They now drive the dialog (click on the name, Rename button, Enter, OK, Escape, a flag's plaque box). The three layout failures were real: the info panel (plan 344's type selector made it taller) overran a 648 px window over the body strip and the warp bar; it now scrolls when it would not fit above the body strip.

## Checks

Sim tests `Contracts640Tests` (launch by a person, by a vessel, from a runway; chain order and stars; the offered contract's rating; the seat list's order, tourist pick, default fill). `-harness tracking` passes its rename and layout checks. The Vessel editor staging harness takes the seat list path and a picture of it (`editor-crew-pick.png`).
