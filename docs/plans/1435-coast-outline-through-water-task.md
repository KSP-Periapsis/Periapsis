# 1435 task: coast outline through water

Done: `WaterShader` discards back faces unless `water_under` is set; `UnderwaterView.Update` sets it on change; `TerrainCheck` gained `PERIAPSIS_COAST_VIEWS`. Checked with the terrain harness at the owner's view (before/after pictures above), a view under the sea, quick-tier tests.
