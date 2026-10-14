// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Lightweight MonoBehaviour attached to each catalogue row. Holds the part name so
    /// the click handler can retrieve it without relying on closure-captured strings
    /// (which Unity's event serialization sometimes corrupts).
    /// </summary>
    public class PartCatalogueCell : MonoBehaviour
    {
        public string PartName;
    }
}
