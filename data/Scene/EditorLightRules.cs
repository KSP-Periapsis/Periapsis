// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Periapsis.Data.Model;

namespace Periapsis.Data.Scene;

/// <summary>A light the build volume's key rig adds when the interior's own lights leave the craft dark (plan 318): a point light in the room frame.</summary>
public sealed record EditorRigLight(string Name, double X, double Y, double Z, double Energy, double Range);

/// <summary>A spot light the editor adds itself (plan 383): a position in the room frame, aimed at the build centre, with a half cone angle in degrees.</summary>
public sealed record EditorKeySpot(string Name, double X, double Y, double Z, double Energy, double Range, double HalfAngle);

/// <summary>The editor's shadow settings at one graphics level (plan 383): how many key lights cast, soft or hard, and each map's side in texels.</summary>
public readonly record struct EditorShadowProfile(int Casters, bool Soft, int MapTexels);

/// <summary>
/// The rules that light the vessel editor's interior in a head with a clustered renderer (plan 318, the Godot head). The interior scenes author about fifty realtime lights in the assembly
/// building and three in the hangar (their lightmaps are not loaded: docs/14), and the earlier editor kept only the four that reach the craft, so the hall read dark. Here every authored
/// positional light is used, up to <see cref="MaxLights"/>, with its own type, colour, range and spot angle; the units are converted by <see cref="Energy"/>, and a project-chosen key rig
/// of up to four lights around the build volume lights the sides of the craft that the chosen lights leave dark (<see cref="KeyRig"/>).
/// None of this is in the shipped files: the rig and the ambient constants are project choices, stated as such.
/// </summary>
public static class EditorLightRules
{
    /// <summary>The cap on the lights drawn; the assembly building authors 52 and the hangar 3.</summary>
    public const int MaxLights = 64;

    /// <summary>The range of a light that authors none (the engine's default).</summary>
    public const double DefaultRange = 10.0;

    /// <summary>The Godot light energy of an authored intensity of 1: both engines' forward lights give albedo x colour x intensity x cos at the light's own distance 0, so the factor is 1.</summary>
    public const double EnergyPerIntensity = 1.0;

    /// <summary>A side of the build centre whose summed strength (<see cref="SideStrengths"/>) is below this gets a rig light.</summary>
    public const double MinSideStrength = 0.5;

    /// <summary>The rig's lights' energy each (a project choice; plan 383 halved it so the rig fills the sides without flattening the key light's shading).</summary>
    public const double RigEnergy = 0.2;

    /// <summary>The ambient light of the interior (project choice, linear colour, energy): the hall's lightmaps carried the bounce light the realtime lights do not. Plan 480: a neutral warm grey (it was a pale blue, which tinted every part blue).</summary>
    public static readonly (double R, double G, double B) AmbientColour = (0.70, 0.68, 0.64);

    /// <summary>The ambient energy (plan 383: lowered from 0.75, which filled every shadow and made the craft read flat; the key lights carry the form now).</summary>
    public const double AmbientEnergy = 0.32;

    /// <summary>The most lights that cast shadows (plan 383): the key lights, one or two spots above the build.</summary>
    public const int MaxShadowCasters = 2;

    /// <summary>The farthest from the build centre a light may stand and still be a key light (metres): the room's own lamps, not the exterior sun an interior authors 400 m up.</summary>
    public const double KeyLightMaxDistance = 80.0;

    /// <summary>A key light's aim must be at least this steep downward (the Y of its unit forward vector, negated): a lamp above the craft, not a spot shining across the room.</summary>
    public const double KeyLightMinDown = 0.5;

    /// <summary>A second key light must stand at least this far (metres, horizontal) from the first, so the two cast distinct shadows.</summary>
    public const double KeyLightMinSeparation = 3.0;

    /// <summary>
    /// A key light's energy is its authored energy times this, kept between <see cref="KeyEnergyMin"/> and <see cref="KeyEnergyMax"/> (a project choice). The authored energies assume the engine's inverse-distance falloff
    /// (attenuation 1: a lamp 20 m up gives a twentieth of its energy); a key light has none inside its range (<see cref="KeyAttenuation"/> 0), so the energy is the light that reaches the craft.
    /// </summary>
    public const double KeyEnergyScale = 0.25, KeyEnergyMin = 0.4, KeyEnergyMax = 1.0;

    /// <summary>The distance-falloff exponent of a key light (0: none inside its range; the engine still fades it out at the range).</summary>
    public const double KeyAttenuation = 0.0;

    /// <summary>The largest side, in texels, one key light's shadow map is given: the profile's map size, capped (a spot covers a narrow cone, the atlas is 2 x this).</summary>
    public const int MaxShadowMapTexels = 2048;

    /// <summary>The most authored lamps taken as key lights (plan 383); the oblique key (<see cref="ObliqueKey"/>) is added to them.</summary>
    public const int MaxAuthoredKeys = 1;

    /// <summary>The oblique key's elevation above the horizontal, degrees.</summary>
    public const double ObliqueElevationDegrees = 50.0;

    /// <summary>The oblique key's nearest and farthest distance from the build centre, metres (the room's walls are not known: it must stay inside the smallest hall).</summary>
    public const double ObliqueMinDistance = 12.0, ObliqueMaxDistance = 24.0;

    /// <summary>The oblique key's energy (a project choice).</summary>
    public const double ObliqueKeyEnergy = 1.4;

    /// <summary>The bearing the oblique key takes when no authored lamp gives one (a lamp straight above): from the north-west.</summary>
    public static readonly (double X, double Z) DefaultBearing = (-1.0, 1.0);

    /// <summary>The light energy for an authored intensity (negative intensities give 0).</summary>
    public static double Energy(double intensity) => System.Math.Max(0.0, intensity) * EnergyPerIntensity;

    /// <summary>The range of a light: its own or <see cref="DefaultRange"/>.</summary>
    public static double RangeOf(float range) => range > 0f ? range : DefaultRange;

    /// <summary>The half angle of a spot's cone for the head's light (the file stores the full angle), kept between 1 and 89 degrees; a spot with no angle gets 15.</summary>
    public static double SpotHalfAngle(float fullAngle) => fullAngle > 0f ? System.Math.Clamp(fullAngle * 0.5, 1.0, 89.0) : 15.0;

    /// <summary>True for a type that is a spot (0); point (2) and area (3, no realtime area lights in a forward renderer) are omni.</summary>
    public static bool IsSpot(int type) => type != 2 && type != 3;

    /// <summary>How much a light matters to the hall: intensity x range squared (the lit area).</summary>
    public static double Importance(LightData light) => System.Math.Max(0.0, light.Intensity) * RangeOf(light.Range) * RangeOf(light.Range);

    /// <summary>
    /// The lights to create: all of <paramref name="all"/> when there are at most <see cref="MaxLights"/>, else the most important ones, in either case in the interior's own order.
    /// </summary>
    public static IReadOnlyList<EditorKeptLight> Select(IReadOnlyList<EditorKeptLight> all)
    {
        var usable = all.Where(l => l.Node.Light is { Intensity: > 0f }).ToList();
        if (usable.Count <= MaxLights)
            return usable;
        var keep = usable.Select((l, i) => (l, i, w: Importance(l.Node.Light!)))
            .OrderByDescending(t => t.w).ThenBy(t => t.i).Take(MaxLights).Select(t => t.i).ToHashSet();
        return usable.Where((_, i) => keep.Contains(i)).ToList();
    }

    /// <summary>The summed strength at a point: intensity x (1 - distance / range)^2 of each light that reaches it (a spot only when aimed inside its cone).</summary>
    public static double StrengthAt(IEnumerable<EditorKeptLight> lights, double x, double y, double z)
    {
        var sum = 0.0;
        foreach (var l in lights)
        {
            if (l.Node.Light is not { } d)
                continue;
            var tx = x - l.WorldX; var ty = y - l.WorldY; var tz = z - l.WorldZ;
            var dist = System.Math.Sqrt(tx * tx + ty * ty + tz * tz);
            var range = RangeOf(d.Range);
            if (dist >= range)
                continue;
            if (IsSpot(d.Type) && dist > 1e-6)
            {
                var cos = (l.ForwardX * tx + l.ForwardY * ty + l.ForwardZ * tz) / dist;
                var angle = System.Math.Acos(System.Math.Clamp(cos, -1.0, 1.0)) * 180.0 / System.Math.PI;
                if (angle > SpotHalfAngle(d.SpotAngle))
                    continue;
            }
            var f = 1.0 - dist / range;
            sum += d.Intensity * f * f;
        }
        return sum;
    }

    /// <summary>
    /// The summed strength each side of the build centre gets from the chosen lights, in the order north (+Z), east (+X), south (-Z), west (-X): a light counts for the side its horizontal offset
    /// from the centre points to, with its strength at the centre (<see cref="StrengthAt"/>'s per-light value) times how horizontal it is (horizontal distance over distance), so a light straight
    /// overhead lights the top of the craft and none of its sides. The centre is (0, <paramref name="anchorY"/>, 0) in the room frame.
    /// </summary>
    public static double[] SideStrengths(IReadOnlyList<EditorKeptLight> chosen, double anchorY)
    {
        var sides = new double[4];
        foreach (var l in chosen)
        {
            var strength = StrengthAt(new[] { l }, 0, anchorY, 0);
            if (strength <= 0.0)
                continue;
            var dy = l.WorldY - anchorY;
            var horizontal = System.Math.Sqrt(l.WorldX * l.WorldX + l.WorldZ * l.WorldZ);
            var dist = System.Math.Sqrt(horizontal * horizontal + dy * dy);
            if (dist < 1e-6 || horizontal < 1e-6)
                continue;
            var side = System.Math.Abs(l.WorldZ) >= System.Math.Abs(l.WorldX) ? (l.WorldZ > 0 ? 0 : 2) : (l.WorldX > 0 ? 1 : 3);
            sides[side] += strength * horizontal / dist;
        }
        return sides;
    }

    /// <summary>
    /// The key rig (a project choice, the files author no light that shades the craft's sides): for each of the four sides whose <see cref="SideStrengths"/> is below
    /// <see cref="MinSideStrength"/>, one point light on that side as far from the centre as the build volume's wider half extent (at least 4 m), half the volume's half height above the centre,
    /// <see cref="RigEnergy"/> with a range of three times that distance. The lights are named RigNorth, RigEast, RigSouth, RigWest.
    /// </summary>
    public static IReadOnlyList<EditorRigLight> KeyRig(IReadOnlyList<EditorKeptLight> chosen, BuildVolume? volume, double anchorY)
    {
        var sides = SideStrengths(chosen, anchorY);
        var reach = System.Math.Max(4.0, volume is null ? 0.0 : System.Math.Max(volume.ExtentX, volume.ExtentZ));
        var height = anchorY + (volume?.ExtentY ?? 0f) * 0.5;
        var range = reach * 3.0;
        var rig = new List<EditorRigLight>();
        if (sides[0] < MinSideStrength) rig.Add(new EditorRigLight("RigNorth", 0, height, reach, RigEnergy, range));
        if (sides[1] < MinSideStrength) rig.Add(new EditorRigLight("RigEast", reach, height, 0, RigEnergy, range));
        if (sides[2] < MinSideStrength) rig.Add(new EditorRigLight("RigSouth", 0, height, -reach, RigEnergy, range));
        if (sides[3] < MinSideStrength) rig.Add(new EditorRigLight("RigWest", -reach, height, 0, RigEnergy, range));
        return rig;
    }

    /// <summary>The key lights (plan 383): the indices into <paramref name="chosen"/> of up to <paramref name="max"/> spot lights that stand above the build, aim down at it and reach its centre, strongest first; a light within <see cref="KeyLightMinSeparation"/> (horizontally) of one already taken is skipped.</summary>
    public static IReadOnlyList<int> KeyLightIndices(IReadOnlyList<EditorKeptLight> chosen, double anchorY, int max)
    {
        var candidates = new List<(int Index, double Strength)>();
        for (var i = 0; i < chosen.Count; i++)
        {
            var l = chosen[i];
            if (l.Node.Light is not { } d || !IsSpot(d.Type))
                continue;
            var length = System.Math.Sqrt(l.ForwardX * l.ForwardX + l.ForwardY * l.ForwardY + l.ForwardZ * l.ForwardZ);
            if (length < 1e-9 || -l.ForwardY / length < KeyLightMinDown || l.WorldY <= anchorY)
                continue;
            var dx = l.WorldX; var dy = l.WorldY - anchorY; var dz = l.WorldZ;
            if (System.Math.Sqrt(dx * dx + dy * dy + dz * dz) > KeyLightMaxDistance)
                continue;
            var strength = StrengthAt(new[] { l }, 0, anchorY, 0);
            if (strength > 0.0)
                candidates.Add((i, strength));
        }
        var taken = new List<int>();
        foreach (var c in candidates.OrderByDescending(t => t.Strength).ThenBy(t => t.Index))
        {
            if (taken.Count >= max)
                break;
            var l = chosen[c.Index];
            if (taken.Any(t => System.Math.Sqrt(System.Math.Pow(chosen[t].WorldX - l.WorldX, 2) + System.Math.Pow(chosen[t].WorldZ - l.WorldZ, 2)) < KeyLightMinSeparation))
                continue;
            taken.Add(c.Index);
        }
        return taken;
    }

    /// <summary>The energy an authored key light is given (see <see cref="KeyEnergyScale"/>).</summary>
    public static double KeyEnergy(double intensity) => System.Math.Clamp(Energy(intensity) * KeyEnergyScale, KeyEnergyMin, KeyEnergyMax);

    /// <summary>
    /// The oblique key light (plan 383, a project choice): a lamp straight above a craft lights only its top, so a rocket under the building's ceiling lamps reads flat. This spot stands on a compass bearing
    /// (<paramref name="bearingX"/>, <paramref name="bearingZ"/>, the horizontal direction from the build centre; a zero vector takes <see cref="DefaultBearing"/>) at <see cref="ObliqueElevationDegrees"/> above the
    /// horizontal, <paramref name="distance"/> from the centre (kept between <see cref="ObliqueMinDistance"/> and <see cref="ObliqueMaxDistance"/>), aimed at the centre and wide enough to cover the volume.
    /// Null with no build volume.
    /// </summary>
    public static EditorKeySpot? ObliqueKey(BuildVolume? volume, double anchorY, double bearingX, double bearingZ, double distance)
    {
        if (volume is null)
            return null;
        var length = System.Math.Sqrt(bearingX * bearingX + bearingZ * bearingZ);
        if (length < 1e-6)
        {
            bearingX = DefaultBearing.X;
            bearingZ = DefaultBearing.Z;
            length = System.Math.Sqrt(bearingX * bearingX + bearingZ * bearingZ);
        }
        var reach = System.Math.Max(volume.ExtentX, System.Math.Max(volume.ExtentZ, volume.ExtentY * 0.5));
        var d = System.Math.Clamp(distance, ObliqueMinDistance, ObliqueMaxDistance);
        d = System.Math.Max(d, reach * 2.0);
        var el = ObliqueElevationDegrees * System.Math.PI / 180.0;
        var horizontal = d * System.Math.Cos(el);
        var half = System.Math.Clamp(System.Math.Atan2(reach * 1.25, d) * 180.0 / System.Math.PI, 12.0, 80.0);
        return new EditorKeySpot("KeyOblique", bearingX / length * horizontal, anchorY + d * System.Math.Sin(el), bearingZ / length * horizontal, ObliqueKeyEnergy, d * 3.0, half);
    }

    /// <summary>
    /// What the editor's shadows are at a graphics shadow level (plan 383): the number of key lights that cast, soft or hard edges and each shadow map's side. Low: one hard light with the shared table's
    /// small map; Medium and High: two soft ones. <b>Off is treated as Low</b> (a project choice, measured to cost under a millisecond of GPU time): the editor draws one craft in a hall, the Off level exists
    /// for flight's terrain, and a default machine (preset Low) would otherwise never see the key light's shadow. The map size is the shared table's, capped at <see cref="MaxShadowMapTexels"/>.
    /// </summary>
    public static EditorShadowProfile ShadowProfile(int level)
    {
        var profile = Periapsis.Data.Settings.ShadowQualityRules.Profile(System.Math.Max(level, Periapsis.Data.Settings.GraphicsSettings.ShadowQualityLow));
        var casters = profile.Level >= Periapsis.Data.Settings.GraphicsSettings.ShadowQualityMedium ? MaxShadowCasters : 1;
        return new EditorShadowProfile(casters, profile.Soft, System.Math.Min(profile.MapSizeTexels, MaxShadowMapTexels));
    }

    /// <summary>The Godot emission energy for an authored emissive scalar (the shaders' <c>_Emission</c>, 4 to 8 on the interior's three emissive materials): a fifth of it, at most 2, because the shader's emissive mask is not loaded and the whole surface glows.</summary>
    public static double EmissiveEnergy(double emission) => System.Math.Clamp(emission * 0.2, 0.0, 2.0);
}
