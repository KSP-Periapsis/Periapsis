// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors

// Plan 1648: canvas members the community fixes name (census). Kept; the head lays canvases out itself.
namespace UnityEngine
{
    public partial class Canvas
    {
        /// <summary>The event raised before canvases are drawn (nothing raises it here [H]).</summary>
        public delegate void WillRenderCanvases();

        public float planeDistance { get; set; } = 100f;

        public int sortingLayerID { get; set; }
    }
}
