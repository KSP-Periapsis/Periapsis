# 454-vessel-hits-kerbal.md - a vessel driven into a person outside throws or kills them

**Status:** DONE (2026-10-21). Shared `sim/`; Unity frozen (ADR-017). Branch `454-vessel-hits-kerbal`. Owner pre-approved; closes the gap listed in plan 442 ("a vessel driven into a person does not throw them").

## Problem

Plan 442 made a person go limp on a hit above the install's `stumbleThreshold`, but only for contacts the person's own step sees (a facility contact, a landing). A vessel moved into a person by the vessel's step (a rover, a landing craft, a plane) only ever pushed them: the standing person is a static solid to the primary (plan 067 held pieces), and a controlled person pushed by an unpacked vessel got a velocity but no limp state.

## Behaviour

- `sim/Physics/EvaVesselHit.cs` (pure): `Classify(vesselVelocity, personVelocity, normalVesselToPerson, up, settings)` gives None, Stumble (closing above `EvaRagdoll.Settings.StumbleSpeed`, plan 442) or Fatal (above `EvaMotion.CrashSpeedMetresPerSecond`, the same fatal speed a fall uses). The speed is the **relative** speed along the contact normal, so a person carried along (no relative motion) or moving away is never struck. A contact whose normal points more than 0.7 (cosine) up from the vessel to the person is the person standing or landing on the vessel and is never a hit. `Impulse` is the two-body impulse with the real masses and the vessel-vessel restitution (0.15); the vessel's reaction is small for a 94 kg person against tonnes **[H]**.
- Controlled vessel into a standing (held) person (`DemoFreePlaySession.EvaHit.cs`, from `ResolveHeldPieceCollisions`): below the stumble speed nothing changes (the person stays a static solid, as before). At or above it the vessel gets the real-mass reaction instead of the static piece's full bounce, and the person is let go of the ground and thrown (unpacked with the impulse velocity, pushed out of the vessel's box); the ground then puts them down as any piece (`LandDebris`). While in the air they are drawn limp (`CrewMotionOf(i).Limp`, `IsPersonThrown(i)`). Above the fatal speed the person is lost (crew loss, vessel removed, message).
- Unpacked vessel into the **controlled** person (from `ResolveUnpackedCollisions`): above the stumble speed `EvaStruck` puts them limp (plan 442's tumble and stand-up); above the fatal speed they are killed (`IsCrashed`, last impact "run down"). A person holding a ladder gets no contact at all (plan 214) and `EvaHeld` is checked again.
- Limits: a person thrown while not controlled is not a ragdoll under the limp step; they fall as a piece (gravity, no tumble, no stand-up clock) and are drawn limp until they land. The tumble proper is the controlled person's (plan 442). Switching control to them starts them standing.

## Tests

`EvaVesselHit454Tests`: thresholds (2.0, 3.4 none; 3.6, 11.9 stumble; 12.1 fatal), carried along or separating not struck, standing on top not struck, impulse conserves momentum with a small vessel reaction, a pod flown at a standing person at 7 m/s throws them and keeps most of its speed and the person lands held again, 20 m/s kills them (vessel count drops), 1.5 m/s does not; the controlled person is limp at 7 m/s, crashed at 20 m/s, not limp at 2 m/s. Not covered: a harness scenario (not cheap: the harness has no way to drive a rover at a person without the owner's input), a ladder-hold session test (the exemption is plan 214's, unchanged).

## Not done

- A thrown, uncontrolled person does not tumble or stand up as a ragdoll; only the controlled one does.
- Visual check of the throw in the Godot head.
