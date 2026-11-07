# Plan 1534: mod support queue, part 2 (ModuleMultiJettison and the generic debris spawn)

**Branch:** `1534-mod-support-queue`. **Task doc:** `1534-mod-support-queue-task.md`. **Builds on:** 1070 (cradle debris), 1395 (module registry), 1464/1476 (earlier queue), 1522/1532/1533 (per-mod layout, ADR-019). **Stub:** `backlog/mod-support-queue.md`.

## 1. Scope decision

The queue's left modules, in order of part count and value:

| Module | Parts | Decision |
|---|---|---|
| `ModuleMultiJettison` | 8 | **built here** |
| WBI sample arm and crane servos | 2 | skipped: the owner marked them low value |
| legacy NF Electrical reactors | 10 | nothing to do: `category = none`, hidden in the original |
| DMagic anomaly scanner, asteroid scanner, seismic hammer and sensor | 1, 3, 2 | left: each needs a system that does not exist yet (surface anomaly list, asteroid interior scan, timed ground pulses); not a clean extension of this plan |

## 2. What was built

**Generic debris spawn (core, names no mod).** `ModuleBehaviourDefinition.ObjectJettison(module)` returns an `ObjectJettisonSpec` (object names, mass in tonnes, push direction in the part's frame, force); `ModuleBehaviourRegistry.ObjectJettisonOf(part)` reads it once per definition. The session (`DemoFreePlaySession.ReleaseObjects`, next to the cradle code of plan 1070) lets the objects go as a debris vessel of their own (`World.AddObjectDebris`, sharing `AddReleasedDebris` with `AddCradleDebris`): one part (the same part, `JettisonOnly` set, id `<part>-jettison`), the mass off the parent part and the vessel's dry mass, the centre of mass following, momentum conserved, classified Debris. The parent part gets `JettisonedObjects`. Both fields are on `CraftAssemblyPart`, in the flight save (`jettisonedObjects`, `jettisonOnly`), in `RenderPartSnapshot`, and the Godot head hides the named objects on the parent and draws only them on the piece (`PartVisibility.ApplyJettisoned`).

**Triggers.** A part in the fired stage sheds on the stage press; the part window has "Jettison panels" (the generic activate action). `PartStagingEligibility.IsActionGroupCandidate` is true for such a part (offered dimmed in the stage list, the plan 490 rule): the original's default staging of the module is not known.

**The mod's side.** `mods/NearFuture/Sim/MultiJettisonBehaviour.cs` (`ModuleMultiJettison`): `fairingTransformName` (comma list), `fairingTotalMass` (tonnes), `jettisonDirection`, `jettisonForce`.

## 3. Provenance and gaps `[H]`

No published source of `ModuleMultiJettison` was found; the keys are the shipped configs' and the rule is read from their names. Design values: separation speed = 0.5 m/s per unit of `jettisonForce` (2.5 m/s for the shipped 5); the leaving mass is capped at half the part (the 14 kg `nfe-reactor-tiny-1` states 20 kg of panels). In the shipped models the `AeroshellPanel` objects are inactive in the `.mu` (the shell belongs to the aeroshell variants), so with the default look nothing visible leaves; the mass and the debris vessel are real, and a variant that shows the shell hides the panels on the parent and draws them on the piece. The stage card list showed no card for a part whose only staging is a jettison: plan 1540 gave it the radial decoupler's card.

## 4. Verification

`MultiJettisonTests` (spec parse and staging candidacy; on the modded copy all 8 reactors carry the spec and `nfe-reactor-25-1` sheds 20 kg: part 8071.6 to 8051.6 kg, dry mass down 20 kg, one Debris vessel, a save round trip keeps both fields, a second activation is refused). Harness: `-harness staging` on the modded copy with a pod over `nfe-reactor-25-1` staged: `jettisonDebrisVessels` 1, `jettisonDebrisKg` 20, part 8071.6 to 8051.6 kg. (The scenario's own card checks did not pass for this craft then, no stage cards; plan 1540 fixed that.)
