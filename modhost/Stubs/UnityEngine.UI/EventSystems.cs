// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;

// Plan 1621 (ADR-020): the event-system names corpus DLLs bind to in UnityEngine.UI (modsigs). Behaviour from the engine vendor's public script
// reference. There is no pointer: input reaches a control through the GUI model (CanvasUiRecorder), so raycasts find nothing [H].
namespace UnityEngine.EventSystems
{
    public interface IEventSystemHandler
    {
    }

    public interface IPointerEnterHandler : IEventSystemHandler
    {
        void OnPointerEnter(PointerEventData eventData);
    }

    public interface IPointerExitHandler : IEventSystemHandler
    {
        void OnPointerExit(PointerEventData eventData);
    }

    public interface IPointerDownHandler : IEventSystemHandler
    {
        void OnPointerDown(PointerEventData eventData);
    }

    public interface IPointerClickHandler : IEventSystemHandler
    {
        void OnPointerClick(PointerEventData eventData);
    }

    public interface IInitializePotentialDragHandler : IEventSystemHandler
    {
        void OnInitializePotentialDrag(PointerEventData eventData);
    }

    public interface IBeginDragHandler : IEventSystemHandler
    {
        void OnBeginDrag(PointerEventData eventData);
    }

    public interface IDragHandler : IEventSystemHandler
    {
        void OnDrag(PointerEventData eventData);
    }

    public interface IEndDragHandler : IEventSystemHandler
    {
        void OnEndDrag(PointerEventData eventData);
    }

    public interface IScrollHandler : IEventSystemHandler
    {
        void OnScroll(PointerEventData eventData);
    }

    /// <summary>A UI behaviour's base: the lifecycle methods a subclass overrides. Its object gets a RectTransform [H: the engine requires one per UI type].</summary>
    [RequireComponent(typeof(RectTransform))]
    public abstract class UIBehaviour : MonoBehaviour
    {
        protected virtual void Awake()
        {
        }

        protected virtual void OnEnable()
        {
        }

        protected virtual void Start()
        {
        }

        protected virtual void OnDisable()
        {
        }

        protected virtual void OnDestroy()
        {
        }

        protected virtual void OnRectTransformDimensionsChange()
        {
        }

        public virtual bool IsActive() => isActiveAndEnabled;

        /// <summary>Plan 1627: true once the object was destroyed (SCANsat's box slider answers the canvas element's IsDestroyed through this).</summary>
        public virtual bool IsDestroyed() => this == null;

        protected virtual void OnTransformParentChanged()
        {
        }

        protected virtual void OnCanvasGroupChanged()
        {
        }

        protected virtual void OnCanvasHierarchyChanged()
        {
        }

        protected virtual void OnBeforeTransformParentChanged()
        {
        }

        protected virtual void OnDidApplyAnimationProperties()
        {
        }

        protected virtual void OnValidate()
        {
        }

        protected virtual void Reset()
        {
        }
    }

    public class BaseEventData
    {
        public BaseEventData(EventSystem eventSystem) => currentInputModule = eventSystem;

        public EventSystem currentInputModule { get; }

        public bool used { get; private set; }

        public void Use() => used = true;
    }

    public class PointerEventData : BaseEventData
    {
        /// <summary>Which button. Values <c>[P]</c>.</summary>
        public enum InputButton
        {
            Left = 0,
            Right = 1,
            Middle = 2,
        }

        public PointerEventData(EventSystem eventSystem) : base(eventSystem)
        {
        }

        public Vector2 position { get; set; }

        public Vector2 delta { get; set; }

        public Vector2 scrollDelta { get; set; }

        public InputButton button { get; set; }

        public bool useDragThreshold { get; set; } = true;

        public Camera enterEventCamera => null;

        public Camera pressEventCamera => null;
    }

    public struct RaycastResult
    {
        public GameObject gameObject { get; set; }
    }

    public partial class EventSystem : UIBehaviour
    {
        private static EventSystem _current;

        public static EventSystem current
        {
            get
            {
                if (_current == null)
                    _current = new GameObject("EventSystem").AddComponent<EventSystem>();
                return _current;
            }
            set => _current = value;
        }

        /// <summary>Finds nothing: there is no pointer in the stand-in world [H].</summary>
        public void RaycastAll(PointerEventData eventDataCurrentPosition, List<RaycastResult> raycastResults) => raycastResults?.Clear();
    }
}
