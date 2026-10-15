// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
// csc warnings: CS8632 — Unity does not enable nullable ref types by default.
#pragma warning disable CS8632
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using Periapsis.Data.Content;
using Periapsis.Data.Scene;
using Periapsis.Sim.Collision;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Plan 263 shadow run: builds the engine-free facility collision world in the Unity session, runs the sim contact probe beside the
    /// PhysX probe on every live frame <b>without reporting</b>, and compares the two per field. The PhysX probe stays the one that drives
    /// the game; this only measures how far the sim probe is from it, so the sim probe can be trusted before Unity switches to it.
    ///
    /// <para>Runs in <c>LateUpdate</c> at a late execution order, after the host has stepped and the PhysX probe has measured and reported, so
    /// both read the same pose. The sim probe keeps its own last-clear pose; it never calls a <c>Report</c> method.</para>
    /// </summary>
    [DefaultExecutionOrder(10000)]
    public sealed class FacilityShadowRecorder : MonoBehaviour
    {
        private FacilityContactProbe _probe;
        private SpaceCentreSiteFrame _frame;
        private (double X, double Y, double Z) _end09, _end27;
        private bool _haveRunway;
        private float _captureAt = float.NaN;
        private string _captured;
        private int _frames;
        private int _target;
        private bool _running;
        private string _error;

        private int _compared, _skippedUnity, _skippedSim;
        private double _buildSeconds;
        private int _triangles, _shapes;
        private double _simMsSum, _simMsMax;

        private sealed class Field
        {
            public int FramesDiffering;
            public double MaxPoint;       // metres
            public double MaxAngle;       // degrees
            public double MaxValue;       // metres (depths, radii)
            public int Examples;
        }

        private readonly Dictionary<string, Field> _fields = new Dictionary<string, Field>();
        private readonly List<string> _examples = new List<string>();
        private readonly Dictionary<string, int> _presence = new Dictionary<string, int>();

        private Field F(string name)
        {
            if (!_fields.TryGetValue(name, out var f))
                _fields[name] = f = new Field();
            return f;
        }

        /// <summary>Builds the world from the install (a few seconds) and starts recording for <paramref name="frames"/> live frames.</summary>
        public string Begin(int frames)
        {
            var host = FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null)
                return "no session";
            var content = ContentRootService.Instance != null ? ContentRootService.Instance : FindFirstObjectByType<ContentRootService>();
            var install = content?.Roots?.InstallRoot;
            if (string.IsNullOrEmpty(install))
                return "no install root";

            var clock = System.Diagnostics.Stopwatch.StartNew();
            var source = FacilitySiteSource.Open(install);
            if (source == null)
                return "no facility data in the install";
            const int tier = 3;
            if (!source.TryGetSpawnMarkerSiteOffset(FacilitySelection.LaunchPadNodeName, tier, "LaunchPad_spawn", null, out var marker))
                return "no LaunchPad_spawn marker";
            var pad = host.Session.PadBodyFixedPosition;
            var frame = SpaceCentreSiteFrame.Create(
                new Periapsis.Data.Geometry.Vec3d(pad.X, pad.Y, pad.Z), (marker.X, marker.Y, marker.Z));
            _frame = frame;
            _haveRunway = source.TryGetSpawnMarkerSiteOffset("Runway", tier, "SpawnPoint", "End09", out var e09)
                          & source.TryGetSpawnMarkerSiteOffset("Runway", tier, "SpawnPoint", "End27", out var e27);
            if (_haveRunway)
            {
                _end09 = (e09.X, e09.Y, e09.Z);
                _end27 = (e27.X, e27.Y, e27.Z);
            }
            var world = new FacilityCollisionWorld();
            var builder = new FacilityCollisionWorldBuilder(world, frame);
            var index = 0;
            foreach (var node in FacilitySelection.PadFirstOrder(source.Catalogue.Nodes))
            {
                var prefab = node.Tiers != null ? FacilitySelection.ChosenTierRef(node, tier) : node.PlacedConnectorRef;
                if (prefab is not { } p)
                    continue;
                var result = source.Extract(p);
                if (result.RootNode == null)
                    continue;
                var counts = builder.AddRosterNode(node, index++, result.RootNode);
                Debug.Log($"[Periapsis.Shadow] sim collision for '{node.Name}': {counts.Authored} authored ({counts.Meshes} mesh, {counts.Boxes} box, {counts.Capsules} capsule)");
            }
            world.Build();
            _buildSeconds = clock.Elapsed.TotalSeconds;
            _triangles = world.TriangleCount;
            _shapes = world.Shapes.Count;
            _probe = new FacilityContactProbe(world);
            _target = frames;
            _frames = 0;
            _running = true;
            return $"shadow run: {_shapes} shapes, {_triangles} triangles built in {_buildSeconds:F1} s; recording {frames} frames";
        }

        public bool Running => _running;

        /// <summary>Takes <see cref="RunwayReading"/> once, when <paramref name="secondsFromNow"/> game seconds have passed (the report prints it).</summary>
        public void CaptureRunwayIn(float secondsFromNow)
        {
            _captureAt = Time.time + secondsFromNow;
            _captured = null;
        }

        /// <summary>
        /// Where the craft is on the runway, as the Godot harness's contacts scenario reports it: distance along from End09, signed offset from the
        /// End09-End27 centreline (positive to the left of the runway's heading), the nose axis' heading, the ground velocity's heading and speed.
        /// </summary>
        public string RunwayReading(DemoFreePlaySession session)
        {
            if (_frame == null || !_haveRunway)
                return "no runway line (call Begin first)";
            if (!session.TryPrimaryPhys(out var phys, out var body))
                return "no primary physics";
            var theta = body.RotationAngleAt(session.UniversalTime);
            var com = Periapsis.Sim.Frames.BodyFixedFrame.FromInertial(phys.Position, theta);
            var a = _frame.LocalToBodyFixed(_end09);
            var b = _frame.LocalToBodyFixed(_end27);
            var pa = new Vec3(a.X, a.Y, a.Z);
            var pb = new Vec3(b.X, b.Y, b.Z);
            var up = com.Normalized;
            var along = pb - pa;
            along = (along - up * Vec3.Dot(along, up)).Normalized;
            var left = Vec3.Cross(up, along);
            var attitude = (Quat.FromAxisAngle(Vec3.UnitZ, -theta) * session.EffectiveAttitude).Normalized;
            var nose = attitude.Rotate(Vec3.UnitZ);
            var v = Periapsis.Sim.Frames.BodyFixedFrame.FromInertial(
                phys.Velocity - Periapsis.Sim.Frames.BodyFixedFrame.SurfaceVelocity(phys.Position, body.RotationPeriod), theta);
            var velocityHeading = v.Magnitude > 0.5 ? _frame.HeadingDegrees(new Periapsis.Data.Geometry.Vec3d(v.X, v.Y, v.Z)).ToString("F3") : "n/a";
            return string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "along {0:F2} m from End09, lateral {1:F3} m (+ left), nose heading {2:F3} deg, velocity heading {3} deg, ground speed {4:F3} m/s",
                Vec3.Dot(com - pa, along), Vec3.Dot(com - pa, left),
                _frame.HeadingDegrees(new Periapsis.Data.Geometry.Vec3d(nose.X, nose.Y, nose.Z)), velocityHeading, v.Magnitude);
        }

        private void LateUpdate()
        {
            if (!_running)
                return;
            var host = FindFirstObjectByType<DemoFreePlayHost>();
            var unity = host != null ? host.GetComponent<VesselCollisionProbe>() : null;
            if (host == null || host.Session == null || unity == null)
            {
                _error = "lost the host or the PhysX probe";
                _running = false;
                return;
            }
            if (unity.LastSkipReason != null || !host.Session.FacilityCollisionReady)
            {
                _skippedUnity++;
                return;
            }

            var session = host.Session;
            if (!float.IsNaN(_captureAt) && _captured == null && Time.time >= _captureAt)
                _captured = $"at game time +{Time.time - (_captureAt):F2} s past the mark: " + RunwayReading(session);
            var start = System.Diagnostics.Stopwatch.GetTimestamp();
            var sim = _probe.Measure(session, Time.deltaTime);
            var ms = (System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            if (sim.SkipReason != null)
            {
                _skippedSim++;
                return;
            }
            _simMsSum += ms;
            _simMsMax = System.Math.Max(_simMsMax, ms);
            _compared++;
            Compare(unity, sim, session.UniversalTime);
            if (++_frames >= _target)
                _running = false;
        }

        private static double Angle(Vec3 a, Vec3 b)
        {
            var d = Vec3.Dot(a.Normalized, b.Normalized);
            return System.Math.Acos(System.Math.Max(-1.0, System.Math.Min(1.0, d))) * 180.0 / System.Math.PI;
        }

        private void Note(string field, string text, double ut)
        {
            F(field).FramesDiffering++;
            if (_examples.Count < 40 && F(field).Examples++ < 6)
                _examples.Add($"UT {ut:F2} {field}: {text}");
        }

        private void Count(string key) => _presence[key] = (_presence.TryGetValue(key, out var n) ? n : 0) + 1;

        private void CompareHit(string field, ContactSurfaceHit? u, ContactSurfaceHit? s, double ut, ref bool differs)
        {
            if (u == null && s == null)
                return;
            if (u == null || s == null)
            {
                Count(field + (u == null ? ": only sim hit" : ": only PhysX hit"));
                differs = true;
                Note(field, u == null ? $"only the sim hit ({s.Value.Source})" : $"only PhysX hit ({u.Value.Source})", ut);
                return;
            }
            var uh = u.Value;
            var sh = s.Value;
            var f = F(field);
            var point = (uh.PointBodyFixed - sh.PointBodyFixed).Magnitude;
            var angle = Angle(uh.NormalBodyFixed, sh.NormalBodyFixed);
            f.MaxPoint = System.Math.Max(f.MaxPoint, point);
            f.MaxAngle = System.Math.Max(f.MaxAngle, angle);
            var sourceDiffers = uh.Source != sh.Source || uh.IsRoof != sh.IsRoof;
            if (sourceDiffers || point > 0.01 || angle > 0.5)
            {
                differs = true;
                Note(field, $"PhysX {uh.Source}{(uh.IsRoof ? " roof" : "")} vs sim {sh.Source}{(sh.IsRoof ? " roof" : "")}, point {point:F4} m, normal {angle:F3} deg", ut);
            }
        }

        private void Compare(VesselCollisionProbe unity, FacilityProbeResult sim, double ut)
        {
            // Site surfaces under each contact element.
            var differs = false;
            var us = unity.LastSiteHits;
            if ((us == null) != (sim.SiteHits == null) || (us != null && us.Length != sim.SiteHits.Count))
            {
                differs = true;
                Note("site hits", "element count differs", ut);
            }
            else if (us != null)
            {
                for (var i = 0; i < us.Length; i++)
                    CompareHit("site hits", us[i], sim.SiteHits[i], ut, ref differs);
            }
            F("site hits");

            differs = false;
            CompareHit("roof plane", unity.LastRoofPlane, sim.RoofPlane, ut, ref differs);
            F("roof plane");

            differs = false;
            var uh = unity.LastHullHits;
            if ((uh == null) != (sim.HullHits == null) || (uh != null && uh.Length != sim.HullHits.Count))
                Note("hull hits", "point count differs", ut);
            else if (uh != null)
            {
                for (var i = 0; i < uh.Length; i++)
                    CompareHit("hull hits", uh[i], sim.HullHits[i], ut, ref differs);
            }
            F("hull hits");

            // Swept contacts, matched by part.
            var uc = unity.LastContacts;
            var contactsDiffer = uc.Count != sim.Contacts.Count;
            if (contactsDiffer)
                Note("sweep contacts", $"PhysX {uc.Count} vs sim {sim.Contacts.Count}", ut);
            else
            {
                foreach (var c in uc)
                {
                    var match = sim.Contacts.FirstOrDefault(x => x.PartInstanceId == c.PartInstanceId);
                    if (match.PartInstanceId != c.PartInstanceId)
                    {
                        Note("sweep contacts", $"part {c.PartInstanceId} only in PhysX", ut);
                        continue;
                    }
                    var f = F("sweep contacts");
                    f.MaxValue = System.Math.Max(f.MaxValue, System.Math.Abs(c.OverlapDepth - match.OverlapDepth));
                    f.MaxPoint = System.Math.Max(f.MaxPoint, (c.PointBodyFixed - match.PointBodyFixed).Magnitude);
                    f.MaxAngle = System.Math.Max(f.MaxAngle, Angle(c.NormalBodyFixed, match.NormalBodyFixed));
                    if (System.Math.Abs(c.OverlapDepth - match.OverlapDepth) > 0.01)
                        Note("sweep contacts", $"depth PhysX {c.OverlapDepth:F4} vs sim {match.OverlapDepth:F4}", ut);
                }
            }
            F("sweep contacts");

            // Supporting surface radius.
            var ur = unity.LastSupportRadius;
            var sr = sim.SupportRadius;
            if ((ur == null) != (sr == null))
                Note("support radius", $"PhysX {(ur.HasValue ? ur.Value.ToString("F3") : "none")} vs sim {(sr.HasValue ? sr.Value.ToString("F3") : "none")} ({sim.Support})", ut);
            else if (ur != null)
            {
                var d = System.Math.Abs(ur.Value - sr.Value);
                F("support radius").MaxValue = System.Math.Max(F("support radius").MaxValue, d);
                if (d > 0.01)
                    Note("support radius", $"PhysX {ur.Value:F3} vs sim {sr.Value:F3}", ut);
            }
            F("support radius");

            // Facilities touched, and the sweep's struck collider.
            var uT = unity.LastTouchedFacilities.OrderBy(x => x, System.StringComparer.Ordinal).ToArray();
            var sT = sim.TouchedFacilities.OrderBy(x => x, System.StringComparer.Ordinal).ToArray();
            if (!uT.SequenceEqual(sT))
                Note("touched facilities", $"PhysX [{string.Join(",", uT)}] vs sim [{string.Join(",", sT)}]", ut);
            F("touched facilities");
            var uSweep = unity.LastSweepHit;
            if (uSweep != sim.SweepHit)
                Note("sweep hit", $"PhysX '{uSweep}' vs sim '{sim.SweepHit}'", ut);
            F("sweep hit");
        }

        public string Report()
        {
            var sb = new StringBuilder();
            sb.AppendLine($"shadow run: {(_running ? "RUNNING" : "finished")}; {_compared} frames compared (target {_target}), skipped: PhysX probe not running {_skippedUnity}, sim probe {_skippedSim}");
            if (_error != null)
                sb.AppendLine($"error: {_error}");
            if (_captured != null)
                sb.AppendLine($"runway reading {_captured}");
            sb.AppendLine($"sim world: {_shapes} shapes, {_triangles} triangles, built in {_buildSeconds:F1} s");
            if (_compared > 0)
                sb.AppendLine($"sim probe cost: mean {_simMsSum / _compared:F3} ms, max {_simMsMax:F3} ms per frame");
            foreach (var name in new[] { "site hits", "roof plane", "hull hits", "sweep contacts", "support radius", "touched facilities", "sweep hit" })
            {
                _fields.TryGetValue(name, out var f);
                if (f == null)
                    f = new Field();
                sb.AppendLine($"  {name,-18} frames differing {f.FramesDiffering,5} / {_compared}; max point diff {f.MaxPoint:F4} m, normal {f.MaxAngle:F3} deg, value {f.MaxValue:F4} m");
            }
            foreach (var kv in _presence.OrderBy(k => k.Key))
                sb.AppendLine($"  presence: {kv.Key} x{kv.Value}");
            foreach (var e in _examples)
                sb.AppendLine("  " + e);
            return sb.ToString();
        }
    }
}
