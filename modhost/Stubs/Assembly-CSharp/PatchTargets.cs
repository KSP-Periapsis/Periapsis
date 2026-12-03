// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;

// Plan 1648 (ADR-020): game types the community fixes name in its patch classes (census, plan 1620). They exist so those classes load: the aerodynamics
// mod scans every loaded assembly's types and logged one exception per class that failed. The fixes' patches are recorded and never applied (plan 1635),
// so nothing here does anything; members are the census's, kinds (enum, class) [H] where the census does not say.

/// <summary>The part window's number field with buttons (its control; the head draws its own part window).</summary>
public class UIPartActionFloatEdit : UIPartActionFieldItem
{
    public UI_FloatEdit floatControl => null;
}

/// <summary>A number field control of a part-window field, with step buttons (fields as the census lists them; the host does not draw it [H]).</summary>
public class UI_FloatEdit : UI_Control
{
    public float incrementLarge;
    public float incrementSmall;
    public float incrementSlide;
    public float minValue = float.MinValue;
    public float maxValue = float.MaxValue;
    public int sigFigs;
    public string unit = "";
    public bool useSI;

    public UI_FloatEdit()
    {
    }
}

namespace Radiators
{
    /// <summary>A part's cooling state as a radiator sees it (zeros). A value type: a class failed with "value type mismatch" [C].</summary>
    public struct RadiatorData
    {
        public double Energy => 0.0;

        public double EnergyCap => 0.0;

        public double MaxEnergy => 0.0;

        public Part Part => null;
    }

    public static class RadiatorUtilities
    {
        public static RadiatorData GetThermalData(Part part) => new RadiatorData();
    }
}

namespace Expansions.Missions.Adjusters
{
    /// <summary>A mission adjuster of a radiator (type only).</summary>
    public class AdjusterActiveRadiatorBase
    {
    }
}

namespace KSP.UI.Screens
{
    /// <summary>One craft in the craft browser (its name; the head has its own browser).</summary>
    public class CraftEntry : UnityEngine.MonoBehaviour
    {
        public string craftName = "";
        public CraftProfileInfo craftProfileInfo;
    }

    /// <summary>A craft file's summary (type only).</summary>
    public class CraftProfileInfo
    {
    }

    /// <summary>The editor's part search (its tag match kinds).</summary>
    public class BasePartCategorizer : UnityEngine.MonoBehaviour
    {
        public enum MatchType
        {
            Contains = 0,
            StartsWith = 1,
            EndsWith = 2,
            Exact = 3,
        }

        public static MatchType TagMatchType(ref string tag) => MatchType.Contains;
    }
}

namespace SaveUpgradePipeline
{
    /// <summary>What a save upgrade runs on (values [H]).</summary>
    public enum LoadContext
    {
        SFS = 1,
        Craft = 2,
    }

    public enum TestResult
    {
        Pass = 0,
        Upgradeable = 1,
        Failed = 2,
    }

    public partial class SaveUpgradePipeline
    {
        public TestResult RunTest(UpgradeScript script, ConfigNode node, LoadContext context) => TestResult.Pass;

        public ConfigNode RunUpgrade(UpgradeScript script, ConfigNode node, LoadContext context) => node;
    }

    public abstract partial class UpgradeScript
    {
        public virtual bool AppliesInContext(LoadContext context) => false;

        /// <summary>Plan 1752: the version a step upgrades a save to (not read by the stand-ins; a step that asks gets this value [H]).</summary>
        public virtual System.Version TargetVersion => new System.Version(1, 0);
    }

    /// <summary>Plan 1752: the node helpers a save upgrade reads. A part's name is its node's "name" value [H].</summary>
    public static class NodeUtil
    {
        public static string GetPartNodeNameValue(ConfigNode node, LoadContext context) => node?.GetValue("name");
    }

    /// <summary>Plan 1752: the working data of one save upgrade step (the craft and save file URLs it was given).</summary>
    public class UpgradeModule
    {
        public UpgradeModule(LoadContext context) => Context = context;

        public LoadContext Context { get; }

        public string craftNodeUrl;
        public string sfsNodeUrl;
    }
}
