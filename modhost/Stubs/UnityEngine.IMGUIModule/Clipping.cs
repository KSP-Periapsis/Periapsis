// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace UnityEngine
{
    /// <summary>Plan 1635 (Contract Configurator): what text past a style's edge does. Values [P].</summary>
    public enum TextClipping
    {
        Overflow = 0,
        Clip = 1,
    }

    public partial class GUIStyle
    {
        /// <summary>Plan 1635: kept, not drawn.</summary>
        public TextClipping clipping { get; set; }
    }
}
