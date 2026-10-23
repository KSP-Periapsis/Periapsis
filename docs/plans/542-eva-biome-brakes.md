# 542 - EVA crew read the space-centre mini-biomes; the craft's brake and assist survive going outside

## Problem
Owner reports 2026-10-23:
1. By the horizontal hangar a craft (and a crew member on its ladder) reads the building's mini-biome; stepping down to the ground reads "Shores". The facility probe skipped a person (no collision spheres), so no touch was ever reported for an EVA vessel.
2. Going EVA (or boarding again) released the craft's brakes. The brake latch and stability assist are session-wide fields; nothing kept the craft's values apart from the person's.

## Change
- `FacilityContactProbe.Measure`: for an EVA primary on the ground or on a ladder, `MeasurePerson` casts straight down (1 m above to 8 m below the person) against the facility world; the slab or building under them is the touched facility (ground slabs included). `FacilityProbeResult.PersonOnly` makes `Report` hand over only the touched list (a person has no wheels, hull or support to hold).
- `DemoFreePlaySession.SwitchControlTo`: craft to person saves the craft's brake latch, stability assist and hold mode and clears the latch (a B tap outside is not the craft's); person to craft restores them. RCS already did this.

## Tests
`EvaBiomeBrakes542Tests`: a person on a ground slab of Hangar, Runway, LaunchPad and VehicleAssemblyBuilding reads that facility (touch, `TouchedFacility`, `BiomeOfVessel` is a facility); beside the slabs reads none; brake latch on and assist off survive go-EVA and board; a craft with the brake off comes back off after a B tap outside.

## Outcome
Targeted tests green (40: new, probe 263, biomes 213, ladder 520, EVA session). The facility test uses synthetic slabs; the real hangar, runway and pad slabs are assumed to carry their facility names in the collision world as for craft contact (not checked in a harness run). Wall contact beside a building (not above its slab) is not measured for a person.
