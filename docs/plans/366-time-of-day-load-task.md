# 366 task — time of day load

1. `World.SetUniversalTime`: after setting the clock, refresh body positions/velocities when the world has body ephemerides.
2. `World.FromFlightSave`: read FLIGHTSTATE `UT`; loaded clock = max(saved UT, newest vessel EPH).
3. Add `TimeOfDayLoad366Tests` (resume sun direction, hub save without vessel, saved UT past vessel epoch).
4. Run the targeted tests, then the full `dotnet test Periapsis.sln` once.

Done when: all pass and the tests fail with the World change reverted.
