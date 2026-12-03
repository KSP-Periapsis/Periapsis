// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using UnityEngine;

// Plan 1631: the members the load census listed for the DLLs that were a few references short of binding whole (Dynamic Battery Storage, SCANsat's
// MechJeb bridge, Kerbal Actuators). Names and signatures are the corpus's member references (modsigs); behaviour is ours, labelled where guessed.

/// <summary>A lab's science converter (Dynamic Battery Storage reads its power draw).</summary>
public partial class ModuleScienceConverter : PartModule
{
    /// <summary>Electric charge a second while it converts [H: the config's value, 0 when not set].</summary>
    [KSPField]
    public float powerRequirement;
}

public partial class ModuleScienceLab
{
    /// <summary>The resources the lab uses while it processes data (from its config's processing nodes [H: none read here]).</summary>
    public List<ModuleResource> processResources = new List<ModuleResource>();

    /// <summary>
    /// Plan 1934: the field KIS's prefab check fills when it is null (a <c>List&lt;string&gt;</c>, by KIS's own IL: <c>stfld ModuleScienceLab::ExperimentData</c>).
    /// Without it the check threw MissingFieldException on every module it looked at.
    /// </summary>
    public List<string> ExperimentData = new List<string>();

    /// <summary>Whether the lab can work: crewed and enabled [H: the layer runs no lab; true when the module is enabled].</summary>
    public bool IsOperational() => isEnabled;
}

/// <summary>A target that is only a direction (SCANsat's MechJeb bridge names the type).</summary>
public partial class DirectionTarget : ITargetable
{
    private readonly string _name;

    public DirectionTarget(string name) => _name = name ?? "";

    public Vector3d direction;

    public Transform GetTransform() => null;

    public Orbit GetOrbit() => null;

    public string GetName() => _name;

    public string GetDisplayName() => _name;

    public Vector3 GetFwdVector() => new Vector3((float)direction.x, (float)direction.y, (float)direction.z);

    public Vessel GetVessel() => null;
}

/// <summary>Marks a module class with its display name (Kerbal Actuators).</summary>
[AttributeUsage(AttributeTargets.Class)]
public class KSPModule : Attribute
{
    public string guiName;

    public KSPModule(string guiName) => this.guiName = guiName;
}

/// <summary>Small helpers on objects.</summary>
public static partial class MonoUtilities
{
    /// <summary>Asks the part's open part window to rebuild (our part window rebuilds from the module's fields each frame: nothing to do) [P].</summary>
    public static void RefreshContextWindows(Part part)
    {
    }
}

/// <summary>The pause menu.</summary>
public partial class PauseMenu : MonoBehaviour
{
    /// <summary>Whether it is open. The head pauses the game itself and does not step the layer then: false [P].</summary>
    public static bool isOpen => false;
}

public partial class OrbitDriver
{
    /// <summary>The position relative to the reference body (a field, as Kerbal Actuators binds it) [H: not mirrored; zero].</summary>
    public Vector3d pos;
}

namespace KSP.UI.Dialogs
{
    /// <summary>The flight results dialog (shown after a crash; the head has its own) .</summary>
    public class FlightResultsDialog : MonoBehaviour
    {
        /// <summary>Whether it is showing: never through the layer [P].</summary>
        public static bool isDisplaying => false;
    }
}

namespace KSP.IO
{
    /// <summary>
    /// A mod's own files under its folder's <c>PluginData</c> (the game's per-mod file area). The path is that of the type's DLL, then
    /// <c>PluginData</c>, then the file name [P]; the vessel argument is not used [H].
    /// </summary>
    public static class IOUtils
    {
        public static string GetFilePathFor(Type t, string file, Vessel flight = null)
        {
            var asm = t?.Assembly;
            string path = null;
            if (asm != null && !Periapsis.ModHost.Native.Game.GameHooks.AssemblyPaths.TryGetValue(asm, out path))
            {
                try
                {
                    path = asm.Location;
                }
                catch (Exception)
                {
                    path = null;
                }
            }
            var dir = string.IsNullOrEmpty(path) ? "" : System.IO.Path.GetDirectoryName(path) ?? "";
            return System.IO.Path.Combine(dir, "PluginData", System.IO.Path.GetFileNameWithoutExtension(path ?? ""), file ?? "");
        }
    }

    /// <summary>File reads in a mod's own file area (<see cref="IOUtils.GetFilePathFor"/>). Reads only: the layer never writes into a mod's folder.</summary>
    public static class File
    {
        public static bool Exists<T>(string filename, Vessel flight = null) => System.IO.File.Exists(IOUtils.GetFilePathFor(typeof(T), filename, flight));

        public static byte[] ReadAllBytes<T>(string filename, Vessel flight = null)
        {
            var path = IOUtils.GetFilePathFor(typeof(T), filename, flight);
            return System.IO.File.Exists(path) ? System.IO.File.ReadAllBytes(path) : Array.Empty<byte>();
        }
    }
}

/// <summary>Plan 1837: the stock game settings that Kopernicus's terrain code reads and writes every frame.</summary>
public partial class GameSettings
{
    // TERRAIN_SHADER_QUALITY and SaveSettings: one copy each, in Deployable.cs (plan 1819), not repeated here.

    /// <summary>Plan 1837: the orbit count above which the map stops drawing orbits in 3D (a static setting). The install's value, 150 there [C] (plan 2027:
    /// was 10 [H]); the host draws its own map and does not read it.</summary>
    public static int MAP_MAX_ORBIT_BEFORE_FORCE2D = GameSettingsValues.Int("MAP_MAX_ORBIT_BEFORE_FORCE2D", 150);
}

/// <summary>Plan 1837: the stock event that fires when a saved vessel is loaded. Kopernicus subscribes to it to re-point body references; the host
/// loads vessels through its own path and does not fire it [H].</summary>
public static partial class GameEvents
{
    public static EventData<FromToAction<ProtoVessel, ConfigNode>> onProtoVesselLoad =
        new EventData<FromToAction<ProtoVessel, ConfigNode>>("onProtoVesselLoad");

    /// <summary>Plan 1837: the stock event that fires when a vessel is saved to its ProtoVessel node. Not fired here (no save path raises it yet) [H].</summary>
    public static EventData<FromToAction<ProtoVessel, ConfigNode>> onProtoVesselSave =
        new EventData<FromToAction<ProtoVessel, ConfigNode>>("onProtoVesselSave");
}
