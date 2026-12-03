// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine.EventSystems;

// Plan 1641: the layout and raycast names the body-config, texture-loader and click-blocker mods bind to (from the census of their references; the
// members are the engine vendor's public script reference). The canvas layout (plan 1622) does not read them: an aspect fitter keeps its settings,
// the layout is never "rebuilding" when asked, and a raycaster is a component with nothing to cast.
namespace UnityEngine.UI
{
    public interface ILayoutElement
    {
        float minWidth { get; }

        float preferredWidth { get; }

        float flexibleWidth { get; }

        float minHeight { get; }

        float preferredHeight { get; }

        float flexibleHeight { get; }

        int layoutPriority { get; }

        void CalculateLayoutInputHorizontal();

        void CalculateLayoutInputVertical();
    }

    public class AspectRatioFitter : UIBehaviour
    {
        public enum AspectMode
        {
            None = 0,
            WidthControlsHeight = 1,
            HeightControlsWidth = 2,
            FitInParent = 3,
            EnvelopeParent = 4,
        }

        public AspectMode aspectMode { get; set; }

        public float aspectRatio { get; set; } = 1f;
    }

    public class CanvasUpdateRegistry
    {
        public static bool IsRebuildingLayout() => false;

        public static bool IsRebuildingGraphics() => false;
    }

    public class GraphicRaycaster : MonoBehaviour
    {
    }
}
