// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;

// Plan 1648 (ADR-020): the engine's web request, as the aerodynamics mod loads its icon textures with it (census: UnityWebRequest in
// UnityEngine.UnityWebRequestModule). As the old WWW stand-in (plan 1634), only local files are read: a "file://" address or a plain path finishes at
// once; any other address fails with an error, as the layer makes no network request.
namespace UnityEngine.Networking
{
    /// <summary>A request for a local file, finished when sent.</summary>
    public class UnityWebRequest : IDisposable
    {
        public UnityWebRequest(string url)
        {
            this.url = url ?? "";
            if (this.url.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
                LocalPath = Uri.TryCreate(this.url, UriKind.Absolute, out var u) ? u.LocalPath : this.url.Substring("file://".Length);
            else if (!this.url.Contains("://"))
                LocalPath = this.url;
        }

        public string url { get; set; }

        /// <summary>The file the address names, or null for a network address.</summary>
        public string LocalPath { get; }

        /// <summary>Null after a successful send.</summary>
        public string error { get; private set; }

        public bool isDone { get; private set; }

        public bool isNetworkError => false;

        public bool isHttpError => error != null;

        /// <summary>The file's bytes after a successful send.</summary>
        public byte[] Bytes { get; private set; } = Array.Empty<byte>();

        public UnityWebRequestAsyncOperation SendWebRequest()
        {
            if (LocalPath == null)
                error = "the layer reads local files only";
            else if (!System.IO.File.Exists(LocalPath))
                error = "file not found: " + LocalPath;
            else
                Bytes = System.IO.File.ReadAllBytes(LocalPath);
            isDone = true;
            return new UnityWebRequestAsyncOperation(this);
        }

        public static UnityWebRequest Get(string uri) => new UnityWebRequest(uri);

        public void Dispose()
        {
        }
    }

    /// <summary>A sent request (finished at once).</summary>
    public class UnityWebRequestAsyncOperation : AsyncOperation
    {
        internal UnityWebRequestAsyncOperation(UnityWebRequest request) => webRequest = request;

        public UnityWebRequest webRequest { get; }
    }
}
