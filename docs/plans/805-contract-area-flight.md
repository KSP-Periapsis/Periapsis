# 805 - Contract area in the flight map

**Owner request (2026-10-31):** plans 795/797 draw a contract's area only for the highlighted contract, and nothing highlights one in a flight.

## Done

- The tool rail's Overlays row "Contract area" is listed in a flight's map whenever an accepted contract asks for a place. Each press steps through those contracts (none, first, second, ..., none) by highlighting the contract on the map; the row's detail line names the contract, its place and the cell count. In the tracking station the row stays a plain switch.
- `DemoFreePlaySession.ActiveContractsWithArea()` lists the accepted contracts with a place; the map reads it at most twice a second. The raster is still built once per place on a worker thread (plan 793), nothing per frame.
- Not done: a ground marker or direction pointer in the flight view (not the map).

## Check

`-harness mission-control` (`BuildAreaFlightSteps`): in a flight with the map shown, the row is listed with nothing drawn, the first presses pick the contract (17 cells, mesh visible, row on), further presses clear it. Numbers under `flightArea*`.
