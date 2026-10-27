# Questions for the research agent

Open questions an implementation task could not settle from the specs. Each names the task that is waiting on it.
Answer in the cited spec (or a new observation record) and delete the entry here.

## Old-format part shaders (blocks `backlog/old-format-original-shaders`)

5. `02` §7.2 maps old-format `.mu` shader indices 1–8, 11 and 15 to named shaders only at `[P]`, and 9, 10, 12, 13 have
   no candidate. A shipped-game render of one part per index (or a model carrying the same surface in both formats)
   would settle the mapping; the binding code (`MaterialBuilder.TryBuildOriginal`) is ready once it is settled.
