# The tracking scenario's last step times out (the flight from the pad click)

**Found by:** plan 1641 (experimental branch). **Code:** the Godot `tracking` harness scenario (`godot/Scripts/Harness/Tracking/TrackingCheck.cs`,
step O) or the hub's resume from the pad; not checked on `main`.

`-harness tracking` at 1600x900, `PERIAPSIS_QUALITY=0`, `--max-fps 30`: every check passes except "timed out waiting for the flight from the pad
click" (the scenario waits 10 s for `HubActive` to go false after the pad click). It fails the same way on the stock install and on the planet-pack
copy, so it is not a mod's. Diagnosis so far: none [H: the resume takes longer than 10 s on a machine shared with other agents' runs, or the click
after Clear debris no longer reaches the pad]. Next step: read the log around the click and time the resume; run it on `main`.
