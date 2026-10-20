# CommNet 06: science transmission over the network

**Status:** DONE (2026-10-20), plan 429 (with steps 05, 07 and 08). A transmission needs a stable connection, goes at the antenna's packet rate times the signal (`transmitRateScalesWithSignal`, the owner's choice over the draft's "none"), pauses and resumes with the link, and banks once; `IScienceLink` gained `RateScale`. Not built: a queue per antenna. The record is `docs/38` section 8, item 16.

**Size:** M. **Depends on:** 03, and career 05 (science collection). **Ships:** transmission that needs a connection, takes time, costs electric charge, and can be partial.

## Goal

Replace career 05's instant transmit: data is sent in packets through the best antenna, over time, consuming EC per packet, and arrives (and is banked) only when all packets are delivered. No connection means the transmit is refused (or, when the link drops mid-transfer, paused or lost per the original).

## What exists to build on

Career 05's `IScienceTransmitter` seam (instant implementation), career 06's banking, step 01 packet data (`packetSize`, `packetInterval`, `packetResourceCost`; the 42 parts' costs in `docs/22`), EC drawing (plan 076), the flight message feed.

## Data to decode

Packet size (Mits per packet), interval (s) and EC per packet from the antenna cfgs (step 01 census). The transmit rate is `packetSize / packetInterval` Mits per second **[C data, rule [VERIFY]]**. The data size of each science data is from `ScienceDefs` (career 04). The transmit scalar per experiment is from the module (career 05).

## New shared sim rules

- `Transmission` (data, antenna, remaining Mits, last packet time, path). Each packet interval: draw `packetResourceCost` EC (if the vessel is short, the transmission stalls and resumes when there is power); remove `packetSize` from remaining; when remaining is 0, call the banking with the transmitted value.
- Which antenna: the best (highest power) direct or relay antenna with a connection, per the original's rule; one transmission at a time per antenna, a queue per vessel **[VERIFY]**.
- Connection loss mid-transfer: the original keeps the partial and retries or loses it; choose: pause and resume, no loss, flagged **[VERIFY]**.
- Signal strength effect on rate: none in the original or a scale by signal **[VERIFY]**; default none.
- An interrupted vessel (destroyed, recovered) with an unfinished transmission: the data returns to the container if the vessel lives on (no loss), else is lost.
- Events for contracts: `DataTransmitted` fires at completion only.

## UI

Result dialog's Transmit button disabled with "no connection" when unconnected; a progress readout in the part window ("sending 3 of 12 Mits, 0.4 EC/s"), flight messages for completion and for a stalled transfer; the science archive (career 06) notes the transmitted share.

## Save format

A vessel in flight with a transmission in progress saves the container data unchanged and the `Transmission` progress as part module state (`remaining`, `antennaPartId`); on load the transmission resumes. Revert restores.

## Verification

Unit: duration = size / rate, EC drawn = packets x cost, stall on EC shortage, pause and resume on link loss, completion banks exactly once. Harness: transmit an experiment from a probe with a relay, watch the balance rise at the end and not before; cut the link and see the pause.

## Risks

Large transmissions over many warp seconds require the packet loop to run on rails or in warp: compute analytically per step. Double-banking on save/load: key by data id.

## Owner observations needed

[VERIFY] Transmit time for one experiment on one antenna; whether a lost link loses the partial transfer; whether signal strength changes the transmit rate; the EC accounting per packet.
