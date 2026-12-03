// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors

// Plan 1648 (ADR-020): a texture request over a local file (census: the aerodynamics mod's texture loader). The image is decoded by the image
// conversion stand-in (plan 1625), so a file it cannot decode gives an empty texture.
namespace UnityEngine.Networking
{
    public static class UnityWebRequestTexture
    {
        public static UnityWebRequest GetTexture(string uri) => new UnityWebRequest(uri);

        public static UnityWebRequest GetTexture(string uri, bool nonReadable) => new UnityWebRequest(uri);
    }

    public static class DownloadHandlerTexture
    {
        /// <summary>The sent request's file as a texture named after the file.</summary>
        public static Texture2D GetContent(UnityWebRequest www)
        {
            var tex = new Texture2D(2, 2);
            if (www != null && www.error == null && www.Bytes.Length > 0)
            {
                tex.LoadImage(www.Bytes);
                if (www.LocalPath != null)
                    tex.name = System.IO.Path.GetFileNameWithoutExtension(www.LocalPath);
            }
            return tex;
        }
    }
}
