// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using UnityEngine;

// Plan 1634: game types Firespitter's aero, wheel, float and editor modules name (modsigs). Our sim computes lift, thrust, buoyancy and wheels itself;
// these keep what a mod writes and answer reads with what the host knows, so a mod's own module can load and run beside our port.

/// <summary>The editor's centre-of-lift query a lift provider answers (the editor's marker is ours [H]).</summary>
public class CenterOfLiftQuery
{
    public Vector3 refVector;
    public Vector3 pos;
    public Vector3 dir;
    public float lift;

    public void Reset()
    {
        refVector = pos = dir = Vector3.zero;
        lift = 0f;
    }
}

/// <summary>The editor's centre-of-thrust query a thrust provider answers.</summary>
public class CenterOfThrustQuery
{
    public Vector3 pos;
    public Vector3 dir;
    public float thrust;

    public void Reset()
    {
        pos = dir = Vector3.zero;
        thrust = 0f;
    }
}

/// <summary>A module that gives lift. Only the member the corpus calls is declared [H]: a member a mod's class lacks would stop it loading.</summary>
public interface ILiftProvider
{
    bool DisableBodyLift { get; }
}

/// <summary>A module that gives thrust (no member is called through it in the corpus [H]).</summary>
public interface IThrustProvider
{
}

/// <summary>How the target marker is shown. Names and order [H].</summary>
public enum VesselTargetModes
{
    None = 0,
    Direction = 1,
    DirectionAndVelocity = 2,
    DirectionVelocityAndOrientation = 3,
}

/// <summary>A control surface: a lifting surface that deflects. Its deflection range kept; our aero moves the surface [H].</summary>
public partial class ModuleControlSurface : ModuleLiftingSurface
{
    [KSPField]
    public float ctrlSurfaceRange = 20f;

    [KSPField]
    public float ctrlSurfaceArea = 1f;

    [KSPField]
    public bool ignorePitch;

    [KSPField]
    public bool ignoreYaw;

    [KSPField]
    public bool ignoreRoll;
}

/// <summary>A part's buoyancy component (kept; our sim floats parts).</summary>
public partial class PartBuoyancy : MonoBehaviour
{
    public bool splashed;
    public double depth;
}

/// <summary>A one-shot effect object.</summary>
public class FXObject : MonoBehaviour
{
}

/// <summary>The effects spawner. A splash draws nothing here (the head has its own) and returns null [H].</summary>
public static partial class FXMonger
{
    public static FXObject Splash(Vector3 pos, float intensity) => null;
}

public partial class Part
{
    /// <summary>Plan 1634 (Firespitter): the part's buoyancy (null until a mod adds one [H]).</summary>
    public PartBuoyancy partBuoyancy;

    /// <summary>Plan 1901: the part's base variant (KSPDev's variant helpers read it; null here: the host keeps no variants [H]).</summary>
    public PartVariant baseVariant;

    /// <summary>Plan 1634 (Firespitter's tank switch): adds a resource from a <c>RESOURCE</c> node (name, amount, maxAmount, flow flags), replacing one of
    /// that name.</summary>
    public PartResource AddResource(ConfigNode node)
    {
        if (node == null || node.GetValue("name") is not { Length: > 0 } name)
            return null;
        var r = Resources.Ensure(name, this);
        r.amount = Num(node.GetValue("amount"));
        r.maxAmount = Num(node.GetValue("maxAmount"));
        if (node.GetValue("flowState") is { } flow && bool.TryParse(flow, out var f))
            r.flowState = f;
        if (node.GetValue("isTweakable") is { } tw && bool.TryParse(tw, out var t))
            r.isTweakable = t;
        return r;
    }

    /// <summary>Plan 1774: the stock part's <c>SetResource(ConfigNode)</c>: the named resource takes the node's amounts, created when the part has none (Procedural
    /// Parts' tank switcher sets each tank resource this way; its missing method threw on the tank's start).</summary>
    public void SetResource(ConfigNode node) => AddResource(node);

    private static double Num(string text) =>
        double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 0.0;
}

namespace KSP.UI.Screens
{
    /// <summary>
    /// The editor's action group screen. Plan 1642: the editor has one (the click-through blocker reads its selected parts every editor GUI frame and
    /// threw on none) [P: the original's editor always holds it]; outside the editor there is none. Nothing is ever selected here [H].
    /// </summary>
    public partial class EditorActionGroups : MonoBehaviour
    {
        private static EditorActionGroups _instance;

        public static EditorActionGroups Instance
        {
            get => _instance != null ? _instance : HighLogic.LoadedSceneIsEditor ? _instance = new GameObject("EditorActionGroups").AddComponent<EditorActionGroups>() : null;
            set => _instance = value;
        }

        public List<global::Part> GetSelectedParts() => new List<global::Part>();

        /// <summary>Plan 1646: the click-through blocker's selection calls (nothing is selected while the screen is not open [H]).</summary>
        public bool HasSelectedParts() => false;

        public void ClearSelection(bool resetGroups)
        {
        }

        public void AddToSelection(EditorActionPartSelector selector)
        {
        }
    }

    /// <summary>Plan 1646: one part's highlight on the action group screen (the click-through blocker makes and clears one).</summary>
    public class EditorActionPartSelector : MonoBehaviour
    {
        public void Deselect()
        {
        }
    }
}
