// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;

// Plan 1634: game types and members DMagic's science parts and MechJebRPM name (modsigs) that slice 20 left missing. The layer runs no stock transfer
// dialog, centre-of-mass marker or orbit renderer; these answer with nothing to show, so the mod's code that names them loads and its other paths run.

/// <summary>The stock part-window icons a mod may ask for. Names and order [H]: only the type's kind is bound.</summary>
public enum DefaultIcons
{
    CUSTOM = 0,
    ADV_SCIENCE = 1,
    SCIENCE = 2,
}

/// <summary>The part-to-part transfer pick (one at a time in the original). None is ever open here: <see cref="Instance"/> is null [H].</summary>
public class PartItemTransfer : MonoBehaviour
{
    /// <summary>How a transfer pick ended. Names and order [H].</summary>
    public enum DismissAction
    {
        None = 0,
        Interrupted = 1,
        Cancelled = 2,
        ItemMoved = 3,
    }

    public static PartItemTransfer Instance;
}

/// <summary>A science transfer pick. The layer opens none: <see cref="Create"/> answers null, as when no pick could be made [H].</summary>
public class ExperimentTransfer : PartItemTransfer
{
    public static ExperimentTransfer Create(Part part, IScienceDataContainer container, Callback<DismissAction, Part> onDismiss) => null;
}

/// <summary>The flight scene's centre-of-mass marker (none here).</summary>
public class FlightCoMTracker : MonoBehaviour
{
    public OrbitDriver GetOrbitDriver() => null;
}

/// <summary>The render layers' named numbers.</summary>
public static class LayerUtil
{
    /// <summary>The layer a default object sits on: 0 [P: the engine's default layer].</summary>
    public static int DefaultEquivalent = 0;
}

/// <summary>An orbit line's renderer base (nothing draws it here).</summary>
public partial class OrbitRendererBase : MonoBehaviour
{
    public OrbitDriver driver;
}

namespace Experience.Effects
{
    /// <summary>A crew skill that repairs parts (the type only).</summary>
    public class RepairSkill : global::Experience.ExperienceEffect
    {
    }

    /// <summary>A crew skill that resets experiments (the type only).</summary>
    public class ScienceResetSkill : global::Experience.ExperienceEffect
    {
    }}
