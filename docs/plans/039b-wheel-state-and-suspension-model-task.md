# 039b-wheel-state-and-suspension-model — Task

Read `docs/plans/039-rover-driving.md` first, particularly "Where the physics lives, and why" and
milestone 039b's own description. Also read `docs/plans/039a-terrain-contact-and-wheel-data-task.md`'s
outcome — this milestone consumes `WheelPartData` and the slope query 039a produced. **This milestone
is `sim/` only, headless: nothing under `unity/Assets/` changes, and nothing here is wired into
`DemoFreePlaySession` yet — that is 039c.** No code in this doc is prescriptive — read the actual
files. **Stop before committing.**

## Context to read first

- `sim/Craft/CraftAssembly.cs:9` (`CraftAssemblyPart`) — the immutable pose record this milestone adds
  a state slot beside. Read the whole file's remarks on why it is currently stateless (no per-part
  behaviour has needed hysteresis before this).
- `sim/Physics/FlightControls.cs:22` (the record) and its two `ControlTorque` overloads at `:73` and
  `:346` — the shape a new `Brake` field must fit (`init`-clamped the same way `Throttle` and the
  `Translate*` fields already are). **Do not add `WheelThrottle`/`WheelSteer` fields** — 039c reuses
  `PitchRate`/`YawRate` for that; this milestone only adds `Brake`. Re-read `docs/plans/
  039-rover-driving.md`'s "Control scheme" section if this seems surprising.
- `sim/Physics/PhysicsIntegrator.cs:18` (`Step`) and `:84` (`StepWithAero`) — the `extraAcceleration(r,
  v)` callback shape every force contributor in this project plugs into. The suspension model this
  milestone builds should be callable in the same style: given inputs, return a force (and, since wheel
  contact points are off-centre, a torque about the vessel's centre of mass).
- `sim/Physics/PoweredPhysics.cs` — read as the closest existing precedent for a self-contained force
  model with its own `Step`/`SampleExtra` shape, even though thrust and suspension are physically
  different. Note how it stays a pure function of its inputs plus explicit state (propellant mass) it
  is handed, rather than reaching into `DemoFreePlaySession` itself.
- `docs/09-simulation-core.md` §1.6 (mass coupling) if wheel mass/dry-mass interacts with
  `ResourceInventory` in any way (it should not, for this milestone — wheels don't consume a resource
  yet, see `docs/plans/040-electricity-generation-storage-consumption.md`).

## Block 1 — Per-wheel state

Add a small, explicit state record — compression, spin angle, steering angle, at minimum — and a way to
carry one per wheel part across frames. The plan's suggestion is a per-vessel `WheelState[]` threaded
alongside the vessel's `CraftAssemblyPart` list (matched by index or by part instance id — pick whichever
the existing per-part dictionaries in `DemoFreePlaySession` already key by, so 039c's join is
straightforward). **Do not build a general per-part state system** — `docs/07-architecture-decisions.md`
ADR-008 marks reduced-coordinate multibody as provisional and explicitly out of scope; this is a
rover-specific array, not new infrastructure.

Keep the state record itself free of any storage decision about *where* it lives long-term — that's
`DemoFreePlaySession`'s call in 039c. This milestone just needs the record shape and the step function
that evolves it.

## Block 2 — Suspension force model

One function/class (e.g. `sim/Physics/WheelSuspension.cs`) that, given a wheel's `WheelPartData` spec,
its current `WheelState`, a contact point + normal (from 039a's slope query, or a raycast result once
039d exists — this milestone doesn't care which, it just takes a normal and a penetration depth as
input), and the vessel's velocity at that point, computes:

- Spring-damper suspension force along the contact normal, from compression and compression rate.
- A simple slip-based tire friction force in the ground plane (longitudinal for drive/brake, lateral
  for steering/cornering) — a basic slip-ratio model is enough; this is explicitly not required to match
  a specific real-world tire model, just to be stable and directionally sensible.
- Rolling resistance opposing motion when not under throttle.

Each wheel is resolved independently — no cross-wheel coupling in this milestone (a vehicle's four
wheels each get their own call; summing into one net force/torque is 039c's job once real contact
points from multiple wheels exist per vessel).

## Block 3 — `Brake` on `FlightControls`

Add the field, clamped the same way existing fields are (`[0,1]`, matching `Throttle`'s own range unless
a signed convention makes more sense — check how the friction model in Block 2 wants to consume it before
deciding).

## Block 4 — The settle test

A headless test that drops a four-wheeled test vehicle (an assembly of test `WheelState`s with a known
`WheelPartData` spec, no need for a real `.craft` file) onto a flat surface from a small height under
gravity, steps the suspension model repeatedly, and asserts it settles to a stable resting compression —
not oscillating without bound, not penetrating through the ground. This is the "does it explode on
contact" check `docs/09-simulation-core.md`'s own history of physics features has needed at least once;
do not skip it even though it feels like it duplicates 039c's later integration test — this one isolates
Block 2 from everything else, so a bug here is found here rather than three milestones later.

## Done when

- [ ] `WheelState` and the suspension force model exist, headless, with no `unity/Assets/` dependency.
- [ ] `Brake` is on `FlightControls`, clamped, with no `WheelThrottle`/`WheelSteer` fields added.
- [ ] The settle test passes and is not flaky (run it a handful of times, not once).
- [ ] `dotnet test` is green across the solution.
- [ ] `docs/plans/039-rover-driving.md` has 039b ticked.

Then **stop and report.** Do not commit.
