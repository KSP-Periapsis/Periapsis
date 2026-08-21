using UnityEngine;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Minimal procedural exhaust effect for engine parts (Block 8).
    /// Creates a scaled quad at the thrust transform that glows with additive blending,
    /// coloured by engine type and scaled by throttle.
    /// No ParticleSystem dependency — uses a simple mesh + material.
    /// </summary>
    public class EngineExhaustEffect : MonoBehaviour
    {
        private MeshRenderer _renderer;
        private MeshFilter _meshFilter;
        private Transform _visual;
        private Color _baseColor;
        private float _maxScale;

        /// <summary>
        /// Create an exhaust effect as a child of the given thrust transform.
        /// </summary>
        public static EngineExhaustEffect Create(Transform thrustTransform, Color exhaustColor)
        {
            if (thrustTransform == null)
                return null;

            var go = new GameObject("ExhaustEffect");
            go.transform.SetParent(thrustTransform, false);
            go.transform.localPosition = new Vector3(0, -0.1f, 0);
            go.transform.localRotation = Quaternion.identity;

            // Create a small quad mesh
            var meshFilter = go.AddComponent<MeshFilter>();
            meshFilter.mesh = CreateQuadMesh();

            var renderer = go.AddComponent<MeshRenderer>();
            renderer.material = CreateExhaustMaterial(exhaustColor);

            var effect = go.AddComponent<EngineExhaustEffect>();
            effect._renderer = renderer;
            effect._meshFilter = meshFilter;
            effect._visual = go.transform;
            effect._baseColor = exhaustColor;
            effect._maxScale = 0.4f;

            // Start invisible
            go.transform.localScale = Vector3.zero;
            return effect;
        }

        /// <summary>
        /// Update the exhaust effect for the current frame.
        /// </summary>
        public void UpdateEffect(float throttle, bool isFiring)
        {
            if (_visual == null)
                return;

            if (!isFiring || throttle <= 0.001f)
            {
                _visual.localScale = Vector3.zero;
                return;
            }

            // Scale by throttle with a slight flicker
            var flicker = 1f + 0.05f * Mathf.Sin(Time.time * 30f);
            var scale = _maxScale * throttle * flicker;
            _visual.localScale = new Vector3(scale, scale, scale);

            // Always face the camera (billboard)
            if (Camera.main != null)
            {
                _visual.LookAt(Camera.main.transform);
            }
        }

        private static Mesh CreateQuadMesh()
        {
            var mesh = new Mesh();
            mesh.vertices = new Vector3[]
            {
                new Vector3(-0.5f, -0.5f, 0),
                new Vector3( 0.5f, -0.5f, 0),
                new Vector3( 0.5f,  0.5f, 0),
                new Vector3(-0.5f,  0.5f, 0),
            };
            mesh.uv = new Vector2[]
            {
                new Vector2(0, 0),
                new Vector2(1, 0),
                new Vector2(1, 1),
                new Vector2(0, 1),
            };
            mesh.triangles = new int[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateNormals();
            return mesh;
        }

        private static Material CreateExhaustMaterial(Color exhaustColor)
        {
            // Use Standard shader with emission for a simple glow
            var mat = new Material(Shader.Find("Standard"));
            mat.SetFloat("_Mode", 3); // Transparent mode
            mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
            mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
            mat.SetInt("_ZWrite", 0);
            mat.DisableKeyword("_ALPHATEST_ON");
            mat.DisableKeyword("_ALPHABLEND_ON");
            mat.EnableKeyword("_ALPHAPREMULTIPLY_ON");
            mat.renderQueue = 3000;

            // Emission for glow effect
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", exhaustColor * 2f);
            mat.color = new Color(exhaustColor.r, exhaustColor.g, exhaustColor.b, 0.6f);

            return mat;
        }

        /// <summary>
        /// Determine exhaust colour from engine definition data.
        /// Nuclear -> white-blue, high vacuum ratio -> blue, default -> yellow-orange.
        /// </summary>
        public static Color GetExhaustColor(Periapsis.Data.Parts.PartDefinition partDef)
        {
            if (partDef == null)
                return new Color(1f, 0.6f, 0.1f);

            var partName = partDef.Name ?? "";

            // Check for nuclear engine
            if (partName.Contains("LV-N") || partName.Contains("lv-n"))
                return new Color(0.7f, 0.8f, 1.0f);

            // Parse engine type and ISP from MODULE
            string engineType = null;
            double vacuumIsp = 0;
            double seaLevelIsp = 0;

            foreach (var child in partDef.SourceNode.Nodes)
            {
                if (child.Name != "MODULE")
                    continue;

                var names = child.GetValues("name");
                if (names.Count == 0)
                    continue;

                var moduleName = names[0].Trim();
                if (moduleName != "ModuleEngines" && moduleName != "ModuleEnginesFX")
                    continue;

                // Engine type
                var etVals = child.GetValues("engineType");
                if (etVals.Count > 0)
                    engineType = etVals[0].Trim();

                // ISP curve: key = 0 <vacIsp>, key = 1 <seaLevelIsp>
                foreach (var sub in child.Nodes)
                {
                    if (sub.Name != "atmosphereCurve")
                        continue;
                    var keys = sub.GetValues("key");
                    foreach (var key in keys)
                    {
                        var parts = key.Trim().Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
                        if (parts.Length >= 2)
                        {
                            if (parts[0] == "0" && double.TryParse(parts[1], System.Globalization.NumberStyles.Float,
                                System.Globalization.CultureInfo.InvariantCulture, out var vIsp))
                                vacuumIsp = vIsp;
                            else if (parts[0] == "1" && double.TryParse(parts[1], System.Globalization.NumberStyles.Float,
                                System.Globalization.CultureInfo.InvariantCulture, out var sIsp))
                                seaLevelIsp = sIsp;
                        }
                    }
                }
                break; // Use first engine module found
            }

            // Nuclear check by engine type
            if (engineType != null && engineType.Contains("Nuclear"))
                return new Color(0.7f, 0.8f, 1.0f);

            // High vacuum ISP ratio -> blue
            if (seaLevelIsp > 0 && vacuumIsp / seaLevelIsp > 1.3)
                return new Color(0.3f, 0.5f, 1.0f);

            // Default: yellow-orange
            return new Color(1f, 0.6f, 0.1f);
        }
    }
}
