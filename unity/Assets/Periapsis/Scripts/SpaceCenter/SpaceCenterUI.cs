// csc warnings: CS8632 — Unity does not enable nullable ref types by default;
// pragma avoids annotating every file with #nullable for a project-wide setting.
#pragma warning disable CS8632
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Hub screen text (plan 022c): control hints and the "no craft selected"
    /// message. Visible only in Space Center mode. Built the same way as
    /// <see cref="SettingsUI"/> (runtime Canvas + TextMeshPro) rather than OnGUI,
    /// and anchored at the bottom so it does not overlap <see cref="DebugOverlay"/>.
    /// </summary>
    [RequireComponent(typeof(DemoFreePlayHost))]
    public class SpaceCenterUI : MonoBehaviour
    {
        private GameObject _canvasGo;
        private GameObject _hintGo;
        private GameObject _messageGo;
        private TextMeshProUGUI _messageText;
        private bool _built;

        void Start()
        {
            EnsureBuilt();
            ApplyMode(WorldState.CurrentMode);
        }

        void Update()
        {
            ApplyMode(WorldState.CurrentMode);
        }

        /// <summary>Show the no-craft warning. No-op outside Space Center mode.</summary>
        public void ShowNoCraftMessage()
        {
            EnsureBuilt();
            if (WorldState.CurrentMode != WorldMode.SpaceCenter)
                return;
            _messageText.text = "No craft selected — build one in the assembly building.";
            _messageGo.SetActive(true);
            StopNoticeTimer();
        }

        public void HideNoCraftMessage()
        {
            StopNoticeTimer();
            if (_messageGo != null)
                _messageGo.SetActive(false);
        }

        /// <summary>
        /// Transient hub notice (plan 037, "the existing message slot opens") — reuses the same
        /// amber message label as the no-craft warning. A newer notice overwrites the current one
        /// and restarts the auto-clear timer, so rapid clicks keep showing the latest text instead
        /// of flickering. No-op outside Space Center mode.
        /// </summary>
        public void ShowNotice(string text)
        {
            EnsureBuilt();
            if (WorldState.CurrentMode != WorldMode.SpaceCenter)
                return;
            _messageText.text = text;
            _messageGo.SetActive(true);
            StartNoticeTimer();
        }

        /// <summary>How long a notice stays up before auto-clearing.</summary>
        private const float NoticeDurationSeconds = 4f;

        private Coroutine _noticeTimer;

        private void StartNoticeTimer()
        {
            if (_noticeTimer != null)
                StopCoroutine(_noticeTimer);
            _noticeTimer = StartCoroutine(NoticeTimerRoutine());
        }

        private void StopNoticeTimer()
        {
            if (_noticeTimer == null)
                return;
            StopCoroutine(_noticeTimer);
            _noticeTimer = null;
        }

        private IEnumerator NoticeTimerRoutine()
        {
            yield return new WaitForSeconds(NoticeDurationSeconds);
            _noticeTimer = null;
            if (_messageGo != null)
                _messageGo.SetActive(false);
        }

        private void ApplyMode(WorldMode mode)
        {
            EnsureBuilt();
            var hub = mode == WorldMode.SpaceCenter;
            _canvasGo.SetActive(hub);
            if (!hub)
                HideNoCraftMessage();
        }

        private void EnsureBuilt()
        {
            if (_built)
                return;
            _built = true;

            _canvasGo = new GameObject("SpaceCenterCanvas");
            _canvasGo.transform.SetParent(transform, false);
            var canvas = _canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            // Below SettingsUI (100), above the world; DebugOverlay is OnGUI at (10,10).
            canvas.sortingOrder = 20;
            var scaler = _canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            _canvasGo.AddComponent<GraphicRaycaster>();

            _hintGo = CreateLabel(
                _canvasGo.transform,
                "HubHint",
                "Right-drag: orbit    Scroll: zoom    Click a building to enter it",
                16f,
                new Vector2(0.5f, 0f),
                new Vector2(0f, 28f),
                Color.white);

            _messageGo = CreateLabel(
                _canvasGo.transform,
                "NoCraftMessage",
                "",
                18f,
                new Vector2(0.5f, 0f),
                new Vector2(0f, 58f),
                new Color(1f, 0.85f, 0.4f));
            _messageText = _messageGo.GetComponent<TextMeshProUGUI>();
            _messageGo.SetActive(false);
        }

        private static GameObject CreateLabel(
            Transform parent,
            string name,
            string content,
            float fontSize,
            Vector2 anchor,
            Vector2 anchoredPos,
            Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = new Vector2(0.5f, 0f);
            rect.anchoredPosition = anchoredPos;
            rect.sizeDelta = new Vector2(900f, fontSize + 12f);

            var text = go.AddComponent<TextMeshProUGUI>();
            text.text = content;
            text.font = TMP_Settings.defaultFontAsset;
            text.fontSize = fontSize;
            text.color = color;
            text.alignment = TextAlignmentOptions.Center;
            text.raycastTarget = false;
            return go;
        }
    }
}
