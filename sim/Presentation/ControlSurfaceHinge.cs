// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Model;
using Periapsis.Data.Parts;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// The hinge of one control surface (plan 282), in the model's own authored (Unity) local axes of the deflecting transform.
/// </summary>
/// <param name="TransformName">The model transform that deflects (the module's <c>transformName</c>).</param>
/// <param name="AxisLocal">Unit hinge axis in the transform's local frame: <see cref="ControlSurfaceHinges.HingeAxis"/>.</param>
/// <param name="NormalLocal">The surface's lift normal (the module's axis and sign in the part's frame) carried into the transform's local frame.</param>
/// <param name="PartToHinge">Rotation taking a vector of the part's model-root frame into the transform's local frame (the inverse of the model's rotation chain down to it).</param>
public readonly record struct ControlSurfaceHinge(string TransformName, Vec3 AxisLocal, Vec3 NormalLocal, Quat PartToHinge);

/// <summary>
/// Finds a control surface's hinge from its model (plan 282) and turns the sim's deflection into a rotation about it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Axis.</b> A deflecting transform turns about its own local X. Measured on the install's 15 control-surface models (13 name a transform,
/// the two winglets use the default <c>obj_ctrlSrf</c>; the 9 propeller and rotor blades and the airbrake do not follow this rule and are not
/// posed): the X line through the transform's origin runs through the mesh's bounding box of every one, along the hinge edge of the elevons and
/// flaps and along the span of the all-moving fins, canards and winglets (docs/plans/282, Outcome). A hinge found from the geometry alone would have been ambiguous
/// between those two shapes (both have the origin centred on one axis and at the end of the other).
/// </para>
/// <para>
/// <b>Sign.</b> The sim's deflection <c>d</c> is an angle-of-attack offset: positive raises the angle of attack of the moving fraction in forward flight
/// (<c>alpha = -asin(v . n)</c>, <see cref="Periapsis.Sim.Aero.VesselAeroSampler.SampleLiftingSurface"/>), which adds lift along <c>+n</c>. Turning the surface by <c>theta</c> about the unit axis <c>a</c> tilts its
/// normal by <c>theta (a x n)</c>, so <c>alpha</c> changes by <c>-theta v . (a x n)</c> with <c>v</c> the vessel's forward direction in the same frame. The pose therefore
/// turns by <c>theta = -sign(v . (a x n)) d</c>: a trailing edge that moves toward <c>-n</c> for positive <c>d</c> (a flap moving down adds lift up), whichever way the model's axes happen to lie.
/// All of it is numeric in the model's own axes, the precedent of every other <see cref="PartPoseRules"/> delta; a head's reflection of the model is the head's business.
/// </para>
/// </remarks>
public static class ControlSurfaceHinges
{
    /// <summary>The transform a control-surface module deflects when it names none (the winglets' own object name).</summary>
    public const string DefaultTransformName = "obj_ctrlSrf";

    /// <summary>The hinge axis of every posed control surface, in the deflecting transform's local frame.</summary>
    public static readonly Vec3 HingeAxis = Vec3.UnitX;

    /// <summary>Resolve the hinge of <paramref name="entry"/> on <paramref name="model"/>; false when it is not a posable control surface or the transform is missing.</summary>
    public static bool TryResolve(LiftingSurfaceEntry entry, ModelExtract model, out ControlSurfaceHinge hinge)
    {
        hinge = default;
        if (entry.ControlRangeDegrees is not { } range || range <= 0 || entry.IsAirbrake || model.RootObject is null)
            return false;
        var name = string.IsNullOrEmpty(entry.ControlTransformName) ? DefaultTransformName : entry.ControlTransformName!;

        if (!ModelFrames.TryPartToNode(model, name, out var partToHinge))
            return false;

        var normalPart = entry.NormalAxis switch
        {
            'X' => Vec3.UnitX,
            'Y' => Vec3.UnitY,
            _ => Vec3.UnitZ,
        } * (entry.NormalSign < 0 ? -1.0 : 1.0);
        hinge = new ControlSurfaceHinge(name, HingeAxis, partToHinge.Rotate(normalPart), partToHinge);
        return true;
    }

    /// <summary>
    /// The angle about the hinge axis for a sim deflection, given the vessel's forward direction in the part's model-root frame (see the type remarks).
    /// Zero forward (a surface with no flight direction yet) or a flow parallel to the hinge's plane keeps the positive sense.
    /// </summary>
    public static double AngleAboutHinge(ControlSurfaceHinge hinge, double deflectionRadians, Vec3 forwardPart)
    {
        var forward = hinge.PartToHinge.Rotate(forwardPart);
        var rate = Vec3.Dot(forward, Vec3.Cross(hinge.AxisLocal, hinge.NormalLocal));
        return rate > 0 ? -deflectionRadians : deflectionRadians;
    }
}

/// <summary>
/// Frames inside a part model (plan 282): where a named transform's local axes sit relative to the part's model-root frame, from the model's own rotation chain. A pose rule
/// that works in the vessel's axes (a control surface's flow, a gimbal's pitch and yaw) carries them into a transform's axes through this.
/// </summary>
public static class ModelFrames
{
    /// <summary>
    /// The rotation taking a vector of the part's model-root frame into the local frame of the transform called <paramref name="nodeName"/>: the inverse of the model's root rotation
    /// and every object rotation down to it. False when the model has no such object.
    /// </summary>
    public static bool TryPartToNode(ModelExtract model, string nodeName, out Quat partToNode)
    {
        partToNode = Quat.Identity;
        if (model.RootObject is null)
            return false;
        var chain = new System.Collections.Generic.List<ObjectNode>();
        if (!FindPath(model.RootObject, nodeName, chain))
            return false;
        var rotation = model.RootRotation is { Length: >= 4 } rr ? Q(rr) : Quat.Identity;
        foreach (var n in chain)
            rotation = rotation * Q(n.Rotation);
        partToNode = rotation.Inverse;
        return true;
    }

    /// <summary>
    /// Plan 397: <see cref="TryPartToNode"/> for every object of the name, in the model tree's depth-first order (a twin or quad engine has several nodes of one
    /// gimbal name, each turned its own way). False when there is none.
    /// </summary>
    public static bool TryPartToNodes(ModelExtract model, string nodeName, out System.Collections.Generic.List<Quat> partToNodes)
    {
        partToNodes = new System.Collections.Generic.List<Quat>();
        if (model.RootObject is null)
            return false;
        var rootRotation = model.RootRotation is { Length: >= 4 } rr ? Q(rr) : Quat.Identity;
        Collect(model.RootObject, nodeName, rootRotation, partToNodes);
        return partToNodes.Count > 0;
    }

    private static void Collect(ObjectNode node, string name, Quat parentRotation, System.Collections.Generic.List<Quat> into)
    {
        var rotation = parentRotation * Q(node.Rotation);
        if (string.Equals(node.Name, name, System.StringComparison.Ordinal))
            into.Add(rotation.Inverse);
        foreach (var child in node.Children)
            Collect(child, name, rotation, into);
    }

    private static Quat Q(float[] q) => q.Length >= 4 ? new Quat(q[0], q[1], q[2], q[3]).Normalized : Quat.Identity;

    private static bool FindPath(ObjectNode node, string name, System.Collections.Generic.List<ObjectNode> path)
    {
        path.Add(node);
        if (string.Equals(node.Name, name, System.StringComparison.Ordinal))
            return true;
        foreach (var child in node.Children)
            if (FindPath(child, name, path))
                return true;
        path.RemoveAt(path.Count - 1);
        return false;
    }
}
