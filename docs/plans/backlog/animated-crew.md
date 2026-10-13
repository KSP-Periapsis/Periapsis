# animated-crew — crew figures move

**Goal.** A crew member outside a vessel (walking, climbing a ladder, floating, on a chute) and the faces in a crewed part
animate instead of being posed statically.

**Diagnosis so far (owner request, 2026-10-13).**
- Crew outside are built by `PartVesselRenderer.BuildCrewOrFlagFigure` and moved by the sim (plans 071, 156, 196, 214),
  but the figure itself does not animate.
- The install's crew models and their animation clips have not been located or specified. Find where the figure model
  and clips ship (`.mu` animation chunks, `21-part-animation.md`, or the player's SerializedFiles), then specify them.
- Which clip plays when (idle, walk, run, climb, swim, float, chute) follows the sim's crew state; that mapping needs
  behavioural observation (`11`).
