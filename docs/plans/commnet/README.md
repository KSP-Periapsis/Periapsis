# Communication network: implementation roadmap

Planning only. No code. Same workflow as [`../career/README.md`](../career/README.md) and [`../godot/README.md`](../godot/README.md): a step becomes the next plan number plus a task doc when picked up. Godot only (ADR-017); rules in `sim/` and `data/`.

Default stance: follow the original game's behaviour; data from install bytes; **formulas the install does not hold are marked [VERIFY]** (the owner checks them against the original in play and records an observation in `docs/observations/` before they become `[C]`). Until then they are `[H]` and sit in one tuning table. No trademarks in project text.

## What exists today

- (Before plan 425.) `ModuleDataTransmitter` is on **42 parts** with `requiredResource = ElectricCharge` (42/42) and `packetResourceCost` 12.0 x34, 24.0 x4, 20.0 x2, 18.0 x2 (`docs/22` section 3.6). Nothing reads it in the sim. Other keys expected on the module and to be censused: `packetInterval`, `packetSize`, `antennaPower`, `antennaCombinable`, `antennaCombinableExponent`, `antennaType` (internal, direct, relay), `DataRate`-style display keys.
- Probe cores carry a control module (`ModuleCommand` with `minimumCrew = 0`; the "has crew" rule matters for control); probe hibernation exists (plan 197), the Tracking Station (plans 334, 344), the vessel list and types (`VesselTypes`, including Relay and Probe), the map view with orbit lines and patched conics (plans 269, 270, 331), electric charge (plan 076), body radii and positions (`sim/Bodies`, `sim/Orbit`).
- Science (career 05-06) is the main consumer of transmission; contracts (career 09) the second.
- Not present: any link or signal concept, ground stations, a connection overlay.

## Steps

| # | Step | Size | Depends on |
|---|---|---|---|
| 01 | [Antenna data and the decoded power model](01-antenna-data.md) **DONE (plan 425)** | S | none |
| 02 | [Ground stations and the home network](02-ground-stations.md) **DONE (plan 425)** | M | 01 |
| 03 | [Link math and the path graph](03-link-graph.md) **DONE (plan 428)** | L | 01, 02 |
| 04 | [Occlusion by bodies](04-occlusion.md) **DONE (plan 428)** | M | 03 |
| 05 | [Control and connection states](05-control-states.md) **DONE (plan 429)** | L | 03, 04 |
| 06 | [Science transmission over the network](06-science-transmission.md) **DONE (plan 429)** | M | 03; career 05 |
| 07 | [Map view overlay and signal UI](07-overlay-ui.md) **DONE (plan 429)** | L | 03, 04 |
| 08 | [Difficulty options and the career interplay](08-difficulty-career.md) **DONE (plan 429)** | M | 03, 05; career 01, 03 |

**Steps 01 and 02 are done** ([`../425-commnet-01-02.md`](../425-commnet-01-02.md), data record [`docs/38`](../../38-communication-network.md)): the antenna census (42 blocks on 42 of 489 parts), the combination rule `[H]`, the six ground stations (the space centre and five remote dishes from the install) and the DSN power read from the limits table, which records none yet.

**Steps 03 and 04 are done** ([`../428-commnet-03-04.md`](../428-commnet-03-04.md), record [`docs/38`](../../38-communication-network.md) section 7): `CommNetwork.Solve` finds every craft's strongest path to a station over relay antennas with a signal strength (geometric-mean range, linear signal, product over the path, all `[H]`), blocked by a body between the ends (sphere test, margin 0, limb hysteresis); the debug window shows the link. Off by default; the DSN powers are still not recorded, so until the owner records them no craft reaches a station in play. Next: 05 (control states) and 07 (overlay).

**Steps 05 to 08 are done** ([`../429-commnet-05-08.md`](../429-commnet-05-08.md), record [`docs/38`](../../38-communication-network.md) section 8): an uncrewed vessel with no connection has partial control (attitude, assist, planning; the throttle holds, so a burn goes on) or none when the game requires a signal, a crewed vessel never loses control, the state follows the connection after a two-solve hold; science is sent only over a connection at the antenna's rate times the signal and pauses and resumes with the link; the map draws the links by strength band (the active vessel's, all, or none; path thicker, blocked pairs dashed), the HUD has the signal bars and the install's "No Signal" words; the difficulty page has the eight "CommNet Options" rows (enable, require signal, plasma blackout stored only, range, DSN, two occlusion modifiers, extra stations) and `CommNetEnabled` follows the option. **The network is still off by default in every mode**, and the DSN powers per tracking station level are still not recorded: until the owner fills the limits table's `dsnPower` rows (`TrackingStation <level> dsnPower <metres>`) a game that turns the network on has no craft connected; the code uses a figure the moment it is there. Owner items: `docs/38` section 8 (13 to 18). Not done: plasma blackout's effect, the tracking station's per-vessel pill, the antenna window's combined power, a sandbox switch, a per-antenna queue.

**The DSN values are in (plan 444, [`../444-commnet-dsn.md`](../444-commnet-dsn.md), record [`docs/38`](../../38-communication-network.md) section 9; wiki source `[P]`, https://wiki.kerbalspaceprogram.com/wiki/CommNet).** The DSN power is 2 Gm, 50 Gm and 250 Gm by tracking station level; the vessel power combines with the power-weighted exponent (default 0.75); a signal is `(3 - 2x) x^2`; the presets switch the network on for Normal, Moderate and Hard and off for Easy (a stored game without the block, and a session without a difficulty, keep it off); partial control is the assist's lock and the throttle at zero or full, with no manoeuvre nodes, and a crewed vessel without a connection needs a pilot to create or delete nodes. This supersedes the "off by default" and "partial control keeps attitude" statements of steps 03 and 05 above. Still `[H]`: the occlusion margin, the hold, the bars and band cuts, a weak signal's effect on science, the science transmit bonus (the wiki's +40 % at full signal has no curve).

Steps 01-04 are headless and testable by arithmetic; 05 and 07 are the visible gameplay. A game can ship after 05+07 with an instant-transmit science (step 06 later). Step 08 is a small pass and can fold into others when the career features exist.

## Cross-cutting rules

1. **One data table per decoded source, one tuning table for [VERIFY] values** (the `RotationPeriods` pattern with a `Source` column).
2. **The network is a pure function.** `CommNetwork.Solve(vessels, stations, bodies, time, options)` returns each vessel's best connection (path, signal strength, home-connected flag); no hidden state, deterministic, unit-testable with hand-built geometry. A cache keyed on a time step keeps it cheap (see the performance note in 03).
3. **Off by default in sandbox and per game.** A game option "enable comm network" (step 08) gates all effects; with it off the game is exactly today's. Existing saves read as off.
4. **Compute on a step, not per frame**: the solve runs at a fixed interval (about 1 s of game time at normal rate, and once per warp step on rails), not each render frame.
5. **Verification pattern:** unit tests with hand-solved geometry; Godot harness scenarios (a probe behind a body loses signal at the right time); both window sizes for UI; temp saves root.

## Out of scope

Relay signal delay (light-time), bandwidth sharing between concurrent transfers beyond a simple queue, mod-defined networks, Unity.

## Owner observations needed (collected)

**The DSN powers, the range formula, the strength curve, the combination exponent and the control-loss list are now `[P]` from the wiki (plan 444); an in-game reading would make them `[OBS]`.** Still open: the occlusion margin; the connection hold; staging, translation and the other groups under partial control; the science transmit time and loss rules; the occlusion margin; the overlay's colours and line states. Each is also in the step that uses it.
