// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using Periapsis.Data.Config;

namespace Periapsis.Data.Interior;

/// <summary>
/// One <c>MODEL</c> block of an internal space (plan 403): a model reference rooted at the GameData folder (no extension), the texture replacements the block names, and the block's own
/// placement in the space (a <c>position</c> and an Euler <c>rotation</c> in degrees, both optional: the overlay masks carry a rotation, one lander shell an offset).
/// </summary>
public sealed class InternalModelRef
{
    public InternalModelRef(string model, IReadOnlyDictionary<string, string> textures, float[] position, float[] eulerDegrees)
    {
        Model = model;
        Textures = textures;
        Position = position;
        EulerDegrees = eulerDegrees;
    }

    /// <summary>The model's path from GameData, as the config gives it (forward slashes, no extension).</summary>
    public string Model { get; }

    /// <summary>Texture replacements: the model's texture name (no extension) to a GameData-rooted path (no extension). Empty when none.</summary>
    public IReadOnlyDictionary<string, string> Textures { get; }

    /// <summary>The block's local position (x, y, z), zeros when absent.</summary>
    public float[] Position { get; }

    /// <summary>The block's local rotation as Euler angles in degrees (x, y, z), zeros when absent.</summary>
    public float[] EulerDegrees { get; }

    /// <summary>
    /// True for the models of the original's overlay: the picture-in-picture frame (the <c>Mask</c> and <c>Border</c> models of the shared overlay folder). They are drawn by the original's
    /// own interface, not part of the room, and are not built here.
    /// </summary>
    public bool IsOverlay => Model.IndexOf("/OverlayMasks/", StringComparison.OrdinalIgnoreCase) >= 0;
}

/// <summary>A seat of an internal space (an <c>InternalSeat</c> module): the transform the person sits at, the portrait camera and the eye offset.</summary>
public sealed class InternalSeat
{
    public InternalSeat(string seatTransformName, string? portraitCameraName, float[] eyeOffset, bool allowCrewHelmet)
    {
        SeatTransformName = seatTransformName;
        PortraitCameraName = portraitCameraName;
        EyeOffset = eyeOffset;
        AllowCrewHelmet = allowCrewHelmet;
    }

    /// <summary>The name of the model's transform the person is seated at (the person's frame is that transform's).</summary>
    public string SeatTransformName { get; }

    public string? PortraitCameraName { get; }

    /// <summary><c>kerbalEyeOffset</c>: where the eye is from the figure's own eye node (zeros when absent).</summary>
    public float[] EyeOffset { get; }

    public bool AllowCrewHelmet { get; }
}

/// <summary>A window camera of an internal space (an <c>InternalCameraSwitch</c> module): the trigger transform and the camera transform it switches to.</summary>
public sealed class InternalCameraSwitch
{
    public InternalCameraSwitch(string colliderTransformName, string cameraTransformName)
    {
        ColliderTransformName = colliderTransformName;
        CameraTransformName = cameraTransformName;
    }

    public string ColliderTransformName { get; }

    public string CameraTransformName { get; }
}

/// <summary>A <c>PROP</c> of an internal space: the prop's name and its local placement in the space (position, rotation quaternion x y z w, scale).</summary>
public sealed class InternalPlacedProp
{
    public InternalPlacedProp(string name, float[] position, float[] rotation, float[] scale)
    {
        Name = name;
        Position = position;
        Rotation = rotation;
        Scale = scale;
    }

    public string Name { get; }

    public float[] Position { get; }

    /// <summary>Quaternion x, y, z, w; the identity when the config gives none.</summary>
    public float[] Rotation { get; }

    public float[] Scale { get; }
}

/// <summary>
/// An internal space (plan 403, <c>docs/32-internal-spaces.md</c>): the <c>INTERNAL</c> node of a <c>Spaces</c> folder. Read from the player's install at run time.
/// </summary>
public sealed class InternalSpaceDefinition
{
    public InternalSpaceDefinition(string name, IReadOnlyList<InternalModelRef> models, IReadOnlyList<InternalSeat> seats, IReadOnlyList<InternalCameraSwitch> cameraSwitches, IReadOnlyList<InternalPlacedProp> props, string configDirectory)
    {
        Name = name;
        Models = models;
        Seats = seats;
        CameraSwitches = cameraSwitches;
        Props = props;
        ConfigDirectory = configDirectory;
    }

    public string Name { get; }

    public IReadOnlyList<InternalModelRef> Models { get; }

    /// <summary>The <c>InternalSeat</c> modules in file order; the people of the part sit in them in this order.</summary>
    public IReadOnlyList<InternalSeat> Seats { get; }

    public IReadOnlyList<InternalCameraSwitch> CameraSwitches { get; }

    public IReadOnlyList<InternalPlacedProp> Props { get; }

    /// <summary>The folder of the config file (absolute).</summary>
    public string ConfigDirectory { get; }

    /// <summary>Reads an <c>INTERNAL</c> node; null when it has no <c>name</c>.</summary>
    public static InternalSpaceDefinition? FromNode(ConfigNode node, string configDirectory)
    {
        var names = node.GetValues("name");
        if (names.Count == 0 || names[0].Length == 0)
            return null;
        var models = new List<InternalModelRef>();
        var seats = new List<InternalSeat>();
        var switches = new List<InternalCameraSwitch>();
        var props = new List<InternalPlacedProp>();
        foreach (var child in node.Nodes)
        {
            switch (child.Name)
            {
                case "MODEL":
                    if (ReadModel(child) is { } model)
                        models.Add(model);
                    break;
                case "MODULE":
                    var module = First(child, "name");
                    if (module == "InternalSeat" && First(child, "seatTransformName") is { Length: > 0 } seat)
                    {
                        var helmet = First(child, "allowCrewHelmet");
                        seats.Add(new InternalSeat(seat, First(child, "portraitCameraName"), Vector(First(child, "kerbalEyeOffset"), 3, 0f), !string.Equals(helmet, "false", StringComparison.OrdinalIgnoreCase)));
                    }
                    else if (module == "InternalCameraSwitch" && First(child, "colliderTransformName") is { Length: > 0 } collider && First(child, "cameraTransformName") is { Length: > 0 } camera)
                        switches.Add(new InternalCameraSwitch(collider, camera));
                    break;
                case "PROP":
                    if (First(child, "name") is { Length: > 0 } propName)
                    {
                        var rotation = Vector(First(child, "rotation"), 4, 0f);
                        if (First(child, "rotation") is null)
                            rotation[3] = 1f;
                        props.Add(new InternalPlacedProp(propName, Vector(First(child, "position"), 3, 0f), rotation, Vector(First(child, "scale"), 3, 1f)));
                    }
                    break;
            }
        }
        return new InternalSpaceDefinition(names[0], models, seats, switches, props, configDirectory);
    }

    internal static InternalModelRef? ReadModel(ConfigNode node)
    {
        if (First(node, "model") is not { Length: > 0 } model)
            return null;
        return new InternalModelRef(model.Replace('\\', '/'), ReadTextures(node), Vector(First(node, "position"), 3, 0f), Vector(First(node, "rotation"), 3, 0f));
    }

    internal static IReadOnlyDictionary<string, string> ReadTextures(ConfigNode node)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in node.GetValues("texture"))
        {
            var comma = line.IndexOf(',');
            if (comma <= 0)
                continue;
            var name = System.IO.Path.GetFileNameWithoutExtension(line.Substring(0, comma).Trim().Replace('\\', '/'));
            var path = line.Substring(comma + 1).Trim().Replace('\\', '/');
            if (name.Length > 0 && path.Length > 0)
                map[name] = path;
        }
        return map;
    }

    internal static string? First(ConfigNode node, string key)
    {
        var values = node.GetValues(key);
        return values.Count > 0 ? values[0].Trim() : null;
    }

    /// <summary>Parses "a, b, c" into <paramref name="count"/> floats; a missing or short value gives <paramref name="fallback"/> for the rest.</summary>
    internal static float[] Vector(string? text, int count, float fallback)
    {
        var result = new float[count];
        for (var i = 0; i < count; i++)
            result[i] = fallback;
        if (string.IsNullOrWhiteSpace(text))
            return result;
        var parts = text!.Split(',');
        for (var i = 0; i < count && i < parts.Length; i++)
        {
            if (float.TryParse(parts[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v))
                result[i] = v;
        }
        return result;
    }
}
