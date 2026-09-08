// csc warnings: CS8632 — Unity does not enable nullable ref types by default;
// pragma avoids annotating every file with #nullable for a project-wide setting.
#pragma warning disable CS8632
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Clickable hub structure (plan 022c). Owns collider, world-space label, hover
    /// scale/glow, and synthesized hover/click sounds. Knows nothing about what a
    /// click means — the controller wires <see cref="onClick"/>.
    ///
    /// Hover scale is applied to a <b>child</b> visual, never this transform: the
    /// site's placement code owns the structure root, and a billboarded label must
    /// not drag the body-fixed object. The label lives under SimHost (scale 1),
    /// not under the body mesh, so its metre size is the size you see at the
    /// 100 m hub camera.
    /// </summary>
    [DefaultExecutionOrder(50)]
    public class InteractiveMarker : MonoBehaviour
    {
        [Header("Look")]
        public Color colour = new Color(0.6f, 0.65f, 0.7f);
        public string labelText = "Marker";
        public Vector3 size = new Vector3(2f, 2f, 2f);
        public float hoverScale = 1.12f;
        public float glowStrength = 1.4f;
        [Tooltip("World-space TMP size — 6× the previous 5 so it reads at the 100 m hub camera.")]
        public float labelFontSize = 30f;

        [Header("Sound")]
        [Range(0f, 1f)]
        public float soundVolume = 0.12f;

        public UnityEvent onClick;

        private Transform _visual;
        private Vector3 _baseVisualScale;
        private Renderer _renderer;
        private Material _material;
        private Color _baseEmission;
        private bool _emissionWasOn;
        private Collider _collider;
        private TextMeshPro _label;
        private Transform _labelRoot;
        private AudioSource _audio;
        private AudioClip _hoverClip;
        private AudioClip _clickClip;
        private bool _hovered;
        private bool _interactive = true;
        private readonly List<RaycastResult> _uiHits = new List<RaycastResult>();

        void Awake()
        {
            if (onClick == null)
                onClick = new UnityEvent();
        }

        void Start()
        {
            EnsureVisual();
            EnsureAudio();
        }

        /// <summary>
        /// Parent the name under a scale-1 root (SimHost), not the body mesh.
        /// </summary>
        public void BindLabelRoot(Transform root)
        {
            if (root == null)
                return;
            _labelRoot = root;
            EnsureLabel();
        }

        /// <summary>
        /// Enable or disable pointer hits. Colliders stay off in Flight so a click
        /// cannot go through the hub into a structure that is only visually culled.
        /// </summary>
        public void SetInteractive(bool enabled)
        {
            _interactive = enabled;
            if (_collider != null)
                _collider.enabled = enabled;
            if (_label != null)
                _label.gameObject.SetActive(enabled);
            if (!enabled && _hovered)
                ClearHover();
        }

        void Update()
        {
            if (WorldState.CurrentMode != WorldMode.SpaceCenter)
            {
                if (_hovered)
                    ClearHover();
                if (_collider != null && _collider.enabled)
                    _collider.enabled = false;
                return;
            }

            if (!_interactive || _visual == null)
                return;

            var mouse = Mouse.current;
            var cam = Camera.main;
            if (mouse == null || cam == null)
            {
                if (_hovered)
                    ClearHover();
                return;
            }

            if (IsPointerOverUi(mouse))
            {
                if (_hovered)
                    ClearHover();
                return;
            }

            var over = IsThisMarkerUnderPointer(cam, mouse.position.ReadValue());

            if (over && !_hovered)
                BeginHover();
            else if (!over && _hovered)
                ClearHover();

            if (over && mouse.leftButton.wasPressedThisFrame)
                HandleClick();
        }

        void LateUpdate()
        {
            if (_label == null || !_label.gameObject.activeSelf)
                return;
            var cam = Camera.main;
            if (cam == null)
                return;

            _label.transform.position = transform.position + transform.up * (size.y * 0.5f + 3f);
            _label.transform.localScale = Vector3.one;
            var toCam = cam.transform.position - _label.transform.position;
            if (toCam.sqrMagnitude > 1e-8f)
                _label.transform.rotation = Quaternion.LookRotation(-toCam.normalized, cam.transform.up);
        }

        private void EnsureVisual()
        {
            _renderer = GetComponentInChildren<Renderer>();
            if (_renderer == null)
            {
                var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube.name = "MarkerVisual";
                cube.transform.SetParent(transform, false);
                cube.transform.localPosition = Vector3.zero;
                cube.transform.localRotation = Quaternion.identity;
                cube.transform.localScale = size;
                _renderer = cube.GetComponent<Renderer>();
            }

            _visual = _renderer.transform;
            _baseVisualScale = _visual.localScale;
            _collider = _visual.GetComponent<Collider>();
            if (_collider == null)
                _collider = _visual.gameObject.AddComponent<BoxCollider>();
            _collider.enabled = _interactive;

            _material = _renderer.material;
            _material.color = colour;
            _emissionWasOn = _material.IsKeywordEnabled("_EMISSION");
            _baseEmission = _material.HasProperty("_EmissionColor")
                ? _material.GetColor("_EmissionColor")
                : Color.black;
        }

        private void EnsureLabel()
        {
            if (_label != null || _labelRoot == null)
                return;

            var go = new GameObject("MarkerLabel_" + labelText);
            go.transform.SetParent(_labelRoot, false);

            _label = go.AddComponent<TextMeshPro>();
            _label.text = labelText;
            _label.fontSize = labelFontSize;
            _label.alignment = TextAlignmentOptions.Center;
            _label.textWrappingMode = TextWrappingModes.NoWrap;
            _label.overflowMode = TextOverflowModes.Overflow;
            _label.rectTransform.sizeDelta = new Vector2(40f, 8f);
            _label.color = Color.white;
            _label.outlineWidth = 0.25f;
            _label.outlineColor = new Color(0f, 0f, 0f, 0.9f);
            if (TMP_Settings.defaultFontAsset != null)
                _label.font = TMP_Settings.defaultFontAsset;
            var tmpRenderer = go.GetComponent<Renderer>();
            if (tmpRenderer != null)
                tmpRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        private void EnsureAudio()
        {
            _audio = gameObject.AddComponent<AudioSource>();
            _audio.playOnAwake = false;
            _audio.spatialBlend = 0f;
            _audio.loop = false;
            _hoverClip = SynthesizeTone("ksc-hover", frequencyHz: 880f, duration: 0.08f);
            _clickClip = SynthesizeTone("ksc-click", frequencyHz: 220f, duration: 0.12f);
        }

        private void BeginHover()
        {
            _hovered = true;
            _visual.localScale = _baseVisualScale * hoverScale;
            if (_material != null && _material.HasProperty("_EmissionColor"))
            {
                _material.EnableKeyword("_EMISSION");
                _material.SetColor("_EmissionColor", colour * glowStrength);
            }

            Play(_hoverClip);
        }

        private void ClearHover()
        {
            _hovered = false;
            if (_visual != null)
                _visual.localScale = _baseVisualScale;
            if (_material != null && _material.HasProperty("_EmissionColor"))
            {
                _material.SetColor("_EmissionColor", _baseEmission);
                if (!_emissionWasOn)
                    _material.DisableKeyword("_EMISSION");
            }
        }

        private void HandleClick()
        {
            Play(_clickClip);
            Debug.Log("[Periapsis] SC: clicked '" + labelText + "'");
            onClick.Invoke();
        }

        private void Play(AudioClip clip)
        {
            if (_audio == null || clip == null || soundVolume <= 0f)
                return;
            _audio.PlayOneShot(clip, soundVolume);
        }

        /// <summary>
        /// Closest <see cref="InteractiveMarker"/> along the ray, ignoring the body
        /// mesh and ground disc so they cannot steal the pointer.
        /// </summary>
        private bool IsThisMarkerUnderPointer(Camera cam, Vector2 screenPos)
        {
            var ray = cam.ScreenPointToRay(screenPos);
            var hits = Physics.RaycastAll(ray, cam.farClipPlane);
            var bestDist = float.MaxValue;
            InteractiveMarker best = null;
            for (var i = 0; i < hits.Length; i++)
            {
                var marker = hits[i].collider != null
                    ? hits[i].collider.GetComponentInParent<InteractiveMarker>()
                    : null;
                if (marker == null || !marker._interactive)
                    continue;
                if (hits[i].distance < bestDist)
                {
                    bestDist = hits[i].distance;
                    best = marker;
                }
            }
            return best == this;
        }

        private bool IsPointerOverUi(Mouse mouse)
        {
            // Do not use IsPointerOverGameObject() — with the Input System it
            // often stays true after a UI click (PlacementController, 017).
            if (EventSystem.current == null)
                return false;
            var eventData = new PointerEventData(EventSystem.current)
            {
                position = mouse.position.ReadValue()
            };
            _uiHits.Clear();
            EventSystem.current.RaycastAll(eventData, _uiHits);
            for (var i = 0; i < _uiHits.Count; i++)
            {
                var go = _uiHits[i].gameObject;
                if (go == null)
                    continue;
                if (go.GetComponentInParent<Selectable>() != null)
                    return true;
            }
            return false;
        }

        /// <summary>Short decaying sine — no audio files, none may come from the reference install.</summary>
        private static AudioClip SynthesizeTone(string name, float frequencyHz, float duration)
        {
            const int sampleRate = 22050;
            var samples = Mathf.Max(1, Mathf.RoundToInt(sampleRate * duration));
            var data = new float[samples];
            for (var i = 0; i < samples; i++)
            {
                var t = i / (float)sampleRate;
                var env = 1f - (t / duration);
                env *= env;
                data[i] = Mathf.Sin(2f * Mathf.PI * frequencyHz * t) * env;
            }

            var clip = AudioClip.Create(name, samples, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        void OnDisable()
        {
            if (_hovered)
                ClearHover();
        }

        void OnDestroy()
        {
            if (_label != null)
                Destroy(_label.gameObject);
        }
    }
}
