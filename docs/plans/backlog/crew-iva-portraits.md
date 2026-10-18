# crew-iva-portraits - the in-cockpit crew figures and faces animate

**Goal.** A crewed part's interior and the crew portraits show the crew: the in-cockpit figures (`kerbalMale`, `kerbalFemale`, `slimSuitIVAMale`, `slimSuitIVAFemale`) idle, turn their heads and make faces.

**What is done (plan 348).** The outside figure is drawn and animated (`docs/plans/348-crew-figures.md`); `docs/30` section 5.5 decodes the non-legacy clip values (streamed cubic, dense, constant blocks, checked against each clip's own first and last values) and section 5.4 the CRC-32 binding of a clip's curves to nodes. The product reader (`data/Scene/CrewFigureReader`, `FigureAnimator`) reads and plays the legacy clips only.

**What is missing.**
- A non-legacy clip reader in `data/Scene`: the streamed, dense and constant blocks into curves, the `GenericBinding` list (path hash, attribute, class) to node indices by hashing the figure's node paths (`docs/30` section 5.4), a seven-value `Animator` curve family to ignore (`typeID 95`). The quaternion component order of the rotation curves is `[P]` (x, y, z, w) and the first picture decides it.
- A host: neither head has an interior or a crew portrait. The Godot head draws no internal space and no portrait strip; where a figure would sit is not yet specified here. The figure itself needs only a `FigureAnimator` with the non-legacy curves added.
- Which of the 132 non-legacy clips plays when (idle bodies `idle_anim*`, `head_idle`, the `head_faceExp_*` expressions, the `head_rotation_*` look-ats) is `[H]` like the outside table; the five clips whose bindings match no hierarchy in `sharedassets0.assets` (`docs/30` section 9 question 4) may belong to scene files.
