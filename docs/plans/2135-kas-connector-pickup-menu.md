# 2135: taking a cable connector that is away from its winch (person's "Pickup connector", reach to the connector, eject)

**Status:** implemented on branch `kas-grab-connector-menu`; see Outcome for what was and was not run.

## Problem (owner playtest, EVA at a craft with a W-50 winch)

1. "Grab cable" did not work. The game log (build 2dc0b6d) shows one KAS exception around the attempts: pressing the winch's "Eject connector" threw
   `MissingMethodException: Rigidbody.get_collisionDetectionMode()` in KAS's eject coroutine (the stand-in had no such member), so the connector was never thrown.
   No other KAS exception is in the log and no earlier plan (2133, 2134, the live-assembly lookup, the saved KIS item prefabs) touches the grab path: the winch's
   "Grab connector" runs through the same `ExecuteAction` the tests use and passes.
2. No menu to take a connector that hangs or lies away from the winch. In the original that menu is the **person's own** right-click menu: KAS's person module
   (`KASLinkTargetKerbal`) has the event "Pickup connector" (shown while a connector is within reach; the Y key does the same). The winch's "Grab connector" is
   offered only while the connector is locked in the winch; a released or ejected connector is not the winch's grab.

## Cause

- The stand-in `Rigidbody` lacked `collisionDetectionMode` (and the `CollisionDetectionMode` enum).
- `PartActions` returned the person's own menu after the stock rows (`AddEvaActions`, science) and never added the mods' events of the person's part, so KAS's
  "Pickup connector" (active in the module, gui-active while a connector is in range) was not shown.
- A mod part's events shown to a person outside used the reach to the part's collision sphere only. A connector that is the part's own object but lies away from
  it (the pipe/connector collider is a child of the winch part) did not count, so the winch's events read "too far" beside the connector.

## Change

- `modhost/Stubs/UnityEngine.PhysicsModule/BodiesAndBoxes.cs`: `CollisionDetectionMode` and `Rigidbody.collisionDetectionMode` (kept values).
- `sim/Presentation/PartActions.cs`: the person's menu also lists the external module events of their part (`AddExternalActions`).
- `sim/World/ExternalModules.cs`, `modhost/Runtime/NativeModuleProvider.cs` (`NativePart.ObjectGapFromPerson`, `ActivePersonPart`),
  `sim/Presentation/DemoFreePlaySession.ExternalModules.cs`: an event's reach counts the nearest collider the part owns, not only the part's sphere.
- Test: `KasFromDllTests.ConnectorCarry.cs` `Kas_person_window_offers_pickup_for_a_connector_on_the_ground_and_eject_works` (the person's window has no pickup
  while the connector is locked, offers it once released, pressing it links the winch; eject throws no missing member).

## Outcome

See the hand-back report: quick tier three `Passed!` lines, the KAS test class, godot build 0 warnings. Not run: a real mouse in the head, the harness
(`-harness kas-cable`) with the new step, and the reach rule on its own (no test places the person beside a connector far from the winch).

### Outcome, second pass (owner's quicksave, harness `kas-pickup`)

The owner's `test4-sandbox-modded` quicksave (copied to a temp saves root, never run in place) showed no "Pickup connector". Measured with the new scenario
`-harness kas-pickup -load-game <slug>` (loads the save as the pause menu's Load does, then a real left click on the person's pixel, a real click on the window's
button, the Y key as a key event; `kas-pickup.json` and pictures):

- Before the link-restore fix (4407ed8e), a restored connector's trigger collider (`InternalKASModulePhysicalHead_InteractionCollider`) belonged to no part and
  sat 1.9 m from the person (gap 0.75 m to its 0.5 m reach), so the engine's trigger messages never fired and the person's event stayed hidden. Walking with the
  keys did not close the gap.
- With 4407ed8e the connector is restored on its winch part within reach, the overlap is reported (`TriggerDiagnostics`), the person's menu lists "Pickup connector",
  the hint reads "[Y]: Pickup connector", the button carries the connector (menu then offers "Detach connector", hint "To drop the connector press: [Y]"), Y drops
  it, Y again picks it up. No change to the trigger rule was needed.
- The person's window is taller than the screen with the mods' panels open; "Pickup connector" is near its bottom and needs the wheel (the scenario scrolls it).
- Added: `KasPickupCheck` (harness), `Boot.HudNode/PickerNode/CameraNode`, `NativeModuleProvider.TriggerDiagnostics/NearestTriggerGapFromPerson`, test
  `Kas_person_window_offers_pickup_only_within_reach_of_a_hanging_connector` (offered beside the hanging connector, not 6 m off, offered again on return).
- Not verified: attaching the carried connector to a socket in this scene (none beside the person).
