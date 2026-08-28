using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Periapsis.Sim.Craft;
using Periapsis.Data.Parts;
using Periapsis.Data.Config;
using System.IO;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Save button and autosave timer for the vessel editor.
    /// Provides manual save to user-named .craft files and periodic autosave,
    /// both writing to Application.persistentDataPath/Craft/ via EditorAssemblyDraftCraftWriter.
    /// </summary>
    public class EditorSaveUI : MonoBehaviour
    {
        private VesselEditorController _controller;
        private PartCatalogue _catalogue;
        private TMP_InputField _shipNameField;
        private float _autosaveTimer;

        private const float AutosaveIntervalSeconds = 30f;

        void Start()
        {
            _controller = gameObject.GetComponent<VesselEditorController>();
            if (_controller == null)
            {
                Debug.LogWarning("[Periapsis.EditorSaveUI] Missing VesselEditorController on same GameObject.");
                enabled = false;
                return;
            }

            var registry = PartRegistry.Instance;
            if (registry == null)
            {
                Debug.LogWarning("[Periapsis.EditorSaveUI] No PartRegistry found.");
                enabled = false;
                return;
            }

            var gameDataPath = registry.GameDataPath;
            if (string.IsNullOrEmpty(gameDataPath))
            {
                Debug.LogWarning("[Periapsis.EditorSaveUI] Empty GameDataPath.");
                enabled = false;
                return;
            }

            var result = PartCatalogue.FromDirectory(gameDataPath);
            _catalogue = result.Catalogue.Parts.Count > 0 ? result.Catalogue : null;
            if (_catalogue == null)
            {
                Debug.LogWarning("[Periapsis.EditorSaveUI] Empty catalogue — cannot load parts.");
                enabled = false;
                return;
            }

            BuildUI();
        }

        void Update()
        {
            _autosaveTimer += Time.deltaTime;
            if (_autosaveTimer >= AutosaveIntervalSeconds)
            {
                _autosaveTimer = 0f;
                if (_controller.Draft.Entries.Count > 0)
                {
                    SaveDraft("autosave");
                }
            }
        }

        private void BuildUI()
        {
            var canvasGo = new GameObject("SaveUICanvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 101;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            canvasGo.AddComponent<GraphicRaycaster>();

            var panel = new GameObject("SaveUIPanel");
            panel.transform.SetParent(canvasGo.transform, false);
            var panelRect = panel.AddComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(0f, 1f);
            panelRect.anchorMax = new Vector2(0f, 1f);
            panelRect.pivot = new Vector2(0f, 1f);
            panelRect.anchoredPosition = new Vector2(12f, -12f);
            panelRect.sizeDelta = new Vector2(300f, 36f);
            var img = panel.AddComponent<Image>();
            img.color = new Color(0.12f, 0.12f, 0.12f, 0.92f);

            var layout = panel.AddComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(6, 6, 5, 5);
            layout.spacing = 4;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = true;

            // Create input field
            var inputFieldGo = new GameObject("ShipNameInput");
            inputFieldGo.transform.SetParent(panel.transform, false);
            _shipNameField = inputFieldGo.AddComponent<TMP_InputField>();
            _shipNameField.text = "Untitled Ship";
            _shipNameField.contentType = TMP_InputField.ContentType.Standard;
            _shipNameField.lineType = TMP_InputField.LineType.SingleLine;

            var inputImage = inputFieldGo.AddComponent<Image>();
            inputImage.color = new Color(0.2f, 0.2f, 0.2f, 0.95f);

            var textAreaGo = new GameObject("Text Area");
            textAreaGo.transform.SetParent(inputFieldGo.transform, false);
            var textAreaRect = textAreaGo.AddComponent<RectTransform>();
            textAreaRect.anchorMin = Vector2.zero;
            textAreaRect.anchorMax = Vector2.one;
            textAreaRect.offsetMin = new Vector2(4f, 4f);
            textAreaRect.offsetMax = new Vector2(-4f, -4f);

            var textGo = new GameObject("Text");
            textGo.transform.SetParent(textAreaGo.transform, false);
            var textMesh = textGo.AddComponent<TextMeshProUGUI>();
            textMesh.text = "Untitled Ship";
            textMesh.font = TMP_Settings.defaultFontAsset;
            textMesh.fontSize = 13;
            textMesh.color = Color.white;
            textMesh.raycastTarget = false;
            var textRect = textMesh.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;

            _shipNameField.textViewport = textAreaRect;
            _shipNameField.textComponent = textMesh;

            // Save button
            var buttonImage = AddButton(panel.transform, "Save", OnSaveClicked);
        }

        private void OnSaveClicked()
        {
            var shipName = _shipNameField != null && !string.IsNullOrWhiteSpace(_shipNameField.text)
                ? _shipNameField.text.Trim()
                : "Untitled Ship";
            SaveDraft(shipName);
        }

        private void SaveDraft(string shipName)
        {
            if (_controller.Draft.Entries.Count == 0)
            {
                Debug.Log("[Periapsis.EditorSaveUI] Nothing to save (empty draft).");
                return;
            }

            try
            {
                var craftDir = Path.Combine(Application.persistentDataPath, "Craft");
                Directory.CreateDirectory(craftDir);

                var path = Path.Combine(craftDir, shipName + ".craft");

                var craftDoc = EditorAssemblyDraftCraftWriter.Write(
                    _controller.Draft,
                    _catalogue,
                    shipName);

                var configFile = craftDoc.ToConfigFile();
                ConfigWriter.WriteFile(configFile, path);

                Debug.Log("[Periapsis] Saved craft to " + path);
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("[Periapsis] Save failed: " + ex.Message);
            }
        }

        private static Image AddButton(Transform parent, string caption, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(caption);
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.color = new Color(0.25f, 0.25f, 0.25f, 1f);
            var button = go.AddComponent<Button>();
            button.targetGraphic = img;
            if (onClick != null)
                button.onClick.AddListener(onClick);
            var textGo = new GameObject("Text");
            textGo.transform.SetParent(go.transform, false);
            var text = textGo.AddComponent<TextMeshProUGUI>();
            text.text = caption;
            text.font = TMP_Settings.defaultFontAsset;
            text.fontSize = 13;
            text.color = Color.white;
            text.alignment = TextAlignmentOptions.Center;
            text.raycastTarget = false;
            var textRect = text.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;
            return img;
        }
    }
}
