# Plan 790: asteroid sample, survey telescope and the install's asteroid contracts (a record)

**Owner, 2026-10-31.** Written after the fact from commit `4ad0b490`, which landed with no plan document and a wrong number in its message and code comments (it said "plan 786", which is the hub-warp plan, `786-hub-warp-orbit.md`). Every "plan 790" in `sim/`, `godot/`, `tests/` and `docs/41` means this record. The design and its sources are in `docs/41-space-objects.md` section 10; this file only lists what the commit did.

**Change.**
- **Sample on foot.** The install's `asteroidSample` experiment (60 base, 70 cap, any situation) has no part, so a person outside takes it with a button in the Crew window, within 3 m of a rock's surface (`SpaceObjectRules.SampleReachMetres`, `[H]`), filed as a result of the body and situation they stand in (`DemoFreePlaySession.AsteroidSample.cs`, `CrewPanel`).
- **Survey telescope.** A vessel with the `SentinelModule` part in space raises the untracked-object ceiling by 10 (`perSentinelSpawnGroupMaxLimit`, `[C]`); a message names an object that becomes detectable (`DemoFreePlaySession.SpaceObjects.cs`, `SpaceObjectScenario`).
- **Contracts** (`ContractGenerator.Asteroids.cs`, `ContractPricing.ArmPay` and `SentinelPay`, `ContractTuning` rows `arm*` and `sentinel*`). `ARM` asks to hold a captured asteroid of a size class at a body (class A to C, C to E, D to G by stars; a landing only at home at the install's 20 %, else an orbit); a rock held at the accept does not count. `Sentinel` asks to have survey telescopes find unknown objects (the install's min and max per tier, the class variant at 40 %). Texts are the install's.
- A station is asked to be enlarged only when it has a docking port (owner, 2026-10-31).
- `MissionControlModel` lines for the held rock, the place and the survey's progress.

**Not done.** ARM's solar ejection variant; Sentinel's inclination and eccentricity variants and its "passing near a body" filter; "undisturbed" beyond "not held at the accept"; a sample of a comet (`backlog/asteroid-comet-vessels.md`).

**Tests.** `AsteroidScienceTests` (sample, survey finds and the message, ARM and Sentinel generation, pay, completion), `ContractFixture426` additions, `ContractVariantTests` (docking-port rule).
