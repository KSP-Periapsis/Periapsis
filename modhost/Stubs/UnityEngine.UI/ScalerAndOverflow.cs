// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors

// Plan 1648 (ADR-020): canvas-UI members the community fixes name (census). Values are kept; the head lays canvases out itself.
namespace UnityEngine.UI
{
    /// <summary>Scales a canvas to the screen (its settings kept).</summary>
    public class CanvasScaler : EventSystems.UIBehaviour
    {
        public enum ScaleMode
        {
            ConstantPixelSize = 0,
            ScaleWithScreenSize = 1,
            ConstantPhysicalSize = 2,
        }

        public ScaleMode uiScaleMode { get; set; }

        public float scaleFactor { get; set; } = 1f;

        public float referencePixelsPerUnit { get; set; } = 100f;
    }

    public abstract partial class Graphic
    {
        private Material _material;

        /// <summary>The material drawn with (kept; the default is a plain one).</summary>
        public static Material defaultGraphicMaterial { get; } = new Material((Shader)null) { name = "Default UI Material" };

        public virtual Material defaultMaterial => defaultGraphicMaterial;

        public virtual Material material
        {
            get => _material ?? defaultMaterial;
            set => _material = value;
        }
    }

    public partial class Text
    {
        public HorizontalWrapMode horizontalOverflow { get; set; }

        public VerticalWrapMode verticalOverflow { get; set; }
    }
}

namespace UnityEngine.EventSystems
{
    public partial class EventSystem
    {
        /// <summary>The selected object (kept; the head owns keyboard focus).</summary>
        public GameObject currentSelectedGameObject { get; private set; }

        public void SetSelectedGameObject(GameObject selected) => currentSelectedGameObject = selected;

        public void SetSelectedGameObject(GameObject selected, BaseEventData pointer) => currentSelectedGameObject = selected;
    }
}
