using UnityEngine;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Generates a simple procedural starfield skybox at runtime and assigns it via
    /// RenderSettings.skybox. Without this, Unity's default flat/gradient skybox gives no
    /// visual feedback when the camera rotates — the background looks the same wherever
    /// you look, which is disorienting for a free-look space camera.
    /// </summary>
    public class StarfieldSkybox : MonoBehaviour
    {
        [Tooltip("Cube face resolution.")]
        public int faceSize = 256;

        [Tooltip("Fraction of pixels that are stars.")]
        public float starDensity = 0.001f;

        void Awake()
        {
            RenderSettings.skybox = BuildSkyboxMaterial();
        }

        private Material BuildSkyboxMaterial()
        {
            var mat = new Material(Shader.Find("Skybox/6 Sided"));
            const int seedBase = 12345;
            mat.SetTexture("_FrontTex", GenerateFaceTexture(seedBase + 0));
            mat.SetTexture("_BackTex", GenerateFaceTexture(seedBase + 1));
            mat.SetTexture("_LeftTex", GenerateFaceTexture(seedBase + 2));
            mat.SetTexture("_RightTex", GenerateFaceTexture(seedBase + 3));
            mat.SetTexture("_UpTex", GenerateFaceTexture(seedBase + 4));
            mat.SetTexture("_DownTex", GenerateFaceTexture(seedBase + 5));
            return mat;
        }

        private Texture2D GenerateFaceTexture(int seed)
        {
            var tex = new Texture2D(faceSize, faceSize, TextureFormat.RGBA32, false);
            var pixels = new Color[faceSize * faceSize];
            for (var i = 0; i < pixels.Length; i++)
                pixels[i] = Color.black;

            var rng = new System.Random(seed);
            var starCount = Mathf.RoundToInt(faceSize * faceSize * starDensity);
            for (var s = 0; s < starCount; s++)
            {
                var x = rng.Next(faceSize);
                var y = rng.Next(faceSize);
                var brightness = 0.2f + (float)rng.NextDouble() * 0.3f;
                pixels[y * faceSize + x] = new Color(brightness, brightness, brightness);
            }

            tex.SetPixels(pixels);
            tex.Apply();
            tex.wrapMode = TextureWrapMode.Clamp;
            return tex;
        }
    }
}
