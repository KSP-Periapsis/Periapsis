// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors

// Plan 1750: a mod built against the single engine assembly ("UnityEngine", the 5.x-era name) names the immediate-mode GUI, the font style and the input
// classes under that name, but this stand-in set keeps them in per-module assemblies. ModAssemblyRewriter points those references at this assembly
// (its own references are the game's, so the rewritten name resolves here), and these forwards send the runtime on to the module that defines each type.
// The list is ModAssemblyRewriter.UnityEngineForwards; a name is added in both places.
using UnityEngine;

[assembly: System.Runtime.CompilerServices.TypeForwardedTo(typeof(GUI))]
[assembly: System.Runtime.CompilerServices.TypeForwardedTo(typeof(GUIStyle))]
[assembly: System.Runtime.CompilerServices.TypeForwardedTo(typeof(GUIStyleState))]
[assembly: System.Runtime.CompilerServices.TypeForwardedTo(typeof(GUIContent))]
[assembly: System.Runtime.CompilerServices.TypeForwardedTo(typeof(GUILayout))]
[assembly: System.Runtime.CompilerServices.TypeForwardedTo(typeof(GUILayoutOption))]
[assembly: System.Runtime.CompilerServices.TypeForwardedTo(typeof(GUISkin))]
[assembly: System.Runtime.CompilerServices.TypeForwardedTo(typeof(Event))]
[assembly: System.Runtime.CompilerServices.TypeForwardedTo(typeof(EventType))]
[assembly: System.Runtime.CompilerServices.TypeForwardedTo(typeof(FontStyle))]
[assembly: System.Runtime.CompilerServices.TypeForwardedTo(typeof(TextAnchor))]
[assembly: System.Runtime.CompilerServices.TypeForwardedTo(typeof(Input))]
