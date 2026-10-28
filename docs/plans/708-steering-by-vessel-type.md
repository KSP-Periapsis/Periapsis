# 708 - Steering follows the vessel type

**Status:** DONE (2026-10-28). Replaces the layout rule of plan 704 (its modifier and warp parts stand).

## Rule (owner, 2026-10-28)
The control layout follows the vessel TYPE only: type Plane = plane layout (A/D roll, Q/E yaw, under the "Planes only" setting), every other type = rocket layout. There is no parts-based fallback.

## Change
- The launch site gives a craft its type when it has none: `DemoFreePlaySession.PrimaryLaunchSite` (set by `TrySpawnCraftAtSite`) assigns Plane for a runway or island runway and Ship for the pad or any other site. A type the craft already carries is kept. (The original types a craft by its editor facility, which this project does not carry as a vessel type; the owner's site rule replaces it.)
- `PlaneControlLayoutRules.IsPlane(givenType)`: Plane only. `PrimaryIsPlane` reads the vessel's current type every frame, so the vessel type dialog (`SetVesselTypeTo`) changes the steering at once. The type is saved with the vessel; an old save without a site keeps its saved type (none = rocket).
- Removed the jet-engine / powered-wheel / launch-site overloads (plan 704's rule).

## Tests
`SteeringByType708Tests` (pad -> Ship -> rocket; runway -> Plane; type change in flight; kept existing type; save/load), `GraphicsRulesTests.PlaneLayout_IsPlane`. The 704 layout tests were removed.
