// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Shared floating-label-follows-pointer drag visual for the staging panel
    /// (docs/plans/018-editor-staging.md) — the part of drag-and-drop that is identical whether
    /// what's being dragged is one part chip (<see cref="EditorStagingDragItem"/>) or a whole
    /// stage row (<see cref="EditorStagingStageDragItem"/>). Purely visual; each subclass only
    /// supplies <see cref="DisplayLabel"/> and whatever identity field its own drop-side handling
    /// needs — the actual reassignment happens in <see cref="EditorStagingDropZone.OnDrop"/>.
    /// Also carries hover (<see cref="OnHoverChanged"/>), unrelated to dragging but convenient to
    /// share here since both chip and stage-row hover need the exact same "tell the hangar view
    /// to highlight/unhighlight a set of parts" callback shape.
    /// </summary>
    public abstract class EditorStagingDragVisual : MonoBehaviour,
        IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerEnterHandler, IPointerExitHandler
    {
        public string DisplayLabel;

        /// <summary>Called with <c>true</c> on hover start, <c>false</c> on hover end. Set by whoever builds this row/chip.</summary>
        public Action<bool> OnHoverChanged;

        private RectTransform _ghost;
        private Canvas _canvas;

        public void OnPointerEnter(PointerEventData eventData) => OnHoverChanged?.Invoke(true);

        public void OnPointerExit(PointerEventData eventData) => OnHoverChanged?.Invoke(false);

        public void OnBeginDrag(PointerEventData eventData)
        {
            _canvas = GetComponentInParent<Canvas>();
            if (_canvas == null)
                return;

            var ghostGo = new GameObject("StagingDragGhost");
            ghostGo.transform.SetParent(_canvas.transform, false);
            ghostGo.transform.SetAsLastSibling();
            _ghost = ghostGo.AddComponent<RectTransform>();
            _ghost.sizeDelta = new Vector2(160f, 22f);

            var img = ghostGo.AddComponent<Image>();
            img.color = new Color(0.3f, 0.3f, 0.3f, 0.9f);
            img.raycastTarget = false;

            var textGo = new GameObject("Text");
            textGo.transform.SetParent(ghostGo.transform, false);
            var text = textGo.AddComponent<TextMeshProUGUI>();
            text.text = DisplayLabel;
            text.font = TMP_Settings.defaultFontAsset;
            text.fontSize = 11;
            text.color = Color.white;
            text.alignment = TextAlignmentOptions.Center;
            text.raycastTarget = false;
            var textRect = text.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;

            MoveGhostTo(eventData.position);
        }

        public void OnDrag(PointerEventData eventData)
        {
            MoveGhostTo(eventData.position);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (_ghost != null)
                Destroy(_ghost.gameObject);
            _ghost = null;
        }

        private void MoveGhostTo(Vector2 screenPosition)
        {
            if (_ghost == null || _canvas == null)
                return;

            var camera = _canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : _canvas.worldCamera;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    (RectTransform)_canvas.transform, screenPosition, camera, out var localPoint))
            {
                _ghost.anchoredPosition = localPoint;
            }
        }
    }
}
