# 712 - Science: a transmission drains its charge smoothly over the whole time

**Status:** DONE (2026-10-28).
**Fixes:** known-bugs entry "Science: a weak-signal transmission still takes its charge in one chunk at the end" (deleted from the list).

## Cause
`TickTransmissions` drew the charge once per antenna packet (`Packets`, `ChargePerPacket`, one packet per `IntervalSeconds`). A crew report from the pod's own antenna is a single packet, so its whole cost (12 EC) fell in one step at the end of the transmission, however long a weak signal made it (reproduced at 20 % and 100 %: the largest 0.1 s step was 12 EC against an even share of 0.24 EC). Plan 703 measured only a Science Jr. goo (several packets) at full signal.

## Change (owner design, 2026-10-28)
- `DemoFreePlaySession.ScienceTransmit.cs`: the data is sent continuously. `Timer` is the seconds of data sent; each step advances it by `dt` times the signal's rate scale and draws `ChargePerPacket / IntervalSeconds` per second of it. Totals are the original's (`Packets x IntervalSeconds` of data, `Packets x ChargePerPacket` of charge); a weak signal only stretches the time.
- A step the pool cannot pay draws what it has, counts the data that paid for, and cancels (plan 703), possibly mid-packet; `CancelTransmission` banks the share of the data actually sent (`Timer` over the whole), not whole packets.
- Tests (`Science703Tests`): smooth drain at 20 % and 100 %, equal totals, cancel mid-packet. `Science405Tests` allows the sliver a trickle of generated charge can send.
