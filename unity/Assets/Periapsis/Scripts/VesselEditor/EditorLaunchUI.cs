using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using TMPro;
using Periapsis.Sim.Craft;
using Periapsis.Data.Parts;
using Periapsis.Data.Config;
using Periapsis.Data.Scene;
using System.IO;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Launch button for the vessel editor.
    /// Writes the current draft to the active game's Editor/launch.craft via EditorAssemblyDraftCraftWriter,
    /// then hands off the craft path to WorldScene and loads the scene.
    /// </summary>
    public class EditorLaunchUI : MonoBehaviour
    {
        private VesselEditorController _controller;
        private PartCatalogue _catalogue;

        void Start()
        {
            _controller = gameObject.GetComponent<VesselEditorController>();
            if (_controller == null)
            {
                Debug.LogWarning("[Periapsis.EditorLaunchUI] Missing VesselEditorController on same GameObject.");
                enabled = false;
                return;
            }

            var registry = PartRegistry.Instance;
            if (registry == null)
            {
                Debug.LogWarning("[Periapsis.EditorLaunchUI] No PartRegistry found.");
                enabled = false;
                return;
            }

            var gameDataPath = registry.GameDataPath;
            if (string.IsNullOrEmpty(gameDataPath))
            {
                Debug.LogWarning("[Periapsis.EditorLaunchUI] Empty GameDataPath.");
                enabled = false;
                return;
            }

            var result = PartCatalogue.FromDirectory(gameDataPath);
            _catalogue = result.Catalogue.Parts.Count > 0 ? result.Catalogue : null;
            if (_catalogue == null)
            {
                Debug.LogWarning("[Periapsis.EditorLaunchUI] Empty catalogue — cannot load parts.");
                enabled = false;
                return;
            }

            BuildUI();
        }

        private void BuildUI()
        {
            var canvasGo = new GameObject("LaunchUICanvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 103;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            canvasGo.AddComponent<GraphicRaycaster>();

            var panel = new GameObject("LaunchUIPanel");
            panel.transform.SetParent(canvasGo.transform, false);
            var panelRect = panel.AddComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(0f, 0f);
            panelRect.anchorMax = new Vector2(0f, 0f);
            panelRect.pivot = new Vector2(0f, 0f);
            panelRect.anchoredPosition = new Vector2(12f, 12f);
            panelRect.sizeDelta = new Vector2(240f, 36f);
            var img = panel.AddComponent<Image>();
            img.color = new Color(0.12f, 0.12f, 0.12f, 0.92f);

            var layout = panel.AddComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(6, 6, 5, 5);
            layout.spacing = 4;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = true;
            layout.childControlWidth = true;
            layout.childControlHeight = true;

            AddButton(panel.transform, "Launch", OnLaunchClicked);
            AddButton(panel.transform, "Return", OnReturnClicked);
        }

        private void OnLaunchClicked()
        {
            LaunchDraft();
        }

        /// <summary>
        /// Save the draft (if any) through the Launch write path, request a Space Center
        /// entry, and load the world scene. An empty draft writes no file.
        /// </summary>
        private void OnReturnClicked()
        {
            if (_controller.Draft.Entries.Count > 0)
            {
                var path = TryWriteLaunchCraft();
                if (!string.IsNullOrEmpty(path))
                {
                    WorldState.SelectedCraftPath = path;
                    CopyToAutosave(path);
                }
            }

            Debug.Log("[Periapsis] Returning to Space Center from editor");
            EditorLaunchHandoff.RequestSpaceCenter();
            SceneManager.LoadScene("WorldScene");
        }

        private void LaunchDraft()
        {
            if (_controller.Draft.Entries.Count == 0)
            {
                Debug.Log("[Periapsis.EditorLaunchUI] Nothing to launch (empty draft).");
                return;
            }

            var path = TryWriteLaunchCraft();
            if (string.IsNullOrEmpty(path))
                return;

            WorldState.SelectedCraftPath = path;
            CopyToAutosave(path);

            // The building you built in decides the site: a spaceplane hangar craft goes to the
            // runway lying level, everything else stands on the pad.
            var site = _controller.Facility == EditorFacility.SPH
                ? LaunchSite.Runway
                : LaunchSite.Pad;

            Debug.Log($"[Periapsis] Launching {path} to {site}");
            EditorLaunchHandoff.RequestLaunch(path, site);
            SceneManager.LoadScene("WorldScene");
        }

        /// <summary>
        /// Mirror launch.craft to autosave so returning to the assembly building
        /// restores the craft that was just flown, without a manual Save.
        /// Plan 060: writes to the active game's Editor folder.
        /// </summary>
        private static void CopyToAutosave(string launchPath)
        {
            try
            {
                var auto = EditorSaveLoadUI.AutosaveCraftPath;
                var dir = Path.GetDirectoryName(auto);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);
                File.Copy(launchPath, auto, overwrite: true);
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("[Periapsis] Autosave copy failed: " + ex.Message);
            }
        }

        /// <summary>
        /// Plan 060: write to the active game's Editor/launch.craft.
        /// Returns the path, or null when there is nothing to write or the write failed.
        /// </summary>
        private string TryWriteLaunchCraft()
        {
            if (_controller.Draft.Entries.Count == 0)
                return null;

            try
            {
                var craftDir = GameSaveService.GetGameFolder().EditorPath(GameSaveService.EnsureActiveGame());
                Directory.CreateDirectory(craftDir);

                var path = Path.Combine(craftDir, "launch.craft");

                var craftDoc = EditorAssemblyDraftCraftWriter.Write(
                    _controller.Draft,
                    _catalogue,
                    "Launch Vehicle");

                var configFile = craftDoc.ToConfigFile();
                ConfigWriter.WriteFile(configFile, path);
                return path;
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[Periapsis] Craft write failed: {ex.Message}");
                return null;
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
            var layoutElement = go.AddComponent<LayoutElement>();
            layoutElement.flexibleWidth = 1f;
            layoutElement.minWidth = 80f;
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
