// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Plan 071c §16: project-authored stand-ins for a person outside and a flag, built from primitives.
    /// Nothing here is loaded from the reference install — not a model, texture or flag image — because
    /// the look of the original's crew and flags is its own; a proper model is a future art task.
    /// </summary>
    public static class CrewFigures
    {
        /// <summary>
        /// The person's up in the part frame the renderer places a part clone in. A craft part's model
        /// has its stack axis on +Y, which becomes the vessel's nose (body +Z); the person's up is body
        /// +Y, which the assembly-to-body basis (+90 deg about X) reaches from part -Z. Measured in the
        /// Editor in plan 071c's outcome (figure up against local vertical).
        /// </summary>
        public static Vector3 UpAxis = new Vector3(0f, 0f, -1f);

        /// <summary>The person's facing in the part frame (body +Z = part +Y).</summary>
        public static Vector3 FacingAxis = new Vector3(0f, 1f, 0f);

        /// <summary>Suit colour per role. [H] — our choice.</summary>
        public static Color RoleColour(string role)
        {
            switch (role)
            {
                case "Engineer": return new Color(0.95f, 0.65f, 0.15f);
                case "Scientist": return new Color(0.25f, 0.75f, 0.35f);
                case "Tourist": return new Color(0.75f, 0.75f, 0.8f);
                default: return new Color(0.2f, 0.45f, 0.95f);
            }
        }

        /// <summary>
        /// A figure about 1.25 m tall whose origin is its centre of mass, 0.35 m above its feet (the sim's
        /// EVA radius): a capsule body, a sphere helmet with a dark visor and a backpack box behind.
        /// </summary>
        public static GameObject BuildPerson(Color suit)
        {
            var root = new GameObject("CrewFigure");
            var up = UpAxis.normalized;
            var facing = FacingAxis.normalized;
            var toUp = Quaternion.LookRotation(facing, up);

            var feet = -0.35f;
            Part(root, PrimitiveType.Capsule, "Body", up * (feet + 0.45f), toUp, new Vector3(0.42f, 0.45f, 0.36f), suit);
            Part(root, PrimitiveType.Sphere, "Helmet", up * (feet + 1.05f), toUp, new Vector3(0.38f, 0.38f, 0.38f), new Color(0.92f, 0.92f, 0.95f));
            Part(root, PrimitiveType.Cube, "Visor", up * (feet + 1.06f) + facing * 0.15f, toUp, new Vector3(0.26f, 0.16f, 0.1f), new Color(0.08f, 0.1f, 0.15f));
            Part(root, PrimitiveType.Cube, "Backpack", up * (feet + 0.62f) - facing * 0.24f, toUp, new Vector3(0.36f, 0.48f, 0.18f), new Color(0.35f, 0.36f, 0.4f));
            return root;
        }

        /// <summary>A pole and a cloth panel in our own colours (no flag image), origin at the pole's foot.</summary>
        public static GameObject BuildFlag()
        {
            var root = new GameObject("FlagFigure");
            var up = UpAxis.normalized;
            var facing = FacingAxis.normalized;
            var toUp = Quaternion.LookRotation(facing, up);
            var side = Vector3.Cross(up, facing).normalized;
            Part(root, PrimitiveType.Cylinder, "Pole", up * 1.2f, toUp, new Vector3(0.05f, 1.2f, 0.05f), new Color(0.8f, 0.8f, 0.82f));
            Part(root, PrimitiveType.Cube, "Cloth", up * 2.0f + side * 0.45f, toUp, new Vector3(0.9f, 0.6f, 0.02f), new Color(0.15f, 0.35f, 0.75f));
            Part(root, PrimitiveType.Cube, "Stripe", up * 2.0f + side * 0.45f + facing * 0.012f, toUp, new Vector3(0.9f, 0.12f, 0.01f), new Color(0.95f, 0.85f, 0.2f));
            return root;
        }

        private static void Part(GameObject root, PrimitiveType type, string name, Vector3 position, Quaternion rotation, Vector3 scale, Color colour)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            var collider = go.GetComponent<Collider>();
            if (collider != null)
                Object.Destroy(collider);
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = position;
            go.transform.localRotation = rotation;
            go.transform.localScale = scale;
            var renderer = go.GetComponent<Renderer>();
            if (renderer != null)
                renderer.material.color = colour;
        }
    }
}
