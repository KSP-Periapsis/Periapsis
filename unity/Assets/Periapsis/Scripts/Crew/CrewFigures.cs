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

        /// <summary>Suit colour per role (the shared rule, plan 285).</summary>
        public static Color RoleColour(string role)
        {
            var c = Periapsis.Sim.Presentation.CrewFigureRules.RoleColour(role);
            return new Color((float)c.R, (float)c.G, (float)c.B);
        }

        /// <summary>
        /// A figure about 1.25 m tall whose origin is its centre of mass, 0.35 m above its feet (the sim's
        /// EVA radius). The pieces are the shared <see cref="Periapsis.Sim.Presentation.CrewFigureRules.Person"/>.
        /// </summary>
        public static GameObject BuildPerson(Color suit)
        {
            var root = new GameObject("CrewFigure");
            var colour = new Periapsis.Sim.Presentation.FigureColour(suit.r, suit.g, suit.b);
            Build(root, Periapsis.Sim.Presentation.CrewFigureRules.Person(colour));
            return root;
        }

        /// <summary>A pole and a cloth panel in our own colours (no flag image), origin at the pole's foot.</summary>
        public static GameObject BuildFlag()
        {
            var root = new GameObject("FlagFigure");
            Build(root, Periapsis.Sim.Presentation.CrewFigureRules.Flag());
            return root;
        }

        private static void Build(GameObject root, System.Collections.Generic.IReadOnlyList<Periapsis.Sim.Presentation.FigurePiece> pieces)
        {
            // The figure's own frame (+X right, +Y up, +Z facing) maps onto the part frame the renderer places a clone in.
            var toUp = Quaternion.LookRotation(FacingAxis.normalized, UpAxis.normalized);
            foreach (var piece in pieces)
            {
                var type = piece.Shape == Periapsis.Sim.Presentation.FigureShape.Capsule ? PrimitiveType.Capsule
                    : piece.Shape == Periapsis.Sim.Presentation.FigureShape.Sphere ? PrimitiveType.Sphere
                    : piece.Shape == Periapsis.Sim.Presentation.FigureShape.Cylinder ? PrimitiveType.Cylinder
                    : PrimitiveType.Cube;
                Part(root, type, piece.Name, toUp * new Vector3((float)piece.X, (float)piece.Y, (float)piece.Z), toUp,
                    new Vector3((float)piece.SX, (float)piece.SY, (float)piece.SZ),
                    new Color((float)piece.Colour.R, (float)piece.Colour.G, (float)piece.Colour.B));
            }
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
