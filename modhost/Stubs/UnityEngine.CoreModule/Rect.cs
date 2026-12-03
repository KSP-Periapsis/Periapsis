// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors

// Plan 1615 (ADR-020): a screen rectangle, so a type whose fields name it loads (Near Future Electrical's control windows keep one).
// The layer draws no mod windows; the members are the script reference's plain geometry.
namespace UnityEngine
{
    public partial struct Rect
    {
        public Rect(float x, float y, float width, float height)
        {
            this.x = x;
            this.y = y;
            this.width = width;
            this.height = height;
        }

        /// <summary>Plan 1646: a rectangle from its edges (script reference Rect.MinMaxRect).</summary>
        public static Rect MinMaxRect(float xmin, float ymin, float xmax, float ymax) => new Rect(xmin, ymin, xmax - xmin, ymax - ymin);

        /// <summary>Plan 1642: a copy (the alarm-clock mod).</summary>
        public Rect(Rect source)
            : this(source.x, source.y, source.width, source.height)
        {
        }

        /// <summary>Plan 1642: a rectangle from its corner and size.</summary>
        public Rect(Vector2 position, Vector2 size)
            : this(position.x, position.y, size.x, size.y)
        {
        }

        public Vector2 center
        {
            get => new Vector2(x + width / 2, y + height / 2);
            set
            {
                x = value.x - width / 2;
                y = value.y - height / 2;
            }
        }

        public bool Overlaps(Rect other) => other.xMax > x && other.x < xMax && other.yMax > y && other.y < yMax;

        public float x { get; set; }
        public float y { get; set; }
        public float width { get; set; }
        public float height { get; set; }
        /// <summary>Plan 1629: setting the left edge keeps the right edge (script reference: Rect.xMin).</summary>
        public float xMin
        {
            get => x;
            set
            {
                var right = x + width;
                x = value;
                width = right - value;
            }
        }
        /// <summary>Plan 1634 (RasterPropMonitor): the edges are settable; setting one keeps the opposite edge (script reference).</summary>
        public float yMin
        {
            get => y;
            set
            {
                var bottom = y + height;
                y = value;
                height = bottom - value;
            }
        }

        public float xMax
        {
            get => x + width;
            set => width = value - x;
        }

        public float yMax
        {
            get => y + height;
            set => height = value - y;
        }

        /// <summary>Plan 1627 (SCANsat.Unity): the corner and the size as vectors.</summary>
        public Vector2 position
        {
            get => new Vector2(x, y);
            set
            {
                x = value.x;
                y = value.y;
            }
        }

        public Vector2 size
        {
            get => new Vector2(width, height);
            set
            {
                width = value.x;
                height = value.y;
            }
        }

        public bool Contains(Vector2 point) => point.x >= x && point.x < x + width && point.y >= y && point.y < y + height;

        /// <summary>Plan 1631 (Kerbal Actuators): the point's x and y, its z ignored (the public reference).</summary>
        public bool Contains(Vector3 point) => Contains(new Vector2(point.x, point.y));
    }

    /// <summary>Padding of a style (a type reference only).</summary>
    public class RectOffset
    {
        public RectOffset() { }

        public RectOffset(int left, int right, int top, int bottom)
        {
            this.left = left;
            this.right = right;
            this.top = top;
            this.bottom = bottom;
        }

        public int left { get; set; }
        public int right { get; set; }
        public int top { get; set; }
        public int bottom { get; set; }

        /// <summary>Plan 1642: left plus right, top plus bottom.</summary>
        public int horizontal => left + right;

        public int vertical => top + bottom;
    }

    /// <summary>Plan 1642: the pointer's look (the alarm-clock and autopilot mods set it; the head draws its own) [H: accepted, nothing changes].</summary>
    public static class Cursor
    {
        public static bool visible { get; set; } = true;

        public static CursorLockMode lockState { get; set; }

        public static void SetCursor(Texture2D texture, Vector2 hotspot, CursorMode cursorMode)
        {
        }
    }

    public enum CursorMode
    {
        Auto = 0,
        ForceSoftware = 1,
    }

    public enum CursorLockMode
    {
        None = 0,
        Locked = 1,
        Confined = 2,
    }
}
