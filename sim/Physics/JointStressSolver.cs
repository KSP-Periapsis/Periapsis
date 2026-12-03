// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Physics;

/// <summary>
/// Plan 1618: the structure of one part list the stress pass walks: each part's parent, a post-order (children before parents), the subtree intervals, each joint's
/// limits and how many struts straddle it. Holds no pose or mass (those come with every <see cref="StressFrame"/>), so it is keyed by the list's lineage and a servo
/// move does not touch it. Built on the main thread when the part list changes; read-only afterwards, so a worker may read it.
/// </summary>
public sealed class StressTopology
{
    /// <summary>The number of parts.</summary>
    public int Count { get; }

    /// <summary>Each part's parent index, -1 for the root (or a part whose parent is not in the list).</summary>
    public int[] Parent { get; }

    /// <summary>The part indices, every child before its parent.</summary>
    public int[] PostOrder { get; }

    /// <summary>The force limit of the joint between part i and its parent, N (tension and shear; compression takes <see cref="JointStressSolver.CompressionFactor"/> times it).</summary>
    public double[] LimitForce { get; }

    /// <summary>The moment limit of the joint between part i and its parent, N m.</summary>
    public double[] LimitMoment { get; }

    /// <summary>The number of struts with one end inside part i's subtree and one outside (they share that joint's load).</summary>
    public int[] StrutsAcross { get; }

    /// <summary>The part instance ids, in list order.</summary>
    public string[] Ids { get; }

    /// <summary>The part names, in list order.</summary>
    public string[] Names { get; }

    private Dictionary<string, int> _index = new(System.StringComparer.Ordinal);

    /// <summary>Plan 2093: the list index of the part with this instance id, or -1 (a load that names its part by id is put on that part).</summary>
    public int IndexOf(string? partInstanceId) => partInstanceId is not null && _index.TryGetValue(partInstanceId, out var i) ? i : -1;

    private StressTopology(int count, int[] parent, int[] postOrder, double[] limitForce, double[] limitMoment, int[] strutsAcross, string[] ids, string[] names)
    {
        Count = count;
        Parent = parent;
        PostOrder = postOrder;
        LimitForce = limitForce;
        LimitMoment = limitMoment;
        StrutsAcross = strutsAcross;
        Ids = ids;
        Names = names;
    }

    /// <summary>
    /// The structure of <paramref name="parts"/>. <paramref name="limits"/> gives the force (N) and moment (N m) limits of the joint between a part (by index) and its parent,
    /// from the two indices and the mass the joint holds on (kg: the part and everything beyond it).
    /// </summary>
    public static StressTopology Build(IReadOnlyList<CraftAssemblyPart> parts, System.Func<int, int, double, (double Force, double Moment)> limits)
    {
        var n = parts.Count;
        var index = new Dictionary<string, int>(n, System.StringComparer.Ordinal);
        var ids = new string[n];
        var names = new string[n];
        for (var i = 0; i < n; i++)
        {
            ids[i] = parts[i].PartInstanceId;
            names[i] = parts[i].PartName;
            index[parts[i].PartInstanceId] = i;
        }
        var parent = new int[n];
        var childCount = new int[n + 1];
        for (var i = 0; i < n; i++)
        {
            parent[i] = parts[i].ParentInstanceId is { Length: > 0 } pid && index.TryGetValue(pid, out var p) && p != i ? p : -1;
            if (parent[i] >= 0)
                childCount[parent[i]]++;
        }
        // Children as one flat array (CSR), in list order.
        var start = new int[n + 1];
        for (var i = 0; i < n; i++)
            start[i + 1] = start[i] + childCount[i];
        var fill = new int[n];
        var children = new int[start[n]];
        for (var i = 0; i < n; i++)
        {
            if (parent[i] >= 0)
                children[start[parent[i]] + fill[parent[i]]++] = i;
        }
        // Post-order and Euler intervals by an explicit stack (a long stack would overflow recursion). A cycle in the parent links (a broken file) leaves its parts unvisited;
        // they are given their own roots below.
        var post = new int[n];
        var tin = new int[n];
        var tout = new int[n];
        var visited = new bool[n];
        var postCount = 0;
        var clock = 0;
        var stack = new Stack<(int Part, int Next)>();
        for (var pass = 0; pass < 2; pass++)
        {
            for (var r = 0; r < n; r++)
            {
                if (visited[r] || (pass == 0 && parent[r] >= 0))
                    continue;
                if (pass == 1)
                    parent[r] = -1;
                stack.Push((r, 0));
                visited[r] = true;
                tin[r] = clock++;
                while (stack.Count > 0)
                {
                    var (part, next) = stack.Pop();
                    if (next < start[part + 1] - start[part])
                    {
                        stack.Push((part, next + 1));
                        var child = children[start[part] + next];
                        if (visited[child])
                            continue;
                        visited[child] = true;
                        tin[child] = clock++;
                        stack.Push((child, 0));
                    }
                    else
                    {
                        tout[part] = clock - 1;
                        post[postCount++] = part;
                    }
                }
            }
        }

        // The mass each joint holds on (the part and everything beyond it), at build time.
        var subtreeMass = new double[n];
        for (var k = 0; k < postCount; k++)
        {
            var i = post[k];
            subtreeMass[i] += (parts[i].MassKg ?? 0.0) + parts[i].CrewMassKg;
            if (parent[i] >= 0)
                subtreeMass[parent[i]] += subtreeMass[i];
        }
        var limitForce = new double[n];
        var limitMoment = new double[n];
        for (var i = 0; i < n; i++)
        {
            if (parent[i] < 0)
                continue;
            var (f, m) = limits(i, parent[i], subtreeMass[i]);
            limitForce[i] = f;
            limitMoment[i] = m;
        }

        var struts = new int[n];
        for (var s = 0; s < n; s++)
        {
            if (parts[s].StrutTargetInstanceId is not { Length: > 0 } target || !index.TryGetValue(target, out var b) || b == s)
                continue;
            // A strut part sits on one part (its parent) and reaches the target: the load path is between those two.
            var a = parent[s] >= 0 ? parent[s] : s;
            for (var j = 0; j < n; j++)
            {
                if (parent[j] < 0)
                    continue;
                var inA = tin[a] >= tin[j] && tin[a] <= tout[j];
                var inB = tin[b] >= tin[j] && tin[b] <= tout[j];
                if (inA != inB)
                    struts[j]++;
            }
        }
        return new StressTopology(n, parent, post, limitForce, limitMoment, struts, ids, names) { _index = index };
    }
}

/// <summary>
/// Plan 1618: what one tick hands the stress pass: each part's mass, position about the centre of mass and the external force and moment (about the centre of mass) on it,
/// all in the body frame, and the body's angular velocity and acceleration. Gravity is left out: it accelerates every part alike, so it loads no joint. Buffers are reused.
/// </summary>
public sealed class StressFrame
{
    /// <summary>The number of parts filled.</summary>
    public int Count;

    /// <summary>Per-part mass, kg.</summary>
    public double[] Mass = System.Array.Empty<double>();

    /// <summary>Per-part position about the centre of mass, m.</summary>
    public Vec3[] Position = System.Array.Empty<Vec3>();

    /// <summary>Per-part external force (aerodynamic and thrust), N.</summary>
    public Vec3[] Force = System.Array.Empty<Vec3>();

    /// <summary>Per-part external moment about the centre of mass (including <c>r x F</c> of its force), N m.</summary>
    public Vec3[] Torque = System.Array.Empty<Vec3>();

    /// <summary>The body's angular velocity, rad/s.</summary>
    public Vec3 Omega;

    /// <summary>The body's angular acceleration, rad/s^2. Read only while <see cref="DeriveAlpha"/> is false.</summary>
    public Vec3 Alpha;

    /// <summary>
    /// Plan 2093: true makes the solver take the angular acceleration from this frame's own loads (<see cref="JointStressSolver.AlphaOf"/>) instead of
    /// <see cref="Alpha"/>, so the craft the joints are charged for is the one these forces and moments move: nothing is left over at the root. A flight sets it;
    /// a hand-made frame that states its own acceleration leaves it false.
    /// </summary>
    public bool DeriveAlpha;

    /// <summary>The strength multiplier of the game (the difficulty setting).</summary>
    public double Strength = 1.0;

    /// <summary>Makes room for <paramref name="count"/> parts (grows only).</summary>
    public void Resize(int count)
    {
        if (Mass.Length < count)
        {
            Mass = new double[count];
            Position = new Vec3[count];
            Force = new Vec3[count];
            Torque = new Vec3[count];
        }
        Count = count;
    }
}

/// <summary>Plan 1618: the result of one stress pass and the counters the next one continues (one per vessel, written only by its pass).</summary>
public sealed class StressResult
{
    /// <summary>Each joint's load over its limit (the interaction of axial, shear and bending), by child part index; 0 for the root.</summary>
    public double[] Ratio = System.Array.Empty<double>();

    /// <summary>Consecutive ticks each joint has been over its limit.</summary>
    public int[] Over = System.Array.Empty<int>();

    /// <summary>The joints (child part indices) that failed this pass, the first <see cref="BreakCount"/> entries.</summary>
    public int[] Breaks = System.Array.Empty<int>();

    /// <summary>How many joints failed this pass.</summary>
    public int BreakCount;

    /// <summary>The highest ratio of this pass.</summary>
    public double WorstRatio;

    /// <summary>The child part index of the joint with <see cref="WorstRatio"/>, -1 when none.</summary>
    public int WorstIndex = -1;

    /// <summary>The worst joint's force and moment, N and N m.</summary>
    public double WorstForce, WorstMoment;

    /// <summary>The felt acceleration of the centre of mass (external force over mass), m/s^2.</summary>
    public double FeltAcceleration;

    /// <summary>The angular acceleration the pass charged, rad/s^2 (the frame's own, or the one derived from its loads).</summary>
    public Vec3 Alpha;

    /// <summary>Plan 2093: what is left at the roots after the sweep: the sum of every root's force (N) and moment about the frame's origin (N m). Zero for a consistent frame.</summary>
    public Vec3 RootForce, RootMoment;

    /// <summary>The topology the counters belong to; a new one starts them over.</summary>
    public StressTopology? Topology;

    internal Vec3[] SubForce = System.Array.Empty<Vec3>();
    internal Vec3[] SubMoment = System.Array.Empty<Vec3>();

    internal void Prepare(StressTopology topology)
    {
        var n = topology.Count;
        if (!ReferenceEquals(Topology, topology))
        {
            if (Ratio.Length < n)
            {
                Ratio = new double[n];
                Over = new int[n];
                Breaks = new int[n];
                SubForce = new Vec3[n];
                SubMoment = new Vec3[n];
            }
            System.Array.Clear(Over, 0, n);
            System.Array.Clear(Ratio, 0, n);
            Topology = topology;
        }
    }
}

/// <summary>
/// Plan 1618: the loads on every attachment joint of a rigid craft, and which joints fail. One sweep from the leaves to the root (O(parts)) adds up, for each subtree, the
/// external force minus what the subtree's mass needs to move with the rigid body (<c>m a</c> at each part's point: the centre's felt acceleration plus <c>alpha x r</c> and
/// <c>omega x (omega x r)</c>), and the moment of the same about the centre of mass; the joint carries that (moved to the joint point). Pure and allocation-free: it reads the
/// frame and the topology and writes only the result, so a worker can run it, and its sums are in a fixed order (the threaded and inline results are the same to the bit).
/// </summary>
public static class JointStressSolver
{
    /// <summary>Compression is held this many times better than tension <c>[H]</c>.</summary>
    public const double CompressionFactor = 2.0;

    /// <summary>Consecutive ticks a joint must be over its limit before it breaks (owner decision 7, 2026-11-11).</summary>
    public const int TicksToBreak = 3;

    /// <summary>
    /// Plan 2093: the square of the radius of gyration every part is given about its own centre, m^2 <c>[H]</c> (a part is not a point: a solid cylinder 1.25 m across
    /// has 0.2 m^2 about its axis). It keeps the inertia of a straight stack about its own axis above zero, so a roll torque has an answer; only a frame with
    /// <see cref="StressFrame.DeriveAlpha"/> uses it, in the derived acceleration and in the load alike.
    /// </summary>
    public const double OwnGyrationRadiusSquared = 0.25;

    /// <summary>
    /// Plan 2093: the angular acceleration the frame's own loads give its own masses: <c>I alpha = tau - omega x (I omega)</c>, with the moment <c>tau</c> taken about
    /// the frame's centre of mass (<paramref name="centre"/>: the mass-weighted mean of the positions, which need not be the origin to the last bit) and <c>I</c> the
    /// inertia of the part masses as points about it plus each part's own <see cref="OwnGyrationRadiusSquared"/>. With this acceleration the inertial loads the
    /// sweep subtracts add up to exactly the external loads, so no force or moment is left at the root: what a frame does not hold (a load nobody put in it) is
    /// then simply not charged, instead of appearing as a moment on every joint between the root and the bulk of the mass. One pass over the parts, no allocation.
    /// </summary>
    public static Vec3 AlphaOf(StressFrame frame, int n, double totalMass, Vec3 totalForce, out Vec3 centre)
    {
        var mass = frame.Mass;
        var pos = frame.Position;
        var torque = frame.Torque;
        centre = Vec3.Zero;
        var tau = Vec3.Zero;
        for (var i = 0; i < n; i++)
        {
            centre += pos[i] * mass[i];
            tau += torque[i];
        }
        centre /= totalMass;
        tau -= Vec3.Cross(centre, totalForce);
        double xx = totalMass * OwnGyrationRadiusSquared, yy = xx, zz = xx, xy = 0, xz = 0, yz = 0;
        for (var i = 0; i < n; i++)
        {
            var r = pos[i] - centre;
            var m = mass[i];
            xx += m * (r.Y * r.Y + r.Z * r.Z);
            yy += m * (r.X * r.X + r.Z * r.Z);
            zz += m * (r.X * r.X + r.Y * r.Y);
            xy -= m * r.X * r.Y;
            xz -= m * r.X * r.Z;
            yz -= m * r.Y * r.Z;
        }
        var w = frame.Omega;
        var iw = new Vec3(xx * w.X + xy * w.Y + xz * w.Z, xy * w.X + yy * w.Y + yz * w.Z, xz * w.X + yz * w.Y + zz * w.Z);
        var rhs = tau - Vec3.Cross(w, iw);
        // The inverse of the symmetric matrix by its cofactors (it is positive definite: every part adds its own inertia on the diagonal).
        var c00 = yy * zz - yz * yz;
        var c01 = xz * yz - xy * zz;
        var c02 = xy * yz - xz * yy;
        var det = xx * c00 + xy * c01 + xz * c02;
        if (!(det > 0))
            return Vec3.Zero;
        var c11 = xx * zz - xz * xz;
        var c12 = xy * xz - xx * yz;
        var c22 = xx * yy - xy * xy;
        return new Vec3(
            (c00 * rhs.X + c01 * rhs.Y + c02 * rhs.Z) / det,
            (c01 * rhs.X + c11 * rhs.Y + c12 * rhs.Z) / det,
            (c02 * rhs.X + c12 * rhs.Y + c22 * rhs.Z) / det);
    }

    /// <summary>Runs the pass for one tick.</summary>
    [System.Runtime.CompilerServices.MethodImpl((System.Runtime.CompilerServices.MethodImplOptions)512)]
    public static void Solve(StressTopology topology, StressFrame frame, StressResult result)
    {
        result.Prepare(topology);
        result.BreakCount = 0;
        result.WorstRatio = 0;
        result.WorstIndex = -1;
        result.WorstForce = 0;
        result.WorstMoment = 0;
        var n = System.Math.Min(topology.Count, frame.Count);
        if (n == 0 || frame.Strength <= 0)
            return;

        var mass = frame.Mass;
        var pos = frame.Position;
        var force = frame.Force;
        var torque = frame.Torque;
        var totalMass = 0.0;
        var totalForce = Vec3.Zero;
        for (var i = 0; i < n; i++)
        {
            totalMass += mass[i];
            totalForce += force[i];
        }
        if (totalMass <= 0)
            return;
        var felt = totalForce / totalMass;
        result.FeltAcceleration = felt.Magnitude;
        var omega = frame.Omega;
        var alpha = frame.Alpha;
        // Plan 2093: a flight's frame is charged with the rotation its own loads give it, about its own centre of mass, each part with its own share of inertia.
        var centre = Vec3.Zero;
        var ownInertia = 0.0;
        if (frame.DeriveAlpha)
        {
            alpha = AlphaOf(frame, n, totalMass, totalForce, out centre);
            ownInertia = OwnGyrationRadiusSquared;
        }
        result.Alpha = alpha;

        var subF = result.SubForce;
        var subM = result.SubMoment;
        var rootForce = Vec3.Zero;
        var rootMoment = Vec3.Zero;
        for (var i = 0; i < n; i++)
        {
            var r = pos[i];
            var arm = r - centre;
            var a = felt + Vec3.Cross(alpha, arm) + Vec3.Cross(omega, Vec3.Cross(omega, arm));
            var inertial = a * mass[i];
            subF[i] = force[i] - inertial;
            subM[i] = torque[i] - Vec3.Cross(r, inertial) - alpha * (mass[i] * ownInertia);
            rootForce += subF[i];
            rootMoment += subM[i];
        }
        result.RootForce = rootForce;
        result.RootMoment = rootMoment;

        var parent = topology.Parent;
        var post = topology.PostOrder;
        var ratio = result.Ratio;
        var over = result.Over;
        var strength = frame.Strength;
        for (var k = 0; k < post.Length; k++)
        {
            var i = post[k];
            var p = parent[i];
            if (p < 0 || i >= n || p >= n)
            {
                if (i < n)
                    ratio[i] = 0;
                continue;
            }
            var sf = subF[i];
            var sm = subM[i];
            subF[p] += sf;
            subM[p] += sm;

            // The joint: midway between the two parts' centres [H], its axis from the parent to the child.
            var jointPoint = (pos[i] + pos[p]) * 0.5;
            var axis = pos[i] - pos[p];
            var axisLength = axis.Magnitude;
            axis = axisLength > 1e-9 ? axis / axisLength : Vec3.UnitY;
            var moment = sm - Vec3.Cross(jointPoint, sf);
            var axial = Vec3.Dot(sf, axis);
            var shear = (sf - axis * axial).Magnitude;
            var bending = moment.Magnitude; // torsion folded in [H]
            var share = 1.0 / (1 + topology.StrutsAcross[i]);
            var fLimit = topology.LimitForce[i] * strength;
            var mLimit = topology.LimitMoment[i] * strength;
            double value;
            if (fLimit <= 0 || mLimit <= 0)
            {
                value = 0;
            }
            else
            {
                var axialLimit = axial >= 0 ? fLimit : fLimit * CompressionFactor;
                var ax = axial * share / axialLimit;
                var sh = shear * share / fLimit;
                var be = bending * share / mLimit;
                value = System.Math.Sqrt(ax * ax + sh * sh + be * be);
            }
            ratio[i] = value;
            if (value > 1.0)
            {
                if (++over[i] >= TicksToBreak)
                    result.Breaks[result.BreakCount++] = i;
            }
            else
            {
                over[i] = 0;
            }
            if (value > result.WorstRatio)
            {
                result.WorstRatio = value;
                result.WorstIndex = i;
                result.WorstForce = sf.Magnitude * share;
                result.WorstMoment = bending * share;
            }
        }
    }
}
