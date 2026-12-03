// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors

// Plan 1648 (ADR-020): the physics-body and collider members the aerodynamics mod binds to (census, plan 1620). Values are what the host or the mod last
// wrote; nothing integrates them (our sim moves the craft).
namespace UnityEngine
{
    /// <summary>How a body's collisions are detected (the original's values; kept, nothing integrates it).</summary>
    public enum CollisionDetectionMode
    {
        Discrete = 0,
        Continuous = 1,
        ContinuousDynamic = 2,
        ContinuousSpeculative = 3,
    }

    public sealed partial class Rigidbody
    {
        /// <summary>The collision detection mode a mod sets (KAS's ejected connector switches it while it flies); kept.</summary>
        public CollisionDetectionMode collisionDetectionMode { get; set; }

        /// <summary>Plan 1762: the centre of mass a mod sets (kept; the host's own centre comes from the flight [H]).</summary>
        public Vector3 centerOfMass { get; set; }

        /// <summary>The principal moments, kg m² (kept; the host does not mirror our inertia here [H]).</summary>
        public Vector3 inertiaTensor { get; set; } = Vector3.one;

        public Quaternion inertiaTensorRotation { get; set; } = Quaternion.identity;

        /// <summary>Angular drag (kept; our sim computes its own).</summary>
        public float angularDrag { get; set; }

        /// <summary>The body's rotation: its transform's.</summary>
        public Quaternion rotation
        {
            get => transform == null ? Quaternion.identity : transform.rotation;
            set
            {
                if (transform != null)
                    transform.rotation = value;
            }
        }
    }

    public partial class MeshCollider
    {
        public Mesh sharedMesh { get; set; }
    }

    /// <summary>A box-shaped collider: its centre and size in the object's own frame.</summary>
    public class BoxCollider : Collider
    {
        public Vector3 center { get; set; }

        public Vector3 size { get; set; } = Vector3.one;
    }

    /// <summary>Plan 1665: a sphere-shaped collider (a part model's, kept so the part has a collider).</summary>
    public class SphereCollider : Collider
    {
        public Vector3 center { get; set; }

        public float radius { get; set; } = 0.5f;
    }

    /// <summary>Plan 1665: a capsule-shaped collider (a part model's; direction 0, 1, 2 = X, Y, Z).</summary>
    public class CapsuleCollider : Collider
    {
        public Vector3 center { get; set; }

        public float radius { get; set; } = 0.5f;

        public float height { get; set; } = 2f;

        public int direction { get; set; } = 1;
    }
}
