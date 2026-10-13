# old-format-original-shaders — old-format part materials on the install's shaders

**Goal.** The part materials that still render on `Standard` after plan 216 use the install's own shaders as well.

**Diagnosis so far (plan 216).**
- 81 of 207 part materials built in a typical load stay on `Standard` because they are old-format (`.mu` v0–3) records.
  Those carry a shader *index*, not a name. `02` §7.2 maps indices 1–8, 11 and 15 to named shaders only at `[P]`
  (`KSP/Diffuse`, `KSP/Specular`, `KSP/Bumped`, `KSP/Bumped Specular`, the emissive three, `KSP/Alpha/Cutoff`,
  `KSP/Alpha/Translucent`, `KSP/Particles/Additive`). Indices 9, 10, 12 and 13 have no name candidate.
- Each index's property layout (`02` §7.2 table) already names the properties, so binding works the same way as in
  `MaterialBuilder.TryBuildOriginal`, once the index → name mapping is settled.
- Two new-format materials name Unity built-ins the install does not ship (`Legacy Shaders/Diffuse`,
  `Legacy Shaders/Transparent/VertexLit`). They could take the target engine's own built-in of the same name, which
  then has to go into `m_AlwaysIncludedShaders`.

**What would settle the mapping.** Render a part with an old-format material through each candidate shader and compare
with the shipped game (`11`), or find a model that carries both forms for the same surface.
