// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using UnityEngine;

// Plan 1851: the map context menu and its option types, and the time-of-day animation, that Kopernicus's map-target patch and its light patch name
// (modsigs of Kopernicus.dll: the types and the Create overload it calls). The menu is an object that draws nothing; the map's own menus are the head's.

/// <summary>Plan 1851: what a map context menu is opened on (the orbit cast hit implements it).</summary>
public interface IScreenCaster
{
}

namespace KSP.UI.Screens.Mapview
{
    /// <summary>Plan 1851: the map's context menu. Created by <see cref="Create"/>; the stand-in holds its options and draws nothing.</summary>
    public class MapContextMenu : MonoBehaviour
    {
        /// <summary>The menu's name, its screen rectangle, what it opened on, what closing it calls and its options.</summary>
        public string menuName = "";

        public Rect screenRect;

        public IScreenCaster caster;

        public Callback onDismiss;

        public MapContextMenuOptions.MapContextMenuOption[] options = Array.Empty<MapContextMenuOptions.MapContextMenuOption>();

        public static MapContextMenu Create(string name, Rect rect, IScreenCaster caster, Callback onDismiss,
            params MapContextMenuOptions.MapContextMenuOption[] options)
        {
            var menu = new GameObject(name ?? "MapContextMenu").AddComponent<MapContextMenu>();
            menu.menuName = name ?? "";
            menu.screenRect = rect;
            menu.caster = caster;
            menu.onDismiss = onDismiss;
            menu.options = options ?? Array.Empty<MapContextMenuOptions.MapContextMenuOption>();
            return menu;
        }
    }

    /// <summary>Plan 1851: the options a map context menu lists.</summary>
    // The option types live in a namespace of their own, as the stock game has them (the IL names
    // KSP.UI.Screens.Mapview.MapContextMenuOptions.MapContextMenuOption as a namespace path, not a nested type).
    namespace MapContextMenuOptions
    {
        /// <summary>One option of a menu.</summary>
        public abstract class MapContextMenuOption
        {
        }

        /// <summary>The option that makes a map object the vessel's target; the current target is read through <see cref="CurrentTarget"/>.</summary>
        public class SetAsTarget : MapContextMenuOption
        {
            public SetAsTarget(ITargetable target, Func<ITargetable> currentTarget)
            {
                Target = target;
                CurrentTarget = currentTarget;
            }

            public ITargetable Target { get; }

            public Func<ITargetable> CurrentTarget { get; }
        }
    }
}

/// <summary>Plan 1851: the stock scaled-space movement script (Kopernicus's initial target patch finds it; the stand-in has no scaled space to move).</summary>
public class ScaledMovement : MonoBehaviour
{
}

/// <summary>Plan 1851: the terrain modifier that sets a material's direction (Kopernicus's star-reference patch names its type).</summary>
public class PQSMod_MaterialSetDirection : PQSMod
{
    /// <summary>Plan 1857: the material property the modifier sets, and the transform it takes the direction from (Kopernicus's star patch writes both).</summary>
    public string valueName = "";

    public Transform target;
}

/// <summary>Plan 1851: the stock time-of-day animation (the night-side emissives of the planets; Kopernicus's light patch reads its curve and target).</summary>
public class TimeOfDayAnimation : MonoBehaviour
{
    public AnimationCurve emissivesCurve;

    public Transform target;
}
