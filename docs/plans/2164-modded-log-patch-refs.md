# 2164: the patch engine's `:NEEDS` precedence and `$..$` lists; B9 tank-type duplicates are the data's own

**Status:** on branch `2164-modded-log-patch-refs` (from `origin/main` at `76995357`). Approved by the owner. Items 10 and 9 of `backlog/modded-startup-log-clean.md`.
**Fixes:** rows 9 and 10 of the backlog stub `modded-startup-log-clean.md` (the other rows stay).

## Problem

### #10 `Patch skipped: FuelTanksPlus/.../FuelSwitch_FS.cfg:254..283 NotApplied:ReferenceUnresolved`

The reference forms themselves resolve: `#$../RESOURCE[LiquidFuel]/maxAmount$` from inside a node the statement creates (`..` is the part), a bare
`#$LF$` (a value of the same node, set earlier in the same body) and `#$../TMP/key$` from a sibling node all worked, and tests now say so.
The skipped lines were the symptom of a different bug. `FuelSwitch_FS.cfg:247` is gated `NEEDS[Firespitter|InterstellarFuelSwitch&!CryoTanks&!ModularFuelTanks&!RealFuels&!FTP_B9PS]`.
`FTP_B9PS` is a pass name the same mod's `FuelSwitch_B9.cfg` defines (`:FOR[FTP_B9PS]`), and that file moves the radial tanks TPtankR01 to R03 to
B9PartSwitch (their `RESOURCE` nodes go). The engine read `|` weaker than `&` (plan 623, docs/40 section 6), so `Firespitter` alone opened the gate, the statement ran on
tanks that had no resources left and its first reference found nothing. Module Manager splits the list at `&` and `,` first and `|` binds tighter:
the list means `(Firespitter or InterstellarFuelSwitch) and not CryoTanks and ... and not FTP_B9PS`, so `FTP_B9PS` closes the gate and the statement does
not run on those tanks (plan 2106 had left this as "owner's call"). Reading it the way its author wrote it is also the only reading under which the mod's own
patch works in the original.

A second, silent fault was found while writing the tests: a value that starts `#$a$,$b$;$c$` (the fuel-switch `resourceAmounts` and `tankMass` lists) substitutes
only the first reference; the rest stayed as literal `$../__TMP/OX$` text. Module Manager scans the whole value after the leading `#` for `$path$`.

### #9 `B9TankSettings: The tank type LiquidFuel already exists` (also LFO, Xenon)

Not the host. B9PartSwitch's loader runs once; the patched config really holds two unconditional definitions of each name: `B9PartSwitch/DefaultTankTypes.cfg` and
`Mk2Expansion/Resources/TankTypes.cfg` both define `LiquidFuel` and `LFO`; Mk2Expansion and Near Future Construction (its patch file) define `Xenon`.
A second pass of the loader would also name `MonoPropellant`, `Battery` and the rest; it names exactly these three (`B9PartSwitchFromDllTests`, plan 1711).
The original game prints the same three lines with this list, so they stay and are listed as kept.

## What changed

- `DialectParser.ParseNeeds`: `,` and `&` split first, `|` joins the terms of one group; `PatchApplier.NeedsOk` needs every group to hold, a group holds when any term does
  (`DialectNeeds.Alternatives` now is the list of groups). The `NeedsOr` construct counts a group with more than one term.
- `DialectParser.ParseReferences`: in a value that starts with `#$`, every later `$path$` is a reference too; `DialectReference` carries `Start`/`Length` and
  `PatchApplier.ResolveReferences` rebuilds the value by position (no text replace).
- Tests (`PatchApply660Tests`, `PatchDialect659Tests`): `References_from_a_temporary_node_read_the_part_the_node_and_its_siblings` (`../RESOURCE[R]/key`, bare same-node
  names, `$..$` lists, `../TMP/key` from a sibling node), `Needs_or_binds_tighter_than_and`, `Needs_and_or_not` updated, the corpus test now holds `Assert.Empty(report.Skips)`.

## Outcome

- `Patch skipped` lines in a modded start-up log (all 60 mod entries of the standard list, `-harness hub`, `PERIAPSIS_MODHOST_NATIVE=1`): 8 distinct lines (16 printed) in the
  owner's baseline on `96bc90a`, **0** after. The corpus test `Corpus_is_patched_with_no_unexplained_skip` (modded install through `PERIAPSIS_MOD_CORPUS`) now asserts an empty
  skip list instead of tolerating FuelSwitch_FS.cfg:254 to 283; it passes (1605 parts, 353 with a B9 switch module, 176 switch modules with a numeric `baseVolume`).
- `B9TankSettings: The tank type ... already exists`: still 3 lines (LiquidFuel, LFO, Xenon), **kept**: two mods' own unconditional `B9_TANK_TYPE` files define each name, the
  original prints the same lines. Not a host fault.
- Tests: `PatchApply660Tests` + `PatchDialect659Tests` 79 of 79 with the corpus (2 corpus tests included); quick tier Data 1397, Sim 6359 (1 skipped), ModHost 669 (8 skipped), 0 failed; `dotnet build godot/Periapsis.Godot.csproj` 0 warnings; `-harness hub` with the standard list passed.
