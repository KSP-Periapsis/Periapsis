// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;
using UnityEngine.UI;

namespace KSP.UI.Screens
{
    /// <summary>Plan 1865 (KIS's pickup reads the editor's part list when it wakes): the type and the members KIS names, so the type loads. The host has no
    /// editor part list window, so <see cref="Instance"/> is null [H].</summary>
    public class EditorPartList : MonoBehaviour
    {
        public static EditorPartList Instance => null;

        public EditorPartIcon partPrefab;

        public ScrollRect partListScrollRect;
    }

    /// <summary>Plan 1865: the editor's part icon, the type of <see cref="EditorPartList.partPrefab"/>.</summary>
    public class EditorPartIcon : MonoBehaviour
    {
        /// <summary>Plan 1871: the materials of a model's renderers, in order, for a variant's shaders to be applied to (KIS's inventory icon of a
        /// container with a variant list: a missing method stopped the inventory from opening). The host keeps the model's own materials [H].</summary>
        public static Material[] CreateMaterialArray(GameObject model)
        {
            if (model == null)
                return System.Array.Empty<Material>();
            var list = new System.Collections.Generic.List<Material>();
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
                if (r != null && r.sharedMaterial != null)
                    list.Add(r.sharedMaterial);
            return list.ToArray();
        }
    }
}
