# 403 task - crew interiors and the first-person view

Read `docs/plans/403-crew-interiors.md`, `AGENTS.md`, `docs/30-crew-figure.md` (§7, §11), `docs/23-axes-and-handedness.md` §1, plans 348 and 352. Branch `403-crew-interiors`. Godot head plus `data/` and `sim/`; Unity is frozen (no `unity/` edits). Install content is read at run time only: never commit or copy it.

## Blocks

1. `data/Interior`: `InternalSpaceDefinition`, `InternalPropDefinition`, `InternalSpaceCatalogue`, `InteriorFrame`; `InternalSpace403Tests`, `InternalFrame403Tests`.
2. `sim/Presentation/IvaRules.cs`; `IvaRules403Tests`; `camera.cycle_iva` in `InputActionCatalog`.
3. Godot `Iva/InteriorNodes`: models, props, seats by name, lamps; picture of the Mk1 Command Pod's room to fix the frame.
4. Godot `Iva/IvaView`: the key, enter and leave, camera override, mouse look, exterior hidden, figures seated, head hidden.
5. Harness `iva`; pictures of the Mk1 Command Pod, Mk1 Cockpit, Mk1-3 Pod; costs; coverage over all crewed parts.
6. Docs (`docs/32`), backlog stub, full `dotnet test` once, guarded squash merge.

## Rules to keep

- Spaces and props are read from the install when first looked at, never at start-up. The reader takes the GameData folder as an argument. `[P]` stays `[P]`: the room-to-part turn is measured, not stated.
- Build only on entering; free on leaving. Do not touch `unity/`.
- Harness runs: normal quality for screenshots only, temp saves, content settings and game settings; one launch at a time, every process exits.

## Checklist

- [x] 1 reader and tests
- [x] 2 rules and tests
- [x] 3 interior nodes
- [x] 4 the view
- [x] 5 harness, pictures, costs, coverage
- [x] 6 docs, full test, merge
