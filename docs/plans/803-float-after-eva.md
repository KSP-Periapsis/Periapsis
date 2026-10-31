# 803 - A floating plane stays afloat when its pilot goes outside

**Reported (owner, 2026-10-31):** a plane landed in water and floated; after a crew member went outside it jumped and sank, and floated up again when the crew member boarded.

## Cause

Control leaving a floating craft holds it at its floating point (plan 494). With a wheeled craft left and the person within `LeftCraftFullPhysicsMetres`, `TryResumeLeftCraft` (plan 607) woke the held craft onto the wheel contact solver on the first step. That solver has no water: it seated the craft on the sea-level plane/seabed (a rise of 1.5 m for the stock `Aeris 4A`, then at rest "on the ground", no buoyancy). Boarding put it back on the water path.

## Fix

`TryResumeLeftCraft` returns false for a craft held over deep water (`IsSplashedVessel`), so it stays held where it floats.

## Outcome

`EvaFloatingPlaneTests`: the `Aeris 4A` floating 15 s, EVA, 10 s outside, board, 10 s: height 0.114 m throughout (before: rose to 1.612 m within 2 s outside); no jump at either switch; displaced volume 17.69 -> 17.61 m3.

Not done: a held floating craft is static (no waves or drift while not controlled), as before.
