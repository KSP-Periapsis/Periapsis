# 1711: modhost config parse failures and B9PartSwitch's duplicate tank types

Branch `1711-modhost-config-parse-and-b9-duplicates` from `origin/experimental-native-modssupport` (ADR-020, experimental branch only).
Task doc: `1711-modhost-config-parse-and-b9-duplicates-task.md`. Follows the open items of plan 1691 (its "Log noise" and "Corpus notes" lines).
MechJeb and DMagic files are left alone (other agents).

## Goal
Two log problems in the modded install (`KSP-modtest` copy):
1. Three config files fail to parse ("Part catalogue errors: 3 files failed to parse"). Find which and why. Fix the parser if it is wrong against the
   format spec (`docs/01-config-container-format.md`); if the file is broken, report it and do not add tolerance (owner rule for mod typos).
2. B9PartSwitch logs "The tank type LiquidFuel / LFO / Xenon already exists" three times at boot. Find why the loader adds them twice and fix the cause.

## Findings

### 1. The three files are broken; the parser is right
Each is missing one closing brace. Counted with `//` comments stripped, each file ends one `{` short of balance (`awk` brace depth = 1 at end of file, and
the parser's own diagnostic says the same: "Unclosed node ... (reached end of file)").

| File (GameData) | Diagnostic | What is wrong in the file |
|---|---|---|
| `Firespitter/Parts/Command/FS_copterCockpit/part.cfg` | `Unclosed node 'PART'` at line 181 (end) | The `PART` opened at line 2 is never closed; the last `}` (line 176) closes the `MODULE`/`RESOURCE` block it sits in, so the part's own brace is missing. The cockpit part (FScopterCockpit) is therefore not in the catalogue. |
| `NearFutureLaunchVehicles/Localization/ja.cfg` | `Ignoring unexpected text 'Near Future Launch Vehicles 1.0.0'` (line 746), `'5m Cluster Mount - Superheavy'` (747), stray `]` (753), `Unclosed node '@PART[nflv-cluster-mount-lower-5-4]'` (756) | Two bare text lines (a title pasted into the file), a stray `]`, and the `@PART` patch's `@NODE { ... ]` block closes nothing: one `}` is missing at the end. The bare text is the spec's warn-and-skip case (docs/01 §10.3); the missing brace is not. |
| `XenonHallThrusters/NFPropulsionXenonHETsWaterfall.cfg` | `Unclosed node '@PART[ionArgon-0625-3]:NEEDS[Waterfall]:FOR[zNearFuturePropulsion]'` (line 658) | The patch block opened at line 172 is one `}` short at its end (depth 1 after line 659). The brace-depth count does not say which line lacks it; the `EFFECT` blocks from line 244 on (their `{` at column 0, inconsistent indentation) are the first place to look. |

The format spec has no rule for a node that is still open at end of file. Its one end-of-file rule (docs/01 §10.2) is the opposite case: a *surplus* `}`
at the end of a shipped save, which the reader ignores. The parser's current behaviour (report the error, keep the tree, drop the file from the catalogues
via `Success == false`) is consistent with the owner's rule and was not changed. The only gap was that boot named no file: the warning gave a count.

**Change:** `BootstrapData.UnparsedFileWarnings` names every unparsed `.cfg` at boot (file, and the parser's messages), capped at 20 like the patch skips.
General, not mod-specific: it ports to `main` as is.

### 2. B9's "already exists" is two mods defining the same tank type, not a double add
The three lines are the only three names two unconditional `B9_TANK_TYPE` nodes share in the corpus:

| Tank type | Defined by |
|---|---|
| `LiquidFuel` | `B9PartSwitch/DefaultTankTypes.cfg`, `Mk2Expansion/Resources/TankTypes.cfg` |
| `LFO` | `B9PartSwitch/DefaultTankTypes.cfg`, `Mk2Expansion/Resources/TankTypes.cfg` |
| `Xenon` | `Mk2Expansion/Resources/TankTypes.cfg`, `NearFutureConstruction/Patches/NFConstructionFuelTankTypes.cfg` |

The database hands each node once (`ConfigDatabase.TopLevel` walks each file once; `DatabaseConfigs` maps each node once). The rest of the set would
show up if the loader ran twice: every other name B9 holds (`MonoPropellant`, `Battery`, `OX`, `B9_LH2`, ...) would also report "already exists", and none
does. So nothing is added twice; B9's loader refuses the second definition of a name, which is its own rule.

The first definition wins. Our order is the sorted relative path (`B9PartSwitch` before `Mk2Expansion` before `NearFutureConstruction`), so B9's
`LiquidFuel` is kept. This is an assumption about the original's folder order (alphabetical on Windows), not verified.

**No code change.** Changing the message would silence the mod's own report, and removing a definition would change which mod owns a tank type (a
mod-set choice, not a fix). The B9 DLL test now asserts the exact three names, so a real double add would fail it.

## Changes
- `sim/Presentation/BootstrapData.cs`: `UnparsedFileWarnings(ConfigDatabase)`, called from the part read.
- `tests/Periapsis.Sim.Tests/UnparsedConfigWarningsTests.cs` (new): a broken file is named with its error, a good file is not, a clean database gives none.
- `modhost/Tests/B9PartSwitchFromDllTests.cs`: the "already exists" lines must name exactly `LFO`, `LiquidFuel`, `Xenon`.

## Not done
- The three files are not fixed: they are the mods' files (their authors, or the owner's copy). Once one is repaired, its warning disappears.
- Whether the original game loads any of the three (for example a PART that is missing its last brace) was not measured; there is no decompiled source to read, and the owner's KSP.log has no line for them.
- Which B9 tank type wins when two mods define it, in the original's load order, is unverified (see 2).
