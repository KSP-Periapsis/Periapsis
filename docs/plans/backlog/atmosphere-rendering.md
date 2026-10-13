# atmosphere-rendering — bodies with an atmosphere look like it

**Goal.** A body with an atmosphere shows it: the glowing limb from space, a coloured sky from the ground, and a
fade between the two on ascent and descent.

**Diagnosis so far (2026-10-13, after plan 216).**
- Nothing renders an atmosphere today. "Atmosphere" in the code is physics only (`16-atmosphere-data.md`,
  `sim/Aero/`). The only visual stand-in is a brightness boost in `MenuGlobe.shader` for the menu planet.
- The install ships atmosphere shaders for the view from the ground and from space among its 32 `Terrain/*` shaders
  (`27` §1.1). They are already in the per-user shader bundle from plan 216, so `PartShaderLibrary` could load them
  with no builder change.
- **Missing data, whichever shader is used:** the per-body visual parameters (colour, thickness, intensity and so on).
  `16` decoded pressure and temperature only. The visual values sit in the body data inside the player's
  SerializedFiles and need decoding the way `15` did the orbits.

**Two routes, not yet decided.**
1. **The original shaders**: a shell mesh per body, with per-frame inputs (camera height, sun direction, radii,
   constants). Input names come from the shaders' property lists and defaults, which can be read from outside
   (`27` §7). This extends the open `07` question (`27` §7) from part materials to the whole sky. Unsupported on Metal and
   Vulkan (`27` §1.1).
2. **A project-authored scattering shader** written from published graphics literature. It is clean-room and runs on every
   platform. The original shader can still serve as the visual reference to match against (`27` §4.1). Suggested
   route (2026-10-13), not yet owner-approved.

**Suggested first step (investigation, no implementation).** List the two original atmosphere shaders' properties and
defaults; find and decode each atmosphere body's visual parameters into a spec; render the original shader on a test
sphere as the reference.
