// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using UnityEngine;

// Plan 1634: the game's first-pass assembly ships a third-party line-drawing library that SystemHeat's overlay draws its loop lines with (modsigs:
// Vectrosity.VectorLine, LineType, Joins). The names, kinds and signatures are bound by the mod; this stand-in keeps the line's points and look and draws
// nothing (the head does not draw mod lines yet [H]).
namespace Vectrosity
{
    /// <summary>How a line's points join up. Values [H].</summary>
    public enum LineType
    {
        Continuous = 0,
        Discrete = 1,
        Points = 2,
    }

    /// <summary>How segments meet. Values [H].</summary>
    public enum Joins
    {
        Fill = 0,
        Weld = 1,
        None = 2,
    }

    /// <summary>A drawn line: kept, never drawn.</summary>
    public class VectorLine
    {
        private static Camera _camera3D;

        public VectorLine(string name, List<Vector3> points, float width, LineType lineType, Joins joins)
        {
            this.name = name;
            points3 = points ?? new List<Vector3>();
            this.width = width;
            this.lineType = lineType;
            this.joins = joins;
        }

        public string name { get; set; }
        public List<Vector3> points3 { get; set; }
        public float width { get; private set; }
        public LineType lineType { get; }
        public Joins joins { get; }
        public bool active { get; set; } = true;
        public int layer { get; set; }
        public bool continuousTexture { get; set; }
        public Material material { get; set; }
        public Texture texture { get; set; }
        public Color32 color { get; private set; } = new Color32(255, 255, 255, 255);

        public void SetWidth(float w) => width = w;

        public void SetColor(Color32 c) => color = c;

        /// <summary>The summed segment lengths of a continuous line (each pair for a discrete one).</summary>
        public float GetLength()
        {
            var sum = 0f;
            var step = lineType == LineType.Discrete ? 2 : 1;
            for (var i = 0; i + 1 < points3.Count; i += step)
                sum += Vector3.Distance(points3[i], points3[i + 1]);
            return sum;
        }

        public void Draw3D()
        {
        }

        public static void SetCamera3D(Camera camera) => _camera3D = camera;

        public static void Destroy(ref VectorLine line) => line = null;
    }
}
