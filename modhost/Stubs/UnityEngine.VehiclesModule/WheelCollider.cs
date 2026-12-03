// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors

// Plan 1634: the vehicles module's stand-in (UnityEngine.WheelCollider in UnityEngine.VehiclesModule). Every name is a binding literal a mod DLL names
// (Firespitter's wheel and landing-gear modules: modsigs). Our sim runs its own wheels; this collider keeps what a mod writes and answers its reads from
// the host's ground cast, so nothing rolls through it.
namespace UnityEngine
{
    /// <summary>A wheel collider: suspension, tyre friction and torques are kept as written.</summary>
    public class WheelCollider : Collider
    {
        public float radius { get; set; } = 0.5f;
        public float suspensionDistance { get; set; } = 0.3f;
        public JointSpring suspensionSpring { get; set; }
        public WheelFrictionCurve forwardFriction { get; set; }
        public WheelFrictionCurve sidewaysFriction { get; set; }
        public float mass { get; set; } = 1f;
        public float motorTorque { get; set; }
        public float brakeTorque { get; set; }
        public float steerAngle { get; set; }

        /// <summary>The collider's centre in its object's space (the file's centre; Unity's property).</summary>
        public Vector3 center { get; set; }

        /// <summary>Plan 1799: the spin the sim reports (<see cref="PeriapsisReport"/>), revolutions a minute; 0 until the sim reports one.</summary>
        public float rpm { get; private set; }

        /// <summary>Plan 1799: whether the sim has reported the wheel's contact (<see cref="PeriapsisReport"/>); until then the ground cast answers.</summary>
        public bool PeriapsisContactKnown { get; private set; }

        /// <summary>Plan 1799: the ground contact the sim reported (valid when <see cref="PeriapsisContactKnown"/>).</summary>
        public bool PeriapsisGrounded { get; private set; }

        /// <summary>Plan 1799: the sim's measurement of this wheel after a step: whether it touches the ground, and its spin in revolutions a minute.</summary>
        public void PeriapsisReport(bool grounded, float revolutionsPerMinute)
        {
            PeriapsisContactKnown = true;
            PeriapsisGrounded = grounded;
            rpm = revolutionsPerMinute;
        }

        /// <summary>Whether the wheel touches the ground: the sim's contact when it has reported one (plan 1799), else a cast from the wheel's centre down its
        /// transform to the suspension's reach plus the radius, against the host's ground (<see cref="Physics.PeriapsisGround"/>) [P].</summary>
        public bool isGrounded => PeriapsisContactKnown ? PeriapsisGrounded
            : transform != null && Physics.Raycast(transform.position, -transform.up, out _, suspensionDistance + radius);

        /// <summary>The ground contact, as <see cref="isGrounded"/> finds it.</summary>
        public bool GetGroundHit(out WheelHit hit)
        {
            hit = default;
            if (transform == null || !Physics.Raycast(transform.position, -transform.up, out var ray, suspensionDistance + radius))
                return false;
            hit = new WheelHit { point = ray.point, normal = ray.normal, collider = ray.collider };
            return true;
        }
    }

    /// <summary>A wheel's ground contact.</summary>
    public struct WheelHit
    {
        public Collider collider { get; set; }
        public Vector3 point { get; set; }
        public Vector3 normal { get; set; }
        public float force { get; set; }
        public float forwardSlip { get; set; }
        public float sidewaysSlip { get; set; }
    }
}
