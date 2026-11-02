# Backlog: mod support queue after plan 1387

Owner, 2026-11-02: support popular mods generically (any public information may be used, including published mod source; never decompile
DLLs; temporary test installs go under the temp folder). Plan 1387 (`../1387-near-future-support.md`) ranks the Near Future follow-ups F1 to F13;
plans 1388 (F0, F1), 1389 (F2, F3) and 1390 (F10, B9PartSwitch) took the first ones. This stub holds the other mods the owner named, in order.

1. **Community Tech Tree: a check, not an implementation.** Data only (a tech-tree config plus ModuleManager patches), CC-BY-NC-SA so never
   shipped. Our tree already reads every patched `TechTree` node (`TechTreeCatalogue.FromDatabase`, plan 625). Install it with CKAN into the temp
   Near Future copy after plan 1388 lands, and check by numbers: the tree's node count, the 210 Near Future patches gated on it apply, every
   part's `TechRequired` resolves.
2. **Contract Configurator: investigation first** (owner: "lots of mods depend on this one"). A plugin whose `CONTRACT_TYPE` nodes carry
   `PARAMETER`, `REQUIREMENT`, `BEHAVIOUR` and `DATA` blocks with its own expression language. A data-driven layer beside our stock contract
   types (plans 421, 790, 1120) would make every contract pack built on it work. Census on a temp copy with it and a few popular packs: which
   parameter/requirement/behaviour types and expression features the packs use, ranked.
3. **SCANsat: last** (owner: "very fun ... brings a lot of new things"). Orbital scanning by sensor type, coverage maps, anomaly and resource
   overlays, its own map windows. Investigation first, like plan 1387.

Visual mods (EVE, Scatterer, Parallax) are out of scope for now (plan 1387 section 7).
