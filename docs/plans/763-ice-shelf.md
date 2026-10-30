# 763 Ice shelf is ground, not water

Problem: the home body's polar ice shelves draw as deep open water. Cause (measured): the stored height map there is about 1,000 m below sea level. The install's mod list for the body has no modifier we skip that raises it (map, two noise terms, decals, `OceanFX`).
Fix: project-authored surface floor in the sampler, applied to contact and drawing alike, at 3 m over the shelf biomes with a biome-weight edge. Fingerprint includes the level so terrain caches rebuild.
Open: the original's real mechanism is not in the data; the ground colour of the shelf in the harness looks reddish under its low sun (not investigated here).
