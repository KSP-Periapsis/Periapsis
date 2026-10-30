// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts;

/// <summary>
/// Plan 754: the <c>initRotation</c> of a part config (angle in degrees, then the axis: <c>92.09892, -0.1879652, -0.9640219, -0.1879652</c>) and what it says about the part's mounting plate.
/// Only two stock parts carry one, the LT-1 and LT-2 landing struts. Measured on the stock craft that use them (a leg on a tank's side, 45 degrees round the tank): the rotation the original
/// gave the leg takes the leg model's plate normal onto the tank's outward normal to 1e-5, and that plate normal is the inverse of <c>initRotation</c> applied to the model's -X axis
/// (the LT-1: (0, -0.3757, 0.9268), the LT-2: (0, -0.5736, 0.8192)). The config's <c>node_attach</c> direction is the same vector with its Y sign the other way ((0, 0.3757, 0.9268)), and aligning
/// that one laid the plate 44 degrees (LT-1) off the surface. Parts without an <c>initRotation</c> keep their <c>node_attach</c> direction.
/// </summary>
public static class PartInitRotation
{
    /// <summary>
    /// The direction of the mounting plate's outward normal in the part's own frame, from the part's <c>initRotation</c> (unit vector), or false when the config has none or it is not four numbers.
    /// </summary>
    public static bool TryPlateDirection(ConfigNode partNode, out (double X, double Y, double Z) direction)
    {
        direction = default;
        Guard.ThrowIfNull(partNode);
        foreach (var pair in partNode.Pairs)
        {
            if (!string.Equals(pair.Key, "initRotation", StringComparison.Ordinal))
                continue;
            var fields = pair.Value.Split(',');
            if (fields.Length != 4)
                return false;
            var v = new double[4];
            for (var i = 0; i < 4; i++)
            {
                if (!double.TryParse(fields[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v[i]))
                    return false;
            }
            var ax = v[1];
            var ay = v[2];
            var az = v[3];
            var length = System.Math.Sqrt(ax * ax + ay * ay + az * az);
            if (length < 1e-9)
                return false;
            ax /= length;
            ay /= length;
            az /= length;
            // The inverse rotation (minus the angle) of -X, by Rodrigues' formula: v cos + (a x v) sin + a (a . v)(1 - cos), with v = (-1, 0, 0).
            var theta = -v[0] * System.Math.PI / 180.0;
            var cos = System.Math.Cos(theta);
            var sin = System.Math.Sin(theta);
            double vx = -1, vy = 0, vz = 0;
            var cx = ay * vz - az * vy;
            var cy = az * vx - ax * vz;
            var cz = ax * vy - ay * vx;
            var dot = ax * vx + ay * vy + az * vz;
            direction = (vx * cos + cx * sin + ax * dot * (1 - cos), vy * cos + cy * sin + ay * dot * (1 - cos), vz * cos + cz * sin + az * dot * (1 - cos));
            return true;
        }
        return false;
    }
}
