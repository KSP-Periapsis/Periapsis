// csc warnings: CS8632 — Unity does not enable nullable ref types by default;
// pragma avoids annotating every file with #nullable for a project-wide setting.
#pragma warning disable CS8632
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Config;
using Periapsis.Data.Parts;
using System.Collections.Generic;
using System.Globalization;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Simple TWR (thrust-to-weight) and delta-V HUD in the bottom-right corner
    /// of the vessel editor. Only displays when the draft has at least one part.
    /// Reads engine specs via the registered PartCatalogue.
    /// </summary>
    public class ThrustHUD : MonoBehaviour
    {
        private VesselEditorController _controller;
        private GameObject _panel;
        private TextMeshProUGUI _textMesh;
        private PartCatalogue _catalogue;
        private IReadOnlyDictionary<string, double>? _densityMap;

        // Standard gravity for reference calculations (not tied to any body).
        private const float G0 = 9.80665f;

        void Start()
        {
            // ThrustHUD is added to the same GameObject as VesselEditorController.
            _controller = gameObject.GetComponent<VesselEditorController>();
            if (_controller == null)
            {
                Debug.LogWarning("[Periapsis.ThrustHUD] Missing VesselEditorController on same GameObject.");
                enabled = false;
                return;
            }

            var registry = PartRegistry.Instance;
            if (registry == null)
            {
                Debug.LogWarning("[Periapsis.ThrustHUD] No PartRegistry found.");
                enabled = false;
                return;
            }

            _catalogue = BuildCatalogue(registry, out var dm);
            _densityMap = dm;
            if (_catalogue == null || _catalogue.Parts.Count == 0)
            {
                Debug.LogWarning("[Periapsis.ThrustHUD] Empty catalogue — cannot parse engine modules.");
                enabled = false;
                return;
            }

            BuildUI();
        }

        void Update()
        {
            var entries = _controller.Draft.Entries;
            if (entries.Count == 0)
            {
                _textMesh.text = "TWR —\nDv —";
                return;
            }

            // Structural (dry) mass from PART definitions — all in kg
            var dryMassKg = MassFromEntries(_catalogue, entries);

            var (thrustVacN, ispVacS, thrustSLN, ispSLS) = EngineSpecsFromParts(_catalogue, entries);

            string twrStr = "—";

            // Propellant mass from RESOURCE declarations in tank parts — in kg (densities loaded with tonnesPerUnit: 1000)
            var propMassKg = ComputePropellantMass();
            var wetMassKg = dryMassKg + propMassKg;

            if (thrustVacN > 0 && wetMassKg > 0)
            {
                // Sea-level TWR as headline (matches reference game's editor display)
                var twrSL = thrustSLN / (wetMassKg * G0);
                var twrVac = thrustVacN / (wetMassKg * G0);
                twrStr = $"TWR {twrSL:F2} SL\n{twrVac:F2} vac";
            }

            string dvStr = "Dv —";
            if (thrustVacN > 0 && propMassKg > 0 && wetMassKg > 0)
            {
                var dryAfterBurn = wetMassKg - propMassKg;
                if (dryAfterBurn > 0)
                {
                    var dvSL = ispSLS * G0 * Mathf.Log((float)(wetMassKg / dryAfterBurn));
                    var dvVac = ispVacS * G0 * Mathf.Log((float)(wetMassKg / dryAfterBurn));
                    dvStr = $"Dv {(int)dvSL} SL\n{(int)dvVac} vac";
                }
            }

            _textMesh.text = $"{twrStr}\n{dvStr}";
        }

        private double ComputePropellantMass()
        {
            double estimated = 0;
            foreach (var e in _controller.Draft.Entries)
            {
                if (_catalogue != null && _catalogue.ByName.TryGetValue(e.PartName, out var def))
                {
                    // Parse RESOURCE nodes — stock tanks declare named resources with amounts.
                    foreach (var child in def.SourceNode.Nodes)
                    {
                        if (!string.Equals(child.Name, "RESOURCE", System.StringComparison.Ordinal))
                            continue;
                        var names = child.GetValues("name");
                        var amounts = child.GetValues("amount");
                        if (names.Count == 0 || amounts.Count == 0)
                            continue;
                        var resourceName = names[0].Trim();
                        if (!double.TryParse(amounts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var amount))
                            continue;

                        var density = _densityMap?.GetValueOrDefault(resourceName, 1.0) ?? 1.0;
                        estimated += amount * density;
                    }
                }
            }
            return estimated;
        }

        private static PartCatalogue? BuildCatalogue(PartRegistry registry, out IReadOnlyDictionary<string, double>? densityMap)
        {
            var gameDataPath = registry.GameDataPath;
            Debug.Log($"[ThrustHUD] GameDataPath='{gameDataPath}'");
            if (string.IsNullOrEmpty(gameDataPath))
            {
                densityMap = null;
                return null;
            }
            Debug.Log($"[ThrustHUD] Path exists: {System.IO.Directory.Exists(gameDataPath)}");

            // Load resource densities from stock RESOURCE_DEFINITION nodes.
            densityMap = ResourceDefinitionConfig.DensitiesFromDirectory(
                gameDataPath, tonnesPerUnit: 1000.0);
            Debug.Log($"[ThrustHUD] Densities loaded: {densityMap.Count} resources");

            // Walk GameData for all *.cfg and build a combined catalogue.
            // FromDirectory skips deprecated paths and isolates per-file errors.
            var result = PartCatalogue.FromDirectory(gameDataPath);
            Debug.Log($"[ThrustHUD] Catalogue: {result.Catalogue.Parts.Count} parts, {result.Errors.Count} errors");
            var shown = result.Errors.Count > 5 ? 5 : result.Errors.Count;
            for (int i = 0; i < shown; i++)
                Debug.LogWarning($"[ThrustHUD] Parse error: {result.Errors[i].Path} -> {result.Errors[i].Message}");
            return result.Catalogue.Parts.Count > 0 ? result.Catalogue : null;
        }

        private static double MassFromEntries(
            PartCatalogue catalogue, IReadOnlyList<EditorAssemblyDraftEntry> entries)
        {
            double total = 0;
            foreach (var e in entries)
            {
                // e.Mass is in tonnes (from the craft file / PART mass); convert to kg.
                double massKg = (e.Mass ?? 0) * 1000.0;
                if (massKg <= 0 && catalogue != null && catalogue.ByName.TryGetValue(e.PartName, out var def))
                {
                    if (def.Mass is double m && m > 0)
                        massKg = m * 1000;
                }
                if (massKg > 0)
                    total += massKg;
            }
            return total;
        }

        private static (double thrustVacN, double ispVacS, double thrustSLN, double ispSLS) EngineSpecsFromParts(
            PartCatalogue catalogue, IReadOnlyList<EditorAssemblyDraftEntry> entries)
        {
            double totalThrustKN = 0;
            double bestVacIsp = 0;
            double bestSLIsp = 0;

            foreach (var e in entries)
            {
                if (!catalogue.ByName.TryGetValue(e.PartName, out var partDef))
                    continue;

                // ModuleEngines / ModuleEnginesFX — read full spec
                if (DemoEngineModule.TryParseStockEngine(partDef, out var spec))
                {
                    totalThrustKN += spec.MaxThrustKiloNewtons;
                    var vIsp = spec.VacuumIspSeconds;
                    var sIsp = spec.SeaLevelIspSeconds;
                    if (vIsp > bestVacIsp) bestVacIsp = vIsp;
                    if (sIsp > bestSLIsp) bestSLIsp = sIsp;
                    continue;
                }

                // demo.engine fallback
                if (DemoEngineModule.TryFindOnPart(partDef, out var demoSpec))
                {
                    var thruster = DemoEngineModule.ToThruster(demoSpec);
                    totalThrustKN += thruster.ThrustForceNewtons / 1000.0;
                    if (demoSpec.IspSeconds > bestVacIsp) bestVacIsp = demoSpec.IspSeconds;
                    if (demoSpec.IspSeconds > bestSLIsp) bestSLIsp = demoSpec.IspSeconds;
                }
            }

            var thrustVacN = totalThrustKN * 1000;
            var thrustSLN = totalThrustKN * 1000;
            if (bestSLIsp > 0 && bestVacIsp > 0)
                thrustSLN = totalThrustKN * 1000 * (bestSLIsp / bestVacIsp);

            return (thrustVacN, bestVacIsp, thrustSLN, bestSLIsp);
        }

        private void BuildUI()
        {
            _panel = new GameObject("ThrustHUDCanvas");
            var canvas = _panel.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            var scaler = _panel.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);

            var box = new GameObject("ThrustHUDPanel");
            box.transform.SetParent(_panel.transform, false);
            var rt = box.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(1f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(1f, 0f);
            rt.anchoredPosition = new Vector2(-12f, 12f);
            rt.sizeDelta = new Vector2(200f, 86f);

            var img = box.AddComponent<Image>();
            img.color = new Color(0.12f, 0.12f, 0.12f, 0.92f);
            img.raycastTarget = false;

            var outline = box.AddComponent<Outline>();
            outline.effectColor = new Color(0.38f, 0.38f, 0.38f, 0.95f);
            outline.effectDistance = new Vector2(1f, -1f);

            var textGo = new GameObject("ThrustHUDText");
            textGo.transform.SetParent(box.transform, false);
            var textRt = textGo.AddComponent<RectTransform>();
            textRt.anchorMin = Vector2.zero;
            textRt.anchorMax = Vector2.one;
            textRt.offsetMin = new Vector2(10f, 8f);
            textRt.offsetMax = new Vector2(-10f, -8f);

            _textMesh = textGo.AddComponent<TextMeshProUGUI>();
            _textMesh.font = TMP_Settings.defaultFontAsset;
            _textMesh.fontSize = 16;
            _textMesh.fontStyle = FontStyles.Bold;
            _textMesh.alignment = TextAlignmentOptions.BottomRight;
            _textMesh.color = Color.white;
            _textMesh.raycastTarget = false;
            _textMesh.text = "TWR —\nDv —";
        }
    }
}
