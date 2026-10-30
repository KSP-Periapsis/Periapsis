# Plan 770: a subject's transmissions pay at most value x transmit scalar

**Fixes:** `known-bugs.md` entry "Science: transmitting the same subject again pays again" (deleted, with its owner additions).

**Decision (owner, 2026-10-30; our own improvement on the original if the original creeps, recorded in `docs/33` section 14):** the plan 406 rule paid each transmission `1 - earned / cap` of the data's share, so repeated transmissions crept toward the full value. Now a subject's transmissions together pay at most `min(cap, baseValue x multiplier) x transmit factor` (the factor is `xmitDataScalar` plus a lab's boost, to at most 1); once reached, a transmission pays 0. Recovering the data still earns the rest.

**Change:**
1. `ScienceLedger` keeps `Transmitted` per subject (the part of `Earned` that transmissions paid; saved as `transmitted`, copied by the launch mark so a revert restores it). `Yield` takes the room left (`TransmitRoom`); `Preview` and `BankData` pass it for a transmission.
2. The science dialog shows "Transmits: N %" and, when a transmission will not pay in full, an orange line (`UiTheme.Warning`): "Transmitting gives only 1.2 of 2.4 science" or "Transmitting gives 0 science" (`ScienceLedger.PreviewFirst` is the full figure). The part window's Science section shows "Transmits: N %" under each experiment.
3. A transmission that pays 0 is allowed and still raises the transmitted event, so contracts that ask for the data are satisfied.

**Check:** `ScienceTransmitShare770Tests` (thermometer-like 50 % then 0, 100 % then 0, recovery after a transmission pays the rest, save and revert, the install's crew report twice with the warning and the event). Harness `-harness science -science-script transmit` (`science-xmit-first.png`, `science-xmit-warning.png`).
