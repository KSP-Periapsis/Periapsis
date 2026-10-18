# crew-iva-portraits - the crewed part's interior spaces

**Goal.** A crewed part's interior (the internal space the in-cockpit figures sit in) is drawn, and the crew in it are the figures of the portraits.

**What is done.** Plan 348 draws and animates the outside figure. Plan 352 reads the non-legacy clips (`data/Scene/MecanimClip`, the streamed, dense and constant blocks and the CRC-32 path binding of `docs/30` sections 5.4 and 5.5: 167 of 167 clips, first and last values on every curve, 127 of 132 clips bound) and shows each person aboard as a live portrait in the flight Crew window: the in-cockpit figure (`kerbalMale` / `kerbalFemale`), three clip layers (body, head, face) chosen by `CrewPortraitTable` (`[H]`) from the vessel's g-load and spin (`CrewMood`).

**What is missing.**
- The interiors themselves: no head draws an internal space; `Internals/` props and the seat positions of a part's interior are not read.
- A first-person IVA camera, and the figures seated in those interiors (the portraits are on their own backdrop).
- The `slimSuitIVAMale` / `slimSuitIVAFemale` rigs (read by the same reader, not offered: the roster has no suit choice).
- The five clips whose bindings match no hierarchy in `sharedassets0.assets` (`docs/30` section 9 question 4), the seven animator-level values (type 95) and the quaternion order beyond the first picture (x, y, z, w gave upright, plausible heads).
