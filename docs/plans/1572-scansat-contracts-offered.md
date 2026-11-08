# Plan 1572: SCANsat's contracts are offered (hyphenated part names, every combination of an expanded list)

**Branch:** `1572-scansat-contracts-offered`. **Task doc:** `1572-scansat-contracts-offered-task.md`. **Kind:** `sim/` Contract Configurator layer (plans 1394 to 1441); `tests/`. **Fixes:** nothing in `known-bugs.md` (owner report 2026-11-08: SCANsat and Contract Configurator installed, many SCANsat parts unlocked, both moons of the home body landed on, no SCANsat contract ever offered).

## 0. Provenance

Public information only. The pack is the install's `GameData/SCANsat/Resources/Contracts/` (`Trivial.cfg`, `Significant.cfg`, `Exceptional.cfg`, `ContractPackScanSatOfficial.cfg`), read as data. The Contract Configurator wiki pages the earlier plans cite (Data-Node, Orbit-Requirement). The original's `DATA_EXPAND` meaning (one contract for every element, offered when it passes) is `[H]`, from plan 1405.

## 1. Diagnosis, per contract type

Method: `OfferConfigured(name)` (the debug window's call) 40 times on a career like the owner's (orbit of the home body reached, landings on both moons, the six scan parts unlocked, coverage 10 percent) with the pack read from the install, reading the `skip` reason of each refusal.

| Type | Before | Cause |
|---|---|---|
| `SCAN_Trivial` | 0 of 40, `requirement PartUnlocked` | **Parser.** The requirement's `part = @/scanString1 == "AltimetryLoRes" ? scansat-radar-poseidon-3b-1 : ...` writes the part names unquoted. The expression parser read `scansat-radar-poseidon-3b-1` as a difference of words (`3b` is not a number), so the whole value failed to parse and was read as text with `@` chains replaced: a garbage name that no part has, and `PartUnlocked` was false for every combination. Existing tests used `PartUnlocked = _ => true` and hid it. |
| `SCAN_Significant` | 0 of 40, `requirement Expression_1` | **Correct as the pack states it**: the body must be one of `OrbitedBodies()` and one of `nonHomeBodies` (not the home body or its moons), so the contract needs an orbit of another planet; the owner has only the home body and its moons. Offered in a test once `Orbit:Duna` is reached (20 of 20). |
| `SCAN_Exceptional` | 6 of 40, `requirement Expression_1` | **Combination pick.** The body must be reached (`p3Bodies`) or one of the next two unreached (`p4Bodies`), out of the 14 non-home bodies. The pool made one contract per type from one random element and gave up on a failed requirement, so the odds that a refresh found one of the 2 fitting bodies were about 1 in 7; the original makes a contract for every element and offers those that pass. |

The same one-pick limit hid combinations in `SCAN_Trivial` too: with two `DATA_EXPAND` nodes (3 home bodies, 6 scan types) the nodes shared one index (`index % 3`, `index % 6`), so only 6 of the 18 pairs could ever occur.

The pool (`BuildConfigPool`: one candidate per group, first member that can be made), the group (`maxSimultaneous = 10`) and the weights were not the cause: group weighting and `maxSimultaneous` never refused anything in the runs above.

## 2. Changes

- `ExprParser.ReadBareWord`: a bare word may carry hyphens (`-` followed by a letter joins; a digit joins only after such a hyphen, so `5-1` and `Count-1` stay subtractions; a space on either side is always the operator). `[P]`: the pack works in the original, which must read the word as one name.
- `ConfigContractEvaluator`: the lists of the `DATA_EXPAND` nodes of a contract and its groups are a product: the iterator index is read as digits, one per list, so every combination has an index (`ExpandCombinations`). A type with no `DATA_EXPAND`, and `ITERATOR` nodes, read as before.
- `ConfigContractMaker.TryMake`: for a type with `DATA_EXPAND` nodes the combinations are tried from a random one on (at most 400) until one passes its values, requirements and uniqueness; a refusal that is about the type (`maxSimultaneous`, `maxCompletions`, a type without a runtime body) stops at once as before.

## 3. Tests

`tests/Periapsis.Sim.Tests/ConfigContractScansatOfferTests.cs` (4 tests, install tier except the parser one): Trivial made 40 of 40 starts; with one part unlocked the contract asks for that scan type; Significant and Exceptional made 20 of 20 once a body qualifies; the parser reads hyphenated bare words and keeps `5-1` a difference.

## 4. Not done

The real session's world (bodies from the install, the scan percent from the map, the part availability) was not run end to end; the tests use the stand-in solar system with the hooks the session fills. If the owner still sees no offer with a planet orbited, the debug window's `OfferConfigured` skip reason names the step.
