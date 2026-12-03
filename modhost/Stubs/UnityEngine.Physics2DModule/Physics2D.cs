// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
// Plan 1629: the 2D physics module's stand-in (UnityEngine.Physics2D and Rigidbody2D in UnityEngine.Physics2DModule, modsigs: ModuleManager's load
// screen animation binds them). There is no 2D physics in the layer: the values are kept and nothing moves [H].

namespace UnityEngine
{
    /// <summary>The 2D physics settings: gravity, kept.</summary>
    public static class Physics2D
    {
        public static Vector2 gravity { get; set; } = new Vector2(0f, -9.81f);
    }

    /// <summary>A 2D body: its pose and mass are kept; a move sets the pose at once [H: no simulation].</summary>
    public class Rigidbody2D : Component
    {
        public float mass { get; set; } = 1f;

        public bool isKinematic { get; set; }

        public Vector2 position { get; set; }

        public float rotation { get; set; }

        public void MovePosition(Vector2 position) => this.position = position;

        public void MoveRotation(float angle) => rotation = angle;
    }
}
