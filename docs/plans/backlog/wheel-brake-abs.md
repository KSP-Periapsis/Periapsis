# Wheel brakes with anti-lock (ABS)

**Owner, 2026-10-31 (owner design choice, improves on the original).** Braking a plane on the runway locks the wheels,
so it slides and turns sideways. Add anti-lock braking: per braked wheel, limit brake torque so the wheel's slip ratio
stays near the peak of the tyre's friction curve (release when the wheel would lock, reapply as it spins up), so the
craft stops straight and keeps steering. Keep the player's brake input and the wheel's brake-torque setting as the
upper bound; the ABS only takes torque away. Test by numbers: stopping distance and heading change for the stock plane
braking from landing speed on the runway, with and without ABS.
