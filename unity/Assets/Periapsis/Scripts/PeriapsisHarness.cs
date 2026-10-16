// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
// csc warnings: CS8632 — Unity does not enable nullable ref types by default;
// pragma avoids annotating every file with #nullable for a project-wide setting.
#pragma warning disable CS8632
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;
using Periapsis.UnityIntegration.Ui;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Launch a named craft at a named site, and read the flight state back as text (plan 043).
    /// A development convenience, callable from anywhere — the in-editor console, a tools menu, an
    /// automation client, or the <c>-craft</c> / <c>-site</c> command line (<see cref="BootArguments"/>).
    ///
    /// <para><b>Why this exists.</b> Reproducing a flight situation by hand — boot, menu, editor,
    /// pick a craft, launch — takes long enough that it discourages measuring, and measuring is the
    /// only thing that has reliably found defects in this project. <see cref="Launch"/> collapses
    /// that to one call, and <see cref="Describe"/> answers "where is the craft and what does the
    /// sim think it is resting on" without anyone hand-rolling geometry from mesh bounds. Two fixes
    /// in plan 042b were made against wrong readings taken that way, and a third against a session
    /// that did not exist yet — all three were avoidable with this readout.</para>
    ///
    /// <para><b>This does not reimplement launching.</b> <see cref="Launch"/> calls exactly what the
    /// assembly building's launch button calls — <see cref="EditorLaunchHandoff.RequestLaunch"/>
    /// followed by a load of the world scene. A harness that spawned craft its own way would test
    /// its own code path rather than the game's, which is worse than no harness.</para>
    /// </summary>
    public static class PeriapsisHarness
    {
        /// <summary>
        /// What <see cref="Launch"/> last asked for, so <see cref="Describe"/> can say it outright.
        /// <c>DemoFreePlaySession.SpawnedOnPad</c> is true for a runway launch as well, so reading
        /// it as "which site" is wrong — a reading that has already caused one false conclusion.
        /// <c>IsRestingOnPad</c> is the honest discriminator and is printed beside this.
        /// </summary>
        private static string _lastRequestedSite = "(none this session)";

        /// <summary>
        /// Plan 216: the original part-shader library (loaded / supported, cold or warm cache, timings) and the census of
        /// part materials built so far, by path (<c>original:&lt;shader&gt;</c> or <c>standard:&lt;reason&gt;</c>).
        /// </summary>
        public static string ShaderLibraryReport(bool loadAll = false)
        {
            PartShaderLibrary.EnsureLoaded();
            var sb = new StringBuilder();
            sb.AppendLine(PartShaderLibrary.Report());
            if (loadAll)
            {
                var t0 = System.DateTime.UtcNow;
                var counts = PartShaderLibrary.LoadAll();
                sb.AppendLine($"all shaders loaded/supported: {counts} ({(System.DateTime.UtcNow - t0).TotalMilliseconds:F0} ms)");
            }
            int original = 0, standard = 0;
            foreach (var kv in MaterialBuilder.Census)
            {
                if (kv.Key.StartsWith("original:")) original += kv.Value; else standard += kv.Value;
            }
            sb.AppendLine($"part materials: {original} original, {standard} standard, of {original + standard}");
            foreach (var kv in MaterialBuilder.Census.OrderByDescending(k => k.Value))
                sb.AppendLine($"  {kv.Value,6}  {kv.Key}");
            int fOriginal = 0, fStandard = 0;
            foreach (var kv in FacilityMaterialBuilder.Census)
            {
                if (kv.Key.StartsWith("original:")) fOriginal += kv.Value; else fStandard += kv.Value;
            }
            sb.AppendLine($"facility materials: {fOriginal} original, {fStandard} standard, of {fOriginal + fStandard}");
            foreach (var kv in FacilityMaterialBuilder.Census.OrderByDescending(k => k.Value))
                sb.AppendLine($"  {kv.Value,6}  {kv.Key}");
            return sb.ToString();
        }

        /// <summary>
        /// Plan 216: load one part and list each renderer's materials with their shader and every texture property the
        /// shader exposes, bound or not (docs/27 §4.2: an unbound <c>_SpecMap</c> renders white).
        /// </summary>
        public static string ShaderPartCheck(string partName)
        {
            var registry = PartRegistry.Instance != null ? PartRegistry.Instance : Object.FindObjectOfType<PartRegistry>();
            if (registry == null) return "no registry";
            var inst = registry.LoadPart(partName);
            if (inst == null || inst.GameObject == null) return "part not loaded: " + partName;
            var sb = new StringBuilder();
            sb.AppendLine(partName + ":");
            var seen = new HashSet<Material>();
            foreach (var r in inst.GameObject.GetComponentsInChildren<Renderer>(true))
            {
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null || !seen.Add(m)) continue;
                    var sh = m.shader;
                    sb.Append($"  {r.name}/{m.name}: '{(sh != null ? sh.name : "null")}' supported={(sh != null && sh.isSupported)}");
                    if (sh != null)
                    {
                        for (var i = 0; i < sh.GetPropertyCount(); i++)
                        {
                            if (sh.GetPropertyType(i) != UnityEngine.Rendering.ShaderPropertyType.Texture) continue;
                            var pn = sh.GetPropertyName(i);
                            var t = m.GetTexture(pn);
                            sb.Append($" {pn}={(t != null ? t.name : "-")}");
                        }
                        if (m.HasProperty("_Opacity")) sb.Append($" _Opacity={m.GetFloat("_Opacity"):F2}");
                    }
                    sb.AppendLine();
                }
            }
            return sb.ToString();
        }

        /// <summary>Plan 216: every part on the active vessel with a heat tint, and the colour written.</summary>
        public static string HeatTintReport()
        {
            var sb = new StringBuilder();
            var n = 0;
            foreach (var t in Object.FindObjectsByType<PartHeatTint>(FindObjectsSortMode.None))
            {
                n++;
                var c = t.Applied;
                sb.AppendLine($"  {t.name}: _TemperatureColor=({c.r:F2},{c.g:F2},{c.b:F2},{c.a:F2})");
            }
            return "heat tints: " + n + System.Environment.NewLine + sb;
        }

        /// <summary>Plan 295: every part with a throttle or heat glow: its clip positions and the emissive colour written to each driven renderer.</summary>
        public static string GlowReport()
        {
            var sb = new StringBuilder();
            var n = 0;
            var glowing = 0;
            foreach (var g in Object.FindObjectsByType<PartGlowPresenter>(FindObjectsSortMode.None))
            {
                n++;
                if (g.Glow != null && g.Glow.AnyActive) glowing++;
                sb.AppendLine($"{g.name} ({g.PartInstanceId}), unresolved targets {g.UnresolvedTargets}, targets without a renderer {g.UnrenderedTargets}");
                sb.Append(g.Describe());
            }
            return "glow parts: " + n + ", off rest: " + glowing + System.Environment.NewLine + sb;
        }

        /// <summary>
        /// Every craft <see cref="Launch"/> can find by bare name, newest first.
        /// Plan 060: lists the active game's Ships/VAB and Ships/SPH.
        /// </summary>
        public static string ListCraft()
        {
            var sb = new StringBuilder();
            var found = 0;

            // Plan 060: active game's craft folders first.
            var slug = WorldState.ActiveGameSlug;
            if (!string.IsNullOrEmpty(slug))
            {
                var folder = GameSaveService.GetGameFolder();
                var vabDir = folder.ShipsVabPath(slug);
                var sphDir = folder.ShipsSphPath(slug);
                foreach (var dir in new[] { vabDir, sphDir })
                {
                    if (!System.IO.Directory.Exists(dir)) continue;
                    var files = System.IO.Directory.GetFiles(dir, "*.craft")
                        .OrderByDescending(f => System.IO.File.GetLastWriteTimeUtc(f))
                        .ToArray();
                    foreach (var f in files)
                    {
                        sb.AppendLine($"  {System.IO.Path.GetFileName(f),-32} {System.IO.File.GetLastWriteTime(f):yyyy-MM-dd HH:mm}  ({System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(f))})");
                        found++;
                    }
                }
                if (found > 0)
                {
                    sb.Insert(0, $"{found} craft in game '{slug}' (newest first):\n");
                    return sb.ToString();
                }
                sb.AppendLine($"No .craft files in game '{slug}'");
            }

            if (sb.Length == 0)
                sb.AppendLine("No active game — start or load one first");
            return sb.ToString();
        }

        /// <summary>
        /// Launch <paramref name="craftPath"/> at <paramref name="site"/> (<c>"pad"</c> or
        /// <c>"runway"</c>, case-insensitive). A relative path resolves against the content root.
        /// Returns false with a logged reason when the craft file cannot be found.
        ///
        /// <para>This reloads the world scene, so it returns before the craft exists. The session
        /// takes a moment to come up: poll <see cref="IsFlightReady"/>, or read
        /// <see cref="Describe"/>, which says so rather than reporting a craft that is not there.</para>
        /// </summary>
        public static bool Launch(string craftPath, string site = "pad")
        {
            var resolved = ResolveCraftPath(craftPath);
            if (resolved == null)
            {
                Debug.LogError($"[Periapsis.Harness] Craft not found: '{craftPath}'. " +
                               "Pass an absolute path, or one relative to the content root.");
                return false;
            }

            if (!TryParseSite(site, out var launchSite))
            {
                Debug.LogError($"[Periapsis.Harness] Unknown site '{site}'. Use 'pad' or 'runway'.");
                return false;
            }

            _lastRequestedSite = launchSite.ToString();
            Debug.Log($"[Periapsis.Harness] Launching {resolved} to {launchSite}");
            WorldState.SelectedCraftPath = resolved;
            EditorLaunchHandoff.RequestLaunch(resolved, launchSite);
            // Always (re)load the world scene: the session reads the launch handoff only when it is
            // built, so launching from flight without a reload keeps the old craft. Reloading from an
            // MCP RunCommand in play mode works (plan 062 drop tests did it for every row).
            SceneManager.LoadScene("WorldScene");
            return true;
        }

        /// <summary>
        /// Make a game active so <see cref="ListCraft"/> and <see cref="Launch"/> have somewhere to
        /// look (plan 065). Picks the game whose slug contains <paramref name="slugContains"/>, else
        /// the first game, else creates one. Returns a list of games with the chosen one marked.
        /// </summary>
        public static string UseGame(string slugContains = null)
        {
            var folder = GameSaveService.GetGameFolder();
            var games = folder.EnumerateGames();
            var pick = games.FirstOrDefault(g => !string.IsNullOrEmpty(slugContains) &&
                                                 g.Slug.IndexOf(slugContains, System.StringComparison.OrdinalIgnoreCase) >= 0)
                       ?? games.FirstOrDefault();
            WorldState.ActiveGameSlug = pick != null ? pick.Slug : folder.CreateGame("Harness");
            var sb = new StringBuilder();
            foreach (var g in games)
                sb.AppendLine($"{(g.Slug == WorldState.ActiveGameSlug ? "*" : " ")} {g.Slug}");
            if (pick == null)
                sb.AppendLine($"* {WorldState.ActiveGameSlug} (created)");
            return sb.ToString();
        }

        /// <summary>
        /// Plan 065: run the sim forward until the primary touches down (or <paramref name="maxSteps"/>
        /// pass), recording the surface-relative speed on the last airborne step, and report it next
        /// to the free-fall prediction from the lowest part. Call right after <see cref="DropTest"/>.
        /// </summary>
        public static string TouchdownReport(int maxSteps = 2000, double dt = 0.002)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null)
                return "no session";
            var session = host.Session;
            if (!session.TryPrimaryPhys(out var start, out var body))
                return "no primary physics";
            session.TryGetPrimaryContactRadius(out var contact);
            var up = start.Position.Normalized;
            var clearance = session.LowestPointBelowComMetres(up);
            var surfaceVel = Sim.Frames.BodyFixedFrame.SurfaceVelocity(start.Position, body.RotationPeriod);
            var v0 = -Sim.Math.Vec3.Dot(start.Velocity - surfaceVel, up);
            var g = body.Mu / start.Position.SqrMagnitude;
            var fall = start.Position.Magnitude - contact - clearance;
            var predicted = System.Math.Sqrt(v0 * v0 + 2 * g * System.Math.Max(0, fall));

            var arrival = 0.0;
            var steps = 0;
            var trace = new StringBuilder();
            for (; steps < maxSteps && !session.IsLanded && !session.IsCrashed; steps++)
            {
                if (session.TryPrimaryPhys(out var p, out _))
                {
                    arrival = (p.Velocity - Sim.Frames.BodyFixedFrame.SurfaceVelocity(p.Position, body.RotationPeriod)).Magnitude;
                    session.TryGetPrimaryContactRadius(out var c);
                    if (steps < 3 || steps % 100 == 0)
                        trace.AppendLine($"  step {steps}: CoM-contact {p.Position.Magnitude - c:F2} m (contact {c - contact:+0.00;-0.00} vs start, " +
                                         $"resting {session.RestingFacilitySurfaceRadiusMetres:F1}), speed {arrival:F2}");
                }
                session.Step(dt);
            }
            if (session.TryPrimaryPhys(out var end, out _))
            {
                session.TryGetPrimaryContactRadius(out var c);
                trace.AppendLine($"  end step {steps}: CoM-contact {end.Position.Magnitude - c:F2} m (contact {c - contact:+0.00;-0.00} vs start, " +
                                 $"resting {session.RestingFacilitySurfaceRadiusMetres:F1})");
            }
            return $"steps {steps}, clearance {clearance:F2} m, fall {fall:F2} m, arrival {arrival:F2} m/s, " +
                   $"predicted {predicted:F2} m/s\n" + trace + DescribeImpact();
        }

        /// <summary>
        /// True once a flight session exists and has a vessel — i.e. once <see cref="Describe"/>'s
        /// numbers mean something. False during loading, in the hub, and in the window after
        /// <see cref="Launch"/> before the session is built.
        /// </summary>
        public static bool IsFlightReady()
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            return host != null && host.Session != null && host.Session.VesselCount > 0;
        }

        /// <summary>
        /// Names of the facilities currently built under the space-centre site, with how many
        /// collision colliders each carries. The input to <see cref="PlaceOverFacility"/>.
        /// </summary>
        public static string ListFacilities()
        {
            var site = GameObject.Find("KSC_Site");
            if (site == null)
                return "No KSC_Site in the scene.";

            var mask = FacilityCollisionBuilder.CollisionLayerMask;
            var sb = new StringBuilder();
            sb.AppendLine("facility                        collisionColliders");
            foreach (Transform child in site.transform)
            {
                var n = child.GetComponentsInChildren<Collider>(true)
                             .Count(c => mask != 0 && ((1 << c.gameObject.layer) & mask) != 0);
                sb.AppendLine($"  {child.name,-30} {n}");
            }
            return sb.ToString();
        }

        /// <summary>
        /// Teleport the craft to <paramref name="heightMetres"/> above the top of
        /// <paramref name="facilityName"/>'s collision geometry, at rest relative to the ground —
        /// i.e. set up to fall onto its roof. Returns false, with a logged reason, when the facility
        /// or its collision geometry cannot be found.
        ///
        /// <para>Positions are carried through the <b>body-fixed</b> frame: the craft's current
        /// body-fixed position plus the Unity-space offset to the target, axis-swapped. Both the
        /// craft and the facility sit in the same rotating frame near the site, so the offset is
        /// meaningful; going via inertial would need the rotation applied twice and is the kind of
        /// frame mistake this project keeps paying for.</para>
        /// </summary>
        public static bool PlaceOverFacility(string facilityName, float heightMetres = 30f)
            => PlaceRelativeToFacility(facilityName, heightMetres, lateralMetres: 0f);

        /// <summary>
        /// Teleport the craft to a facility's collision-bounds centre height, offset
        /// <paramref name="lateralMetres"/> horizontally from its centre — close enough to a wall
        /// that the contact response has something to resolve. Used to exercise facility contact on
        /// a landed craft without needing driving input.
        /// </summary>
        public static bool PlaceBesideFacility(string facilityName, float lateralMetres = 0f)
            => PlaceRelativeToFacility(facilityName, heightMetres: null, lateralMetres: lateralMetres);

        /// <summary>
        /// Plan 062 drop test. Moves the active craft <paramref name="lateralMetres"/> off the pad
        /// (so it lands on terrain, not the deck), with its CoM <paramref name="heightMetres"/> above
        /// the contact radius there, moving straight down at <paramref name="downwardSpeedMetresPerSecond"/>
        /// relative to the surface. Attitude and angular velocity are left as they are, so launch on the
        /// pad first for an upright craft with zero spin. Keep the height small: gravity adds speed on
        /// the way down. Read the result with <see cref="Describe"/> (the <c>last impact</c> line).
        /// </summary>
        public static bool DropTest(float heightMetres = 0.2f, float downwardSpeedMetresPerSecond = 10f,
            float lateralMetres = 300f)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null)
            {
                Debug.LogError("[Periapsis.Harness] DropTest: no session.");
                return false;
            }
            var session = host.Session;
            if (!session.TryPrimaryPhys(out var phys, out var body))
            {
                Debug.LogError("[Periapsis.Harness] DropTest: no primary physics.");
                return false;
            }

            var theta = body.RotationAngleAt(session.UniversalTime);
            var pad = session.PadBodyFixedPosition;
            var up = pad.Normalized;
            var seed = System.Math.Abs(up.X) < 0.9 ? new Sim.Math.Vec3(1, 0, 0) : new Sim.Math.Vec3(0, 1, 0);
            var tangent = (seed - up * Sim.Math.Vec3.Dot(seed, up)).Normalized;
            var siteUp = (pad + tangent * lateralMetres).Normalized;

            // First placement well above the site, only to read the contact radius under it.
            Sim.Physics.PhysicsState At(double radius)
            {
                var posInertial = Sim.Frames.BodyFixedFrame.ToInertial(siteUp * radius, theta);
                var upInertial = posInertial.Normalized;
                var surfaceVel = Sim.Frames.BodyFixedFrame.SurfaceVelocity(posInertial, body.RotationPeriod);
                return new Sim.Physics.PhysicsState(phys.DominantBodyId, posInertial,
                    surfaceVel - upInertial * downwardSpeedMetresPerSecond, phys.UniversalTime, phys.Mass);
            }

            session.SetPrimaryPhysics(At(pad.Magnitude + 200.0));
            if (!session.TryGetPrimaryContactRadius(out var contact))
            {
                Debug.LogError("[Periapsis.Harness] DropTest: no contact radius at the drop site.");
                return false;
            }
            session.SetPrimaryPhysics(At(contact + heightMetres));

            Debug.Log($"[Periapsis.Harness] Drop test: {lateralMetres:F0} m off the pad, CoM {heightMetres:F2} m " +
                      $"above contact radius {contact:F1} m, {downwardSpeedMetresPerSecond:F1} m/s down");
            return true;
        }

        /// <summary>
        /// Plan 067: put the primary <paramref name="heightMetres"/> straight above vessel
        /// <paramref name="vesselIndex"/>, moving down at <paramref name="downwardSpeedMetresPerSecond"/>
        /// relative to the ground, to drive it into a held piece. Returns the distance between the two
        /// afterwards as a check.
        /// </summary>
        public static string PlaceAboveVessel(int vesselIndex, float heightMetres = 10f, float downwardSpeedMetresPerSecond = 2f)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null)
                return "no session";
            var session = host.Session;
            if (vesselIndex <= 0 || vesselIndex >= session.World.Vessels.Count)
                return $"no vessel {vesselIndex}";
            if (!session.TryPrimaryPhys(out var phys, out var body))
                return "no primary physics";
            var target = session.World.Vessels[vesselIndex].Vessel.RelativeState(body.Mu).Position;
            var up = target.Normalized;
            var pos = target + up * heightMetres;
            var surfaceVel = Sim.Frames.BodyFixedFrame.SurfaceVelocity(pos, body.RotationPeriod);
            session.SetPrimaryPhysics(new Sim.Physics.PhysicsState(phys.DominantBodyId, pos,
                surfaceVel - up * downwardSpeedMetresPerSecond, phys.UniversalTime, phys.Mass));
            return $"primary {heightMetres:F1} m above vessel {vesselIndex}";
        }

        /// <summary>Plan 067: distance between the primary's CoM and vessel <paramref name="vesselIndex"/>'s.</summary>
        public static double DistanceToVessel(int vesselIndex)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null || vesselIndex >= host.Session.World.Vessels.Count)
                return double.NaN;
            if (!host.Session.TryPrimaryPhys(out var phys, out var body))
                return double.NaN;
            return (host.Session.World.Vessels[vesselIndex].Vessel.RelativeState(body.Mu).Position - phys.Position).Magnitude;
        }

        /// <summary>
        /// Plan 210: the biome at a geodetic latitude/longitude in degrees on the named body (a data literal, e.g.
        /// the home body's name): "name | key | display text", or why there is none. Works without a flight scene
        /// once the height-map catalogue is loaded; display text needs the session's dictionary.
        /// </summary>
        public static string BiomeAt(string bodyName, double latDeg, double lonDeg)
        {
            var catalogue = BodyHeightMapLoader.GetBiomeCatalogue();
            if (catalogue == null)
                return "no biome catalogue";
            var id = Periapsis.Data.Scene.StockBodyConfigGenerator.GetBodyId(bodyName ?? "");
            if (id < 0)
                return "unknown body " + bodyName;
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var lookup = host != null && host.Session != null && host.Session.Biomes != null
                ? host.Session.Biomes
                : new Periapsis.Sim.Bodies.BiomeLookup(catalogue, null);
            var biome = lookup.AtGeodeticDegrees(id, latDeg, lonDeg);
            return biome is { } b ? b.Name + " | " + b.Key + " | " + b.DisplayName : "no biome map for " + bodyName;
        }

        /// <summary>Plan 210: the controlled vessel's biome and situation as the HUD line shows them.</summary>
        public static string CurrentBiome()
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null)
                return "no session";
            var session = host.Session;
            if (session.Biomes == null)
                return "no biome lookup";
            var biome = session.BiomeOfVessel(Periapsis.Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex);
            var probe = Object.FindFirstObjectByType<VesselCollisionProbe>();
            // Plan 213: the source says whether the name is a facility the vessel touches or the map biome under it.
            return (biome is { } b ? b.Name + " | " + b.Key + " | " + b.DisplayName : "none")
                + " | source: " + (biome is { IsFacility: true } ? "facility" : "map")
                + " | HUD: " + FlightHud.SituationLine(session.PrimarySituation(), biome?.DisplayName)
                + " | landed=" + session.IsLanded + ", " + session.FacilityTouchDiagnostic()
                + ", lastProbeFrame=[" + (probe != null ? string.Join(",", probe.LastTouchedFacilities) : "no probe") + "]";
        }

        /// <summary>
        /// Plan 256: home-body relief census over a 0.5° grid (lat ±80): highest point and where, the share of
        /// points above 3/5/6.7 km, and the KSC slab height. Run in flight (needs the site flatten and detail).
        /// </summary>
        public static string TerrainRelief()
        {
            var sampler = BodyHeightMapLoader.GetElevationSampler();
            if (sampler == null) return "no sampler";
            const int homeId = 5;
            double max = double.MinValue, maxLat = 0, maxLon = 0;
            int n = 0, over3 = 0, over5 = 0, over67 = 0;
            for (double latD = -80; latD <= 80; latD += 0.5)
                for (double lonD = -180; lonD < 180; lonD += 0.5)
                {
                    if (!sampler.TryGetElevationMetres(homeId, latD * System.Math.PI / 180, lonD * System.Math.PI / 180, out var m))
                        continue;
                    n++;
                    if (m > 3000) over3++;
                    if (m > 5000) over5++;
                    if (m > 6700) over67++;
                    if (m > max) { max = m; maxLat = latD; maxLon = lonD; }
                }
            var sb = new StringBuilder();
            sb.Append("points ").Append(n).Append(", max ").Append(max.ToString("F0")).Append(" m at (")
                .Append(maxLat).Append(", ").Append(maxLon).Append("), >3km ").Append(over3).Append(", >5km ")
                .Append(over5).Append(", >6.7km ").Append(over67);
            foreach (var f in sampler.SiteFlattens)
                if (f.BodyId == homeId && sampler.TryGetElevationMetres(homeId, f.LatitudeRadians, f.LongitudeRadians, out var site))
                    sb.Append(", site ").Append(site.ToString("F2")).Append(" m");
            return sb.ToString();
        }

        /// <summary>
        /// Plan 210 acceptance numbers: maps, attributes and texels resolved (against 15, 145 and 66,060,288), the
        /// home body's first and last rows, and the water-biome / below-sea-level agreement over a grid of the home
        /// body (the grid alignment of docs/14 §7.22.4, measured through the live elevation sampler).
        /// </summary>
        public static string BiomeCensus()
        {
            var catalogue = BodyHeightMapLoader.GetBiomeCatalogue();
            if (catalogue == null)
                return "no biome catalogue";
            long attributes = 0, texels = 0, resolved = 0;
            foreach (var binding in catalogue.Bindings)
            {
                var map = binding.Map;
                attributes += map.Attributes.Count;
                var p = map.Payload;
                for (int o = 0; o < p.Length; o += 3)
                {
                    texels++;
                    if (map.AttributeIndexOfRgb(p[o], p[o + 1], p[o + 2]) >= 0)
                        resolved++;
                }
            }

            var sb = new StringBuilder();
            sb.Append("maps ").Append(catalogue.Bindings.Count).Append(" of 15, attributes ").Append(attributes)
                .Append(" of 145, texels resolved ").Append(resolved).Append(" of ").Append(texels);

            const int homeId = 5;
            if (catalogue.TryGetMap(homeId, out var home))
            {
                var first = new HashSet<string>();
                var last = new HashSet<string>();
                for (int x = 0; x < home.Width; x++)
                {
                    first.Add(home.Attributes[home.AttributeIndexAtTexel(x, 0)].Name);
                    last.Add(home.Attributes[home.AttributeIndexAtTexel(x, home.Height - 1)].Name);
                }
                sb.Append("; first row {").Append(string.Join(",", first)).Append("} last row {")
                    .Append(string.Join(",", last)).Append("}");

                var sampler = BodyHeightMapLoader.GetElevationSampler();
                if (sampler != null)
                {
                    int points = 0, agree = 0, water = 0, below = 0;
                    for (int iy = 0; iy < 90; iy++)
                    {
                        double lat = (-80.0 + 160.0 * (iy + 0.5) / 90.0) * System.Math.PI / 180.0;
                        for (int ix = 0; ix < 180; ix++)
                        {
                            double lon = (-180.0 + 360.0 * (ix + 0.5) / 180.0) * System.Math.PI / 180.0;
                            if (!sampler.TryGetElevationMetres(homeId, lat, lon, out var metres))
                                continue;
                            var sample = catalogue.Lookup(homeId, lat, lon);
                            if (sample == null)
                                continue;
                            bool isWater = sample.Value.Name == "Water";
                            bool isBelow = metres < 0;
                            points++;
                            if (isWater) water++;
                            if (isBelow) below++;
                            if (isWater == isBelow) agree++;
                        }
                    }
                    sb.Append("; water vs below-sea-level over ").Append(points).Append(" points: agree ").Append(agree)
                        .Append(", water ").Append(water).Append(", below ").Append(below);
                }
            }
            return sb.ToString();
        }

        private static bool PlaceRelativeToFacility(string facilityName, float? heightMetres, float lateralMetres)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null)
            {
                Debug.LogError("[Periapsis.Harness] No flight session — launch first.");
                return false;
            }
            var anchor = host.KscTransform;
            var site = GameObject.Find("KSC_Site");
            if (anchor == null || site == null)
            {
                Debug.LogError("[Periapsis.Harness] Space-centre site is not built yet.");
                return false;
            }

            var facility = site.transform.Cast<Transform>()
                               .FirstOrDefault(t => string.Equals(t.name, facilityName,
                                   System.StringComparison.OrdinalIgnoreCase));
            if (facility == null)
            {
                Debug.LogError($"[Periapsis.Harness] No facility '{facilityName}'. See ListFacilities().");
                return false;
            }

            var mask = FacilityCollisionBuilder.CollisionLayerMask;
            var cols = facility.GetComponentsInChildren<Collider>(false)
                               .Where(c => mask != 0 && ((1 << c.gameObject.layer) & mask) != 0)
                               .ToArray();
            if (cols.Length == 0)
            {
                Debug.LogError($"[Periapsis.Harness] '{facilityName}' has no collision colliders.");
                return false;
            }

            var bounds = cols[0].bounds;
            for (var i = 1; i < cols.Length; i++)
                bounds.Encapsulate(cols[i].bounds);

            var up = anchor.up;
            var centre = bounds.center;
            // Height of the bounds' top along true up, relative to the bounds centre.
            var halfUp = Vector3.Dot(bounds.extents, new Vector3(Mathf.Abs(up.x), Mathf.Abs(up.y), Mathf.Abs(up.z)));

            Vector3 target;
            if (heightMetres.HasValue)
            {
                target = centre + up * (halfUp + heightMetres.Value);
            }
            else
            {
                // Beside: at the bounds' mid height, pushed out along a horizontal direction.
                var side = Vector3.ProjectOnPlane(anchor.forward, up).normalized;
                target = centre + side * lateralMetres;
            }

            var vessel = Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                               .FirstOrDefault(t => t.name.StartsWith("Vessel_"));
            if (vessel == null)
            {
                Debug.LogError("[Periapsis.Harness] No vessel root in the scene.");
                return false;
            }

            var session = host.Session;
            if (!session.TryPrimaryPhys(out var phys, out var body))
            {
                Debug.LogError("[Periapsis.Harness] No primary vessel physics.");
                return false;
            }

            var theta = body.RotationAngleAt(session.UniversalTime);
            var currentBodyFixed = Sim.Frames.BodyFixedFrame.FromInertial(phys.Position, theta);
            var deltaBodyFixed = UnityToSim(target - vessel.position);
            var targetBodyFixed = currentBodyFixed + deltaBodyFixed;
            var targetInertial = Sim.Frames.BodyFixedFrame.ToInertial(targetBodyFixed, theta);

            session.SetPrimaryPhysics(new Sim.Physics.PhysicsState(
                phys.DominantBodyId,
                targetInertial,
                Sim.Frames.BodyFixedFrame.SurfaceVelocity(targetInertial, body.RotationPeriod),
                phys.UniversalTime,
                phys.Mass));

            Debug.Log($"[Periapsis.Harness] Placed over '{facilityName}' " +
                      (heightMetres.HasValue ? $"+{heightMetres.Value:F1} m" : $"lateral {lateralMetres:F1} m"));
            return true;
        }

        /// <summary>Unity (Y-up) -> sim (Z-up), the convention the collision probe uses.</summary>
        private static Sim.Math.Vec3 UnityToSim(Vector3 v) => new Sim.Math.Vec3(v.x, v.z, v.y);

        /// <summary>
        /// One text block describing where the craft is and what is holding it up. Safe to call in
        /// any state — it reports what is missing instead of throwing.
        ///
        /// <para>Everything sim-side is read through the session's public API; everything geometric
        /// is measured along the space centre's true local up, <b>not</b> Unity's +Y and not a
        /// normalized vessel position (the vessel sits at the floating origin, so normalizing it
        /// yields noise — a mistake made while diagnosing 042b).</para>
        /// </summary>
        /// <summary>
        /// Which way the sea is, as the navball sees it (plan 059). From the pad, step
        /// <paramref name="stepMetres"/> along the navball frame's north / east / south / west
        /// (<see cref="Periapsis.Sim.Presentation.NavReference"/> at the pad, the frame the player
        /// reads headings from), map each point through the sim's own
        /// <c>FromInertial</c> → <c>ToElevationSpherical</c> chain and read the render elevation
        /// sampler. Also reports the pad's surface-velocity heading. A correct world has the sea
        /// (negative elevation) toward heading ~90° and surface velocity at heading 90°.
        /// </summary>
        public static string DescribeGeography(double stepMetres = 5000)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null)
                return "no session";
            var session = host.Session;
            var sampler = BodyHeightMapLoader.GetElevationSampler();
            if (sampler == null)
                return "no elevation sampler";

            Periapsis.Sim.Bodies.BodyRecord body = default;
            bool found = false;
            foreach (var b in session.World.Bodies)
                if (b.Id == session.PadBodyId) { body = b; found = true; }
            if (!found)
                return "no pad body";

            double theta = body.RotationAngleAt(session.UniversalTime);
            var padInertial = Periapsis.Sim.Frames.BodyFixedFrame.ToInertial(session.PadBodyFixedPosition, theta);
            var frame = Periapsis.Sim.Presentation.NavReference.Compute(
                padInertial, Periapsis.Sim.Math.Vec3.Zero, Periapsis.Sim.Math.Quat.Identity,
                Periapsis.Sim.Presentation.FlightViewMode.Surface, body.RotationPeriod);

            var sb = new StringBuilder();
            sb.Append("theta ").Append((theta * 180 / System.Math.PI).ToString("F3")).Append(" deg; ");
            var names = new[] { "N 0", "E 90", "S 180", "W 270" };
            var dirs = new[] { frame.Forward, frame.Right, frame.Forward * -1, frame.Right * -1 };
            for (int i = 0; i < 4; i++)
            {
                var q = Periapsis.Sim.Frames.BodyFixedFrame.FromInertial(padInertial + dirs[i] * stepMetres, theta);
                var sph = Periapsis.Sim.Frames.BodyFixedFrame.ToElevationSpherical(q);
                string e = sampler.TryGetRenderElevationMetres(body.Id, sph.LatitudeRadians, sph.LongitudeRadians, out var m)
                    ? m.ToString("F0") + " m" : "n/a";
                sb.Append(names[i]).Append(": ").Append(e).Append(i < 3 ? ", " : "; ");
            }

            var vs = Periapsis.Sim.Frames.BodyFixedFrame.SurfaceVelocity(padInertial, body.RotationPeriod);
            double hdg = System.Math.Atan2(Periapsis.Sim.Math.Vec3.Dot(vs, frame.Right), Periapsis.Sim.Math.Vec3.Dot(vs, frame.Forward)) * 180 / System.Math.PI;
            if (hdg < 0) hdg += 360;
            sb.Append("surface velocity ").Append(vs.Magnitude.ToString("F1")).Append(" m/s at heading ").Append(hdg.ToString("F1"));
            return sb.ToString();
        }

        /// <summary>
        /// Plan 258: the Godot head's <c>launch</c> harness scenario, run on this session synchronously so the two
        /// heads can be compared step for step. Fixed 1/60 s steps at warp 1, full throttle from the first step, one
        /// stage request on the first step at or after t = 1 s, for <paramref name="seconds"/>. Call right after
        /// <see cref="Launch"/> once <see cref="IsFlightReady"/>. Returns the same fields as
        /// <c>godot/Scripts/Harness.cs</c> writes.
        /// </summary>
        public static string Plan258LaunchParity(double seconds = 30.0, bool idle = false)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null)
                return "no session";
            var session = host.Session;
            const double dt = 1.0 / 60.0;
            var utStart = session.UniversalTime;
            var physStart = session.PrimaryPhysics is Sim.Physics.PhysicsState ps ? ps.UniversalTime : double.NaN;
            var altStart = session.TryGetPrimaryAltitudes(out var radar0, out _) ? radar0 : double.NaN;
            var stageStart = session.CurrentStage;
            var partsStart = PrimaryPartCount(session);
            var steps = (int)System.Math.Round(seconds / dt);
            var staged = false;
            for (var i = 0; i < steps; i++)
            {
                if (!idle)
                {
                    var stage = !staged && i * dt >= 1.0 - 1e-9;
                    if (stage) staged = true;
                    var previous = session.CurrentControls;
                    session.SetControls(new Sim.Physics.FlightControls(1.0, previous.Attitude, StageRequested: stage));
                }
                session.Step(dt, 1.0);
            }
            var altEnd = session.TryGetPrimaryAltitudes(out var radar1, out _) ? radar1 : double.NaN;
            var vSpeed = double.NaN;
            var physEnd = double.NaN;
            if (session.PrimaryPhysics is Sim.Physics.PhysicsState pe)
            {
                physEnd = pe.UniversalTime;
                var r = pe.Position.Magnitude;
                if (r > 0)
                    vSpeed = Sim.Math.Vec3.Dot(pe.Position, pe.Velocity) / r;
            }
            var ic = System.Globalization.CultureInfo.InvariantCulture;
            return string.Format(ic,
                "scenario {0} steps {1} utWorld {2:F4}->{3:F4} utPhysics {4:F4}->{5:F4} altitude {6:F4}->{7:F4} " +
                "verticalSpeed {8:F4} stage {9}->{10} parts {11}->{12}",
                idle ? "pad-idle" : "launch", steps, utStart, session.UniversalTime, physStart, physEnd, altStart, altEnd,
                vSpeed, stageStart, session.CurrentStage, partsStart, PrimaryPartCount(session));
        }

        /// <summary>Plan 062: the F5 quicksave path, into the active game.</summary>
        public static bool Quicksave()
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null) return false;
            host.HandleQuicksave();
            return true;
        }

        /// <summary>Plan 062: the F9 quickload path. Reloads the world scene, so poll <see cref="IsFlightReady"/>.</summary>
        public static bool Quickload()
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null) return false;
            host.HandleQuickload();
            return true;
        }

        /// <summary>
        /// Plan 272: replaces the saves root for the rest of the Editor session (null or empty restores the OS location), so a cross-head test never
        /// touches the player's games. Returns the root now in use.
        /// </summary>
        public static string UseSavesRoot(string path)
        {
            GameSaveService.SavesRootOverride = string.IsNullOrEmpty(path) ? null : path;
            return GameSaveService.SavesRoot;
        }

        /// <summary>
        /// Plan 272: enters a save point as the start menu's Load does (active game and save point set, resume intent, world scene). Reloads the scene,
        /// so poll <see cref="IsFlightReady"/>.
        /// </summary>
        public static bool ResumeSave(string gameSlug, string savePointName)
        {
            WorldState.ActiveGameSlug = gameSlug;
            WorldState.ActiveSavePointName = savePointName;
            EditorLaunchHandoff.RequestResume(gameSlug, savePointName);
            SceneManager.LoadScene("WorldScene");
            return true;
        }

        /// <summary>
        /// Plan 272: the numbers the Godot head's quicksave and boot scenarios report, for the cross-head comparison: UT, vessel count and the
        /// primary vessel's body-relative inertial position (<c>TryGetPrimaryRelativeState</c>), in the same invariant format.
        /// </summary>
        public static string Plan272State()
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null)
                return "no session";
            var session = host.Session;
            var ic = System.Globalization.CultureInfo.InvariantCulture;
            if (!session.TryGetPrimaryRelativeState(out var state, out _))
                return string.Format(ic, "ut {0:R} vessels {1} position none", session.UniversalTime, session.World.Vessels.Count);
            return string.Format(ic, "ut {0:R} vessels {1} position {2:R} {3:R} {4:R}",
                session.UniversalTime, session.World.Vessels.Count, state.Position.X, state.Position.Y, state.Position.Z);
        }

        /// <summary>
        /// Plan 062: the state a drop test reads back. Every vessel's parts, situation, dry mass and
        /// height above the drop site's contact radius; the primary's collision spheres resolved along
        /// local up (lowest point first); and the last impact record.
        /// </summary>
        public static string DescribeImpact()
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null)
                return "no session";
            var session = host.Session;
            var sb = new StringBuilder();
            sb.AppendLine($"landed / crashed: {session.IsLanded} / {session.IsCrashed}   " +
                          $"primary mass {session.PrimaryInventory?.TotalMassKg ?? 0:F1} kg, " +
                          $"dry {session.PrimaryInventory?.DryMassKg ?? 0:F1} kg");

            if (!session.TryPrimaryPhys(out var phys, out var body))
                return sb.Append("no primary physics").ToString();
            session.TryGetPrimaryContactRadius(out var contact);
            var up = phys.Position.Normalized;
            var surfaceVel = Sim.Frames.BodyFixedFrame.SurfaceVelocity(phys.Position, body.RotationPeriod);
            sb.AppendLine($"primary CoM {phys.Position.Magnitude - contact:F2} m above contact, " +
                          $"lowest point {session.LowestPointBelowComMetres(up):F2} m below CoM, " +
                          $"vertical speed {Sim.Math.Vec3.Dot(phys.Velocity - surfaceVel, up):F2} m/s");

            var vessels = session.World.Vessels;
            for (var i = 0; i < vessels.Count; i++)
            {
                var v = vessels[i];
                var names = v.AssemblyParts == null
                    ? "-"
                    : string.Join(", ", v.AssemblyParts.Select(p => p.PartName));
                var r = v.Vessel.RelativeState(body.Mu).Position.Magnitude;
                sb.AppendLine($"  vessel {i}: sit={v.Sit ?? "-"} dry={v.Inventory?.DryMassKg ?? 0:F1} kg " +
                              $"r-contact={r - contact:F2} m held={v.LandedBodyFixed.HasValue}  [{names}]");
            }

            var renderer = host.GetComponent<PartVesselRenderer>();
            if (renderer != null)
            {
                var root = renderer.GetVesselRootTransform(0);
                sb.AppendLine($"primary wreck hidden: {renderer.HidePrimaryWreck}, " +
                              $"root active: {(root != null && root.gameObject.activeInHierarchy)}");
            }

            var attitude = session.EffectiveAttitude;
            foreach (var s in session.GetVesselCollisionSpheres()
                         .Select(s => (s, h: Sim.Physics.VesselCollisionShape.LowestPointAlong(s, attitude, up)))
                         .OrderBy(t => t.h))
                sb.AppendLine($"  sphere {s.s.PartInstanceId}: lowest point {s.h:F2} m from CoM, r={s.s.RadiusMetres:F2}");

            if (session.LastCrewLoss is { } crewLoss)
                sb.AppendLine($"crew lost UT {crewLoss.Time:F2}: {string.Join(", ", crewLoss.Names)}");
            sb.AppendLine($"debris destroyed by the ground: {session.DebrisDestroyedCount}" +
                          (session.LastDebrisLoss is { } loss ? $" (last: {loss.Message})" : ""));
            if (session.LastImpact is { } impact)
            {
                sb.AppendLine($"last impact UT {impact.Time:F2}: {impact.Speed:F2} m/s, {impact.FormattedMessage}");
                foreach (var d in impact.Destroyed)
                    sb.AppendLine($"  destroyed {d.PartInstanceId}: {d.ClosingSpeed:F2} m/s > {d.Tolerance:F1}");
            }
            else
                sb.AppendLine("last impact: none");
            return sb.ToString();
        }

        // ── Plan 068: ground contact (wheels and legs) ───────────────────────────────────────
        //
        // Frames used throughout this block. Body-fixed (BF): the rotating frame the elevation map
        // and the contact solver use; Z is the spin axis. Local basis at a footprint: radial up,
        // north (spin axis projected onto the tangent plane), east = up × north. Vessel ground axes:
        // "up" is minus the mean suspension axis of the contact elements (the direction the
        // suspension pushes the craft), "forward" is the vessel nose (body +Z) projected off it —
        // the same forward the sim's wheels roll along.
        //
        // Headings here use east = up x north, the mirrored sense (see LocalBasis), so a clockwise turn seen from above
        // (a right turn, steer +1, the "yaw right" key) is reported as heading DEcreasing. Plan 278 corrected the sim: before it,
        // steer +1 turned the craft to the left and this block reported that as heading increasing; the old note here took the
        // mirrored sense for a mirrored picture, but the display is a relabelling of axes, not a mirror, and turns the same way.
        // Measured in the Unity editor (2026-10-16, original sim): steer +1 on the runway Aeris turned the nose -2.93 degrees
        // (SignedAngle about the roof axis, Unity's + is clockwise from above), i.e. counterclockwise = left, while this block's
        // heading rose +3.14. The turn totals reported below are now clockwise-positive (compass sense), so steer +1 reads positive.

        /// <summary>
        /// Launch a craft from the reference install's own <c>Ships/VAB</c> or <c>Ships/SPH</c>
        /// (plan 068), by file name: exact match first (case-insensitive), else the first name that
        /// contains <paramref name="name"/>. The install path comes from the configured content
        /// roots, never a literal.
        /// </summary>
        public static bool LaunchStock(string name, string site = "runway")
        {
            var content = ContentRootService.Instance != null ? ContentRootService.Instance : Object.FindFirstObjectByType<ContentRootService>();
            // A scene copy may not have run Awake yet (play entered straight into the start menu); initialisation is idempotent.
            if (content != null) content.EnsureInitialized();
            var install = content?.Roots?.InstallRoot;
            if (string.IsNullOrEmpty(install))
            {
                Debug.LogError("[Periapsis.Harness] LaunchStock: no configured install.");
                return false;
            }

            string exact = null;
            string partial = null;
            foreach (var sub in new[] { "VAB", "SPH" })
            {
                var dir = System.IO.Path.Combine(install, "Ships", sub);
                if (!System.IO.Directory.Exists(dir))
                    continue;
                foreach (var f in System.IO.Directory.GetFiles(dir, "*.craft").OrderBy(f => f, System.StringComparer.OrdinalIgnoreCase))
                {
                    var stem = System.IO.Path.GetFileNameWithoutExtension(f);
                    if (exact == null && string.Equals(stem, name, System.StringComparison.OrdinalIgnoreCase))
                        exact = f;
                    if (partial == null && stem.IndexOf(name, System.StringComparison.OrdinalIgnoreCase) >= 0)
                        partial = f;
                }
            }

            var chosen = exact ?? partial;
            if (chosen == null)
            {
                Debug.LogError($"[Periapsis.Harness] LaunchStock: no install craft matches '{name}'.");
                return false;
            }

            Debug.Log($"[Periapsis.Harness] LaunchStock: {chosen}");
            return Launch(chosen, site);
        }

        /// <summary>
        /// Per-element contact readout (plan 068): kind, contact, compression/travel, load, slip,
        /// the hit normal's tilt from radial up, and the suspension axis. Header: ground-contact,
        /// drivable, landed, view mode, loaded count, bottom-out, axis fallbacks, CoM height.
        /// </summary>
        public static string DescribeContacts()
        {
            if (!TryGround(out var session, out var g))
                return "no session / no primary physics";

            var contacts = session.ContactReadouts;
            var summary = session.LastContactSummary;
            var sb = new StringBuilder();
            sb.AppendLine($"ground-contact={Yes(session.IsGroundContactVessel)} drivable={Yes(session.IsDrivable)} " +
                          $"landed={Yes(session.IsLanded)} crashed={Yes(session.IsCrashed)} view={session.EffectiveViewMode} " +
                          $"loaded {summary.LoadedContactCount}/{contacts.Count} " +
                          $"bottomed={Yes(summary.AnyBottomedOut)}{(summary.AnyBottomedOut ? $" ({summary.PeakBottomOutClosingSpeed:F2} m/s)" : "")} " +
                          $"axis-fallbacks={session.ContactAxisFallbackCount}");
            sb.AppendLine($"CoM {g.HeightAboveContact:F3} m above contact radius; tilt {g.TiltDeg:F2} deg " +
                          $"(roll {g.RollDeg:F2}, pitch {g.PitchDeg:F2}); heading {g.HeadingDeg:F1}; ground speed {g.GroundSpeed:F3} m/s");
            sb.AppendLine($"hull points {session.HullPointCount}, in contact {session.HullPointsInContact}, " +
                          $"peak hull closing speed (last step) {summary.PeakHullClosingSpeed:F2} m/s");

            var totalLoad = 0.0;
            foreach (var c in contacts)
            {
                totalLoad += c.LoadNewtons;
                var tilt = c.NormalGroundFrame.SqrMagnitude > 0
                    ? AngleDeg(c.NormalGroundFrame, g.RadialUp)
                    : double.NaN;
                var pct = c.TravelMetres > 0 ? c.CompressionMetres / c.TravelMetres * 100 : 0;
                sb.AppendLine($"  {c.PartId,-28} {c.Kind,-9} contact={Yes(c.InContact)} " +
                              $"comp {c.CompressionMetres * 1000:F1}/{c.TravelMetres * 1000:F0} mm ({pct:F1}%) " +
                              $"load {c.LoadNewtons:F0} N slip {c.SlipSpeedMetresPerSecond:F3} m/s " +
                              $"normal-tilt {tilt:F2} deg{(c.BottomedOut ? " BOTTOMED" : "")} " +
                              $"axis ({c.AxisVesselFrame.X:F2},{c.AxisVesselFrame.Y:F2},{c.AxisVesselFrame.Z:F2}) " +
                              $"anchor ({c.AnchorVesselFrame.X:F2},{c.AnchorVesselFrame.Y:F2},{c.AnchorVesselFrame.Z:F2}) " +
                              $"on {c.SurfaceSource}");
            }

            if (session.TryPrimaryPhys(out var phys, out var body) && phys.Position.SqrMagnitude > 0)
            {
                var weight = phys.Mass * body.Mu / phys.Position.SqrMagnitude;
                sb.AppendLine($"total load {totalLoad:F0} N vs weight {weight:F0} N (mass {phys.Mass:F0} kg)");
            }

            return sb.ToString();
        }

        // ── Plan 071: crew ───────────────────────────────────────────────────────────────────

        /// <summary>
        /// Plan 071: the roster (name, role, status) and, per vessel, its kind and who sits in which part
        /// (with each part's capacity), plus the last crew loss.
        /// </summary>
        public static string DescribeCrew()
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var session = host != null ? host.Session : null;
            if (session == null)
                return "no session";
            var sb = new StringBuilder();
            var roster = session.Roster.Members;
            sb.AppendLine($"roster: {roster.Count} ({roster.Count(m => m.IsPlayerCrew)} player crew)");
            foreach (var m in roster.Where(m => m.IsPlayerCrew))
                sb.AppendLine($"  {m.Name,-24} {m.Role,-9} {m.Status}");
            var vessels = session.World.Vessels;
            for (var i = 0; i < vessels.Count; i++)
            {
                var v = vessels[i];
                var seats = 0;
                if (v.AssemblyParts != null)
                    foreach (var p in v.AssemblyParts)
                        seats += session.CrewCapacityOf(p.PartName);
                var aboard = v.Crew?.Values.Sum(n => n.Count) ?? 0;
                sb.AppendLine($"vessel {i} '{v.Vessel.Name}' kind {v.Kind}: {aboard}/{seats} seats");
                if (v.Crew != null)
                    foreach (var kv in v.Crew)
                        sb.AppendLine($"  {kv.Key}: {string.Join(", ", kv.Value)}");
            }
            if (session.LastCrewLoss is { } loss)
                sb.AppendLine($"last crew loss UT {loss.Time:F2}: {string.Join(", ", loss.Names)}");
            return sb.ToString();
        }

        private static Periapsis.Sim.Presentation.DemoFreePlaySession CurrentSession()
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            return host != null ? host.Session : null;
        }

        /// <summary>
        /// Plan 071: send the controlled craft's <paramref name="crewIndex"/>-th occupant (seat order, all
        /// parts) outside, or the one called <paramref name="crewName"/>. Returns "ok" or why not.
        /// </summary>
        public static string Eva(int crewIndex = 0, string crewName = null)
        {
            var session = CurrentSession();
            if (session == null)
                return "no session";
            var names = session.PrimaryCrew.Values.SelectMany(n => n).ToList();
            var name = crewName ?? (crewIndex >= 0 && crewIndex < names.Count ? names[crewIndex] : null);
            if (name == null)
                return $"no occupant {crewIndex} (aboard: {names.Count})";
            return session.GoEva(name) ?? "ok: " + name + " is outside";
        }

        /// <summary>
        /// Plan 071: hold an EVA input for <paramref name="durationSteps"/> sim steps (walk: forward;
        /// jetpack: forward/right/up in the person's frame; turn about up). Read on the next steps.
        /// </summary>
        public static string SetEvaInput(double forward, double right = 0, double up = 0, int durationSteps = 50, double turn = 0)
        {
            var session = CurrentSession();
            if (session == null)
                return "no session";
            session.SetEvaInputOverride(new Sim.Physics.EvaInput(Forward: forward, Turn: turn, Right: right, Up: up), durationSteps);
            return "ok";
        }

        /// <summary>
        /// Plan 071: walk (or, off the ground, jetpack) with <paramref name="forward"/>/<paramref name="up"/>
        /// held for <paramref name="seconds"/>, stepping synchronously, and report the body-fixed displacement,
        /// its component along local up, the speed change and the propellant used.
        /// </summary>
        public static string MeasureEva(double forward, double seconds, double up = 0, double right = 0, double dt = 0.02)
        {
            var session = CurrentSession();
            if (session == null || !session.TryPrimaryPhys(out var a, out var body))
                return "no session / no primary";
            var tank = session.World.Vessels[0].Inventory?.IndexOf(Periapsis.Sim.Presentation.DemoFreePlaySession.EvaPropellantName) ?? -1;
            var p0 = tank >= 0 ? session.World.Vessels[0].Inventory.Tanks[tank].Amount : 0;
            var start = Sim.Frames.BodyFixedFrame.FromInertial(a.Position, body.RotationAngleAt(a.UniversalTime));
            var v0 = a.Velocity;
            var steps = (int)System.Math.Round(seconds / dt);
            session.SetEvaInputOverride(new Sim.Physics.EvaInput(Forward: forward, Right: right, Up: up), steps);
            for (var i = 0; i < steps; i++)
                session.Step(dt);
            session.TryPrimaryPhys(out var b, out _);
            var end = Sim.Frames.BodyFixedFrame.FromInertial(b.Position, body.RotationAngleAt(b.UniversalTime));
            var d = end - start;
            var radialUp = start.Normalized;
            var p1 = tank >= 0 ? session.World.Vessels[0].Inventory.Tanks[tank].Amount : 0;
            // Velocity change with gravity's share removed (mean of the start and end gravity x time).
            Sim.Math.Vec3 G(Sim.Math.Vec3 r) => r * (-body.Mu / System.Math.Pow(r.Magnitude, 3));
            var gravityDv = (G(a.Position) + G(b.Position)) * (0.5 * (b.UniversalTime - a.UniversalTime));
            var nonGravity = (b.Velocity - v0) - gravityDv;
            return $"moved {d.Magnitude:F3} m in {seconds:F2} s ({d.Magnitude / seconds:F3} m/s), of which {Sim.Math.Vec3.Dot(d, radialUp):F3} m along up; " +
                   $"inertial speed change {(b.Velocity - v0).Magnitude:F3} m/s, without gravity {nonGravity.Magnitude:F3} m/s (plan 156: {Sim.Math.Vec3.Dot(nonGravity, a.Position.Normalized):F3} of it along local up); propellant {p0:F4} -> {p1:F4}; " + DescribeEva();
        }

        /// <summary>Plan 071: the controlled person climbs into the nearest free seat in reach. "ok" or why not.</summary>
        public static string Board()
        {
            var session = CurrentSession();
            return session == null ? "no session" : session.Board() ?? "ok";
        }

        /// <summary>Plan 071: plant a flag where the controlled person stands. "ok" or why not.</summary>
        public static string PlantFlag(string name = "Harness flag")
        {
            var session = CurrentSession();
            return session == null ? "no session" : session.PlantFlag(name) ?? "ok";
        }

        /// <summary>
        /// Plan 122: add a second vessel from the install craft named <paramref name="stockCraftName"/> (a bare name such as
        /// "Kerbal X", or a path) in a circular orbit <paramref name="altitudeMetres"/> above body <paramref name="bodyId"/>
        /// at <paramref name="meanAnomalyDegrees"/>. The primary is not replaced, so SwitchTo(index) can take control of it.
        /// Returns "ok, vessel index N" or why not.
        /// </summary>
        public static string SpawnVesselInOrbit(string stockCraftName, int bodyId, double altitudeMetres, double meanAnomalyDegrees)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null)
                return "no session";
            var path = ResolveCraftPath(stockCraftName);
            if (string.IsNullOrEmpty(path))
                return "craft not found: " + stockCraftName;
            var index = host.AddVesselInOrbit(path, bodyId, altitudeMetres, meanAnomalyDegrees);
            return index < 0 ? "failed (see the console)" : "ok, vessel index " + index;
        }

        /// <summary>
        /// Plan 165: seat available people in the current primary's empty seats (default fill, as a launch does). For a
        /// vessel added by <see cref="SpawnVesselInOrbit"/>, which joins the world uncrewed. Returns who is aboard.
        /// </summary>
        public static string CrewPrimary()
        {
            var session = CurrentSession();
            if (session == null) return "no session";
            var seated = session.CrewPrimaryFromRoster();
            var aboard = string.Join(", ", System.Linq.Enumerable.SelectMany(session.PrimaryCrew.Values, n => n));
            return $"seated {seated}; aboard: {(aboard.Length == 0 ? "nobody" : aboard)}";
        }

        /// <summary>Plan 071: take control of vessel <paramref name="vesselIndex"/> (any vessel, any body; plan 122). "ok" or why not.</summary>
        public static string SwitchTo(int vesselIndex)
        {
            var session = CurrentSession();
            return session == null ? "no session" : session.SwitchControlTo(vesselIndex) ?? "ok";
        }

        /// <summary>
        /// Plan 071: the controlled person's state: kind, on the ground or not, height above the contact
        /// radius, ground speed, propellant, and the radial direction of gravity against local up (an
        /// independent frame check: the angle must be 180 degrees).
        /// </summary>
        public static string DescribeEva()
        {
            var session = CurrentSession();
            if (session == null || !session.TryPrimaryPhys(out var phys, out var body))
                return "no session / no primary";
            session.TryGetPrimaryContactRadius(out var contact);
            var vRel = phys.Velocity - Sim.Frames.BodyFixedFrame.SurfaceVelocity(phys.Position, body.RotationPeriod);
            var entry = session.World.Vessels[0];
            var tank = entry.Inventory != null ? entry.Inventory.IndexOf(Periapsis.Sim.Presentation.DemoFreePlaySession.EvaPropellantName) : -1;
            var propellant = tank >= 0 ? entry.Inventory.Tanks[tank].Amount : 0;
            var gravity = phys.Position * (-body.Mu / System.Math.Pow(phys.Position.Magnitude, 3));
            var gravityVsUp = AngleDeg(gravity, phys.Position.Normalized);
            var clearance = session.LastEvaClearanceMetres is double c ? c.ToString("F3") : "-";
            return $"kind {session.PrimaryKind}, on ground {Yes(session.EvaOnGround)}, landed {Yes(session.IsLanded)}, crashed {Yes(session.IsCrashed)}; " +
                   $"clearance above the surface under them {clearance} m; ground speed {vRel.Magnitude:F3} m/s; " +
                   $"propellant {propellant:F4} units; mass {phys.Mass:F1} kg; gravity vs local up {gravityVsUp:F2} deg; vessels {session.VesselCount}";
        }

        /// <summary>
        /// Plan 196: the controlled person's chute: phase and progress, ambient pressure (and the pressure it opens at),
        /// radar altitude (and the height it opens fully at), vertical speed against the air, on the ground or not.
        /// </summary>
        public static string DescribeEvaChute()
        {
            var session = CurrentSession();
            return session == null ? "no session" : session.DescribeEvaChute();
        }

        /// <summary>Plan 196: open the controlled person's chute by hand (the C key). "ok" or why not.</summary>
        public static string DeployEvaChute()
        {
            var session = CurrentSession();
            return session == null ? "no session" : session.DeployEvaChute() ?? "ok";
        }

        /// <summary>Plan 196: cut the controlled person's open chute. "ok" or why not.</summary>
        public static string CutEvaChute()
        {
            var session = CurrentSession();
            return session == null ? "no session" : session.CutEvaChute() ?? "ok";
        }

        // ── Plan 214: ladders ────────────────────────────────────────────────────────────────

        /// <summary>
        /// Plan 214: extend (or retract) every telescopic ladder of the controlled craft and step <paramref name="settleSeconds"/>
        /// so the transition finishes (5 s). Do this before <c>Eva</c>: a person outside does not control the craft's parts.
        /// Returns one line per ladder part, or why not.
        /// </summary>
        public static string ExtendLadders(bool extend = true, double settleSeconds = 6.0, double dt = 0.02)
        {
            var session = CurrentSession();
            if (session == null)
                return "no session";
            var entry = session.World.Vessels[Periapsis.Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex];
            if (entry.AssemblyParts == null)
                return "no parts";
            var sb = new StringBuilder();
            foreach (var part in entry.AssemblyParts)
            {
                if (!session.IsRetractableLadderPart(part.PartName))
                    continue;
                var action = extend
                    ? Periapsis.Sim.Presentation.DemoFreePlaySession.ActionExtendLadder
                    : Periapsis.Sim.Presentation.DemoFreePlaySession.ActionRetractLadder;
                // Only a part not already there refuses ("not a telescopic ladder" never applies here).
                var result = session.ExecuteAction(Periapsis.Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex, part.PartInstanceId, action);
                sb.AppendLine(part.PartInstanceId + " " + part.PartName + ": " + (result ?? "ok"));
            }
            var steps = (int)System.Math.Round(settleSeconds / dt);
            for (var i = 0; i < steps; i++)
                session.Step(dt);
            entry = session.World.Vessels[Periapsis.Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex];
            foreach (var part in entry.AssemblyParts)
                if (session.IsRetractableLadderPart(part.PartName))
                    sb.AppendLine(part.PartInstanceId + " state " + session.DeployStateOf(entry, part.PartInstanceId).Phase);
            return sb.Length == 0 ? "no telescopic ladder on the controlled craft" : sb.ToString();
        }

        /// <summary>
        /// Plan 214: put the controlled person beside the nearest usable ladder of any craft, <paramref name="standOffMetres"/> out
        /// from its face and 0.4 m above its lower end, moving with the craft. For when walking there is impractical. "ok" or why not.
        /// </summary>
        public static string EvaNearLadder(double standOffMetres = 0.4)
        {
            var session = CurrentSession();
            return session == null ? "no session" : session.PlaceEvaNearLadder(standOffMetres) ?? "ok";
        }

        /// <summary>Plan 214: grab a ladder in reach (the F key). "ok" or why not.</summary>
        public static string EvaGrab()
        {
            var session = CurrentSession();
            if (session == null)
                return "no session";
            return session.GrabLadder() ?? "ok: " + (session.EvaHold is { } h
                ? "holding " + h.PartInstanceId + " ladder " + h.LadderIndex + " at " + h.AxisPosition.ToString("F3")
                : "not holding");
        }

        /// <summary>
        /// Plan 214: climb for <paramref name="seconds"/> (W is +1, S is -1), stepping synchronously. Reports the axis position and
        /// ladder before and after, the radial height change, and what the person is holding.
        /// </summary>
        public static string EvaClimb(double direction = 1.0, double seconds = 2.0, double dt = 0.02)
        {
            var session = CurrentSession();
            if (session == null || !session.TryPrimaryPhys(out var a, out var body))
                return "no session / no primary";
            if (!session.EvaHeld)
                return "not holding a ladder";
            var before = session.EvaHold.Value;
            var steps = (int)System.Math.Round(seconds / dt);
            for (var i = 0; i < steps; i++)
            {
                session.SetEvaInputOverride(new Sim.Physics.EvaInput(Forward: direction), 1);
                session.Step(dt);
            }
            session.TryPrimaryPhys(out var b, out _);
            var held = session.EvaHold;
            return $"climbed {direction:F1} for {seconds:F2} s: axis {before.AxisPosition:F3} -> {(held.HasValue ? held.Value.AxisPosition.ToString("F3") : "released")}; " +
                   $"ladder {before.LadderIndex} -> {(held.HasValue ? held.Value.LadderIndex.ToString() : "-")}; " +
                   $"radial height {(a.Position.Magnitude - (body.EquatorialRadius ?? 0.0)):F3} -> {(b.Position.Magnitude - (body.EquatorialRadius ?? 0.0)):F3} m; holding {session.EvaHeld}";
        }

        /// <summary>Plan 214: let go (F again), or jump off (<paramref name="jump"/>, the jetpack-up key). "ok" or why not.</summary>
        public static string EvaRelease(bool jump = false)
        {
            var session = CurrentSession();
            return session == null ? "no session" : session.ReleaseLadder(jump) ?? "ok";
        }

        /// <summary>
        /// Plan 214: the hold, the ladders of every craft (part, shape, usable, centre and axis in the craft's drawn body frame,
        /// distance from the person), then <c>DescribeEva</c>.
        /// </summary>
        public static string EvaReport()
        {
            var session = CurrentSession();
            return session == null ? "no session" : session.DescribeLadders() + DescribeEva();
        }

        // ── Plan 070: re-entry heating ───────────────────────────────────────────────────────

        /// <summary>
        /// Plan 070: put the active craft <paramref name="altitudeMetres"/> above the body's mean radius
        /// over where it is now, moving east at <paramref name="speedMetresPerSecond"/> relative to the
        /// surface, descending at <paramref name="flightPathAngleDegrees"/> below the horizon (pass a
        /// negative angle for a descent, e.g. -3). <paramref name="attitude"/>: "retrograde" (nose
        /// against the flow, heat shield first for a pod), "prograde" (nose first), anything else keeps
        /// the current attitude. Temperatures are reset to the ambient there.
        /// </summary>
        /// <summary>
        /// Plan 076: put the controlled vessel in a circular equatorial orbit at <paramref name="altitudeMetres"/>,
        /// with the speed computed from the body's own gravity (a hand-typed speed crashed the craft). Builds
        /// on <see cref="PlaceOnReentry"/>, whose speed is relative to the turning surface, so the surface speed
        /// at that radius is subtracted. Release launch clamps (stage) first.
        /// </summary>
        public static string PlaceInCircularOrbit(double altitudeMetres, string attitude = "prograde")
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var session = host != null ? host.Session : null;
            if (session == null || !session.TryPrimaryPhys(out _, out var body) || body.EquatorialRadius is not double radius)
                return "no session / no primary physics";
            var r = radius + altitudeMetres;
            var inertial = System.Math.Sqrt(body.Mu / r);
            var surface = body.RotationPeriod is double p && p != 0 ? 2 * System.Math.PI * r / p : 0;
            return PlaceOnReentry(altitudeMetres, inertial - surface, 0, attitude)
                   + string.Format(" (circular {0:F1} m/s inertial, period {1:F0} s)", inertial, 2 * System.Math.PI * r / inertial);
        }

        /// <summary>
        /// Plan 076 review: trace the primary vessel's orbit through warp — per chunk UT, mode, altitude, speed,
        /// periapsis/apoapsis altitude (from the rails elements and from the physics state), landed/crashed.
        /// Used to find where a placed orbit goes wrong.
        /// </summary>
        public static string TraceOrbit(double chunkSeconds = 30, int count = 10, double warpRate = 100)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var s = host != null ? host.Session : null;
            if (s == null) return "no session";
            var sb = new System.Text.StringBuilder();
            for (var i = 0; i <= count; i++)
            {
                if (i > 0) StepWarp(chunkSeconds, warpRate);
                var v = s.World.Vessels[0].Vessel;
                var body = default(Sim.Bodies.BodyRecord);
                foreach (var b in s.World.Bodies) if (b.Id == v.DominantBodyId) body = b;
                var R = body.EquatorialRadius ?? 0;
                var el = v.Elements;
                var railsPe = el.SemiMajorAxis * (1 - el.Eccentricity) - R;
                var railsAp = el.SemiMajorAxis * (1 + el.Eccentricity) - R;
                var rel = v.RelativeState(body.Mu);
                sb.AppendFormat("UT={0:F0} mode={1} rails: alt={2:F0} spd={3:F1} pe={4:F0} ap={5:F0} e={6:F4} epoch={7:F0}",
                    s.UniversalTime, s.FlightMode, rel.Position.Magnitude - R, rel.Velocity.Magnitude, railsPe, railsAp,
                    el.Eccentricity, el.Epoch);
                if (s.TryPrimaryPhys(out var ph, out _))
                {
                    // Physics-state orbit, from vis-viva on the body-relative state.
                    var r = ph.Position.Magnitude; var sp = ph.Velocity.Magnitude;
                    var a = 1.0 / (2.0 / r - sp * sp / body.Mu);
                    var h = Sim.Math.Vec3.Cross(ph.Position, ph.Velocity).Magnitude;
                    var e = System.Math.Sqrt(System.Math.Max(0, 1 - h * h / (body.Mu * a)));
                    sb.AppendFormat(" | phys: alt={0:F0} spd={1:F1} pe={2:F0} ap={3:F0} ut={4:F0}",
                        r - R, sp, a * (1 - e) - R, a * (1 + e) - R, ph.UniversalTime);
                }
                sb.AppendFormat(" landed={0} crashed={1}\n", s.IsLanded, s.IsCrashed);
                if (s.IsCrashed) break;
            }
            return sb.ToString();
        }

        public static string PlaceOnReentry(double altitudeMetres, double speedMetresPerSecond, double flightPathAngleDegrees,
            string attitude = "retrograde")
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var session = host != null ? host.Session : null;
            if (session == null || !session.TryPrimaryPhys(out var phys, out var body) || body.EquatorialRadius is not double radius)
                return "no session / no primary physics";

            var theta = body.RotationAngleAt(session.UniversalTime);
            var here = Sim.Frames.BodyFixedFrame.FromInertial(phys.Position, theta);
            var (lat, lon, _) = Sim.Frames.BodyFixedFrame.ToElevationSpherical(here);
            var (up, north, _) = LocalBasis(lat, lon);
            // Horizontal direction of the body's spin (ω × r with ω on +Z): north × up. Not LocalBasis's
            // "east", which is up × north — the opposite way (see LocalBasis). Using that one launched every
            // placed flight against the spin, so a "circular" speed came out ~2 × surface speed short and
            // the orbit fell in (plan 076 review, measured with TraceOrbit: 2043 m/s surface-relative gave
            // 1839 m/s inertial instead of 2246).
            var east = Sim.Math.Vec3.Cross(north, up).Normalized;
            var gamma = flightPathAngleDegrees * System.Math.PI / 180;
            var velocityBodyFixed = (east * System.Math.Cos(gamma) + up * System.Math.Sin(gamma)) * speedMetresPerSecond;
            var positionBodyFixed = up * (radius + altitudeMetres);

            var position = Sim.Frames.BodyFixedFrame.ToInertial(positionBodyFixed, theta);
            var velocity = Sim.Frames.BodyFixedFrame.ToInertial(velocityBodyFixed, theta)
                           + Sim.Frames.BodyFixedFrame.SurfaceVelocity(position, body.RotationPeriod);
            session.SetPrimaryPhysics(new Sim.Physics.PhysicsState(phys.DominantBodyId, position, velocity, session.UniversalTime, phys.Mass));

            var mode = (attitude ?? "").ToLowerInvariant();
            if (mode == "retrograde" || mode == "prograde")
            {
                // Plan 125 review: aim the CONTROL frame (the cockpit's nose and top), not body +Z. For a plane the control
                // frame is turned 90 degrees from body +Z, so pointing body +Z along the flight left the plane tumbling.
                // Control +Z goes along the nose direction and control +Y towards local up (wings level), then the
                // control frame is taken back out: ControlAttitude = attitude * ControlFrame.
                var nose = (mode == "prograde" ? velocityBodyFixed : velocityBodyFixed * -1).Normalized;
                var aim = FromTo(Sim.Math.Vec3.UnitZ, nose);
                var wantedTop = up - nose * Sim.Math.Vec3.Dot(up, nose);
                if (wantedTop.Magnitude > 1e-6)
                {
                    wantedTop = wantedTop.Normalized;
                    var top = aim.Rotate(Sim.Math.Vec3.UnitY);
                    var roll = System.Math.Atan2(Sim.Math.Vec3.Dot(Sim.Math.Vec3.Cross(top, wantedTop), nose),
                        Sim.Math.Vec3.Dot(top, wantedTop));
                    aim = (Sim.Math.Quat.FromAxisAngle(nose, roll) * aim).Normalized;
                }
                var attitudeBodyFixed = (aim * session.ControlFrame.Inverse).Normalized;
                session.SetPrimaryAttitude((Sim.Math.Quat.FromAxisAngle(Sim.Math.Vec3.UnitZ, theta) * attitudeBodyFixed).Normalized);
            }

            foreach (var r in session.ThermalReadouts.ToArray())
                session.SetPartTemperature(r.InstanceId, Sim.Thermal.PartThermalModel.SpaceAmbientKelvin);
            return $"placed at {altitudeMetres / 1000:F1} km, {speedMetresPerSecond:F0} m/s, {flightPathAngleDegrees:F1} deg, attitude {mode}";
        }

        /// <summary>Plan 203: set the chute full-opening blend exponent (1 = linear) for a sweep.</summary>
        public static string SetChuteOpeningExponent(double exponent)
        {
            Sim.Aero.DragCubeBlend.FullOpeningExponent = exponent;
            return "chute opening exponent " + exponent.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>Plan 154: switch the internal drag model rule (surfaces skip their drag cube) for an A/B flight.</summary>
        public static string SetInternalDragModel(bool on)
        {
            Sim.Aero.VesselAeroSampler.InternalDragModelEnabled = on;
            return "internal drag model " + (on ? "on" : "off");
        }

        /// <summary>Plan 070 tuning: set the model's three [H] scales (NaN keeps a value) and return all three.</summary>
        public static string SetThermalScales(double convective = double.NaN, double engineWatts = double.NaN, double conduction = double.NaN)
        {
            if (!double.IsNaN(convective)) Sim.Thermal.PartThermalModel.ConvectiveScale = convective;
            if (!double.IsNaN(engineWatts)) Sim.Thermal.PartThermalModel.EngineHeatScaleWatts = engineWatts;
            if (!double.IsNaN(conduction)) Sim.Thermal.PartThermalModel.ConductionScaleWattsPerKelvin = conduction;
            return $"convective {Sim.Thermal.PartThermalModel.ConvectiveScale}, engine {Sim.Thermal.PartThermalModel.EngineHeatScaleWatts} W, " +
                   $"conduction {Sim.Thermal.PartThermalModel.ConductionScaleWattsPerKelvin} W/K";
        }

        /// <summary>Plan 070: per-part temperature, limit, ratio and exposure, hottest first, with the step cost.</summary>
        public static string DescribeThermal()
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var session = host != null ? host.Session : null;
            if (session == null)
                return "no session";
            var sb = new StringBuilder();
            sb.AppendLine($"hottest ratio {session.HottestThermalRatio:P1}; thermal step {session.LastThermalMilliseconds:F3} ms; " +
                          $"HUD: {HeatIndicator.Shown ?? "(hidden)"}");
            foreach (var r in session.ThermalReadouts)
                sb.AppendLine($"  {r.Title,-32} {r.InstanceId,-28} {r.Kelvin,7:F1} / {r.LimitKelvin,5:F0} K ({r.Ratio:P1}) " +
                              $"exposed {r.ExposedArea:F2} m2 ({r.ExposedFraction:P0})" +
                              (r.HasAblator ? $" ablator {r.AblatorUnits:F1}/{r.AblatorMaxUnits:F0} ({r.AblatorFraction:P0})" : "") +
                              (r.InstanceId.EndsWith(Sim.Thermal.CanopyThermalModel.ReadoutSuffix, System.StringComparison.Ordinal) ? " [canopy]" : ""));
            var chutes = session.ParachuteStates;
            if (chutes != null && chutes.Count > 0)
                sb.AppendLine("chutes: " + string.Join(", ", chutes.Select(c => $"{c.Key}={c.Value.Phase}" +
                    (session.ChutesWaitingForSafeOpen.Contains(c.Key) ? " (armed - waiting for safe)" : ""))));
            if (session.LastOverheat is { } o)
                sb.AppendLine($"last overheat UT {o.Time:F2}: {o.Message}");
            return sb.ToString();
        }

        /// <summary>
        /// Plan 129: the heat budget of every part of the active vessel whose part name or title contains
        /// <paramref name="partNameFragment"/>: mass and capacity, temperature and limit, exposed and total area, the flow
        /// (ambient, density, speed, Mach, recovery temperature, convective coefficient), the convective, radiative and
        /// conductive flows in W, and each conduction link with its partner and conductance. Read-only. Run it in flight,
        /// e.g. after AscentToOrbitReport has been stopped early or from a placed flight (PlaceOnReentry).
        /// </summary>
        public static string HeatBudget(string partNameFragment = "battery")
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var session = host != null ? host.Session : null;
            if (session == null)
                return "no session";
            var budgets = session.ThermalBudget(partNameFragment);
            if (budgets.Count == 0)
                return "no part matching '" + partNameFragment + "'";
            var sb = new StringBuilder();
            foreach (var b in budgets)
            {
                sb.AppendLine($"{b.Title} [{b.PartName}] {b.InstanceId}, parent {b.ParentInstanceId ?? "(none)"}");
                sb.AppendLine($"  mass used {b.MassKg:F1} kg, capacity {b.HeatCapacity:F0} J/K, T {b.Kelvin:F1} K, limit {b.LimitKelvin:F0} K, emissivity {b.Emissivity:F2}");
                sb.AppendLine($"  exposed {b.ExposedArea:F3} m2 of total {b.TotalArea:F3} m2");
                sb.AppendLine($"  flow: ambient {b.AmbientKelvin:F1} K, density {b.Density:F5} kg/m3, speed {b.Speed:F0} m/s, Mach {b.Mach:F2}, " +
                              $"recovery {b.RecoveryKelvin:F0} K, h {b.ConvectiveCoefficient:F2} W/m2K");
                sb.AppendLine($"  convective {b.ConvectiveWatts:F0} W, radiative {b.RadiativeWatts:F0} W (loss), conductive {b.ConductiveWatts:F0} W, internal {b.InternalWatts:F0} W");
                foreach (var l in b.Links)
                    sb.AppendLine($"  link to {l.PartnerName} {l.PartnerInstanceId}: {l.ConductanceWattsPerKelvin:F1} W/K");
            }
            var result = sb.ToString();
            Debug.Log("[Periapsis.Harness] HeatBudget\n" + result);
            return result;
        }

        /// <summary>
        /// Plan 119: deploy every chute on the primary through the session's own part action (the player's
        /// "Deploy parachute"): each stowed chute is armed, and opens once the air is thick enough. Returns one
        /// line per chute with the action's result and the chute's phase before. A hand deploy skips the safe-open wait
        /// (plan 119 §6): it opens at once, and can burn. An armed chute waiting for a safe open is forced open too.
        /// </summary>
        public static string DeployChutesNow()
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var session = host != null ? host.Session : null;
            if (session == null)
                return "no session";
            var states = session.ParachuteStates;
            if (states == null || states.Count == 0)
                return "no chutes on the primary (or no step has run yet)";
            var sb = new StringBuilder();
            foreach (var kv in states.ToArray())
            {
                var before = kv.Value.Phase;
                var result = before == Sim.Craft.ParachutePhase.Stowed || before == Sim.Craft.ParachutePhase.Armed
                    ? session.ExecuteAction(Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex, kv.Key,
                        Sim.Presentation.DemoFreePlaySession.ActionParachuteDeploy) ?? "ok"
                    : "skipped";
                sb.AppendLine($"  {kv.Key}: was {before}, deploy -> {result}");
            }
            return sb.ToString();
        }

        /// <summary>Plan 234: the live flight record (peaks since launch) and whether the end event has fired.</summary>
        public static string DescribeFlightRecord()
        {
            var session = CurrentSession();
            if (session == null)
                return "no session";
            var r = session.FlightRecord;
            if (!r.Started)
                return "no flight record yet";
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            return string.Format(ci,
                "duration {0:F1} s; max speed {1:F1} m/s; max Mach {2:F2}; max altitude {3:F0} m; max q {4:F2} kPa; "
                + "max felt {5:F2} g; ground distance {6:F0} m (furthest {7:F0} m); parts {8} of {9}; end {10} (events {11})",
                r.DurationSeconds, r.MaxSurfaceSpeed, r.MaxMach, r.MaxAltitudeMetres, r.MaxDynamicPressureKPa,
                r.MaxFeltG, r.GroundDistanceMetres, r.MaxGroundDistanceMetres, r.PartsNow, r.PartsAtLaunch,
                r.EndCause, session.FlightEndSerial);
        }

        /// <summary>Plan 234: whether the flight report is open, its title, cause line and rows; and whether the sim is paused.</summary>
        public static string FlightReportState()
        {
            var report = FlightReportUI.Instance;
            if (report == null)
                return "no flight report window";
            if (!FlightReportUI.IsOpen)
                return "closed (paused " + (SettingsUI.IsPaused ? "yes" : "no") + ")";
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("open: " + report.Title + " (paused " + (SettingsUI.IsPaused ? "yes" : "no") + ")");
            sb.AppendLine("cause: " + report.Cause);
            foreach (var row in report.Rows)
                sb.AppendLine("  " + row.Key + ": " + row.Value);
            return sb.ToString();
        }

        /// <summary>Plan 234: press a flight report button: revert-launch, revert-building, space-center or continue. "ok" or why not.</summary>
        public static string ClickFlightReportButton(string name)
        {
            var report = FlightReportUI.Instance;
            if (report == null)
                return "no flight report window";
            return report.ClickButton(name) ? "ok" : "report closed or no button called " + name;
        }

        /// <summary>
        /// Plan 234, test only: raise the flight-end event ("destroyed" or "commandlost") without destroying anything,
        /// so the window opens. "ok" or why not.
        /// </summary>
        public static string ForceFlightEnd(string cause = "destroyed")
        {
            var session = CurrentSession();
            if (session == null)
                return "no session";
            var parsed = string.Equals(cause, "commandlost", System.StringComparison.OrdinalIgnoreCase)
                ? Periapsis.Sim.Presentation.FlightEndCause.CommandLost
                : Periapsis.Sim.Presentation.FlightEndCause.Destroyed;
            return session.ForceFlightEnd(parsed) ? "ok" : "an end was already raised for this flight";
        }

        /// <summary>Plan 070: set one part's temperature (save/load and HUD checks).</summary>
        public static bool SetPartTemperature(string partInstanceId, double kelvin)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            return host != null && host.Session != null && host.Session.SetPartTemperature(partInstanceId, kelvin);
        }

        /// <summary>
        /// Plan 070: step the sim synchronously (thermal needs no Unity collider, so this is the real
        /// path) until <paramref name="maxSeconds"/>, a crash, landing, or the craft is slow and low
        /// (below <paramref name="stopBelowSpeed"/> m/s and 20 km). Reports each part's peak temperature
        /// and ratio, every overheat event with altitude and speed, the peak deceleration and the
        /// thermal step cost.
        /// </summary>
        public static string ReentryRun(double maxSeconds = 600, double dt = 0.02, double stopBelowSpeed = 400, double warp = 1.0,
            double traceEverySeconds = 10, double untilAltitudeMetres = 0, bool autoStage = false)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var session = host != null ? host.Session : null;
            if (session == null || !session.TryPrimaryPhys(out var start, out var body))
                return "no session / no primary physics";

            var peaks = new System.Collections.Generic.Dictionary<string, (string Title, double Kelvin, double Ratio, double Limit)>();
            var events = new StringBuilder();
            // Plan 118: ablator per part: title, units at the first step, max, units left, time it ran dry (-1 = not yet).
            var ablators = new System.Collections.Generic.Dictionary<string, (string Title, double Start, double Max, double Left, double EmptyAt)>();
            var lastOverheat = session.LastOverheat is { } o0 ? o0.Time : double.NaN;
            // Plan 119: canopy lines: title, peak K, limit, last K seen.
            var canopies = new System.Collections.Generic.Dictionary<string, (string Title, double Peak, double Limit, double Last)>();
            double peakG = 0, peakMs = 0, sumMs = 0, peakHottest = 0;
            var steps = 0;
            var reason = "time up";
            var radius = body.EquatorialRadius ?? 0;
            var previousSpeed = double.NaN;
            var sinceStage = 0;
            for (; steps < (int)(maxSeconds / dt); steps++)
            {
                // Ascent helper: stage when nothing has burned for a second (burnout or not yet lit).
                if (autoStage && ++sinceStage > (int)(1.0 / dt) && session.BurningEnginePartIds.Count == 0)
                {
                    RequestStage();
                    sinceStage = 0;
                    events.AppendLine($"  t={steps * dt * warp:F1} s stage");
                }
                session.Step(dt, warp);
                if (!session.TryPrimaryPhys(out var p, out _))
                {
                    reason = "no primary";
                    break;
                }
                var vRel = p.Velocity - Sim.Frames.BodyFixedFrame.SurfaceVelocity(p.Position, body.RotationPeriod);
                var speed = vRel.Magnitude;
                var altitude = p.Position.Magnitude - radius;
                if (!double.IsNaN(previousSpeed))
                    peakG = System.Math.Max(peakG, (previousSpeed - speed) / (dt * warp) / 9.81);
                previousSpeed = speed;
                peakMs = System.Math.Max(peakMs, session.LastThermalMilliseconds);
                sumMs += session.LastThermalMilliseconds;
                peakHottest = System.Math.Max(peakHottest, session.HottestThermalRatio);
                foreach (var r in session.ThermalReadouts)
                {
                    if (!peaks.TryGetValue(r.InstanceId, out var pk) || r.Kelvin > pk.Kelvin)
                        peaks[r.InstanceId] = (r.Title, r.Kelvin, r.Ratio, r.LimitKelvin);
                    if (r.InstanceId.EndsWith(Sim.Thermal.CanopyThermalModel.ReadoutSuffix, System.StringComparison.Ordinal))
                    {
                        if (!canopies.TryGetValue(r.InstanceId, out var cp))
                            events.AppendLine($"  t={steps * dt * warp:F1} s alt {altitude / 1000:F1} km speed {speed:F0} m/s: {r.Title} opened at {r.Kelvin:F0} K");
                        canopies[r.InstanceId] = (r.Title, System.Math.Max(r.Kelvin, canopies.ContainsKey(r.InstanceId) ? cp.Peak : 0), r.LimitKelvin, r.Kelvin);
                    }
                    if (r.HasAblator)
                    {
                        var known = ablators.TryGetValue(r.InstanceId, out var ab);
                        var emptyAt = known ? ab.EmptyAt : -1.0;
                        if (emptyAt < 0 && r.AblatorUnits <= 1e-6 && known)
                        {
                            emptyAt = steps * dt * warp;
                            events.AppendLine($"  t={emptyAt:F1} s alt {altitude / 1000:F1} km speed {speed:F0} m/s: {r.Title} ablator ran dry");
                        }
                        ablators[r.InstanceId] = (r.Title, known ? ab.Start : r.AblatorUnits, r.AblatorMaxUnits, r.AblatorUnits, emptyAt);
                    }
                }
                if (steps % (int)System.Math.Max(1, traceEverySeconds / (dt * warp)) == 0)
                {
                    var nose = session.EffectiveAttitude.Rotate(Sim.Math.Vec3.UnitZ);
                    var aoa = speed > 0 ? AngleDeg(nose, vRel * -1) : 0;
                    var hot = session.ThermalReadouts.Count > 0 ? session.ThermalReadouts[0] : default;
                    events.AppendLine($"  t={steps * dt * warp:F0} s alt {altitude / 1000:F1} km speed {speed:F0} m/s nose-vs-retrograde {aoa:F0} deg; " +
                                      $"hottest {hot.Title} {hot.Kelvin:F0} K exposed {hot.ExposedArea:F2} m2; " +
                                      $"spin {session.AngularVelocity.Magnitude:F3} rad/s, SAS {(session.StabilityAssistEnabled ? "on" : "off")}");
                }
                if (session.LastOverheat is { } o && !(o.Time == lastOverheat))
                {
                    lastOverheat = o.Time;
                    events.AppendLine($"  t={steps * dt * warp:F1} s alt {altitude / 1000:F1} km speed {speed:F0} m/s: {o.Message}");
                }
                if (session.IsCrashed) { reason = "crashed"; break; }
                if (untilAltitudeMetres > 0)
                {
                    // Ascent mode: run until the craft climbs past the altitude.
                    if (altitude >= untilAltitudeMetres) { reason = $"reached {altitude / 1000:F1} km"; break; }
                    continue;
                }
                if (session.IsLanded) { reason = "landed"; break; }
                if (speed < stopBelowSpeed && altitude < 20000) { reason = $"slowed below {stopBelowSpeed:F0} m/s at {altitude / 1000:F1} km"; break; }
            }

            var sb = new StringBuilder();
            sb.AppendLine($"{reason} after {steps * dt * warp:F1} s; peak hottest ratio {peakHottest:P1}; peak deceleration {peakG:F1} g; " +
                          $"thermal step {sumMs / System.Math.Max(steps, 1):F3} ms mean / {peakMs:F3} peak; parts now {PrimaryPartCount(session)}");
            foreach (var kv in peaks.OrderByDescending(k => k.Value.Ratio))
                sb.AppendLine($"  peak {kv.Value.Title,-32} {kv.Key,-28} {kv.Value.Kelvin,7:F1} / {kv.Value.Limit,5:F0} K ({kv.Value.Ratio:P1})");
            foreach (var kv in canopies)
                sb.AppendLine($"  canopy {kv.Value.Title,-32} {kv.Key,-28} peak {kv.Value.Peak,7:F1} / {kv.Value.Limit,5:F0} K, last {kv.Value.Last:F1} K");
            foreach (var kv in ablators)
                sb.AppendLine($"  ablator {kv.Value.Title,-32} {kv.Key,-28} {kv.Value.Left,7:F1} left of {kv.Value.Start:F1} " +
                              $"(max {kv.Value.Max:F0}); used {(kv.Value.Start > 0 ? 1 - kv.Value.Left / kv.Value.Start : 0):P1}" +
                              (kv.Value.EmptyAt >= 0 ? $"; ran dry at t={kv.Value.EmptyAt:F1} s" : ""));
            sb.Append(events.Length > 0 ? events.ToString() : "  no overheat\n");
            return sb.ToString();
        }

        // ── Plan 069: driving on site surfaces (live loop) ──────────────────────────────────────

        private static RunwayDriveRecorder _runwayDrive;

        /// <summary>
        /// Plan 262: does the Unity head's built space-centre site sit where the shared <c>SpaceCentreSiteFrame</c> says it does?
        /// Needs a flight session on the pad in a surface view, with the site built. The frame is made from the sim's pad position
        /// (<c>PadBodyFixedPosition</c>) and the facility tier's own <c>LaunchPad_spawn</c> offset, from geodetic east/north/up only.
        /// <para>Origin: for each built facility, its world position relative to the anchor (which the site is pinned to by the pad
        /// marker), turned into a body-fixed delta by the display swap, against the frame's prediction for that facility's
        /// site-local position. Axes: the site's own +X, +Y, +Z in the same body-fixed terms against east, up, north, in degrees.
        /// Read-only: it changes nothing in the scene or the session.</para>
        /// </summary>
        public static string SiteFrameAgreement()
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null || host.KscTransform == null || !host.KscAnchorPlaced)
                return "no flight session or anchor";
            var session = host.Session;
            if (session.EffectiveViewMode != Periapsis.Sim.Presentation.FlightViewMode.Surface
                && session.EffectiveViewMode != Periapsis.Sim.Presentation.FlightViewMode.Rover)
                return $"needs a surface view (anchor carries the body spin otherwise); view={session.EffectiveViewMode}";
            var controller = host.GetComponent<SpaceCenterController>();
            var site = host.KscTransform.Find("KSC_Site");
            if (controller == null || site == null || !FacilityDataLoader.IsLoaded)
                return "site not built (no controller, KSC_Site or facility catalogue)";
            var tier = controller.FacilityTier;
            if (!FacilityDataLoader.TryGetSpawnMarkerSiteOffsetMetres("LaunchPad", tier, "LaunchPad_spawn", null, out var marker))
                return "no LaunchPad_spawn marker at tier " + tier;

            var pad = session.PadBodyFixedPosition;
            var frame = Periapsis.Data.Scene.SpaceCentreSiteFrame.Create(
                new Periapsis.Data.Geometry.Vec3d(pad.X, pad.Y, pad.Z), (marker.x, marker.y, marker.z));
            var padGeo = new Periapsis.Data.Geometry.Vec3d(pad.X, pad.Y, pad.Z);

            var factor = WorldScale.Factor;
            var anchor = host.KscTransform;
            var sb = new StringBuilder();
            sb.AppendLine($"tier {tier}, marker site-local ({marker.x:F3}, {marker.y:F3}, {marker.z:F3}), WorldScale.Factor {factor:F6}, view {session.EffectiveViewMode}");

            // Origin: built facility positions against the frame.
            var maxOrigin = 0.0;
            foreach (var node in FacilityDataLoader.Catalogue.Nodes)
            {
                if (node.Tiers == null) continue;
                var go = site.Find(node.Name);
                if (go == null) continue;
                var local = (X: (double)node.LocalPosition.X, Y: (double)node.LocalPosition.Y, Z: (double)node.LocalPosition.Z);
                var predicted = frame.LocalToBodyFixed(local) - padGeo;
                var delta = UnityToSim((go.position - anchor.position) / Mathf.Max(factor, 1e-12f));
                var dx = delta.X - predicted.X;
                var dy = delta.Y - predicted.Y;
                var dz = delta.Z - predicted.Z;
                var diff = System.Math.Sqrt(dx * dx + dy * dy + dz * dz);
                if (diff > maxOrigin) maxOrigin = diff;
                sb.AppendLine($"  {node.Name,-24} site-local ({local.X:F2}, {local.Y:F2}, {local.Z:F2})  Unity delta ({delta.X:F3}, {delta.Y:F3}, {delta.Z:F3})  frame delta ({predicted.X:F3}, {predicted.Y:F3}, {predicted.Z:F3})  diff {diff:F4} m");
            }

            // Axes: the site's own x, y, z (what the facility meshes are authored in) against east, up, north.
            var maxAxis = 0.0;
            var axes = new[]
            {
                ("+X vs east", site.TransformDirection(Vector3.right), frame.East),
                ("+Y vs up", site.TransformDirection(Vector3.up), frame.Up),
                ("+Z vs north", site.TransformDirection(Vector3.forward), frame.North),
            };
            foreach (var (name, world, expected) in axes)
            {
                var sim = UnityToSim(world.normalized);
                var dot = sim.X * expected.X + sim.Y * expected.Y + sim.Z * expected.Z;
                var angle = System.Math.Acos(System.Math.Max(-1.0, System.Math.Min(1.0, dot))) * 180.0 / System.Math.PI;
                if (angle > maxAxis) maxAxis = angle;
                sb.AppendLine($"  axis {name,-12} Unity ({sim.X:F5}, {sim.Y:F5}, {sim.Z:F5})  frame ({expected.X:F5}, {expected.Y:F5}, {expected.Z:F5})  angle {angle:F4} deg");
            }

            sb.AppendLine($"MAX origin difference {maxOrigin:F4} m (limit 0.05), MAX axis difference {maxAxis:F4} deg (limit 0.1): "
                          + (maxOrigin <= 0.05 && maxAxis <= 0.1 ? "AGREE" : "DISAGREE"));
            return sb.ToString();
        }

        /// <summary>
        /// Plan 069 wall test: put the vessel on the ground <paramref name="clearMetres"/> outside the
        /// horizontal extent of <paramref name="facilityName"/>'s non-ground colliders, on the side the
        /// vessel is already on, facing the facility's centre. Follow with <see cref="DriveRunway"/>;
        /// the wall must still register as a sweep hit and an impact (walls are not ground). Returns
        /// the distance to the facility's centre, or why it could not place.
        /// </summary>
        public static string PlaceFacingFacility(string facilityName, float clearMetres = 30f)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null || host.KscTransform == null)
                return "no session or no site";
            var site = host.KscTransform.Find("KSC_Site");
            var facility = site != null
                ? site.Cast<Transform>().FirstOrDefault(t => string.Equals(t.name, facilityName, System.StringComparison.OrdinalIgnoreCase))
                : null;
            if (facility == null)
                return $"no facility '{facilityName}'";
            var mask = FacilityCollisionBuilder.CollisionLayerMask;
            var walls = facility.GetComponentsInChildren<Collider>(false)
                                .Where(c => ((1 << c.gameObject.layer) & mask) != 0 && !FacilityCollisionBuilder.IsGroundSurface(c))
                                .ToArray();
            if (walls.Length == 0)
                return $"'{facilityName}' has no wall colliders";
            var bounds = walls[0].bounds;
            foreach (var c in walls)
                bounds.Encapsulate(c.bounds);

            var up = host.KscTransform.up;
            var centre = bounds.center;
            var reach = Vector3.ProjectOnPlane(bounds.extents, up).magnitude;
            var vesselWorld = Vector3.zero; // the vessel root is pinned at the floating origin
            var outward = Vector3.ProjectOnPlane(vesselWorld - centre, up).normalized;
            var target = centre + outward * (reach + clearMetres);
            target -= up * Vector3.Dot(target - vesselWorld, up);

            var session = host.Session;
            if (!session.TryPrimaryPhys(out var phys, out var body))
                return "no primary physics";
            var theta = body.RotationAngleAt(session.UniversalTime);
            var here = Sim.Frames.BodyFixedFrame.FromInertial(phys.Position, theta);
            var targetBodyFixed = here + UnityToSim(target - vesselWorld);
            var (lat, lon, _) = Sim.Frames.BodyFixedFrame.ToElevationSpherical(targetBodyFixed);
            var (_, north, east) = LocalBasis(lat, lon);
            var towards = UnityToSim(-outward);
            var heading = System.Math.Atan2(Sim.Math.Vec3.Dot(towards, east), Sim.Math.Vec3.Dot(towards, north)) * 180 / System.Math.PI;
            if (!PlaceOnSurface(lat * 180 / System.Math.PI, lon * 180 / System.Math.PI, heading, 0.05))
                return "PlaceOnSurface failed";
            return $"placed {reach + clearMetres:F0} m from the centre of '{facilityName}' (wall reach {reach:F0} m), heading {heading:F1}";
        }


        /// <summary>
        /// Plan 069: hold <paramref name="throttle"/> on the <b>live</b> game loop (through the pitch
        /// pulse, which a drivable vessel reads as throttle) for up to <paramref name="seconds"/> game
        /// seconds or <paramref name="maxDistanceMetres"/> of travel, recording every frame. The
        /// facility probe and the per-element site raycasts only run on live frames, so a synchronous
        /// <see cref="Drive"/> never exercises them. Returns at once; read the result with
        /// <see cref="DriveRunwayReport"/>.
        /// </summary>
        public static string DriveRunway(float seconds = 120f, double throttle = 1.0, double maxDistanceMetres = 2400)
        {
            if (!TryGround(out var session, out _))
                return "no session / no primary physics";
            if (_runwayDrive != null)
                Object.Destroy(_runwayDrive.gameObject);
            _runwayDrive = new GameObject("HarnessRunwayDrive").AddComponent<RunwayDriveRecorder>();
            _runwayDrive.Begin(seconds, maxDistanceMetres);
            SchedulePitchPulse(0f, seconds, throttle);
            return $"driving: throttle {throttle:F2} for up to {seconds:F0} s / {maxDistanceMetres:F0} m; parts {PrimaryPartCount(session)}";
        }

        /// <summary>
        /// Plan 069: the record of the last <see cref="DriveRunway"/>: whether it is still running,
        /// distance, peak speed, peak tilt, every change of surface under each element (the section
        /// joints) with the body pitch there, every part loss and impact, and the per-frame cost of
        /// the contact solve and the site raycasts.
        /// </summary>
        public static string DescribeSiteSurfaces()
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            return host != null && host.Session != null ? host.Session.DescribeSiteSurfaces() : "no session";
        }

        /// <summary>
        /// Plan 224: texels per metre of the ground's asphalt, per renderer. Two groups: renderers on
        /// <c>Periapsis/GroundSplat</c> (tarmac texture) and renderers whose main texture is named like asphalt or
        /// concrete. Per submesh: sqrt(UV0 area / world area in metres) x tiling x texture width. A splat line also
        /// gives the planar figure (<c>_Tiling</c> x width), which is what the shader samples at once plan 224 is in.
        /// World units are not metres, so world area is divided by <see cref="WorldScale.Factor"/> squared.
        /// </summary>
        public static string GroundTexelDensityReport()
        {
            var sb = new StringBuilder();
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var f2 = Mathf.Max(WorldScale.Factor, 1e-12f);
            f2 *= f2;
            var splat = new List<float>();
            var splatPlanar = new List<float>();
            var paving = new List<float>();
            var skipped = 0;

            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                var mf = r.GetComponent<MeshFilter>();
                var mesh = mf != null ? mf.sharedMesh : null;
                if (mesh == null) continue;
                var mats = r.sharedMaterials;
                var uvs = new List<Vector2>();
                var verts = new List<Vector3>();
                var readable = mesh.isReadable;
                if (readable)
                {
                    mesh.GetUVs(0, uvs);
                    mesh.GetVertices(verts);
                }

                for (var s = 0; s < mesh.subMeshCount && s < mats.Length; s++)
                {
                    var mat = mats[s];
                    if (mat == null) continue;
                    var isSplat = mat.shader != null && mat.shader.name == "Periapsis/GroundSplat";
                    Texture tex;
                    float tiling;
                    if (isSplat)
                    {
                        tex = mat.HasProperty("_TarmacTexture") ? mat.GetTexture("_TarmacTexture") : null;
                        tiling = mat.HasProperty("_Tiling") ? mat.GetFloat("_Tiling") : 1f;
                    }
                    else
                    {
                        tex = mat.HasProperty("_MainTex") ? mat.mainTexture : null;
                        tiling = mat.HasProperty("_MainTex") ? mat.mainTextureScale.x : 1f;
                        var n = tex != null ? tex.name.ToLowerInvariant() : "";
                        if (!(n.Contains("asphalt") || n.Contains("concrete"))) continue;
                    }
                    if (tex == null) continue;
                    if (!readable || uvs.Count != verts.Count)
                    {
                        skipped++;
                        continue;
                    }

                    var tris = mesh.GetTriangles(s);
                    double uvArea = 0, worldArea = 0;
                    for (var t = 0; t + 2 < tris.Length; t += 3)
                    {
                        int a = tris[t], b = tris[t + 1], c = tris[t + 2];
                        var uv = (uvs[b] - uvs[a]);
                        var uw = (uvs[c] - uvs[a]);
                        uvArea += 0.5 * System.Math.Abs(uv.x * uw.y - uv.y * uw.x);
                        var pa = r.transform.TransformPoint(verts[a]);
                        var pb = r.transform.TransformPoint(verts[b]);
                        var pc = r.transform.TransformPoint(verts[c]);
                        worldArea += 0.5 * Vector3.Cross(pb - pa, pc - pa).magnitude;
                    }
                    worldArea /= f2;
                    if (worldArea < 1e-9) continue;

                    var uv0 = (float)(System.Math.Sqrt(uvArea / worldArea) * tiling * tex.width);
                    sb.Append(r.name).Append(" [").Append(s).Append("] ")
                      .Append(isSplat ? "splat" : "paving").Append(' ').Append(tex.name)
                      .Append(": UV0 ").Append(uv0.ToString("F1", inv)).Append(" texels/m");
                    if (isSplat)
                    {
                        var planar = tiling * tex.width;
                        sb.Append(", planar ").Append(planar.ToString("F1", inv)).Append(" texels/m");
                        splat.Add(uv0);
                        splatPlanar.Add(planar);
                    }
                    else paving.Add(uv0);
                    sb.AppendLine();
                }
            }

            AppendDensitySummary(sb, "splat UV0", splat);
            AppendDensitySummary(sb, "splat planar", splatPlanar);
            AppendDensitySummary(sb, "paving", paving);
            sb.AppendLine($"skipped (unreadable mesh or missing UV0): {skipped}");
            return sb.ToString();
        }

        private static void AppendDensitySummary(StringBuilder sb, string label, List<float> values)
        {
            if (values.Count == 0)
            {
                sb.AppendLine($"{label}: none");
                return;
            }
            values.Sort();
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            sb.AppendLine($"{label}: n={values.Count} min {values[0].ToString("F1", inv)} median "
                + $"{values[values.Count / 2].ToString("F1", inv)} max {values[values.Count - 1].ToString("F1", inv)} texels/m");
        }

        /// <summary>
        /// Plan 183: the last space-centre site build (warm = built from a prewarmed template, cold =
        /// extracted on demand), its wall-clock ms and frame count, and how many templates the store
        /// holds now.
        /// </summary>
        public static string DescribeSiteBuild()
        {
            var templates = FacilityDataLoader.StructureTemplateCount;
            var b = SpaceCenterController.LastSiteBuild;
            if (b == null) return $"no site build finished this session; templates stored {templates}";
            var r = b.Value;
            return $"site build: warm {r.WarmNodes}, cold {r.ColdNodes}, {r.Milliseconds:F0} ms, {r.Frames} frames, "
                   + $"{r.ObjectsBuilt} objects; templates stored {templates}";
        }

        /// <summary>
        /// Plan 223: the direct children of KSC_Site whose name contains <paramref name="nameFilter"/>
        /// (default "grounds", the paved connector fillers): name, local position and rotation in site-local
        /// units, renderer count, and each distinct material with its shader. Distinct positions for the
        /// eight connectors confirm each filler sits at its own roster node.
        /// </summary>
        public static string DescribeSiteNodes(string nameFilter = "grounds")
        {
            var site = GameObject.Find("KSC_Site");
            if (site == null) return "No KSC_Site in the scene.";
            var sb = new StringBuilder();
            var count = 0;
            foreach (Transform child in site.transform)
            {
                if (!string.IsNullOrEmpty(nameFilter)
                    && child.name.IndexOf(nameFilter, System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                var renderers = child.GetComponentsInChildren<Renderer>(true);
                var mats = new System.Collections.Generic.List<string>();
                foreach (var r in renderers)
                    foreach (var m in r.sharedMaterials)
                    {
                        if (m == null) continue;
                        var label = m.name + " / " + (m.shader != null ? m.shader.name : "no shader");
                        if (!mats.Contains(label)) mats.Add(label);
                    }
                var p = child.localPosition;
                var e = child.localEulerAngles;
                sb.AppendLine($"{child.name}: pos=({p.x:F2}, {p.y:F2}, {p.z:F2}) rot=({e.x:F1}, {e.y:F1}, {e.z:F1}) "
                              + $"active={child.gameObject.activeSelf} renderers={renderers.Length} materials=[{string.Join("; ", mats)}]");
                count++;
            }
            sb.Append($"{count} KSC_Site children match '{nameFilter}'");
            return sb.ToString();
        }

        public static string DriveRunwayReport() =>
            _runwayDrive != null ? _runwayDrive.Report() : "no runway drive this session";

        // ── Plan 263: the engine-free facility probe next to PhysX ─────────────────────────────

        private static FacilityShadowRecorder _shadow;

        /// <summary>
        /// Plan 263: builds the engine-free facility collision world in this session (a few seconds) and runs the sim contact probe beside
        /// the PhysX probe on each of the next <paramref name="frames"/> live frames, without reporting. Returns at once; read the
        /// per-field differences with <see cref="FacilityShadowRunReport"/>. Needs a launched craft and a built site.
        /// </summary>
        public static string FacilityShadowRun(int frames = 300)
        {
            if (_shadow != null)
                Object.Destroy(_shadow.gameObject);
            _shadow = new GameObject("HarnessFacilityShadow").AddComponent<FacilityShadowRecorder>();
            return _shadow.Begin(frames);
        }

        /// <summary>Plan 263: takes the runway reading once, <paramref name="seconds"/> game seconds from now (read it in <see cref="FacilityShadowRunReport"/>).</summary>
        public static string FacilityShadowCaptureRunway(float seconds)
        {
            if (_shadow == null)
                return "no shadow run";
            _shadow.CaptureRunwayIn(seconds);
            return $"runway reading in {seconds:F1} s";
        }

        /// <summary>Plan 263: the craft's place on the runway (along, lateral offset from the centreline, headings), the numbers the Godot contacts scenario reports. Needs <see cref="FacilityShadowRun"/> first (it builds the site frame).</summary>
        public static string FacilityShadowRunwayReading()
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            return _shadow != null && host != null && host.Session != null ? _shadow.RunwayReading(host.Session) : "no shadow run or no session";
        }

        /// <summary>Plan 263: the per-field comparison of the sim probe against the PhysX probe so far (see <see cref="FacilityShadowRun"/>).</summary>
        public static string FacilityShadowRunReport() =>
            _shadow != null ? _shadow.Report() : "no shadow run this session";

        /// <summary>
        /// Plan 263: the contact and wheel-load readout both heads compare, from <c>SessionDiagnostics.DescribeContacts</c> (the same text the
        /// Godot harness writes), so the numbers can be set side by side.
        /// </summary>
        public static string DescribeContactParity()
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            return host != null && host.Session != null
                ? Periapsis.Sim.Presentation.SessionDiagnostics.DescribeContacts(host.Session)
                : "no session";
        }

        /// <summary>Per-frame recorder for <see cref="DriveRunway"/>; samples after the host's step.</summary>
        private sealed class RunwayDriveRecorder : MonoBehaviour
        {
            private float _endTime;
            private double _maxDistance;
            private bool _running;
            private GroundReading _start;
            private double _distance, _peakSpeed, _peakTilt, _peakPitch, _peakSolveMs, _peakRayMs, _sumSolveMs, _sumRayMs;
            private int _frames, _partsStart, _partsNow, _grazes;
            private double _peakImpactSpeed;
            private string _lastSweep;
            private int _siteFrames, _siteAboveFrames;
            private double _gapMin = double.MaxValue, _gapMax = double.MinValue;
            private string[] _sources;
            private double _lastImpactTime = double.NaN;
            private readonly StringBuilder _events = new StringBuilder();
            private string _stopReason = "";

            public void Begin(float seconds, double maxDistance)
            {
                _endTime = Time.time + seconds;
                _maxDistance = maxDistance;
                TryGround(out var session, out _start);
                _partsStart = _partsNow = PrimaryPartCount(session);
                if (session.LastImpact is { } i)
                    _lastImpactTime = i.Time;
                _running = true;
            }

            private void LateUpdate()
            {
                if (!_running)
                    return;
                if (!TryGround(out var session, out var g))
                {
                    Stop("no session");
                    return;
                }
                _frames++;
                _distance = (g.ComBodyFixed - _start.ComBodyFixed).Magnitude;
                _peakSpeed = System.Math.Max(_peakSpeed, g.GroundSpeed);
                _peakTilt = System.Math.Max(_peakTilt, g.TiltDeg);
                _peakPitch = System.Math.Max(_peakPitch, System.Math.Abs(g.PitchDeg));
                var solve = session.LastContactSolveMilliseconds;
                var probe = Object.FindFirstObjectByType<VesselCollisionProbe>();
                var ray = probe != null ? probe.LastContactRaycastMilliseconds : 0;
                _peakSolveMs = System.Math.Max(_peakSolveMs, solve);
                _peakRayMs = System.Math.Max(_peakRayMs, ray);
                _sumSolveMs += solve;
                _sumRayMs += ray;
                if (session.SiteSurfaceAboveTerrainMetres() is double gap)
                {
                    _siteFrames++;
                    _gapMin = System.Math.Min(_gapMin, gap);
                    _gapMax = System.Math.Max(_gapMax, gap);
                    if (gap > 0)
                        _siteAboveFrames++;
                }
                var sweep = probe != null ? probe.LastSweepHit : null;
                if (sweep != null && sweep != _lastSweep)
                    _events.AppendLine($"  {_distance,7:F1} m  SWEEP HIT {sweep}, speed {g.GroundSpeed:F1} m/s");
                _lastSweep = sweep;

                var contacts = session.ContactReadouts;
                if (_sources == null || _sources.Length != contacts.Count)
                    _sources = new string[contacts.Count];
                for (var i = 0; i < contacts.Count; i++)
                {
                    var src = contacts[i].SurfaceSource;
                    if (_sources[i] != null && _sources[i] != src)
                        _events.AppendLine($"  {_distance,7:F1} m  {contacts[i].PartId}: {_sources[i]} -> {src}  " +
                                           $"pitch {g.PitchDeg:F1} roll {g.RollDeg:F1} deg, speed {g.GroundSpeed:F1} m/s");
                    _sources[i] = src;
                }

                var parts = PrimaryPartCount(session);
                if (parts != _partsNow)
                {
                    _events.AppendLine($"  {_distance,7:F1} m  PARTS {_partsNow} -> {parts}");
                    _partsNow = parts;
                }
                if (session.LastImpact is { } impact && !(impact.Time == _lastImpactTime))
                {
                    // A rigid part grazing the ground at walking pace is recorded as an impact every
                    // step; list only those that break something or arrive fast, and count the rest.
                    if (impact.Destroyed.Count > 0 || impact.Speed > 1.0)
                        _events.AppendLine($"  {_distance,7:F1} m  IMPACT {impact.Speed:F2} m/s: {impact.FormattedMessage}");
                    else
                        _grazes++;
                    _peakImpactSpeed = System.Math.Max(_peakImpactSpeed, impact.Speed);
                    _lastImpactTime = impact.Time;
                }

                if (session.IsCrashed)
                    Stop("crashed");
                else if (g.TiltDeg > 60)
                    Stop($"tipped over ({g.TiltDeg:F0} deg)");
                else if (_distance >= _maxDistance)
                    Stop("distance reached");
                else if (Time.time >= _endTime)
                    Stop("time up");
            }

            private void Stop(string reason)
            {
                _running = false;
                _stopReason = reason;
                SchedulePitchPulse(0f, 0f, 0);
            }

            public string Report()
            {
                var sb = new StringBuilder();
                sb.AppendLine($"{(_running ? "RUNNING" : "stopped: " + _stopReason)}; frames {_frames}, distance {_distance:F1} m, " +
                              $"peak speed {_peakSpeed:F1} m/s, peak tilt {_peakTilt:F1} deg (|pitch| {_peakPitch:F1}), " +
                              $"parts {_partsStart} -> {_partsNow}; impacts: {_grazes} harmless grazes, peak {_peakImpactSpeed:F2} m/s");
                if (_frames > 0)
                    sb.AppendLine($"contact solve {_sumSolveMs / _frames:F3} ms mean / {_peakSolveMs:F3} peak; " +
                                  $"site raycasts {_sumRayMs / _frames:F3} ms mean / {_peakRayMs:F3} peak");
                if (_siteFrames > 0)
                    sb.AppendLine($"site surface under a wheel on {_siteFrames}/{_frames} frames; its height above the terrain " +
                                  $"{_gapMin:F2}..{_gapMax:F2} m, above on {_siteAboveFrames} frames");
                if (_sources != null)
                    sb.AppendLine("now on: " + string.Join(", ", _sources));
                sb.Append(_events);
                return sb.ToString();
            }
        }

        /// <summary>
        /// Hold throttle/steer/brake for <paramref name="seconds"/>, stepping the session
        /// synchronously (plan 068). Reports distance, peak and final ground speed, max tilt, max
        /// |roll| and |pitch| relative to the local ground normal, heading change, and parts lost.
        /// Controls are restored afterwards.
        /// </summary>
        public static string Drive(double throttle, double steer, bool brake, double seconds, double dt = 0.02)
        {
            if (!TryGround(out var session, out var start))
                return "no session / no primary physics";

            var before = session.CurrentControls;
            var partsBefore = PrimaryPartCount(session);
            var steps = System.Math.Max(1, (int)System.Math.Round(seconds / dt));
            double peak = 0, maxTilt = 0, maxRoll = 0, maxPitch = 0, turned = 0;
            var lastHeading = start.HeadingDeg;
            var current = start;

            for (var i = 0; i < steps; i++)
            {
                var c = session.CurrentControls;
                session.SetControls(new Sim.Physics.FlightControls(
                    c.Throttle, c.Attitude, throttle, steer, c.RollRate,
                    StageRequested: c.StageRequested,
                    TranslateRight: c.TranslateRight, TranslateUp: c.TranslateUp,
                    TranslateForward: c.TranslateForward, Brake: brake ? 1.0 : 0.0));
                session.Step(dt);
                if (!TryGround(out _, out current))
                    break;
                peak = System.Math.Max(peak, current.GroundSpeed);
                maxTilt = System.Math.Max(maxTilt, current.TiltDeg);
                maxRoll = System.Math.Max(maxRoll, System.Math.Abs(current.RollDeg));
                maxPitch = System.Math.Max(maxPitch, System.Math.Abs(current.PitchDeg));
                turned -= WrapDeg(current.HeadingDeg - lastHeading); // clockwise positive: the heading here is the mirrored sense
                lastHeading = current.HeadingDeg;
            }

            var after = session.CurrentControls;
            session.SetControls(new Sim.Physics.FlightControls(
                after.Throttle, after.Attitude, before.PitchRate, before.YawRate, after.RollRate,
                StageRequested: after.StageRequested,
                TranslateRight: after.TranslateRight, TranslateUp: after.TranslateUp,
                TranslateForward: after.TranslateForward, Brake: before.Brake));

            var distance = (current.ComBodyFixed - start.ComBodyFixed).Magnitude;
            var result = $"drive thr={throttle:F2} steer={steer:F2} brake={Yes(brake)} {seconds:F1}s: distance {distance:F3} m, " +
                         $"peak {peak:F2} m/s, final {current.GroundSpeed:F2} m/s, max tilt {maxTilt:F2} deg " +
                         $"(|roll| {maxRoll:F2}, |pitch| {maxPitch:F2}), clockwise heading change {turned:F1} deg, " +
                         $"landed={Yes(session.IsLanded)} crashed={Yes(session.IsCrashed)} parts {partsBefore}->{PrimaryPartCount(session)}, " +
                         $"loaded {session.LastContactSummary.LoadedContactCount}/{session.ContactReadouts.Count}";
            Debug.Log("[Periapsis.Harness] " + result);
            return result;
        }

        // ── Plans 227/228: per-wheel steering ───────────────────────────────────────────────

        /// <summary>
        /// Plan 228: every steerable wheel of vessel <paramref name="vesselIndex"/>: part, steeringEnabled, steeringInvert,
        /// autoSteeringAdjust, the sign the contact solver applies to the steering command, and the foot position along the
        /// nose axis relative to the CoM (negative is behind it; auto-adjust flips the sign for wheels behind the wheelbase midpoint).
        /// </summary>
        public static string DescribeWheelSteering(int vesselIndex = 0)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var session = host != null ? host.Session : null;
            if (session == null)
                return "no session";
            var ids = session.SteerableWheelIds(vesselIndex);
            var parts = vesselIndex >= 0 && vesselIndex < session.World.Vessels.Count ? session.World.Vessels[vesselIndex].AssemblyParts : null;
            var sb = new StringBuilder();
            sb.AppendLine($"{ids.Count} steerable wheels on vessel {vesselIndex}, wheelbase midpoint {session.WheelSteerReference(vesselIndex):F2} m");
            foreach (var id in ids)
            {
                var name = parts?.FirstOrDefault(p => p.PartInstanceId == id).PartName;
                sb.AppendLine($"  {id,-12} {name,-24} enabled {session.WheelSteeringEnabled(vesselIndex, id)} invert {session.WheelSteeringInverted(vesselIndex, id)} " +
                              $"auto {session.WheelAutoSteeringAdjust(vesselIndex, id)} sign {session.ResolvedWheelSteerSign(vesselIndex, id):+0;-0;0} " +
                              $"foot along nose {session.WheelFootAlongNose(vesselIndex, id):F2} m");
            }
            return sb.ToString();
        }

        /// <summary>
        /// Plan 228: set <c>steeringEnabled</c> and <c>steeringInvert</c> of every steerable wheel on the controlled vessel
        /// whose part instance id equals, or whose part name contains, <paramref name="partNameOrId"/>.
        /// </summary>
        public static string SetWheelSteering(string partNameOrId, bool enabled, bool inverted)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var session = host != null ? host.Session : null;
            if (session == null)
                return "no session";
            const int vessel = Periapsis.Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex;
            var parts = session.World.Vessels[vessel].AssemblyParts;
            var count = 0;
            foreach (var id in session.SteerableWheelIds(vessel))
            {
                var name = parts?.FirstOrDefault(p => p.PartInstanceId == id).PartName ?? "";
                if (id != partNameOrId && name.IndexOf(partNameOrId, System.StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                var err = session.SetWheelSteering(vessel, id, enabled, inverted);
                if (err != null)
                    return $"{id}: {err}";
                count++;
            }
            return $"{count} wheel(s) set to enabled={enabled}, inverted={inverted}";
        }

        /// <summary>
        /// Plan 227: hold the engine <paramref name="throttle"/> and the yaw/steer command <paramref name="steer"/> with the
        /// brakes released for <paramref name="seconds"/>, stepping the session synchronously, and report once a second:
        /// ground speed, heading, heading change so far and the crab angle (the ground-velocity direction against the nose
        /// heading, both in the ground plane; ~0 for a wheel set that rolls where it points). The end line gives the total
        /// heading change, the mean |crab| while faster than 1 m/s and the turn radius (mean speed over mean yaw rate).
        /// Each line also says what could be holding the craft: launch clamp, hull points on the ground, wheels loaded.
        /// Controls are restored afterwards. (<see cref="Drive"/> puts its throttle on the pitch axis, which a plane with
        /// no wheel motor does not read as thrust.)
        /// </summary>
        public static string TaxiTurnReport(double throttle, double steer, double seconds, double dt = 0.02)
        {
            if (!TryGround(out var session, out var start))
                return "no session / no primary physics";

            var before = session.CurrentControls;
            var steps = System.Math.Max(1, (int)System.Math.Round(seconds / dt));
            var perReport = System.Math.Max(1, (int)System.Math.Round(1.0 / dt));
            var sb = new StringBuilder();
            sb.AppendLine($"taxi turn: engine throttle {throttle:F2}, steer {steer:F2}, brakes off, {seconds:F1} s");
            double turned = 0, crabSum = 0, crabAbsSum = 0, speedSum = 0;
            var moving = 0;
            var lastHeading = start.HeadingDeg;
            var current = start;
            for (var i = 1; i <= steps; i++)
            {
                var c = session.CurrentControls;
                session.SetControls(new Sim.Physics.FlightControls(
                    throttle, c.Attitude, 0.0, steer, c.RollRate,
                    StageRequested: false,
                    TranslateRight: c.TranslateRight, TranslateUp: c.TranslateUp,
                    TranslateForward: c.TranslateForward, Brake: 0.0));
                session.Step(dt);
                if (!TryGround(out _, out current))
                    break;
                turned -= WrapDeg(current.HeadingDeg - lastHeading); // clockwise positive: the heading here is the mirrored sense
                lastHeading = current.HeadingDeg;

                var crab = double.NaN;
                if (session.TryPrimaryPhys(out var phys, out var body))
                {
                    var theta = body.RotationAngleAt(session.UniversalTime);
                    var v = Sim.Frames.BodyFixedFrame.FromInertial(
                        phys.Velocity - Sim.Frames.BodyFixedFrame.SurfaceVelocity(phys.Position, body.RotationPeriod), theta);
                    var vt = v - current.RadialUp * Sim.Math.Vec3.Dot(v, current.RadialUp);
                    if (vt.Magnitude > 1.0)
                    {
                        crab = System.Math.Atan2(
                            Sim.Math.Vec3.Dot(Sim.Math.Vec3.Cross(current.ForwardBodyFixed, vt), current.RadialUp),
                            Sim.Math.Vec3.Dot(current.ForwardBodyFixed, vt)) * 180 / System.Math.PI;
                        moving++;
                        crabSum += crab;
                        crabAbsSum += System.Math.Abs(crab);
                        speedSum += current.GroundSpeed;
                    }
                }

                if (i % perReport == 0 || i == steps)
                    sb.AppendLine($"  t={i * dt,5:F1}s speed {current.GroundSpeed,6:F2} m/s heading {current.HeadingDeg,7:F1} " +
                                  $"change {turned,7:F2} deg crab {(double.IsNaN(crab) ? "  n/a" : crab.ToString("F1"))} deg | " +
                                  $"clamp={Yes(session.IsClampHeld)} thrust {session.AppliedThrustNewtons / 1000.0:F1} kN " +
                                  $"hull-on-ground {session.HullPointsInContact} loaded {session.LastContactSummary.LoadedContactCount}/{session.ContactReadouts.Count}");
            }

            var after = session.CurrentControls;
            session.SetControls(new Sim.Physics.FlightControls(
                after.Throttle, after.Attitude, before.PitchRate, before.YawRate, after.RollRate,
                StageRequested: after.StageRequested,
                TranslateRight: after.TranslateRight, TranslateUp: after.TranslateUp,
                TranslateForward: after.TranslateForward, Brake: before.Brake));

            var rate = System.Math.Abs(turned) * System.Math.PI / 180.0 / seconds;
            var meanSpeed = moving > 0 ? speedSum / moving : 0.0;
            sb.AppendLine($"total clockwise heading change {turned:F2} deg; mean crab {(moving > 0 ? (crabSum / moving).ToString("F2") : "n/a")} deg " +
                          $"(mean |crab| {(moving > 0 ? (crabAbsSum / moving).ToString("F2") : "n/a")}) over {moving} steps above 1 m/s; " +
                          $"turn radius {(rate > 1e-6 && meanSpeed > 0 ? (meanSpeed / rate).ToString("F1") + " m" : "n/a")}; " +
                          $"distance {(current.ComBodyFixed - start.ComBodyFixed).Magnitude:F2} m; crashed={Yes(session.IsCrashed)}");
            var result = sb.ToString();
            Debug.Log("[Periapsis.Harness] " + result);
            return result;
        }

        /// <summary>
        /// Find a land spot near the pad whose ground slope is within [min, max] degrees and stays
        /// within 1 degree of that over a 10 m patch (plan 068). Scans rings 50 m apart outwards.
        /// Returns "lat=.. lon=.. slope=.. downhill=.. dist=.." (degrees, km) or "none", and remembers
        /// the result for <see cref="PlaceOnSurface"/> callers.
        /// </summary>
        public static string FindSlope(double minDeg, double maxDeg, double searchKm = 10)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var session = host != null ? host.Session : null;
            if (session == null || session.ElevationSampler == null || !session.TryPrimaryPhys(out _, out var body))
                return "no session / no elevation data";
            if (body.EquatorialRadius is not double radius || radius <= 0)
                return "no body radius";

            var pad = session.PadBodyFixedPosition;
            var (padLat, padLon, _) = Sim.Frames.BodyFixedFrame.ToElevationSpherical(pad);
            var (padUp, padNorth, padEast) = LocalBasis(padLat, padLon);

            for (var ring = 50.0; ring <= searchKm * 1000.0; ring += 50.0)
            {
                var count = System.Math.Max(8, (int)(2 * System.Math.PI * ring / 50.0));
                for (var k = 0; k < count; k++)
                {
                    var bearing = 2 * System.Math.PI * k / count;
                    var dir = padNorth * System.Math.Cos(bearing) + padEast * System.Math.Sin(bearing);
                    var unit = (padUp + dir * (ring / radius)).Normalized;
                    var (lat, lon, _) = Sim.Frames.BodyFixedFrame.ToElevationSpherical(unit);
                    if (Sim.Bodies.SurfaceQuery.ContactRadius(body, session.ElevationSampler, lat, lon) <= radius + 1.0)
                        continue;
                    var slope = SlopeDeg(body, session, lat, lon, out var downhill);
                    if (slope < minDeg || slope > maxDeg)
                        continue;

                    // A uniform patch: four points 5 m away agree within 1 degree.
                    var (up, north, east) = LocalBasis(lat, lon);
                    var uniform = true;
                    foreach (var offset in new[] { north, -north, east, -east })
                    {
                        var (la, lo, _) = Sim.Frames.BodyFixedFrame.ToElevationSpherical((up + offset * (5.0 / radius)).Normalized);
                        if (System.Math.Abs(SlopeDeg(body, session, la, lo, out _) - slope) > 1.0)
                        {
                            uniform = false;
                            break;
                        }
                    }

                    if (!uniform)
                        continue;

                    _lastSlope = (lat * 180 / System.Math.PI, lon * 180 / System.Math.PI, slope, downhill);
                    return $"lat={_lastSlope.LatDeg:F6} lon={_lastSlope.LonDeg:F6} slope={slope:F2} downhill={downhill:F1} dist={ring / 1000.0:F2}";
                }
            }

            return "none";
        }

        private static (double LatDeg, double LonDeg, double SlopeDeg, double DownhillDeg) _lastSlope;

        /// <summary>Plan 221: start the next launch worlds at <paramref name="ut"/> (null: back to UT 0).</summary>
        public static string SetLaunchStartUt(double? ut)
        {
            DemoFreePlayHost.LaunchStartUtOverride = ut;
            return ut.HasValue ? $"launch worlds start at UT {ut.Value:F0}" : "launch worlds start at UT 0";
        }

        /// <summary>Plan 221: which code path declared the last crash, and when.</summary>
        public static string DescribeCrash()
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var s = host != null ? host.Session : null;
            if (s == null) return "no session";
            return $"crashed={s.IsCrashed} source={s.LastCrashSource ?? "(none)"} at UT {s.LastCrashUniversalTime:F2}; contact decision: {s.LastContactDecision}";
        }

        /// <summary>
        /// Plan 217: move the active vessel <paramref name="rightMetres"/> to its right and <paramref name="forwardMetres"/>
        /// ahead along the ground, keeping its heading, and set it down there with <see cref="PlaceOnSurface"/> (lowest wheel
        /// <paramref name="heightMetres"/> above the contact ground). For putting a rover beside the runway, on the grass.
        /// </summary>
        public static string PlaceOffset(double rightMetres, double forwardMetres = 0, double heightMetres = 0.3)
        {
            if (!TryGround(out var session, out var g))
                return "no session / no primary physics";
            if (!session.TryPrimaryPhys(out _, out var body) || body.EquatorialRadius is not double radius)
                return "no body radius";
            var right = Sim.Math.Vec3.Cross(g.ForwardBodyFixed, g.RadialUp).Normalized;
            var target = g.ComBodyFixed + right * rightMetres + g.ForwardBodyFixed * forwardMetres;
            var (lat, lon, _) = Sim.Frames.BodyFixedFrame.ToElevationSpherical(target);
            var ok = PlaceOnSurface(lat * 180 / System.Math.PI, lon * 180 / System.Math.PI, g.HeadingDeg, heightMetres);
            return ok ? $"placed {rightMetres:F1} m right, {forwardMetres:F1} m ahead (heading {g.HeadingDeg:F1})" : "PlaceOnSurface failed";
        }

        /// <summary>
        /// Plan 217: under the active vessel, the contact ground (what it rests on) against the drawn terrain (what the
        /// player sees), their difference, how strongly the levelled site governs the spot, and the vessel's height above
        /// the contact ground. Contact and drawn differ by the site's render drop inside the space centre.
        /// </summary>
        public static string DescribeGroundGap()
        {
            if (!TryGround(out var session, out var g))
                return "no session / no primary physics";
            if (!session.TryPrimaryPhys(out _, out var body) || session.ElevationSampler == null)
                return "no body or no elevation data";
            var sampler = session.ElevationSampler;
            var (lat, lon, _) = Sim.Frames.BodyFixedFrame.ToElevationSpherical(g.ComBodyFixed);
            var hasContact = sampler.TryGetElevationMetres(body.Id, lat, lon, out var contact);
            var hasDrawn = sampler.TryGetRenderElevationMetres(body.Id, lat, lon, out var drawn);
            var influence = sampler.SiteInfluence(body.Id, lat, lon);
            var sb = new StringBuilder();
            sb.Append($"lat={lat * 180 / System.Math.PI:F6} lon={lon * 180 / System.Math.PI:F6} ");
            sb.Append(hasContact ? $"contact={contact:F3} m " : "contact=? ");
            sb.Append(hasDrawn ? $"drawn={drawn:F3} m " : "drawn=? ");
            if (hasContact && hasDrawn) sb.Append($"gap={contact - drawn:F3} m ");
            sb.Append($"siteInfluence={influence:F3} comAboveContact={g.HeightAboveContact:F3} m tilt={g.TiltDeg:F1} groundSpeed={g.GroundSpeed:F2} m/s UT={session.UniversalTime:F2}");
            foreach (var f in sampler.SiteFlattens)
                sb.Append($" [site drop {f.RenderDropMetres:F2} m, inner {f.InnerRadiusMetres:F0} m]");
            return sb.ToString();
        }

        /// <summary>
        /// Place the active vessel at a spot (plan 068): its ground "up" along the local ground
        /// normal, its forward at <paramref name="headingDeg"/> from north, at rest relative to the
        /// ground, with its lowest wheel or foot (at full extension) <paramref name="heightMetres"/>
        /// above the ground. Without contact elements the CoM is put 2 m above the ground.
        /// </summary>
        public static bool PlaceOnSurface(double latDeg, double lonDeg, double headingDeg, double heightMetres = 0.05)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var session = host != null ? host.Session : null;
            if (session == null || session.ElevationSampler == null || !session.TryPrimaryPhys(out var phys, out var body))
            {
                Debug.LogError("[Periapsis.Harness] PlaceOnSurface: no session or no elevation data.");
                return false;
            }

            var lat = latDeg * System.Math.PI / 180;
            var lon = lonDeg * System.Math.PI / 180;
            var (radial, north, east) = LocalBasis(lat, lon);
            var normal = Sim.Bodies.SurfaceQuery.SurfaceNormal(body, session.ElevationSampler, lat, lon);
            var ground = radial * Sim.Bodies.SurfaceQuery.ContactRadius(body, session.ElevationSampler, lat, lon);

            var (vUp, vForward) = VesselGroundAxes(session);
            var rest = 2.0;
            if (session.ContactReadouts.Count > 0)
            {
                rest = 0.0;
                foreach (var c in session.ContactReadouts)
                    rest = System.Math.Max(rest, -Sim.Math.Vec3.Dot(c.AnchorVesselFrame, vUp) + c.TravelMetres + c.RadiusMetres);
            }

            // Desired world axes at the spot, body-fixed.
            var h = headingDeg * System.Math.PI / 180;
            var headingDir = north * System.Math.Cos(h) + east * System.Math.Sin(h);
            var wForward = (headingDir - normal * Sim.Math.Vec3.Dot(headingDir, normal)).Normalized;
            var attitudeBodyFixed = AlignAxes(vUp, vForward, normal, wForward);

            var theta = body.RotationAngleAt(session.UniversalTime);
            var comBodyFixed = ground + normal * (rest + heightMetres);
            var position = Sim.Frames.BodyFixedFrame.ToInertial(comBodyFixed, theta);
            var velocity = Sim.Frames.BodyFixedFrame.SurfaceVelocity(position, body.RotationPeriod);
            var attitude = (Sim.Math.Quat.FromAxisAngle(Sim.Math.Vec3.UnitZ, theta) * attitudeBodyFixed).Normalized;

            session.SetPrimaryPhysics(new Sim.Physics.PhysicsState(phys.DominantBodyId, position, velocity, session.UniversalTime, phys.Mass));
            session.SetPrimaryAttitude(attitude);
            Debug.Log($"[Periapsis.Harness] PlaceOnSurface lat={latDeg:F6} lon={lonDeg:F6} heading={headingDeg:F1} " +
                      $"rest offset {rest:F3} m + {heightMetres:F3} m, ground normal tilt {AngleDeg(normal, radial):F2} deg");
            return true;
        }

        /// <summary>
        /// Plan 068 tip-over measurement. Settles on level ground to measure the CoM height above
        /// the ground, takes the half track from the contact elements' anchors across the vessel
        /// (or <paramref name="halfTrackMetres"/> when given), then places the vessel cross-slope
        /// with brakes on at progressively steeper found slopes. The tip angle is the first slope
        /// whose final tilt exceeds 60 degrees (or that crashes), reported against
        /// atan(half track / CoM height).
        /// </summary>
        public static string MeasureTipOver(double halfTrackMetres = 0, double stepDeg = 2, double maxDeg = 40,
            double settleSeconds = 8, double searchKm = 20)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var session = host != null ? host.Session : null;
            if (session == null)
                return "no session";

            var sb = new StringBuilder();
            var level = FindSlope(0, 1, searchKm);
            if (!level.StartsWith("lat="))
                return "no level ground: " + level;
            var levelSpot = _lastSlope;
            PlaceOnSurface(levelSpot.LatDeg, levelSpot.LonDeg, 0);
            Brake(session, true);
            StepFor(session, 5.0);
            if (!TryGround(out _, out var settled))
                return "lost the vessel while settling";
            var comHeight = settled.HeightAboveContact;

            var (vUp, vForward) = VesselGroundAxes(session);
            var lateral = Sim.Math.Vec3.Cross(vUp, vForward).Normalized;
            if (halfTrackMetres <= 0 && session.ContactReadouts.Count > 0)
            {
                double lo = double.MaxValue, hi = double.MinValue;
                foreach (var c in session.ContactReadouts)
                {
                    var x = Sim.Math.Vec3.Dot(c.AnchorVesselFrame, lateral);
                    lo = System.Math.Min(lo, x);
                    hi = System.Math.Max(hi, x);
                }
                halfTrackMetres = (hi - lo) / 2;
            }

            var predicted = System.Math.Atan(halfTrackMetres / comHeight) * 180 / System.Math.PI;
            sb.AppendLine($"level settle at {level}: CoM {comHeight:F3} m above ground, half track {halfTrackMetres:F3} m " +
                          $"-> predicted tip angle {predicted:F1} deg");

            double? tipped = null;
            for (var a = stepDeg; a <= maxDeg + 1e-9; a += stepDeg)
            {
                var found = FindSlope(a - stepDeg / 2, a + stepDeg / 2, searchKm);
                if (!found.StartsWith("lat="))
                {
                    sb.AppendLine($"  {a:F1} deg: no uniform slope within {searchKm} km");
                    continue;
                }

                var spot = _lastSlope;
                PlaceOnSurface(spot.LatDeg, spot.LonDeg, spot.DownhillDeg + 90);
                Brake(session, true);
                var worst = 0.0;
                var steps = (int)System.Math.Round(settleSeconds / 0.02);
                for (var i = 0; i < steps; i++)
                {
                    session.Step(0.02);
                    if (TryGround(out _, out var s))
                        worst = System.Math.Max(worst, s.TiltDeg);
                }

                TryGround(out _, out var end);
                var over = end.TiltDeg > 60 || session.IsCrashed;
                sb.AppendLine($"  slope {spot.SlopeDeg:F2} deg: final tilt {end.TiltDeg:F1} (max {worst:F1}), " +
                              $"drift {end.GroundSpeed:F3} m/s, landed={Yes(session.IsLanded)} crashed={Yes(session.IsCrashed)}{(over ? "  <- TIPPED" : "")}");
                if (over)
                {
                    tipped = spot.SlopeDeg;
                    break;
                }
            }

            Brake(session, false);
            sb.AppendLine(tipped is double t
                ? $"tip angle {t:F1} deg vs predicted {predicted:F1} deg (ratio {t / predicted:F3})"
                : $"did not tip up to {maxDeg} deg (predicted {predicted:F1} deg)");
            Debug.Log("[Periapsis.Harness] MeasureTipOver\n" + sb);
            return sb.ToString();
        }

        /// <summary>
        /// <see cref="PlaceOnSurface"/> at the vessel's current footprint (plan 068): stand it
        /// upright where it is, at <paramref name="headingDeg"/>.
        /// </summary>
        public static bool PlaceOnSurfaceHere(double headingDeg = 0, double heightMetres = 0.05)
        {
            if (!TryGround(out _, out var g))
                return false;
            var (lat, lon, _) = Sim.Frames.BodyFixedFrame.ToElevationSpherical(g.ComBodyFixed);
            return PlaceOnSurface(lat * 180 / System.Math.PI, lon * 180 / System.Math.PI, headingDeg, heightMetres);
        }

        /// <summary>
        /// Step <paramref name="steps"/> times and print one line per step (plan 068): landed,
        /// CoM height, tilt, ground speed, loaded count and each element's compression and load.
        /// </summary>
        public static string TraceContacts(int steps = 20, double dt = 0.02, int every = 1)
        {
            var sb = new StringBuilder();
            for (var i = 0; i < steps; i++)
            {
                if (!TryGround(out var session, out _))
                    return sb.Append("no session").ToString();
                session.Step(dt);
                if (i % every != 0 && i != steps - 1)
                    continue;
                TryGround(out _, out var g);
                sb.Append($"{i,4} landed={Yes(session.IsLanded)} crashed={Yes(session.IsCrashed)} h={g.HeightAboveContact:F3} " +
                          $"tilt={g.TiltDeg:F2} v={g.GroundSpeed:F3} loaded={session.LastContactSummary.LoadedContactCount} |");
                foreach (var c in session.ContactReadouts)
                    sb.Append($" {c.CompressionMetres * 1000:F0}mm/{c.LoadNewtons:F0}N");
                sb.Append("  [").Append(session.LastContactDecision).Append(']');
                sb.AppendLine();
            }

            return sb.ToString();
        }

        private static Sim.Math.Vec3? _mark;

        /// <summary>Remember the vessel's body-fixed CoM, for <see cref="DistanceFromMark"/> (plan 068).</summary>
        public static string MarkPosition()
        {
            if (!TryGround(out _, out var g))
                return "no session";
            _mark = g.ComBodyFixed;
            return $"marked, CoM {g.HeightAboveContact:F3} m above contact";
        }

        /// <summary>Body-fixed distance (total, and radial component) from the last <see cref="MarkPosition"/>.</summary>
        private static Dictionary<string, Vector3> _partMarks;
        private static Dictionary<string, string> _partMarkNames;

        /// <summary>
        /// Plan 080: remember where every rendered part of every vessel is, relative to the launch site
        /// (site-local metres, so a floating-origin shift between the two calls does not count as motion).
        /// Pair with <see cref="PartJumpReport"/> after a split, at zero throttle, once a frame has rendered.
        /// </summary>
        public static string MarkPartPositions()
        {
            if (!TryPartPositions(out var positions, out var names, out var why))
                return why;
            _partMarks = positions;
            _partMarkNames = names;
            return "marked " + positions.Count + " parts";
        }

        /// <summary>
        /// Plan 080: how far each part marked by <see cref="MarkPartPositions"/> has moved on screen, in metres,
        /// split into radial (along the site's up) and horizontal. One line per vessel kind, worst part first,
        /// then the maximum. A split at zero throttle should move nothing.
        /// </summary>
        public static string PartJumpReport(int maxLines = 12)
        {
            if (_partMarks == null)
                return "no mark";
            if (!TryPartPositions(out var positions, out _, out var why))
                return why;
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var renderer = host.GetComponent<PartVesselRenderer>();
            var site = GameObject.Find("KSC_Site").transform;
            var bodies = host.GetComponent<BodyRenderer>();
            if (bodies == null || !bodies.TryGetBodyTransform(host.Session.PadBodyId, out var body))
                return "no body transform";
            // Radial up from the body centre, never world Y (docs/23 §1.2a).
            var up = (site.position - body.position).normalized;
            var rows = new List<(double Total, string Line)>();
            var max = 0.0;
            var missing = 0;
            foreach (var kv in _partMarks)
            {
                if (!positions.TryGetValue(kv.Key, out var now)) { missing++; continue; }
                var d = site.TransformVector(now - kv.Value);
                var radial = Vector3.Dot(d, up);
                var horizontal = Vector3.ProjectOnPlane(d, up).magnitude;
                max = System.Math.Max(max, d.magnitude);
                rows.Add((d.magnitude, string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "  {0} [{1}]: moved {2:F3} m (radial {3:F3}, horizontal {4:F3}, d={5})",
                    _partMarkNames[kv.Key], kv.Key, d.magnitude, radial, horizontal, d.ToString("F3"))));
            }
            rows.Sort((a, b) => b.Total.CompareTo(a.Total));
            var sb = new StringBuilder();
            for (var v = 0; v < host.Session.World.Vessels.Count; v++)
                sb.AppendLine("vessel " + v + " " + host.Session.World.Vessels[v].Kind
                    + " parts=" + (host.Session.World.Vessels[v].AssemblyParts?.Count ?? 0));
            for (var i = 0; i < rows.Count && i < maxLines; i++)
                sb.AppendLine(rows[i].Line);
            sb.AppendLine(string.Format(System.Globalization.CultureInfo.InvariantCulture, "max jump {0:F3} m over {1} parts ({2} not found)", max, rows.Count, missing));
            return sb.ToString();
        }

        /// <summary>
        /// Plan 100: per engine part of a vessel with gimbal specs, one line per gimbal transform: part name,
        /// instance id, transform name, the drawn <c>localRotation</c> (Euler), the rest rotation of a freshly
        /// loaded clone of that part, and the angle between them. At zero deflection the angle is ~0 for every
        /// engine; then a summary with the maximum angle and the engine count.
        /// </summary>
        public static string GimbalRestReport(int vesselIndex = 0)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host?.Session == null || host.LastFrame == null) return "no session";
            var renderer = host.GetComponent<PartVesselRenderer>();
            var registry = PartRegistry.Instance != null ? PartRegistry.Instance : Object.FindObjectOfType<PartRegistry>();
            if (renderer == null || registry == null) return "no renderer or registry";
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            var maxAngle = 0f;
            var engines = 0;
            foreach (var vessel in host.LastFrame.Vessels)
            {
                if (vessel.Index != vesselIndex || vessel.Parts == null) continue;
                var children = renderer.GetVesselChildren(vessel.Index);
                if (children == null) continue;
                for (var p = 0; p < vessel.Parts.Count && p < children.Count; p++)
                {
                    var part = vessel.Parts[p];
                    if (children[p] == null) continue;
                    var template = registry.LoadPart(part.PartName);
                    var def = template?.GetPartDefinition();
                    if (def == null || !Periapsis.Data.Parts.EnginePartData.TryParseGimbal(def, out var specs)) continue;
                    engines++;
                    foreach (var spec in specs)
                    {
                        if (string.IsNullOrEmpty(spec.GimbalTransformName)) continue;
                        var drawn = children[p].GetComponentsInChildren<Transform>(true)
                            .FirstOrDefault(t => t.name == spec.GimbalTransformName);
                        var rest = renderer.FreshRestLocalRotation(part.PartName, spec.GimbalTransformName, registry);
                        if (drawn == null || !rest.HasValue)
                        {
                            sb.AppendLine(part.PartName + "\t" + part.PartInstanceId + "\t" + spec.GimbalTransformName
                                + "\t" + (drawn == null ? "no drawn transform" : "no fresh rest"));
                            continue;
                        }
                        var angle = Quaternion.Angle(drawn.localRotation, rest.Value);
                        if (angle > maxAngle) maxAngle = angle;
                        var d = drawn.localRotation.eulerAngles;
                        var r = rest.Value.eulerAngles;
                        sb.AppendLine(string.Format(ci,
                            "{0}\t{1}\t{2}\tdrawn ({3:F1},{4:F1},{5:F1})\trest ({6:F1},{7:F1},{8:F1})\tangle {9:F2} deg",
                            part.PartName, part.PartInstanceId, spec.GimbalTransformName,
                            d.x, d.y, d.z, r.x, r.y, r.z, angle));
                    }
                }
            }
            sb.AppendLine(string.Format(ci, "max angle {0:F2} deg over {1} engines", maxAngle, engines));
            return sb.ToString();
        }

        private static bool TryPartPositions(out Dictionary<string, Vector3> positions, out Dictionary<string, string> names, out string why)
        {
            positions = new Dictionary<string, Vector3>();
            names = new Dictionary<string, string>();
            why = null;
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host?.Session == null || host.LastFrame == null) { why = "no session"; return false; }
            var renderer = host.GetComponent<PartVesselRenderer>();
            var siteGo = GameObject.Find("KSC_Site");
            if (renderer == null || siteGo == null) { why = "no renderer or KSC_Site"; return false; }
            var site = siteGo.transform;
            foreach (var vessel in host.LastFrame.Vessels)
            {
                var children = renderer.GetVesselChildren(vessel.Index);
                if (children == null || vessel.Parts == null) continue;
                for (var p = 0; p < vessel.Parts.Count && p < children.Count; p++)
                {
                    var id = vessel.Parts[p].PartInstanceId;
                    if (string.IsNullOrEmpty(id) || children[p] == null) continue;
                    // Site-local, so the report can turn the delta back into world units (metres near the craft).
                    positions[id] = site.InverseTransformPoint(children[p].transform.position);
                    names[id] = children[p].name;
                }
            }
            return true;
        }

        public static string DistanceFromMark()
        {
            if (_mark is not { } mark || !TryGround(out _, out var g))
                return "no mark / no session";
            var d = g.ComBodyFixed - mark;
            return $"moved {d.Magnitude:F4} m (radial {Sim.Math.Vec3.Dot(d, g.RadialUp):F4} m), CoM {g.HeightAboveContact:F3} m above contact";
        }

        /// <summary>
        /// Step <paramref name="simSeconds"/> of game time at <paramref name="warpRate"/> (plan 068), in
        /// steps of <paramref name="dt"/> × warp — what the host does under time warp.
        /// </summary>
        public static string StepWarp(double simSeconds, double warpRate, double dt = 0.02)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host?.Session == null)
                return "no session";
            var step = dt * warpRate;
            var steps = System.Math.Max(1, (int)System.Math.Round(simSeconds / step));
            for (var i = 0; i < steps; i++)
                host.Session.Step(step, warpRate);
            return $"stepped {steps} x {step:F2} s at {warpRate}x; landed={Yes(host.Session.IsLanded)} [{host.Session.LastContactDecision}]";
        }

        /// <summary>
        /// Plan 219: the active vessel's site (geodetic latitude/longitude, radians) and its body id, or the stock pad on the
        /// session's default body when there is no vessel.
        /// </summary>
        private static bool TrySunSite(Periapsis.Sim.Presentation.DemoFreePlaySession session, out int bodyId, out double lat, out double lon)
        {
            bodyId = session.PadBodyId; // the pad's body, not DefaultBodyId (a different body in the stock catalogue)
            lat = Periapsis.Sim.Presentation.DemoFreePlaySession.StockPadLatitudeDegrees * System.Math.PI / 180.0;
            lon = Periapsis.Sim.Presentation.DemoFreePlaySession.StockPadLongitudeDegrees * System.Math.PI / 180.0;
            if (session.VesselCount > 0 && session.TryPrimaryPhys(out var phys, out var body))
            {
                var here = Sim.Frames.BodyFixedFrame.FromInertial(phys.Position, body.RotationAngleAt(session.UniversalTime));
                (lat, lon, _) = Sim.Frames.BodyFixedFrame.ToSpherical(here);
                bodyId = body.Id;
            }
            return true;
        }

        /// <summary>
        /// Plan 219: advance game time to the next moment the sun stands <paramref name="sunElevationDegrees"/> above the
        /// horizon of the active vessel's site (the pad when there is none), rising when <paramref name="morning"/>, falling
        /// otherwise. Warps in chunks through <see cref="StepWarp"/> so a landed vessel stays settled; with no vessel the clock
        /// advances directly. Returns the time moved and the elevation measured afterwards.
        /// </summary>
        public static string SetDaytime(double sunElevationDegrees = 45, bool morning = true)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host?.Session == null)
                return "no session";
            var s = host.Session;
            TrySunSite(s, out var bodyId, out var lat, out var lon);
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            var startUt = s.UniversalTime;
            double targetUt;
            try
            {
                targetUt = Sim.Bodies.SiteDaylight.NextUtWithSunElevation(
                    s.World.Bodies, bodyId, lat, lon, startUt, sunElevationDegrees, morning);
            }
            catch (System.Exception ex)
            {
                return "cannot set daytime: " + ex.Message;
            }

            if (s.VesselCount == 0)
            {
                s.World.AdvanceRails(targetUt - startUt, Periapsis.Sim.Presentation.DemoFreePlaySession.RailsMaxStep);
            }
            else
            {
                for (var i = 0; i < 64; i++)
                {
                    var remaining = targetUt - s.UniversalTime;
                    if (remaining < 1.0)
                        break;
                    var chunk = System.Math.Min(remaining, 10800.0);
                    var rate = chunk >= 1000.0 ? 1000.0 : (chunk >= 100.0 ? 100.0 : 1.0);
                    StepWarp(chunk, rate);
                }
            }

            var (el, az) = Sim.Bodies.SiteDaylight.SunHorizontal(s.World.Bodies, bodyId, lat, lon, s.UniversalTime);
            return string.Format(ci, "moved {0:F0} s to UT={1:F0}; sun elevation {2:F2} deg (wanted {3:F2}, {4}), azimuth {5:F1} deg; landed={6}",
                s.UniversalTime - startUt, s.UniversalTime, el, sunElevationDegrees, morning ? "rising" : "setting", az, Yes(s.IsLanded));
        }

        /// <summary>
        /// Plan 219: the sun's elevation and azimuth (degrees clockwise from north) at the active vessel's site, or the pad.
        /// </summary>
        public static string DescribeSun()
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host?.Session == null)
                return "no session";
            var s = host.Session;
            TrySunSite(s, out var bodyId, out var lat, out var lon);
            var (el, az) = Sim.Bodies.SiteDaylight.SunHorizontal(s.World.Bodies, bodyId, lat, lon, s.UniversalTime);
            return string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "UT={0:F0}: sun elevation {1:F2} deg, azimuth {2:F1} deg ({3}) at lat {4:F4}, lon {5:F4}",
                s.UniversalTime, el, az, el > 0 ? "day" : "night", lat * 180.0 / System.Math.PI, lon * 180.0 / System.Math.PI);
        }

        /// <summary>
        /// Plan 111: the primary's last aero readout from the render frame's force snapshot: drag and lift (N), surface
        /// speed (m/s) and drag / speed² (N·s²/m², which is proportional to the drag area at a fixed density).
        /// </summary>
        public static string DescribeAero()
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host?.Session == null || host.LastFrame == null) return "no session / no frame";
            Periapsis.Sim.Presentation.VesselForceSnapshot? found = null;
            foreach (var v in host.LastFrame.Vessels)
                if (v.Index == Periapsis.Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex)
                    found = v.ForceSnapshot;
            if (!found.HasValue) return "no force snapshot";
            var f = found.Value;
            var hud = host.Session.BuildFlightHudSnapshot();
            var speed = hud.HasValue ? hud.Value.SurfaceSpeedMetresPerSecond : double.NaN;
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            var cs = host.Session.ControlSurfaceReadout;
            var defl = new StringBuilder();
            foreach (var kv in host.Session.ControlSurfaceDeflectionsRadians)
            {
                defl.Append(' ').Append(kv.Key).Append('=').Append((kv.Value * 180.0 / System.Math.PI).ToString("F1", ci));
                // Plan 125: the drag-cube blend the surface flies (signed: + toward fullDeflectionPos, - toward fullDeflectionNeg).
                if (host.Session.ControlSurfaceCubeBlendFractions.TryGetValue(kv.Key, out var blend))
                    defl.Append(" (cube blend ").Append(blend.ToString("+0.00;-0.00;0.00", ci)).Append(')');
            }
            return string.Format(ci, "drag {0:F1} N, lift {1:F1} N, surface speed {2:F2} m/s, drag/v^2 {3:F4}, alt {4:F0} m",
                f.DragMagnitudeNewtons, f.LiftMagnitudeNewtons, speed, f.DragMagnitudeNewtons / (speed * speed),
                hud.HasValue ? hud.Value.RadarAltitudeMetres : double.NaN)
                + System.Environment.NewLine + string.Format(ci, "  surfaces: command ({0:F2}, {1:F2}, {2:F2}) authority ({3:F0}, {4:F0}, {5:F0}) N m; deflections deg:{6}",
                    cs.Command.X, cs.Command.Y, cs.Command.Z, cs.AuthorityNewtonMetres.X, cs.AuthorityNewtonMetres.Y, cs.AuthorityNewtonMetres.Z, defl)
                + FairingLines(host.Session);
        }

        /// <summary>
        /// Plan 131: one line per payload fairing of the primary - closed or deployed, how many parts sit inside the shell,
        /// and the closed shell's frontal area. Empty when the vessel has no fairing.
        /// </summary>
        private static string FairingLines(Periapsis.Sim.Presentation.DemoFreePlaySession session)
        {
            var text = session.DescribeFairings();
            return text.Length == 0 ? string.Empty : System.Environment.NewLine + text.TrimEnd();
        }

        /// <summary>
        /// Plan 127: switch the primary's per-part aero breakdown capture on or off. Off by default so normal flight pays
        /// nothing. Turn it on, step the sim at least once (any <c>Step</c> or a frame of play), then call
        /// <see cref="DragBreakdown"/>.
        /// </summary>
        public static string SetDragBreakdown(bool on)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host?.Session == null) return "no session";
            host.Session.CaptureDragBreakdown = on;
            return "drag breakdown capture " + (on ? "on (step the sim, then DragBreakdown)" : "off");
        }

        /// <summary>
        /// Plan 127: angle of attack and sideslip of the primary, from the control frame (control +Z nose, +Y top, +X
        /// right) and the velocity relative to the turning atmosphere. Positive AoA is the flow coming from below the
        /// nose (nose above the flight path); positive sideslip is the flow coming from the right.
        /// </summary>
        public static string AngleOfAttack()
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var s = host != null ? host.Session : null;
            if (s == null || !s.TryPrimaryPhys(out var phys, out var body)) return "no session / no primary physics";
            var air = phys.Velocity - Sim.Frames.BodyFixedFrame.SurfaceVelocity(phys.Position, body.RotationPeriod);
            if (air.Magnitude < 1e-6) return "no airspeed";
            var c = s.ControlAttitude;
            var nose = c.Rotate(Sim.Math.Vec3.UnitZ);
            var top = c.Rotate(Sim.Math.Vec3.UnitY);
            var right = c.Rotate(Sim.Math.Vec3.UnitX);
            var v = air.Normalized;
            var aoa = System.Math.Atan2(-Sim.Math.Vec3.Dot(v, top), Sim.Math.Vec3.Dot(v, nose)) * 180 / System.Math.PI;
            var slip = System.Math.Asin(System.Math.Clamp(Sim.Math.Vec3.Dot(v, right), -1.0, 1.0)) * 180 / System.Math.PI;
            return "AoA " + aoa.ToString("F2") + " deg, sideslip " + slip.ToString("F2") + " deg, airspeed " + air.Magnitude.ToString("F1") + " m/s";
        }

        /// <summary>
        /// Plan 127: the primary's per-part aero breakdown from the last physics step, the top <paramref name="top"/>
        /// parts by cube drag, with category totals: cube drag, lifting-surface induced drag and lift. Columns: cube drag
        /// (N), the drag area Σ A·Cd·facing (m²), the dominant face in the part's own axes with its area after occlusion
        /// and before (m²) and its share of the drag area, the projected windward area (m²), lift, induced drag and body
        /// lift (N). Needs <see cref="SetDragBreakdown"/> on and a step taken since.
        /// </summary>
        public static string DragBreakdown(int top = 15)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host?.Session == null) return "no session";
            var session = host.Session;
            var parts = session.LastDragBreakdown;
            if (parts.Count == 0)
                return session.CaptureDragBreakdown
                    ? "no breakdown yet: step the sim once with air and airspeed"
                    : "capture is off: call SetDragBreakdown(true) and step the sim first";
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            double cube = 0, induced = 0, lift = 0, body = 0, cubeArea = 0;
            foreach (var p in parts)
            {
                cube += p.CubeDragNewtons;
                induced += p.InducedDragNewtons;
                lift += p.LiftNewtons;
                body += p.BodyLiftNewtons;
                cubeArea += p.DragArea;
            }
            var ordered = new System.Collections.Generic.List<Periapsis.Sim.Aero.PartAeroBreakdown>(parts);
            ordered.Sort((a, b) => (b.CubeDragNewtons + b.InducedDragNewtons).CompareTo(a.CubeDragNewtons + a.InducedDragNewtons));
            var sb = new StringBuilder();
            sb.AppendLine(string.Format(ci,
                "{0} parts: cube drag {1:F0} N (drag area {2:F2} m2), induced drag {3:F0} N, lift {4:F0} N, body lift {5:F0} N, total drag {6:F0} N",
                parts.Count, cube, cubeArea, induced, lift, body, cube + induced));
            var count = System.Math.Min(System.Math.Max(top, 1), ordered.Count);
            for (var i = 0; i < count; i++)
            {
                var p = ordered[i];
                sb.AppendLine(string.Format(ci,
                    "  {0,-26} cube {1,8:F0} N  CdA {2,6:F2}  face {3} {4:F2}/{5:F2} m2 ({6:P0})  proj {7:F2} m2  lift {8:F0}  ind {9:F0}  body {10:F0}",
                    p.PartInstanceId, p.CubeDragNewtons, p.DragArea, p.DominantFaceName, p.DominantFaceArea,
                    p.DominantFaceRawArea, p.DominantShare, p.ProjectedArea, p.LiftNewtons, p.InducedDragNewtons,
                    p.BodyLiftNewtons));
            }
            return sb.ToString();
        }

        /// <summary>
        /// Plan 237: one line per fuel line or strut of vessel <paramref name="vesselIndex"/> - its target part id, the saved
        /// <c>pos</c> (part-local), the line's world length and the gap between the line's far end and the target anchor
        /// (about 0 when the line reaches its target). A part whose link was not read says so.
        /// </summary>
        public static string DescribeLinkedParts(int vesselIndex = 0)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host?.Session == null || host.LastFrame == null) return "no session";
            var renderer = host.GetComponent<PartVesselRenderer>();
            if (renderer == null) return "no renderer";
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            var count = 0;
            foreach (var vessel in host.LastFrame.Vessels)
            {
                if (vessel.Index != vesselIndex || vessel.Parts == null) continue;
                var children = renderer.GetVesselChildren(vessel.Index);
                var assembly = vesselIndex >= 0 && vesselIndex < host.Session.World.Vessels.Count
                    ? host.Session.World.Vessels[vesselIndex].AssemblyParts : null;
                if (children == null) continue;
                for (var p = 0; p < vessel.Parts.Count && p < children.Count; p++)
                {
                    var part = vessel.Parts[p];
                    var presenter = children[p] != null ? children[p].GetComponent<LinkedMeshPresenter>() : null;
                    if (presenter == null) continue;
                    count++;
                    var target = assembly?.FirstOrDefault(a => a.PartInstanceId == part.PartInstanceId).FuelLineTargetInstanceId;
                    if (part.LinkedMesh is not { } link)
                    {
                        sb.AppendLine($"  {part.PartInstanceId,-16} {part.PartName,-16} no PARTDATA (rest pose)");
                        continue;
                    }

                    var measured = presenter.TryMeasure(out var length, out var gap);
                    sb.AppendLine(string.Format(ci,
                        "  {0,-16} {1,-16} target {2,-14} pos ({3:F3}, {4:F3}, {5:F3}) |pos| {6:F3} m  line {7} gap {8}",
                        part.PartInstanceId, part.PartName, target ?? "-", link.Position.X, link.Position.Y, link.Position.Z,
                        link.Position.Magnitude,
                        measured ? length.ToString("F3", ci) + " m" : "n/a",
                        measured ? gap.ToString("F4", ci) + " m" : "n/a"));
                }
            }

            return count == 0 ? "no fuel lines or struts" : $"{count} linked part(s) on vessel {vesselIndex}\n{sb}";
        }

        /// <summary>
        /// Plan 194: one line per cargo or service bay of the primary - closed or open, its animation fraction, its closed
        /// position and the ids of the parts inside it (shielded while it is closed). Empty text when the vessel has no bay.
        /// </summary>
        public static string DescribeCargoBays()
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host?.Session == null) return "no session";
            var text = host.Session.DescribeCargoBays();
            return text.Length == 0 ? "no cargo bays" : text;
        }

        /// <summary>Plan 174: the drag cubes each named part flies, with source and faces (comma-separated part names).</summary>
        public static string DescribeDragCubes(string partNames)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host?.Session == null) return "no session";
            var sb = new StringBuilder();
            foreach (var name in partNames.Split(','))
            {
                var text = host.Session.DescribeDragCubes(name.Trim());
                sb.Append(string.IsNullOrEmpty(text) ? name.Trim() + ": no cubes\n" : text);
            }
            return sb.ToString();
        }

        /// <summary>
        /// Plan 173: the reference's six cases (100 / 160 / 256 m/s at AoA 0 and 7, 500 m) in one call. Each case places the
        /// primary with <see cref="PlaceAtAngleOfAttack"/>, takes one step and lists drag (cube + induced) / lift (surface +
        /// body) per part, plus totals. Parts whose name contains <paramref name="match"/> only, when given. Turns drag
        /// breakdown capture on.
        /// </summary>
        public static string AeroCaseSweep(string match = null)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host?.Session == null) return "no session";
            var s = host.Session;
            s.CaptureDragBreakdown = true;
            var names = new System.Collections.Generic.Dictionary<string, string>();
            var entry = s.World.Vessels[0];
            if (entry.AssemblyParts != null)
                foreach (var p in entry.AssemblyParts)
                    names[p.PartInstanceId] = p.PartName;
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            foreach (var (v, aoa) in new[] { (100.0, 0.0), (160.0, 0.0), (256.0, 0.0), (100.0, 7.0), (160.0, 7.0), (256.0, 7.0) })
            {
                PlaceAtAngleOfAttack(500, v, aoa);
                s.Step(0.02);
                double drag = 0, lift = 0;
                var rows = new StringBuilder();
                foreach (var p in s.LastDragBreakdown)
                {
                    var d = p.CubeDragNewtons + p.InducedDragNewtons;
                    var l = p.LiftNewtons + p.BodyLiftNewtons;
                    drag += d;
                    lift += l;
                    names.TryGetValue(p.PartInstanceId, out var name);
                    name ??= p.PartInstanceId;
                    if (!string.IsNullOrEmpty(match) && name.IndexOf(match, System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                    rows.AppendLine(string.Format(ci, "    {0,-28} {1,9:F0} / {2,8:F0}", name, d, l));
                }
                sb.AppendLine(string.Format(ci, "{0} m/s AoA {1}: drag {2:F0} N, lift {3:F0} N ({4} parts)", v, aoa, drag, lift, s.LastDragBreakdown.Count));
                sb.Append(rows);
            }
            return sb.ToString();
        }

        /// <summary>
        /// Plan 175: the reference's 12 whole-vessel cases (100 / 160 / 256 m/s at AoA 0, 3, 7, 10, 500 m) as SIGNED net
        /// forces, the way <c>OBS-2026-10-11</c> §4.2 tabulates them: drag along the flow, lift along the control frame's
        /// top axis made perpendicular to the flow. Split into lifting-surface lift/drag (surface force minus body lift is
        /// not separable per vector, so "surface" = <c>SurfaceForce</c>, which includes body lift) and cube force.
        /// <c>DragBreakdown</c>'s lift columns are magnitudes, so canted surfaces (winglets) overstate there.
        /// </summary>
        public static string AeroNetCases() => AeroNetAt("100,160,256", "0,3,7,10");

        /// <summary>
        /// Plan 191: <see cref="AeroNetCases"/> at chosen speeds (m/s) and angles of attack (deg), comma-separated, at
        /// 500 m: signed lift and drag, split into surface and cube parts, plus Mach. For comparing with reference
        /// tables such as <c>OBS-2026-10-12</c> section 1.
        /// </summary>
        private static double[] ParseCsv(string csv)
        {
            var parts = (csv ?? "").Split(',');
            var list = new List<double>();
            foreach (var p in parts)
                if (double.TryParse(p.Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d))
                    list.Add(d);
            return list.ToArray();
        }

        public static string AeroNetAt(string speedsCsv, string aoasCsv = "0")
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host?.Session == null) return "no session";
            var s = host.Session;
            s.CaptureDragBreakdown = true;
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            var sb = new StringBuilder("case: lift / drag (N); surface lift / drag; cube lift / drag\n");
            foreach (var v in ParseCsv(speedsCsv))
            foreach (var aoa in ParseCsv(aoasCsv))
            {
                PlaceAtAngleOfAttack(500, v, aoa);
                s.Step(0.02);
                if (!s.TryPrimaryPhys(out var phys, out var body)) return "no primary physics";
                var air = (phys.Velocity - Sim.Frames.BodyFixedFrame.SurfaceVelocity(phys.Position, body.RotationPeriod)).Normalized;
                var c = s.ControlAttitude;
                var orient = (c * s.ControlFrame.Inverse).Normalized;
                var top = c.Rotate(Sim.Math.Vec3.UnitY);
                var up = (top - air * Sim.Math.Vec3.Dot(top, air)).Normalized;
                var surf = Sim.Math.Vec3.Zero;
                var cube = Sim.Math.Vec3.Zero;
                foreach (var p in s.LastDragBreakdown)
                {
                    surf += p.SurfaceForce;
                    cube += p.CubeForce;
                }
                surf = orient.Rotate(surf);
                cube = orient.Rotate(cube);
                double L(Sim.Math.Vec3 f) => Sim.Math.Vec3.Dot(f, up);
                double D(Sim.Math.Vec3 f) => -Sim.Math.Vec3.Dot(f, air);
                sb.AppendLine(string.Format(ci, "{0} m/s AoA {1}: {2:F0} / {3:F0}; surface {4:F0} / {5:F0}; cube {6:F0} / {7:F0}",
                    v, aoa, L(surf + cube), D(surf + cube), L(surf), D(surf), L(cube), D(cube)));
            }
            return sb.ToString();
        }

        /// <summary>
        /// Plan 175: each lifting part's surface force (lifting surface + body lift) from the last step, in control axes
        /// (x right, y top, z nose), N, plus its PartName. A vertical fin at zero sideslip should read ~0; a horizontal
        /// surface pushes along y. Needs <see cref="SetDragBreakdown"/> on and a step taken since.
        /// </summary>
        public static string SurfaceForceAxes(double minNewtons = 100)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host?.Session == null) return "no session";
            var s = host.Session;
            var toControl = s.ControlFrame.Inverse;
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            var sb = new StringBuilder("part: surface force in control axes x(right) y(top) z(nose), N\n");
            foreach (var p in s.LastDragBreakdown)
            {
                var f = toControl.Rotate(p.SurfaceForce);
                if (f.Magnitude < minNewtons) continue;
                sb.AppendLine(string.Format(ci, "  {0,-28} {1,9:F0} {2,9:F0} {3,9:F0}  ({4})", p.PartName, f.X, f.Y, f.Z, p.PartInstanceId));
            }
            return sb.ToString();
        }

        /// <summary>
        /// Plan 155: place the primary like <c>PlaceOnReentry(altitude, speed, 0, "prograde")</c>, then pitch it nose-up
        /// by <paramref name="aoaDegrees"/> (negative = nose down). The turn is about the control frame's pitch axis
        /// (nose x top, world frame), so it does not depend on the control frame's handedness; it is verified by
        /// reading <see cref="AngleOfAttack"/> back, which is appended to the result.
        /// </summary>
        public static string PlaceAtAngleOfAttack(double altitudeMetres, double speedMetresPerSecond, double aoaDegrees)
        {
            var placed = PlaceOnReentry(altitudeMetres, speedMetresPerSecond, 0, "prograde");
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var session = host != null ? host.Session : null;
            if (session == null) return placed;

            var c = session.ControlAttitude;
            var nose = c.Rotate(Sim.Math.Vec3.UnitZ);
            var top = c.Rotate(Sim.Math.Vec3.UnitY);
            var axis = Sim.Math.Vec3.Cross(nose, top);
            if (axis.Magnitude < 1e-9) return placed + " | no pitch axis";
            var turn = Sim.Math.Quat.FromAxisAngle(axis.Normalized, aoaDegrees * System.Math.PI / 180);
            var turned = (turn * c * session.ControlFrame.Inverse).Normalized;
            session.SetPrimaryAttitude(turned);
            return placed + $" | pitched {aoaDegrees:F2} deg | " + AngleOfAttack();
        }

        /// <summary>
        /// Plan 155: the pitch moment of the primary's last aero sample, per part and in total. Pitch is control-frame
        /// pitch about the nose-by-top axis with NOSE UP POSITIVE: a stable airframe has a moment of the opposite sign
        /// to its angle of attack (negative at +AoA).
        /// <para>Frame: the sampler runs in the BODY frame (identity orientation, body-frame parts, body-frame airflow;
        /// <c>PoweredPhysics</c>), so each part's <c>CubeTorque</c>/<c>SurfaceTorque</c> are body-frame N.m about the CoM.
        /// The control frame is <c>ControlAttitude = Orientation * ControlFrame</c>, so a body vector in control axes is
        /// <c>ControlFrame.Inverse.Rotate(v)</c> (as the other harness readouts do for angular velocity). Rotating the nose
        /// toward the top is about control Z x Y = -X, hence nose-up pitch = -(control X component).</para>
        /// Needs <see cref="SetDragBreakdown"/> on and a step taken since. Columns: cube, surface, sum (N.m), sorted by
        /// |sum|; totals per kind and the net.
        /// </summary>
        public static string PitchMomentBreakdown(int top = 12)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host?.Session == null) return "no session";
            var session = host.Session;
            var parts = session.LastDragBreakdown;
            if (parts.Count == 0)
                return session.CaptureDragBreakdown
                    ? "no breakdown yet: step the sim once with air and airspeed"
                    : "capture is off: call SetDragBreakdown(true) and step the sim first";
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            var kInv = session.ControlFrame.Inverse;
            var rows = new System.Collections.Generic.List<(string Id, double Cube, double Surface)>();
            double cubeTotal = 0, surfaceTotal = 0;
            foreach (var p in parts)
            {
                var cube = -kInv.Rotate(p.CubeTorque).X;
                var surface = -kInv.Rotate(p.SurfaceTorque).X;
                cubeTotal += cube;
                surfaceTotal += surface;
                rows.Add((p.PartInstanceId, cube, surface));
            }
            rows.Sort((a, b) => System.Math.Abs(b.Cube + b.Surface).CompareTo(System.Math.Abs(a.Cube + a.Surface)));
            var sb = new StringBuilder();
            sb.AppendLine(string.Format(ci,
                "{0} parts, pitch moment (nose up +): cube {1:F0} N.m, surface {2:F0} N.m, net {3:F0} N.m. {4}",
                parts.Count, cubeTotal, surfaceTotal, cubeTotal + surfaceTotal, AngleOfAttack()));
            var count = System.Math.Min(System.Math.Max(top, 1), rows.Count);
            for (var i = 0; i < count; i++)
            {
                var r = rows[i];
                sb.AppendLine(string.Format(ci, "  {0,-26} cube {1,9:F0}  surface {2,9:F0}  sum {3,9:F0}",
                    r.Id, r.Cube, r.Surface, r.Cube + r.Surface));
            }
            return sb.ToString();
        }

        /// <summary>
        /// Plan 107: drop the primary from <paramref name="heightMetres"/> above the ground beside the pad, stage once
        /// (the chute), then step at <paramref name="dt"/> until landed or <paramref name="maxSeconds"/>, reporting
        /// radar altitude, surface speed and the chute's deploy state every <paramref name="everySeconds"/>, plus the
        /// surface speed when passing 100 m and 10 m radar altitude and at touchdown.
        /// </summary>
        public static string ChuteDescentReport(float heightMetres = 2500f, double maxSeconds = 600, double everySeconds = 10, double dt = 0.02)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host?.Session == null) return "no session";
            var session = host.Session;
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            if (!DropTest(heightMetres, 0f, 200f)) return "drop failed";
            SetControls(0, 0);
            RequestStage();
            var sb = new StringBuilder();
            var steps = (int)(maxSeconds / dt);
            var every = System.Math.Max(1, (int)System.Math.Round(everySeconds / dt));
            var passed100 = false;
            var passed10 = false;
            var lastSpeed = 0.0;
            // Plan 203: peak deceleration (from surface speed, step to step) and where it happened, for the opening jolt.
            var peakG = 0.0;
            var peakAt = "";
            for (var i = 0; i <= steps; i++)
            {
                if (i > 0)
                {
                    if (session.BuildFlightHudSnapshot() is { } before) lastSpeed = before.SurfaceSpeedMetresPerSecond;
                    session.Step(dt);
                }
                if (!(session.BuildFlightHudSnapshot() is { } hud)) return sb.Append("no hud").ToString();
                if (i > 0 && hud.RadarAltitudeMetres > 20) // above the touchdown, so contact does not count
                {
                    var g = (lastSpeed - hud.SurfaceSpeedMetresPerSecond) / dt / 9.81;
                    if (g > peakG)
                    {
                        peakG = g;
                        peakAt = string.Format(ci, "t={0:F2} alt {1:F0} m speed {2:F1} m/s", i * dt, hud.RadarAltitudeMetres, hud.SurfaceSpeedMetresPerSecond);
                    }
                }
                var alt = hud.RadarAltitudeMetres;
                if (!passed100 && alt < 100) { passed100 = true; sb.AppendLine(string.Format(ci, "  at 100 m: {0:F2} m/s", hud.SurfaceSpeedMetresPerSecond)); }
                if (!passed10 && alt < 10) { passed10 = true; sb.AppendLine(string.Format(ci, "  at 10 m: {0:F2} m/s", hud.SurfaceSpeedMetresPerSecond)); }
                if (i % every == 0)
                    sb.AppendLine(string.Format(ci, "t={0,6:F1} alt {1,8:F1} m  speed {2,7:F2} m/s  landed={3}", i * dt, alt, hud.SurfaceSpeedMetresPerSecond, Yes(session.IsLanded)));
                if (session.IsLanded || session.IsCrashed)
                {
                    sb.AppendLine(string.Format(ci, "peak deceleration {0:F2} g at {1}", peakG, peakAt));
                    sb.AppendLine(string.Format(ci, "landed declared t={0:F1} (after the contact dwell, so the speed then is ~0: {1:F2} m/s; read the 10 m line for touchdown speed), crashed={2}", i * dt, lastSpeed, Yes(session.IsCrashed)));
                    break;
                }
            }
            return sb.ToString();
        }

        /// <summary>
        /// Plan 099: <see cref="StepWarp"/> with a trace line every <paramref name="every"/> steps (and on any change of
        /// landed / pad-deck / flight mode): UT, distance from the pad, landed, resting on the pad, flight mode, the
        /// recorded facility surface radius and the contact decision. Finds the step a landed craft stops co-rotating.
        /// </summary>
        public static string WarpTrace(double simSeconds, double warpRate, int every = 100, double dt = 0.02)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host?.Session == null)
                return "no session";
            var session = host.Session;
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            var step = dt * warpRate;
            var steps = System.Math.Max(1, (int)System.Math.Round(simSeconds / step));
            var sb = new StringBuilder();
            sb.AppendLine("pad latch last cleared: " + (session.PadLatchClearReason ?? "never"));
            var sweepProbe = host.GetComponent<VesselCollisionProbe>() ?? Object.FindFirstObjectByType<VesselCollisionProbe>();
            sb.AppendLine("last facility sweep hit: " + (sweepProbe != null ? sweepProbe.LastSweepHitRecord ?? "none" : "no probe"));
            string last = null;
            for (var i = 0; i <= steps; i++)
            {
                if (i > 0)
                    session.Step(step, warpRate);
                var state = $"landed={Yes(session.IsLanded)} onPad={Yes(session.IsRestingOnPad)} mode={session.FlightMode} " +
                            $"facility={session.RestingFacilitySurfaceRadiusMetres.ToString("F1", ci)} [{session.LastContactDecision}]";
                if (i % every != 0 && i != steps && state == last)
                    continue;
                last = state;
                var pad = session.PrimaryDistanceToPadMetres;
                sb.AppendLine($"UT {session.UniversalTime.ToString("F1", ci)} pad {(pad.HasValue ? pad.Value.ToString("F2", ci) : "-")} m {state}");
            }
            return sb.ToString();
        }

        /// <summary>
        /// Time the contact solver over <paramref name="steps"/> session steps (plan 068 performance
        /// row): mean, max and 95th-percentile milliseconds per step, and the element count.
        /// </summary>
        public static string ProfileContactSolver(int steps = 500, double dt = 0.02)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host?.Session == null)
                return "no session";
            var s = host.Session;
            var samples = new System.Collections.Generic.List<double>(steps);
            for (var i = 0; i < steps; i++)
            {
                s.Step(dt);
                samples.Add(s.LastContactSolveMilliseconds);
            }

            samples.Sort();
            var mean = samples.Average();
            return $"contact solver over {steps} steps of {dt:F3} s, {s.ContactReadouts.Count} elements: " +
                   $"mean {mean:F4} ms, p95 {samples[(int)(steps * 0.95)]:F4} ms, max {samples[steps - 1]:F4} ms [{s.LastContactDecision}]";
        }

        /// <summary>
        /// Plan 088: step the sim at zero throttle for <paramref name="seconds"/> and report, every 0.5 s and
        /// at the end, tilt, roll, pitch, the CoM height above contact, loaded/total contacts, the landed and
        /// crashed flags, and the angle between the craft's forward and the runway strip (level, 0 = along it,
        /// 180 = facing back). Assumes one craft per play session (relaunching several leaves placeholders).
        /// </summary>
        public static string SettleReport(double seconds, double dt = 0.02)
        {
            if (!TryGround(out var session, out _))
                return "no session / no primary physics";

            var c0 = session.CurrentControls;
            session.SetControls(new Sim.Physics.FlightControls(
                0.0, c0.Attitude, c0.PitchRate, c0.YawRate, c0.RollRate,
                StageRequested: c0.StageRequested,
                TranslateRight: c0.TranslateRight, TranslateUp: c0.TranslateUp,
                TranslateForward: c0.TranslateForward, Brake: c0.Brake));

            var sb = new StringBuilder();
            var steps = System.Math.Max(1, (int)System.Math.Round(seconds / dt));
            var every = System.Math.Max(1, (int)System.Math.Round(0.5 / dt));
            for (var i = 0; i <= steps; i++)
            {
                if (i > 0)
                    session.Step(dt);
                if (i % every != 0 && i != steps)
                    continue;
                if (!TryGround(out _, out var g))
                    return sb.Append("lost the primary vessel").ToString();
                sb.AppendLine(SettleLine(session, g, i * dt));
            }

            var result = sb.ToString();
            Debug.Log("[Periapsis.Harness] SettleReport\n" + result);
            return result;
        }

        private static string SettleLine(Periapsis.Sim.Presentation.DemoFreePlaySession session, GroundReading g, double t)
        {
            var strip = double.NaN;
            if (session.TryPrimaryPhys(out _, out var body))
            {
                var threshold = Periapsis.Sim.Presentation.DemoFreePlaySession.ResolveRunwayBodyFixedPosition(body, session.ElevationSampler);
                var along = Periapsis.Sim.Presentation.DemoFreePlaySession.ResolveRunwayNoseBodyFixed(threshold);
                var alongLevel = along - g.RadialUp * Sim.Math.Vec3.Dot(along, g.RadialUp);
                var fwdLevel = g.ForwardBodyFixed - g.RadialUp * Sim.Math.Vec3.Dot(g.ForwardBodyFixed, g.RadialUp);
                if (alongLevel.SqrMagnitude > 1e-12 && fwdLevel.SqrMagnitude > 1e-12)
                    strip = AngleDeg(fwdLevel, alongLevel);
            }

            return $"t={t:F1}s tilt {g.TiltDeg:F2} roll {g.RollDeg:F2} pitch {g.PitchDeg:F2} " +
                   $"CoM {g.HeightAboveContact:F3} m above contact, loaded {session.LastContactSummary.LoadedContactCount}/{session.ContactReadouts.Count} " +
                   $"landed={Yes(session.IsLanded)} crashed={Yes(session.IsCrashed)} forward-vs-strip {strip:F1} deg";
        }

        // ── plan 089: thrust axis, control frame, takeoff and axis-response measurements ──

        /// <summary>A world direction as "(up, east, north)" components at the vessel, from the navball frame.</summary>
        private static string UpEastNorth(Sim.Math.Vec3 v, Periapsis.Sim.Presentation.NavReferenceFrame nav) =>
            $"(up {Sim.Math.Vec3.Dot(v, nav.Up):F3}, east {Sim.Math.Vec3.Dot(v, nav.Right):F3}, north {Sim.Math.Vec3.Dot(v, nav.Forward):F3})";

        private static string BodyVec(Sim.Math.Vec3 v) => $"({v.X:F3}, {v.Y:F3}, {v.Z:F3})";

        /// <summary>
        /// Plan 089: the vessel's frames in one line each. The control frame K (as the images of control +Z, +Y
        /// and +X in the body frame), the thrust axis in body terms and in world terms (up/east/north at the
        /// vessel), the control forward and up in world terms, and the navball heading, pitch and roll. A rocket
        /// reads K = identity and thrust up; an SPH plane on the runway reads thrust along its nose, pitch ~0.
        /// </summary>
        /// <summary>
        /// Plan 282: do the DRAWN control surfaces of the primary vessel move the way a real aircraft's do? Run with the Aeris 4A on the runway
        /// (<c>LaunchStock("Aeris 4A", "runway")</c>, after <c>UseSavesRoot(temp)</c>): full throttle with one stage request for <paramref name="accelerateSeconds"/>, then roll right,
        /// pitch nose-up and yaw right are each held for <paramref name="holdSeconds"/> through the shared input rules (the session is stepped synchronously, the parts posed with
        /// <c>RefreshNow</c>), each followed by a neutral gap. The Godot head's <c>surfaces</c> scenario is the same measurement: the oracle is read from the drawn meshes, not from the pose
        /// rule. A surface's trailing edge is the rearmost fifth of its drawn vertices at rest (its hinge transform's own rest rotation); where it moved, relative to the hinge origin, in the craft's own
        /// axes (right-handed body frame: nose = K z, up = K y, right = minus K x), says which way it pushes the air: the force change is minus that movement, the torque about the
        /// centre of mass (the root's origin) is <c>r x (-d)</c>. A command passes when the summed torque about the commanded axis has the commanded sign (roll right: about the
        /// nose; pitch up: about the right axis; yaw right: about minus up); roll also needs the right-most surface's trailing edge up and the left-most one's down.
        /// <paramref name="faultSide"/> ("right" or "left") turns that side's surfaces the wrong way on purpose, to show the check fails on a mirrored pair.
        /// </summary>
        public static string SurfacesReport(double accelerateSeconds = 12.0, double holdSeconds = 0.9, double dt = 0.02, string faultSide = null)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var session = host != null ? host.Session : null;
            var renderer = host != null ? host.GetComponent<PartVesselRenderer>() : null;
            if (session == null || renderer == null || host.LastFrame == null)
                return "no session / renderer";
            var rigs = renderer.SurfaceRigsOf(Periapsis.Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex);
            var children = renderer.GetVesselChildren(Periapsis.Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex);
            if (rigs == null || rigs.Count == 0 || children == null || children.Count == 0 || children[0] == null)
                return "no control-surface rigs on the primary vessel (launch the Aeris 4A: LaunchStock(\"Aeris 4A\", \"runway\"))";
            var root = children[0].transform.parent;
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            var sb = new StringBuilder();

            // Craft axes in the right-handed body frame, from the control frame. Drawn points go root-local, then to the body frame (the root's X is mirrored, BodyToRootLocal).
            var k = session.ControlFrame;
            var noseB = k.Rotate(Sim.Math.Vec3.UnitZ);
            var upB = k.Rotate(Sim.Math.Vec3.UnitY);
            var rightB = -1.0 * k.Rotate(Sim.Math.Vec3.UnitX);
            Sim.Math.Vec3 ToBody(Vector3 world)
            {
                var local = root.InverseTransformPoint(world);
                return new Sim.Math.Vec3(-local.x, local.y, local.z);
            }
            List<Sim.Math.Vec3> Vertices(Transform hinge)
            {
                var result = new List<Sim.Math.Vec3>();
                foreach (var mf in hinge.GetComponentsInChildren<MeshFilter>())
                {
                    if (mf.sharedMesh == null || !mf.gameObject.activeInHierarchy) continue;
                    foreach (var v in mf.sharedMesh.vertices)
                        result.Add(ToBody(mf.transform.TransformPoint(v)));
                }
                return result;
            }
            Sim.Math.Vec3 Mean(IEnumerable<Sim.Math.Vec3> points)
            {
                var sum = Sim.Math.Vec3.Zero; var n = 0;
                foreach (var p in points) { sum += p; n++; }
                return n == 0 ? Sim.Math.Vec3.Zero : sum / n;
            }
            void Pose()
            {
                var frame = session.CaptureFrame();
                renderer.RefreshNow(frame);
            }

            // Rest: each hinge transform at its own rest rotation.
            Pose();
            var rest = new Dictionary<int, (List<Sim.Math.Vec3> Vertices, List<int> Trailing, Sim.Math.Vec3 Origin)>();
            foreach (var pair in rigs)
            {
                var rig = pair.Value;
                var posed = rig.Transform.localRotation;
                rig.Transform.localRotation = rig.Rest;
                var vertices = Vertices(rig.Transform);
                var origin = ToBody(rig.Transform.position);
                rig.Transform.localRotation = posed;
                if (vertices.Count == 0) continue;
                var order = Enumerable.Range(0, vertices.Count).OrderBy(i => Sim.Math.Vec3.Dot(vertices[i], noseB)).ToList();
                rest[pair.Key] = (vertices, order.Take(System.Math.Max(3, vertices.Count / 5)).ToList(), origin);
            }
            sb.AppendLine($"surfaces: {rest.Count} drawn control surface(s) of {rigs.Count} rigs");

            var stage = true;
            void Fly(double seconds, bool rollKey, bool pitchUpKey, bool yawKey)
            {
                var steps = System.Math.Max(1, (int)System.Math.Round(seconds / dt));
                for (var i = 0; i < steps; i++)
                {
                    var keys = Periapsis.Sim.Presentation.FlightInputRules.Evaluate(new Periapsis.Sim.Presentation.FlightInputFrame
                    {
                        RollPositiveHeld = rollKey, PitchNoseUpHeld = pitchUpKey, YawPositiveHeld = yawKey,
                        DeltaTime = dt, PreviousThrottle = 1.0, CurrentWarp = 1.0,
                    });
                    var c = session.CurrentControls;
                    session.SetControls(new Sim.Physics.FlightControls(1.0, c.Attitude, keys.PitchRate, keys.YawRate, keys.RollRate, StageRequested: stage));
                    stage = false;
                    session.Step(dt);
                }
            }

            Fly(accelerateSeconds, false, false, false);
            var failed = false;
            foreach (var phase in new[] { "roll", "pitch", "yaw" })
            {
                Fly(holdSeconds, phase == "roll", phase == "pitch", phase == "yaw");
                Pose();
                var torque = Sim.Math.Vec3.Zero;
                double rightUp = double.NaN, leftUp = double.NaN, rightSide = double.NegativeInfinity, leftSide = double.PositiveInfinity;
                var moved = 0;
                var frameNow = host.LastFrame != null ? host.LastFrame : session.CaptureFrame();
                sb.AppendLine($"  {phase} held {holdSeconds:F1} s:");
                foreach (var pair in rest.OrderBy(p => p.Key))
                {
                    var rig = rigs[pair.Key];
                    var now = Vertices(rig.Transform);
                    var origin = ToBody(rig.Transform.position);
                    var (vertices, trailing, restOrigin) = pair.Value;
                    if (now.Count != vertices.Count) continue;
                    var d = (Mean(trailing.Select(i => now[i])) - origin) - (Mean(trailing.Select(i => vertices[i])) - restOrigin);
                    if (faultSide != null)
                    {
                        // The deliberate fault: this side's surfaces turned the wrong way (the movement negated).
                        var side = Sim.Math.Vec3.Dot(restOrigin, rightB);
                        if (faultSide == "right" ? side > 0.05 : side < -0.05) d = -1.0 * d;
                    }
                    var r = Mean(trailing.Select(i => vertices[i]));
                    var t = Sim.Math.Vec3.Cross(r, -1.0 * d);
                    var dUp = Sim.Math.Vec3.Dot(d, upB);
                    var didMove = d.Magnitude > 0.02;
                    var sideNow = Sim.Math.Vec3.Dot(restOrigin, rightB);
                    if (didMove)
                    {
                        moved++;
                        torque += t;
                        if (sideNow > rightSide) { rightSide = sideNow; rightUp = dUp; }
                        if (sideNow < leftSide) { leftSide = sideNow; leftUp = dUp; }
                    }
                    var partId = frameNow.Vessels[Periapsis.Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex].Parts[pair.Key].PartInstanceId ?? "";
                    session.ControlSurfaceDeflectionsRadians.TryGetValue(partId, out var sim);
                    sb.AppendLine(string.Format(ci,
                        "    {0} sim {1,6:F1} deg  at nose {2,5:F2} right {3,5:F2}  trailing edge moved: up {4,6:F3} right {5,6:F3} nose {6,6:F3} m {7}",
                        children[pair.Key].name, sim * 180.0 / System.Math.PI,
                        Sim.Math.Vec3.Dot(restOrigin, noseB), sideNow,
                        dUp, Sim.Math.Vec3.Dot(d, rightB), Sim.Math.Vec3.Dot(d, noseB), didMove ? "moved" : "-"));
                }
                var axisTorque = phase == "roll" ? Sim.Math.Vec3.Dot(torque, noseB)
                    : phase == "pitch" ? Sim.Math.Vec3.Dot(torque, rightB)
                    : -Sim.Math.Vec3.Dot(torque, upB);
                var pass = moved > 0 && axisTorque > 0.01;
                if (phase == "roll")
                    pass &= !double.IsNaN(rightUp) && !double.IsNaN(leftUp) && rightSide > leftSide + 0.5 && rightUp > 0.01 && leftUp < -0.01;
                failed |= !pass;
                sb.AppendLine(string.Format(ci, "    summed torque about the commanded axis {0:F3}  =>  {1}", axisTorque, pass ? "PASS" : "FAIL"));
                Fly(1.5, false, false, false);
            }
            sb.AppendLine(failed ? "RESULT: FAIL" : "RESULT: PASS");
            var text = sb.ToString();
            Debug.Log("[Periapsis.Harness] " + text);
            return text;
        }

        public static string FlightAxesReport()
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var session = host != null ? host.Session : null;
            if (session == null || !(session.BuildFlightHudSnapshot() is { } hud))
                return "no session / no flight snapshot";

            var k = session.ControlFrame;
            var attitude = session.EffectiveAttitude;
            var controlAttitude = session.ControlAttitude;
            var thrustBody = session.ThrustAxisBody;
            var thrustWorld = attitude.Rotate(thrustBody);
            var nav = hud.NavReference;

            var sb = new StringBuilder();
            sb.AppendLine($"K maps control +Z (nose) -> body {BodyVec(k.Rotate(Sim.Math.Vec3.UnitZ))}, " +
                          $"+Y (top) -> body {BodyVec(k.Rotate(Sim.Math.Vec3.UnitY))}, +X (right) -> body {BodyVec(k.Rotate(Sim.Math.Vec3.UnitX))}");
            sb.AppendLine($"thrust axis body {BodyVec(thrustBody)}, world {UpEastNorth(thrustWorld, nav)}");
            sb.AppendLine($"control forward world {UpEastNorth(controlAttitude.Rotate(Sim.Math.Vec3.UnitZ), nav)}, " +
                          $"control up world {UpEastNorth(controlAttitude.Rotate(Sim.Math.Vec3.UnitY), nav)}");
            sb.AppendLine($"navball heading {hud.HeadingDegrees:F1} pitch {hud.PitchDegrees:F1} roll {hud.RollDegrees:F1}");

            var result = sb.ToString();
            Debug.Log("[Periapsis.Harness] FlightAxesReport\n" + result);
            return result;
        }

        /// <summary>
        /// Plan 091: every intake of the primary vessel (area, intakeSpeed, air gathered per second in the air of the
        /// last powered step, its own tank amount and capacity), then the totals against the burning jets' air demand
        /// and the current jet thrust scale (velCurve, atmCurve, Mach, density ratio).
        /// </summary>
        public static string DescribeIntakes()
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var session = host != null ? host.Session : null;
            if (session == null)
                return "no session";

            var sb = new StringBuilder();
            var rows = session.IntakeReadouts();
            double production = 0, amount = 0, capacity = 0;
            foreach (var r in rows)
            {
                sb.AppendLine(
                    $"{r.PartName} [{r.PartInstanceId}] area {r.Area:F4} intakeSpeed {r.IntakeSpeed:F1} " +
                    $"gathers {r.UnitsPerSecond:F2} units/s, tank {r.TankAmount:F2}/{r.TankCapacity:F2}");
                production += r.UnitsPerSecond;
                amount += r.TankAmount;
                capacity += r.TankCapacity;
            }
            if (rows.Count == 0)
                sb.AppendLine("no intakes aboard");

            var air = session.LastAir;
            var jet = session.LastJet;
            var demand = session.LastJetAirDemandUnitsPerSecond;
            sb.AppendLine(
                $"totals: production {production:F2} units/s, jet air demand {demand:F2} units/s " +
                $"(ratio {(demand > 1e-9 ? production / demand : double.NaN):F2}), tanks {amount:F2}/{capacity:F2}");
            sb.AppendLine(
                $"air: density {air.Density:F4} kg/m3 (rho/rho0 {air.DensityRatio:F3}), airspeed {air.Airspeed:F1} m/s, Mach {air.Mach:F2}");
            sb.AppendLine(jet.IsJet
                ? $"jet scale {jet.Scale:F3} = velCurve {jet.VelFactor:F3} x atmCurve {jet.AtmFactor:F3}" +
                  (jet.UncappedScale - jet.Scale > 1e-6 ? $" (flow cap binds: product {jet.UncappedScale:F3} -> {jet.Scale:F3})" : "") + " " +
                  $"(Mach {jet.Mach:F2}, rho/rho0 {jet.DensityRatio:F3}); applied thrust {session.AppliedThrustNewtons / 1000.0:F1} kN"
                : "no jet engines active");

            var result = sb.ToString();
            Debug.Log("[Periapsis.Harness] DescribeIntakes\n" + result);
            return result;
        }

        /// <summary>
        /// Plan 091: hold full throttle with stability assist on (it nulls uncommanded rates and re-seats the hold while
        /// commanding) and fly toward <paramref name="pitchDegrees"/> on the control-frame navball pitch, stepping
        /// synchronously in 0.02 s steps for <paramref name="seconds"/>. The pitch command is 0.02 per degree of pitch
        /// error, clamped to [-0.5, 0.5] (positive input is nose down), and is zero while on the ground until airspeed
        /// exceeds 70 m/s. Every 2 s logs time, sea-level altitude, radar height,
        /// airspeed, Mach, navball pitch, applied thrust, jet scale, intake air supply and demand, LiquidFuel left, and
        /// the landed and crashed flags. Stops early on a crash. Ends with the maximum altitude and the altitude at which
        /// applied thrust first fell below half its sea-level value. Assumes one craft per play session, on the ground
        /// at the start.
        /// Plan 155: with <paramref name="raiseGearAt"/> above 0, the gear is toggled once (the G key) when radar height
        /// first passes that many metres, as a pilot would. Runway-launched planes start with it down; flying through
        /// Mach 1 with it down pitches the plane nose-down past its elevators (plan 155).
        /// </summary>
        public static string ClimbReport(double seconds, double pitchDegrees, double raiseGearAt = 0)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var session = host != null ? host.Session : null;
            if (session == null || !(session.BuildFlightHudSnapshot() is { } first))
                return "no session / no flight snapshot";

            const double dt = 0.02;
            const double groundPitchSpeed = 70.0;
            const double gainPerDegree = 0.02;
            const double maxPitchCommand = 0.5;
            var sb = new StringBuilder();
            var steps = System.Math.Max(1, (int)System.Math.Round(seconds / dt));
            var every = System.Math.Max(1, (int)System.Math.Round(2.0 / dt));
            var assistBefore = session.StabilityAssistEnabled;
            session.StabilityAssistEnabled = true;

            var maxAltitude = double.NegativeInfinity;
            var seaLevelThrustN = double.NaN;
            var fadeAltitude = double.NaN;
            var stopped = "";
            var gearRaised = false;
            for (var i = 0; i <= steps; i++)
            {
                if (!(session.BuildFlightHudSnapshot() is { } hud))
                {
                    stopped = "lost the flight snapshot";
                    break;
                }

                var altitude = hud.SeaLevelAltitudeMetres;
                maxAltitude = System.Math.Max(maxAltitude, altitude);
                var thrustN = session.AppliedThrustNewtons;
                if (double.IsNaN(seaLevelThrustN) && thrustN > 0)
                    seaLevelThrustN = thrustN;
                if (double.IsNaN(fadeAltitude) && !double.IsNaN(seaLevelThrustN) && thrustN < 0.5 * seaLevelThrustN)
                    fadeAltitude = altitude;

                if (i % every == 0 || i == steps)
                {
                    var fuel = session.PrimaryInventory?.PropellantMass("LiquidFuel") ?? double.NaN;
                    sb.AppendLine(
                        $"t={i * dt:F1}s alt {altitude:F0} m radar {hud.RadarAltitudeMetres:F0} m " +
                        $"airspeed {session.LastAir.Airspeed:F1} m/s Mach {session.LastAir.Mach:F2} pitch {hud.PitchDegrees:F1} " +
                        $"thrust {thrustN / 1000.0:F1} kN scale {session.LastJet.Scale:F3} " +
                        $"air supply {session.LastIntakeProductionUnitsPerSecond:F2} demand {session.LastJetAirDemandUnitsPerSecond:F2} units/s " +
                        $"modes {EngineModeSummary(session)} " +
                        $"LiquidFuel {fuel:F1} landed={Yes(session.IsLanded)} crashed={Yes(session.IsCrashed)}");
                }

                if (session.IsCrashed)
                {
                    stopped = "crashed";
                    break;
                }
                if (i == steps)
                    break;

                if (raiseGearAt > 0 && !gearRaised && !session.IsLanded && hud.RadarAltitudeMetres > raiseGearAt)
                {
                    gearRaised = true;
                    sb.AppendLine($"t={i * dt:F1}s radar {hud.RadarAltitudeMetres:F0} m: gear toggled ({session.ExecuteAction(Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex, null, Sim.Presentation.DemoFreePlaySession.ActionToggleGear) ?? "ok"})");
                }

                var pitchInput = 0.0;
                if (!session.IsLanded || session.LastAir.Airspeed > groundPitchSpeed)
                    pitchInput = System.Math.Max(-maxPitchCommand, System.Math.Min(maxPitchCommand, -gainPerDegree * (pitchDegrees - hud.PitchDegrees)));
                session.SetControls(WithRates(session.CurrentControls, 1.0, pitchInput, 0.0, 0.0));
                session.Step(dt);
            }

            session.StabilityAssistEnabled = assistBefore;
            session.SetControls(WithRates(session.CurrentControls, session.CurrentControls.Throttle, 0.0, 0.0, 0.0));
            if (stopped.Length > 0)
                sb.AppendLine("stopped early: " + stopped);
            sb.AppendLine($"max altitude {maxAltitude:F0} m");
            sb.AppendLine(double.IsNaN(fadeAltitude)
                ? $"thrust never fell below 50% of its first value ({seaLevelThrustN / 1000.0:F1} kN)"
                : $"thrust first fell below 50% of its first value ({seaLevelThrustN / 1000.0:F1} kN) at {fadeAltitude:F0} m");

            var result = sb.ToString();
            Debug.Log("[Periapsis.Harness] ClimbReport\n" + result);
            return result;
        }

        /// <summary>
        /// Plan 166: fly the primary (a runway-launched plane, staged, on the ground) up a flight-path angle, synchronously
        /// at 0.02 s, with a cascaded autopilot that stays gentle on the low-drag planes. Full throttle throughout, stability
        /// assist off while it commands (restored afterwards). Ground roll: no pitch input until 60 m/s, then pitch the nose
        /// to 8 degrees of navball pitch. Airborne: the outer loop turns the flight-path error into a target pitch rate
        /// (0.5 per second, clamped to +-5 deg/s, and lowered toward
        /// <paramref name="maxAoaDegrees"/> when the angle of attack exceeds it); the inner loop turns the pitch-rate
        /// error into the pitch input (0.1 per deg/s, positive input is nose down) scaled by q_ref over q (q_ref is the
        /// dynamic pressure at 100 m/s at sea level, scale clamped to 0.05..1) so authority does not grow with the square
        /// of airspeed. The measured pitch rate is the navball pitch change per step, low-passed. The gear is toggled once
        /// when radar height passes <paramref name="raiseGearAt"/>. A row every 2 s; stops on a crash. Summary: lift-off
        /// time and speed, max altitude, max |AoA|, final speed and AoA. Plan 186: with <paramref name="maxAirspeed"/> set
        /// (m/s), throttle is proportional on the airspeed error, full below the target and 0 at 10 % above it; NaN (the
        /// default) keeps full throttle. Each row shows the throttle.
        /// </summary>
        public static string FlightPathClimbReport(double seconds, double pathDegrees, double maxAoaDegrees = 8, double raiseGearAt = 20, double maxAirspeed = double.NaN)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var session = host != null ? host.Session : null;
            if (session == null || !(session.BuildFlightHudSnapshot() is { } first))
                return "no session / no flight snapshot";

            const double dt = 0.02;
            const double rotateSpeed = 60.0;
            const double rotatePitchDegrees = 8.0;
            const double groundGainPerDegree = 0.02;
            const double outerGain = 0.5;
            const double maxTargetRate = 5.0;
            const double innerGain = 0.1;
            const double qRef = 0.5 * 1.225 * 100.0 * 100.0;
            const double rateFilter = 0.1;
            var sb = new StringBuilder();
            var steps = System.Math.Max(1, (int)System.Math.Round(seconds / dt));
            var every = System.Math.Max(1, (int)System.Math.Round(2.0 / dt));
            var assistBefore = session.StabilityAssistEnabled;
            session.StabilityAssistEnabled = false;

            var maxAltitude = double.NegativeInfinity;
            var maxAbsAoa = 0.0;
            var liftoffTime = double.NaN;
            var liftoffSpeed = double.NaN;
            var everLanded = session.IsLanded;
            var airborne = !everLanded;
            var gearRaised = false;
            var stopped = "";
            var pitchRate = 0.0;
            var lastPitch = first.PitchDegrees;
            var pitchInput = 0.0;
            var gamma = 0.0;
            var aoa = 0.0;
            var q = 0.0;
            var finalSpeed = double.NaN;
            var finalAoa = double.NaN;
            var throttle = 1.0;
            for (var i = 0; i <= steps; i++)
            {
                if (!(session.BuildFlightHudSnapshot() is { } hud))
                {
                    stopped = "lost the flight snapshot";
                    break;
                }

                var airspeed = session.LastAir.Airspeed;
                finalSpeed = airspeed;
                // Plan 187: lift-off is the first not-landed step above 10 m/s after having been landed; a run that
                // never starts landed counts as airborne throughout.
                if (session.IsLanded)
                    everLanded = true;
                if (!airborne && everLanded && !session.IsLanded && airspeed > 10.0)
                {
                    airborne = true;
                    if (double.IsNaN(liftoffTime))
                    {
                        liftoffTime = i * dt;
                        liftoffSpeed = airspeed;
                    }
                }
                throttle = double.IsNaN(maxAirspeed)
                    ? 1.0
                    : System.Math.Max(0.0, System.Math.Min(1.0, (maxAirspeed * 1.1 - airspeed) / (maxAirspeed * 0.1)));
                q = 0.5 * session.LastAir.Density * airspeed * airspeed;
                maxAltitude = System.Math.Max(maxAltitude, hud.SeaLevelAltitudeMetres);
                var rawRate = (hud.PitchDegrees - lastPitch) / dt;
                lastPitch = hud.PitchDegrees;
                if (System.Math.Abs(rawRate) < 90.0)
                    pitchRate += rateFilter * (rawRate - pitchRate);

                gamma = double.NaN;
                aoa = double.NaN;
                if (session.TryPrimaryPhys(out var phys, out var body))
                {
                    var air = phys.Velocity - Sim.Frames.BodyFixedFrame.SurfaceVelocity(phys.Position, body.RotationPeriod);
                    if (air.Magnitude > 1.0)
                    {
                        var v = air.Normalized;
                        gamma = System.Math.Asin(System.Math.Clamp(Sim.Math.Vec3.Dot(v, phys.Position.Normalized), -1.0, 1.0)) * 180.0 / System.Math.PI;
                        var c = session.ControlAttitude;
                        var nose = c.Rotate(Sim.Math.Vec3.UnitZ);
                        var top = c.Rotate(Sim.Math.Vec3.UnitY);
                        aoa = System.Math.Atan2(-Sim.Math.Vec3.Dot(v, top), Sim.Math.Vec3.Dot(v, nose)) * 180.0 / System.Math.PI;
                        if (!session.IsLanded && airborne)
                            maxAbsAoa = System.Math.Max(maxAbsAoa, System.Math.Abs(aoa));
                    }
                }

                finalAoa = aoa;

                if (i % every == 0 || i == steps)
                {
                    sb.AppendLine(
                        $"t={i * dt:F1}s alt {hud.SeaLevelAltitudeMetres:F0} m radar {hud.RadarAltitudeMetres:F0} m " +
                        $"airspeed {airspeed:F1} m/s Mach {session.LastAir.Mach:F2} gamma {gamma:F1} pitch {hud.PitchDegrees:F1} " +
                        $"AoA {aoa:F1} q {q / 1000.0:F1} kPa thr {throttle:F2} pitch input {pitchInput:F3} thrust {session.AppliedThrustNewtons / 1000.0:F1} kN " +
                        $"landed={Yes(session.IsLanded)} crashed={Yes(session.IsCrashed)}");
                }

                if (session.IsCrashed)
                {
                    stopped = "crashed";
                    break;
                }
                if (i == steps)
                    break;

                if (raiseGearAt > 0 && !gearRaised && !session.IsLanded && hud.RadarAltitudeMetres > raiseGearAt)
                {
                    gearRaised = true;
                    sb.AppendLine($"t={i * dt:F1}s radar {hud.RadarAltitudeMetres:F0} m: gear toggled ({session.ExecuteAction(Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex, null, Sim.Presentation.DemoFreePlaySession.ActionToggleGear) ?? "ok"})");
                }

                if (session.IsLanded)
                {
                    pitchInput = airspeed < rotateSpeed
                        ? 0.0
                        : System.Math.Max(-0.5, System.Math.Min(0.5, -groundGainPerDegree * (rotatePitchDegrees - hud.PitchDegrees)));
                }
                else if (!double.IsNaN(gamma) && !double.IsNaN(aoa))
                {
                    var targetRate = System.Math.Max(-maxTargetRate, System.Math.Min(maxTargetRate, outerGain * (pathDegrees - gamma)));
                    if (aoa > maxAoaDegrees)
                        targetRate = System.Math.Min(targetRate, System.Math.Max(-maxTargetRate, outerGain * (maxAoaDegrees - aoa)));
                    var scale = System.Math.Max(0.05, System.Math.Min(1.0, qRef / System.Math.Max(q, 1.0)));
                    pitchInput = System.Math.Max(-1.0, System.Math.Min(1.0, -innerGain * (targetRate - pitchRate) * scale));
                }
                session.SetControls(WithRates(session.CurrentControls, throttle, pitchInput, 0.0, 0.0));
                session.Step(dt);
            }

            session.StabilityAssistEnabled = assistBefore;
            session.SetControls(WithRates(session.CurrentControls, session.CurrentControls.Throttle, 0.0, 0.0, 0.0));
            if (stopped.Length > 0)
                sb.AppendLine("stopped early: " + stopped);
            sb.AppendLine(double.IsNaN(liftoffTime)
                ? "never lifted off"
                : $"lift-off at t={liftoffTime:F1}s, {liftoffSpeed:F1} m/s");
            sb.AppendLine($"max altitude {maxAltitude:F0} m, max |AoA| airborne {maxAbsAoa:F1} deg, final speed {finalSpeed:F1} m/s, final AoA {finalAoa:F1} deg");

            var result = sb.ToString();
            Debug.Log("[Periapsis.Harness] FlightPathClimbReport\n" + result);
            return result;
        }

        /// <summary>
        /// Plan 230: hold <paramref name="altitudeMetres"/> (sea-level altitude) at full throttle for <paramref name="seconds"/>,
        /// synchronously at <paramref name="dt"/>, to find a plane's level top speed. Call after
        /// <see cref="PlaceAtAngleOfAttack"/>. Stability assist off while it commands (restored afterwards). Outer loop: target
        /// flight-path angle = clamp(0.02 deg/m * altitude error - 0.5 deg/(m/s) * vertical speed, +-5 deg); then the same
        /// cascade as <see cref="FlightPathClimbReport"/> (flight-path error to pitch rate, lowered toward an 8 degree AoA
        /// limit, low-passed measured pitch rate, pitch input scaled by q_ref over q). With <paramref name="gearUp"/> the gear is
        /// toggled once at the start (the G key, as FlightPathClimbReport does); the toggle's reply is reported, since the
        /// session exposes no gear-state readout. A row every 5 s: time, altitude, airspeed, Mach, AoA, thrust, drag (cube +
        /// induced, from the drag breakdown capture, which is switched on here and restored), intake air supply and demand.
        /// Stops on a crash. Summary: final speed, mean speed and max |altitude error| over the last 20 s, and whether speed
        /// is still rising (more than 2 m/s per 10 s), i.e. top speed not reached.
        /// </summary>
        public static string LevelFlightReport(double altitudeMetres, double seconds, bool gearUp = true, double dt = 0.02, double rowEvery = 5.0)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var session = host != null ? host.Session : null;
            if (session == null || !(session.BuildFlightHudSnapshot() is { } first))
                return "no session / no flight snapshot";

            const double heightGain = 0.02;
            const double verticalSpeedGain = 0.5;
            const double maxPathDegrees = 5.0;
            const double maxAoaDegrees = 8.0;
            const double outerGain = 0.5;
            const double maxTargetRate = 5.0;
            const double innerGain = 0.1;
            const double qRef = 0.5 * 1.225 * 100.0 * 100.0;
            const double rateFilter = 0.1;
            const double tailWindow = 20.0;
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            var steps = System.Math.Max(1, (int)System.Math.Round(seconds / dt));
            var every = System.Math.Max(1, (int)System.Math.Round(rowEvery / dt));
            var tailSteps = System.Math.Max(1, (int)System.Math.Round(tailWindow / dt));
            var assistBefore = session.StabilityAssistEnabled;
            var captureBefore = session.CaptureDragBreakdown;
            session.StabilityAssistEnabled = false;
            session.CaptureDragBreakdown = true;

            if (gearUp)
                sb.AppendLine($"t=0.0s gear toggled up ({session.ExecuteAction(Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex, null, Sim.Presentation.DemoFreePlaySession.ActionToggleGear) ?? "ok"})");

            var speeds = new System.Collections.Generic.List<double>();
            var errors = new System.Collections.Generic.List<double>();
            var stopped = "";
            var pitchRate = 0.0;
            var lastPitch = first.PitchDegrees;
            var pitchInput = 0.0;
            var pitchTrim = 0.0;
            const double trimGain = 0.3;
            var targetPath = 0.0;
            var gamma = double.NaN;
            var aoa = double.NaN;
            var lastIndex = 0;
            for (var i = 0; i <= steps; i++)
            {
                lastIndex = i;
                if (!(session.BuildFlightHudSnapshot() is { } hud))
                {
                    stopped = "lost the flight snapshot";
                    break;
                }

                var airspeed = session.LastAir.Airspeed;
                var altitude = hud.SeaLevelAltitudeMetres;
                speeds.Add(airspeed);
                errors.Add(altitude - altitudeMetres);
                var q = 0.5 * session.LastAir.Density * airspeed * airspeed;
                var rawRate = (hud.PitchDegrees - lastPitch) / dt;
                lastPitch = hud.PitchDegrees;
                if (System.Math.Abs(rawRate) < 90.0)
                    pitchRate += rateFilter * (rawRate - pitchRate);

                gamma = double.NaN;
                aoa = double.NaN;
                var verticalSpeed = 0.0;
                if (session.TryPrimaryPhys(out var phys, out var body))
                {
                    var up = phys.Position.Normalized;
                    var air = phys.Velocity - Sim.Frames.BodyFixedFrame.SurfaceVelocity(phys.Position, body.RotationPeriod);
                    verticalSpeed = Sim.Math.Vec3.Dot(phys.Velocity, up);
                    if (air.Magnitude > 1.0)
                    {
                        var v = air.Normalized;
                        gamma = System.Math.Asin(System.Math.Clamp(Sim.Math.Vec3.Dot(v, up), -1.0, 1.0)) * 180.0 / System.Math.PI;
                        var c = session.ControlAttitude;
                        var nose = c.Rotate(Sim.Math.Vec3.UnitZ);
                        var top = c.Rotate(Sim.Math.Vec3.UnitY);
                        aoa = System.Math.Atan2(-Sim.Math.Vec3.Dot(v, top), Sim.Math.Vec3.Dot(v, nose)) * 180.0 / System.Math.PI;
                    }
                }

                if (i % every == 0 || i == steps)
                {
                    double drag = 0;
                    foreach (var p in session.LastDragBreakdown)
                        drag += p.CubeDragNewtons + p.InducedDragNewtons;
                    sb.AppendLine(string.Format(ci,
                        "t={0:F1}s alt {1:F0} m (err {2:+0;-0;0}) vs {3:F1} m/s airspeed {4:F1} m/s Mach {5:F2} AoA {6:F1} path target {7:F1} thrust {8:F1} kN drag {9:F1} kN " +
                        "air supply {10:F2} demand {11:F2} units/s pitch input {13:F3} trim {14:F3} pitch rate {15:F2} deg/s crashed={12}",
                        i * dt, altitude, altitude - altitudeMetres, verticalSpeed, airspeed, session.LastAir.Mach, aoa, targetPath,
                        session.AppliedThrustNewtons / 1000.0, drag / 1000.0,
                        session.LastIntakeProductionUnitsPerSecond, session.LastJetAirDemandUnitsPerSecond, Yes(session.IsCrashed),
                        pitchInput, pitchTrim, pitchRate));
                }

                if (session.IsCrashed)
                {
                    stopped = "crashed";
                    break;
                }
                if (i == steps)
                    break;

                if (!double.IsNaN(gamma) && !double.IsNaN(aoa))
                {
                    targetPath = System.Math.Max(-maxPathDegrees, System.Math.Min(maxPathDegrees,
                        heightGain * (altitudeMetres - altitude) - verticalSpeedGain * verticalSpeed));
                    var targetRate = System.Math.Max(-maxTargetRate, System.Math.Min(maxTargetRate, outerGain * (targetPath - gamma)));
                    if (aoa > maxAoaDegrees)
                        targetRate = System.Math.Min(targetRate, System.Math.Max(-maxTargetRate, outerGain * (maxAoaDegrees - aoa)));
                    var scale = System.Math.Max(0.05, System.Math.Min(1.0, qRef / System.Math.Max(q, 1.0)));
                    // Integral trim: at high q the airframe needs a steady pitch input a proportional loop cannot hold.
                    pitchTrim = System.Math.Max(-1.0, System.Math.Min(1.0, pitchTrim - trimGain * (targetRate - pitchRate) * scale * dt));
                    pitchInput = System.Math.Max(-1.0, System.Math.Min(1.0, pitchTrim - innerGain * (targetRate - pitchRate) * scale));
                }
                session.SetControls(WithRates(session.CurrentControls, 1.0, pitchInput, 0.0, 0.0));
                session.Step(dt);
            }

            session.StabilityAssistEnabled = assistBefore;
            session.CaptureDragBreakdown = captureBefore;
            session.SetControls(WithRates(session.CurrentControls, session.CurrentControls.Throttle, 0.0, 0.0, 0.0));
            if (stopped.Length > 0)
                sb.AppendLine("stopped early: " + stopped);

            var n = speeds.Count;
            if (n > 0)
            {
                var from = System.Math.Max(0, n - tailSteps);
                double sum = 0, maxErr = 0;
                for (var k = from; k < n; k++)
                {
                    sum += speeds[k];
                    maxErr = System.Math.Max(maxErr, System.Math.Abs(errors[k]));
                }
                var tenSteps = (int)System.Math.Round(10.0 / dt);
                var rise = n > tenSteps ? speeds[n - 1] - speeds[n - 1 - tenSteps] : double.NaN;
                var rising = !double.IsNaN(rise) && rise > 2.0;
                sb.AppendLine(string.Format(ci,
                    "final speed {0:F1} m/s at t={1:F1}s; last {2:F0} s: mean speed {3:F1} m/s, max |altitude error| {4:F1} m; speed change over the last 10 s {5:F1} m/s ({6})",
                    speeds[n - 1], lastIndex * dt, (n - from) * dt, sum / (n - from), maxErr, rise,
                    rising ? "still rising: top speed not reached" : "settled: top speed reached"));
            }

            var result = sb.ToString();
            Debug.Log("[Periapsis.Harness] LevelFlightReport\n" + result);
            return result;
        }

        /// <summary>
        /// Plan 128: fly the launched rocket from the pad to orbit through the real flight path, synchronously at 0.02 s,
        /// and report. Throttle 1 and stability assist on; stage until an engine burns; at <paramref name="turnStartSpeed"/>
        /// airspeed tilt the control frame <paramref name="kickDegrees"/> from local up toward the spin direction (minimal
        /// rotation, so no roll) and hold that attitude until the velocity has followed it (or 25 s), then hold prograde;
        /// auto-stage (no engine burning, or applied thrust below 75 % of its peak since the last stage, at least 1 s apart,
        /// only while a stage with an engine or decoupler remains); cut throttle at the target apoapsis (trimming it back on
        /// in the air while drag pulls the apoapsis under the target); coast on prograde to 20 s before apoapsis; burn
        /// prograde until the periapsis passes target minus 10 km or the fuel is gone. Launch first (stock rocket on the pad);
        /// this method does not launch. The orbit comes from the physics state (vis-viva), not the rails elements.
        /// Report: a row every 10 s, events (stages, flame-outs, lost parts, overheats, impacts), peaks, the final orbit,
        /// propellant left, a thrust over mass Δv estimate and the outcome.
        /// </summary>
        public static string AscentToOrbitReport(double targetApoapsisMetres = 80000, double turnStartSpeed = 80,
            double kickDegrees = 10, double maxSeconds = 900)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var session = host != null ? host.Session : null;
            if (session == null || !session.TryPrimaryPhys(out var start, out var body))
                return "no session / no primary physics";

            const double dt = 0.02;
            const double stageGap = 1.0;
            const double thrustDropFraction = 0.75;
            const double reportEvery = 10.0;
            const double coastLeadSeconds = 20.0;
            const double kickFollowDegrees = 1.5;
            const double kickFollowTimeout = 25.0;
            const double gravityStandard = 9.80665;
            var radius = body.EquatorialRadius ?? 0.0;
            var mu = body.Mu;
            var atmosphereTop = body.AtmosphereTopAltitude ?? 0.0;
            var maxSteps = (int)System.Math.Round(maxSeconds / dt);
            var sb = new StringBuilder();
            sb.AppendLine($"AscentToOrbitReport target Ap {targetApoapsisMetres / 1000:F0} km, turn at {turnStartSpeed:F0} m/s, kick {kickDegrees:F1} deg, limit {maxSeconds:F0} s");

            double t = 0;
            string outcomeNote = null;
            var timedOut = false;

            // --- 1. Lift-off: throttle 1, assist on (hold the current attitude), stage until an engine burns.
            session.StabilityAssistEnabled = true;
            session.StabilityHoldMode = Sim.Physics.StabilityHoldMode.Current;
            SetAscentControls(session, 1.0, false);
            // Plan 136: an engine burning is not enough. Some stacks light the core first and the boosters and clamp release
            // on the next stage (the Z-MAP kit sat on the pad with 168 kN against its weight). Press until the burning
            // thrust beats the weight.
            for (var press = 1; press <= 6 && !AscentCanLift(session); press++)
            {
                var partsBefore = PrimaryPartCount(session);
                SetAscentControls(session, 1.0, true);
                session.Step(dt);
                t += dt;
                for (var i = 0; i < 25; i++)
                {
                    SetAscentControls(session, 1.0, false);
                    session.Step(dt);
                    t += dt;
                }
                sb.AppendLine($"  t={t:F1} s lift-off stage press {press}: parts {partsBefore} -> {PrimaryPartCount(session)}, " +
                              $"counter {session.CurrentStage}, engines burning {session.BurningEnginePartIds.Count}");
            }
            if (session.BurningEnginePartIds.Count <= 0)
            {
                SetAscentControls(session, 0.0, false);
                sb.AppendLine("outcome: no engine lit after 6 stage presses");
                return sb.ToString();
            }

            var phase = 0; // 0 climb, 1 coast, 2 circularise
            var kicked = false;
            var holdPrograde = false;
            double kickAt = 0;
            var trimming = false;
            var airborne = false;
            double lastStageAt = t - 1000.0;
            // Plan 128 review: an engine needs a moment to light after the throttle comes up from 0, so "no engine
            // burning" right then meant nothing and staged away a stage that still had fuel.
            double throttleUpAt = t - 1000.0;
            var noEffectPresses = 0;
            var stagedOnce = false;
            var throttleWasUp = false;
            double peakThrust = 0;
            double noEngineSince = -1;
            string stageWhy = null;
            var partsBeforeStage = 0;
            double peakQ = 0, peakG = 0, peakHot = 0, dvUsed = 0;
            double nextReport = t;
            var previousBurning = new HashSet<string>(session.BurningEnginePartIds);
            var previousParts = PrimaryPartCount(session);
            var lastOverheat = session.LastOverheat is { } o0 ? o0.Time : double.NaN;
            var lastImpact = session.LastImpact is { } i0 ? i0.Time : double.NaN;
            var previousVelocity = start.Velocity;
            var previousUt = start.UniversalTime;
            var havePrevious = false;
            var finished = false;
            double lastMaxThrust = 0;
            double circMinSpread = double.PositiveInfinity;
            double circStartedAt = 0;

            for (var step = 0; step < maxSteps && !finished; step++)
            {
                if (!session.TryPrimaryPhys(out var ph, out _))
                {
                    outcomeNote = "lost the primary vessel";
                    break;
                }
                var pos = ph.Position;
                var vel = ph.Velocity;
                var r = pos.Magnitude;
                var altitude = r - radius;
                var surfaceVelocity = vel - Sim.Frames.BodyFixedFrame.SurfaceVelocity(pos, body.RotationPeriod);
                var airspeed = surfaceVelocity.Magnitude;
                var orbit = AscentOrbit(pos, vel, mu, radius);
                var radialSpeed = Sim.Math.Vec3.Dot(pos, vel) / System.Math.Max(r, 1.0);
                var thrust = session.AppliedThrustNewtons;
                var burning = session.BurningEnginePartIds.Count;
                if (altitude > 200) airborne = true;
                if (session.ThrustForceNewtons > 1000.0) lastMaxThrust = session.ThrustForceNewtons;

                // Peaks. Proper acceleration = change of inertial velocity plus gravity, skipped just after a stage.
                var dynamicPressure = 0.5 * session.LastAir.Density * session.LastAir.Airspeed * session.LastAir.Airspeed;
                peakQ = System.Math.Max(peakQ, dynamicPressure);
                peakHot = System.Math.Max(peakHot, session.HottestThermalRatio);
                var dUt = ph.UniversalTime - previousUt;
                if (havePrevious && dUt > 1e-6)
                {
                    var proper = (vel - previousVelocity) * (1.0 / dUt) + pos * (mu / (r * r * r));
                    if (t - lastStageAt > 0.5)
                        peakG = System.Math.Max(peakG, proper.Magnitude / gravityStandard);
                    if (ph.Mass > 1e-6)
                        dvUsed += thrust / ph.Mass * dUt;
                }
                previousVelocity = vel;
                previousUt = ph.UniversalTime;
                havePrevious = true;

                // Events.
                var burningNow = new HashSet<string>(session.BurningEnginePartIds);
                var stoppedIds = new List<string>();
                foreach (var id in previousBurning)
                    if (!burningNow.Contains(id)) stoppedIds.Add(id);
                if (stoppedIds.Count > 0)
                {
                    var appliedThrottle = session.CurrentControls.Throttle;
                    var label = t - lastStageAt < 2.0 ? "engine stopped at a stage: "
                        : appliedThrottle <= 0.01 ? "engine shut down (throttle 0): " : "FLAME-OUT: ";
                    sb.AppendLine($"  t={t:F1} s alt {altitude / 1000:F1} km: " + label + string.Join(", ", stoppedIds));
                }
                previousBurning = burningNow;
                var partsNow = PrimaryPartCount(session);
                if (partsNow != previousParts && t - lastStageAt >= 2.0)
                    sb.AppendLine($"  t={t:F1} s alt {altitude / 1000:F1} km speed {airspeed:F0} m/s: PARTS LOST, parts {previousParts} -> {partsNow}");
                previousParts = partsNow;
                if (session.LastOverheat is { } o && !(System.Math.Abs(o.Time - lastOverheat) <= 1e-9))
                {
                    lastOverheat = o.Time;
                    sb.AppendLine($"  t={t:F1} s alt {altitude / 1000:F1} km speed {airspeed:F0} m/s: OVERHEAT {o.Message}");
                }
                if (session.LastImpact is { } im && !(System.Math.Abs(im.Time - lastImpact) <= 1e-9))
                {
                    lastImpact = im.Time;
                    sb.AppendLine($"  t={t:F1} s alt {altitude / 1000:F1} km speed {airspeed:F0} m/s: IMPACT {im.FormattedMessage}");
                }

                // Report row.
                if (t >= nextReport)
                {
                    nextReport += reportEvery;
                    var pitch = session.BuildFlightHudSnapshot() is { } hud ? hud.PitchDegrees : double.NaN;
                    var hottest = session.ThermalReadouts.Count > 0 ? session.ThermalReadouts[0] : default;
                    sb.AppendLine($"t={t:F0} s [{(phase == 0 ? "climb" : phase == 1 ? "coast" : "circ")}] alt {altitude / 1000:F1} km " +
                                  $"airspeed {airspeed:F0} m/s pitch {pitch:F1} Ap {FormatApsis(orbit.Apoapsis)} Pe {FormatApsis(orbit.Periapsis)} " +
                                  $"stage {session.CurrentStage} thrust {thrust / 1000.0:F1} kN q {dynamicPressure / 1000.0:F2} kPa " +
                                  $"hottest {session.HottestThermalRatio:P0} ({hottest.Title} {hottest.Kelvin:F0} K, exposed {hottest.ExposedArea:F2} m2) parts {partsNow}");
                }

                // --- 2. Kick, then 5. phases.
                var throttle = session.CurrentControls.Throttle;
                if (phase == 0)
                {
                    throttle = 1.0;
                    if (!kicked && airspeed >= turnStartSpeed)
                    {
                        var up = pos.Normalized;
                        var east = Sim.Math.Vec3.Cross(Sim.Math.Vec3.UnitZ, up);
                        east = east.SqrMagnitude > 1e-12 ? east.Normalized : Sim.Math.Vec3.UnitX;
                        var k = kickDegrees * System.Math.PI / 180.0;
                        var wanted = up * System.Math.Cos(k) + east * System.Math.Sin(k);
                        var noseNow = session.ControlAttitude.Rotate(Sim.Math.Vec3.UnitZ);
                        session.SetPrimaryAttitude((FromTo(noseNow, wanted) * session.EffectiveAttitude).Normalized);
                        kicked = true;
                        kickAt = t;
                        sb.AppendLine($"  t={t:F1} s alt {altitude / 1000:F1} km airspeed {airspeed:F0} m/s: kick {kickDegrees:F1} deg from up toward the spin direction");
                    }
                    if (kicked && !holdPrograde && airspeed > 1.0)
                    {
                        var nose = session.ControlAttitude.Rotate(Sim.Math.Vec3.UnitZ);
                        var off = AngleDeg(nose, surfaceVelocity);
                        if (off < kickFollowDegrees || t - kickAt > kickFollowTimeout)
                        {
                            session.StabilityHoldMode = Sim.Physics.StabilityHoldMode.Prograde;
                            holdPrograde = true;
                            sb.AppendLine($"  t={t:F1} s hold prograde (nose {off:F1} deg off the velocity)");
                        }
                    }
                    if (orbit.Apoapsis >= targetApoapsisMetres)
                    {
                        throttle = 0.0;
                        phase = 1;
                        if (!holdPrograde)
                        {
                            session.StabilityHoldMode = Sim.Physics.StabilityHoldMode.Prograde;
                            holdPrograde = true;
                        }
                        sb.AppendLine($"  t={t:F1} s apoapsis {orbit.Apoapsis / 1000:F1} km reached at alt {altitude / 1000:F1} km: throttle 0, coast");
                    }
                }
                else if (phase == 1)
                {
                    // Drag pulls the apoapsis down while still in the air: burn a little more when it falls under the target.
                    var inAir = session.LastAir.Density > 1e-5 && altitude < atmosphereTop;
                    // Plan 133: a 2 km margin; at 500 m a high-thrust craft that reached the target low (ComSat Lx at 24 km)
                    // toggled a trim burn every 0.3 s for minutes.
                    if (inAir && orbit.Apoapsis < targetApoapsisMetres - 2000.0) trimming = true;
                    if (!inAir || orbit.Apoapsis >= targetApoapsisMetres) trimming = false;
                    if (trimming != (throttle > 0.5))
                        sb.AppendLine($"  t={t:F1} s alt {altitude / 1000:F1} km: " + (trimming ? "trim burn on (Ap " + FormatApsis(orbit.Apoapsis) + ")" : "trim burn off"));
                    throttle = trimming ? 1.0 : 0.0;
                    // Needed delta-v: circular speed at the apoapsis radius minus the speed there (vis-viva). Burn time from
                    // the current max thrust and mass (a mid-burn stage is not modelled). Start at half the burn time before Ap.
                    var rAp = orbit.Apoapsis + radius;
                    var semiMajor = (rAp + orbit.Periapsis + radius) / 2.0;
                    var speedAtAp = System.Math.Sqrt(System.Math.Max(0.0, mu * (2.0 / rAp - 1.0 / semiMajor)));
                    var plannedDv = System.Math.Max(0.0, System.Math.Sqrt(mu / rAp) - speedAtAp);
                    var maxThrust = lastMaxThrust;
                    // Plan 140: the session's per-stage burn estimate (the burn bar's) knows a nearly empty stage hands over
                    // to a weaker one; the last thrust seen did not, and Science Jr started its burn far too late.
                    var burnSeconds = session.EstimateBurnDurationSeconds(plannedDv)
                        ?? (maxThrust > 1000.0 && ph.Mass > 1e-6 ? plannedDv * ph.Mass / maxThrust : 2.0 * coastLeadSeconds);
                    if (!trimming && !double.IsInfinity(orbit.Apoapsis) && (orbit.TimeToApoapsis <= burnSeconds / 2.0 || radialSpeed < 0))
                    {
                        phase = 2;
                        throttle = 1.0;
                        circMinSpread = double.PositiveInfinity;
                        circStartedAt = t;
                        session.StabilityHoldMode = Sim.Physics.StabilityHoldMode.Current; // the burn is steered horizontally
                        sb.AppendLine($"  t={t:F1} s alt {altitude / 1000:F1} km: circularise burn, planned dv {plannedDv:F0} m/s, burn {burnSeconds:F0} s " +
                                      $"(max thrust {maxThrust / 1000.0:F0} kN, mass {ph.Mass:F0}), {orbit.TimeToApoapsis:F0} s to apoapsis, Ap {FormatApsis(orbit.Apoapsis)} Pe {FormatApsis(orbit.Periapsis)}");
                    }
                }
                else
                {
                    throttle = 1.0;
                    // Harness steering (plan 128 review): burn along the horizontal, not prograde. A low-thrust upper stage
                    // starts its burn long before apoapsis while prograde still points up, and burning there ran the
                    // orbit to escape. The attitude is set directly each step, a test pilot's cheat, not a game mode.
                    var upNow = ph.Position.Normalized;
                    var vNow = ph.Velocity;
                    var horizontal = vNow - upNow * Sim.Math.Vec3.Dot(vNow, upNow);
                    if (horizontal.Magnitude > 1.0)
                    {
                        var wantNose = horizontal.Normalized;
                        // Plan 140: a weak upper stage that starts low and slow sinks while it burns flat (Science Jr fell from
                        // 79 km back into the air). While falling with the periapsis still in the air, pitch up 0.5 deg per
                        // m/s of sink, at most 45 deg.
                        var sink = -Sim.Math.Vec3.Dot(vNow, upNow);
                        if (sink > 0.0 && orbit.Periapsis < atmosphereTop)
                        {
                            var pitchUp = System.Math.Min(45.0, 0.5 * sink) * System.Math.PI / 180.0;
                            wantNose = (wantNose * System.Math.Cos(pitchUp) + upNow * System.Math.Sin(pitchUp)).Normalized;
                        }
                        var noseNow = session.ControlAttitude.Rotate(Sim.Math.Vec3.UnitZ);
                        session.SetPrimaryAttitude((FromTo(noseNow, wantNose) * session.EffectiveAttitude).Normalized);
                    }
                    var spread = orbit.Apoapsis - orbit.Periapsis;
                    var stopReason = "";
                    // Plan 133: a near-circular orbit still inside the air is not done (the GDLV3 stopped at 80.7 x 67.7 km).
                    if (orbit.Eccentricity < 0.01 && orbit.Periapsis > atmosphereTop + 1000.0) stopReason = "e under 0.01";
                    else if (orbit.Eccentricity >= 1.0 || orbit.Apoapsis > targetApoapsisMetres + 500000.0)
                        stopReason = "orbit running away (e " + orbit.Eccentricity.ToString("F3") + ")";
                    else if (orbit.Periapsis >= targetApoapsisMetres - 10000.0 && orbit.Apoapsis > targetApoapsisMetres + 20000.0)
                        stopReason = "Pe at target minus 10 km with Ap over target plus 20 km";
                    // Growing spread only means "past circular" once the periapsis is up at the target: from a steep
                    // ascent the spread first shrinks and then grows again while the periapsis is still underground.
                    else if (t - circStartedAt > 3.0 && orbit.Periapsis >= targetApoapsisMetres - 10000.0
                             && spread > circMinSpread + 500.0) stopReason = "Ap minus Pe is growing again";
                    circMinSpread = System.Math.Min(circMinSpread, spread);
                    if (stopReason.Length > 0)
                    {
                        throttle = 0.0;
                        finished = true;
                        sb.AppendLine($"  t={t:F1} s circularise done ({stopReason}): Ap {FormatApsis(orbit.Apoapsis)} Pe {FormatApsis(orbit.Periapsis)} e {orbit.Eccentricity:F4}");
                    }
                }

                // --- 3. Auto-stage (only with the throttle up).
                var stage = false;
                if (throttle > 0.5 && !throttleWasUp)
                    throttleUpAt = t;
                throttleWasUp = throttle > 0.5;
                if (throttle > 0.5)
                {
                    peakThrust = System.Math.Max(peakThrust, thrust);
                    var want = "";
                    if (t - lastStageAt >= stageGap)
                    {
                        if (burning <= 0 && t - throttleUpAt >= 1.0) want = "no engine burning";
                        else if (peakThrust > 0 && thrust < thrustDropFraction * peakThrust)
                            want = $"thrust {thrust / 1000.0:F0} kN fell under {thrustDropFraction:P0} of its {peakThrust / 1000.0:F0} kN peak";
                    }
                    // Plan 133: a press that changed nothing (no part dropped, nothing lit) counts; after two such presses
                    // the stack is spent, so stop pressing (ComSat Lx pressed every second all the way to the ground).
                    if (stagedOnce && t - lastStageAt >= stageGap && t - lastStageAt < stageGap + dt * 1.5)
                        noEffectPresses = partsNow == partsBeforeStage && burning <= 0 ? noEffectPresses + 1 : 0;
                    if (want.Length > 0)
                    {
                        if (noEffectPresses < 2 && AscentStageAvailable(session))
                        {
                            stagedOnce = true;
                            stage = true;
                            stageWhy = want;
                            partsBeforeStage = partsNow;
                            lastStageAt = t;
                            peakThrust = 0;
                            noEngineSince = -1;
                        }
                        else if (burning <= 0)
                        {
                            if (noEngineSince < 0) noEngineSince = t;
                            if (t - noEngineSince > 1.5)
                            {
                                outcomeNote = $"out of fuel and stages at t={t:F0} s in the {(phase == 0 ? "climb" : "circularise burn")}";
                                throttle = 0.0;
                                finished = true;
                            }
                        }
                    }
                    if (burning > 0) noEngineSince = -1;
                }
                else
                {
                    peakThrust = 0;
                    noEngineSince = -1;
                }

                SetAscentControls(session, throttle, stage);
                session.Step(dt);
                t += dt;

                if (stageWhy != null && stage)
                {
                    sb.AppendLine($"  t={t:F1} s alt {altitude / 1000:F1} km speed {airspeed:F0} m/s: STAGE ({stageWhy}): parts {partsBeforeStage} -> " +
                                  $"{PrimaryPartCount(session)}, counter {session.CurrentStage}");
                    stageWhy = null;
                }
                if (session.IsCrashed)
                {
                    outcomeNote = $"crashed at t={t:F1} s";
                    break;
                }
                if (airborne && session.IsLanded && t > 15.0)
                {
                    outcomeNote = $"fell back and landed at t={t:F1} s";
                    break;
                }
                if (step == maxSteps - 1 && !finished) timedOut = true;
            }

            SetAscentControls(session, 0.0, false);

            // --- 6. Final report.
            var crashed = session.IsCrashed;
            var finalOrbit = session.TryPrimaryPhys(out var end, out _)
                ? AscentOrbit(end.Position, end.Velocity, mu, radius)
                : (Apoapsis: double.NaN, Periapsis: double.NaN, Eccentricity: double.NaN, TimeToApoapsis: double.NaN);
            var inventory = session.PrimaryInventory;
            string outcome;
            if (crashed) outcome = "crashed";
            else if (finalOrbit.Eccentricity < 1.0 && finalOrbit.Periapsis > atmosphereTop) outcome = "orbit";
            else if (timedOut) outcome = "time up";
            else outcome = "sub-orbital";
            sb.AppendLine($"peaks: max Q {peakQ / 1000.0:F2} kPa, max {peakG:F2} g, hottest part ratio {peakHot:P0}");
            sb.AppendLine($"final orbit: Ap {FormatApsis(finalOrbit.Apoapsis)} Pe {FormatApsis(finalOrbit.Periapsis)} e {finalOrbit.Eccentricity:F4}, " +
                          $"atmosphere top {atmosphereTop / 1000:F0} km");
            sb.AppendLine($"propellant left: LiquidFuel {(inventory?.PropellantMass("LiquidFuel") ?? double.NaN):F1} kg, " +
                          $"Oxidizer {(inventory?.PropellantMass("Oxidizer") ?? double.NaN):F1} kg, " +
                          $"SolidFuel {(inventory?.PropellantMass("SolidFuel") ?? double.NaN):F1} kg; " +
                          $"delta-v used (thrust over mass, no drag or gravity loss split) {dvUsed:F0} m/s; elapsed {t:F1} s; parts now {PrimaryPartCount(session)}");
            if (outcomeNote != null)
                sb.AppendLine("note: " + outcomeNote);
            sb.AppendLine("outcome: " + outcome);

            var result = sb.ToString();
            Debug.Log("[Periapsis.Harness] AscentToOrbitReport\n" + result);
            return result;
        }

        /// <summary>
        /// Plan 158: the body under the primary, for picking a powered-landing test: id, name, radius, surface gravity and
        /// whether it has an atmosphere, plus the current altitude.
        /// </summary>
        public static string DescribeBodyBelow()
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var session = host != null ? host.Session : null;
            if (session == null || !session.TryPrimaryPhys(out var phys, out var body))
                return "no session / no primary physics";
            var radius = body.EquatorialRadius ?? 0.0;
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            var atmosphereTop = body.AtmosphereTopAltitude ?? 0.0;
            var gravity = radius > 0.0 ? body.Mu / (radius * radius) : double.NaN;
            return string.Format(ci,
                "body {0} (id {1}): radius {2:F0} m, surface gravity {3:F3} m/s2, atmosphere {4}{5}, craft altitude {6:F0} m",
                body.Name ?? "(unnamed)", body.Id, radius, gravity, Yes(atmosphereTop > 0.0),
                atmosphereTop > 0.0 ? " (top " + (atmosphereTop / 1000.0).ToString("F0", ci) + " km)" : "",
                phys.Position.Magnitude - radius);
        }

        /// <summary>Plan 158: point the control nose (body +Z) at a world direction by the shortest rotation, no roll.</summary>
        private static void LandingAimNose(Periapsis.Sim.Presentation.DemoFreePlaySession session, Sim.Math.Vec3 direction)
        {
            if (direction.SqrMagnitude < 1e-18) return;
            // Plan 159: SetPrimaryAttitude is a placement tool and resets the contact state, landing dwell included.
            // Called every step with legs on the ground it kept IsLanded false indefinitely; once anything touches,
            // the craft's own contacts and stability assist hold it.
            if (session.LastContactSummary.LoadedContactCount + session.LastContactSummary.HullContactCount > 0) return;
            var noseNow = session.ControlAttitude.Rotate(Sim.Math.Vec3.UnitZ);
            session.SetPrimaryAttitude((FromTo(noseNow, direction) * session.EffectiveAttitude).Normalized);
        }

        /// <summary>Plan 158: how many parts of the primary are fully or partly deployed (legs, gear, panels).</summary>
        private static int LandingExtendedCount(Periapsis.Sim.Presentation.DemoFreePlaySession session)
        {
            var index = Periapsis.Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex;
            if (session.World.Vessels.Count <= index || session.World.Vessels[index].AssemblyParts == null) return 0;
            var entry = session.World.Vessels[index];
            var count = 0;
            foreach (var p in entry.AssemblyParts)
            {
                var phase = session.DeployStateOf(entry, p.PartInstanceId).Phase;
                if (phase == Sim.Craft.DeployPhase.Extended || phase == Sim.Craft.DeployPhase.Extending) count++;
            }
            return count;
        }

        /// <summary>
        /// Plan 158: fly a powered landing on an airless body from orbit through the real flight path, synchronously, and
        /// report. The primary must be in orbit (not landed) of a body with no atmosphere. Attitude is set directly each
        /// step (a test pilot's cheat, as in the ascent's circularise burn) with the stability assist on.
        /// Control law: (1) align the nose with surface-retrograde (60 s limit), burn at full throttle until the horizontal
        /// surface speed is under 50 m/s. (2) Descent: hold surface-retrograde while the horizontal surface speed is over
        /// 5 m/s, else local up. h = radar height (centre of mass over the ground) minus how far the craft reaches below its
        /// centre of mass (<c>LowestPointBelowComMetres</c>); v = descent rate; g = local gravity; a = maximum thrust over
        /// mass; the throttle waits (0) until the stopping requirement (v^2 / (2 h) + g) / a reaches 0.9, then follows
        /// ((v^2 - touchdown^2) / (2 max(h, 0.5)) + g) / (a cos tilt), clamped 0..1, which also holds the touchdown speed
        /// under 10 m. The gear key is pressed once under 2 km radar height when deploying changes anything. Auto-staging:
        /// no engine burning 1 s after the throttle came up, or maximum thrust under 75 % of its peak since the last
        /// stage, at least 1 s apart, never a parachute row, two presses that change nothing end it. It stops on
        /// landed (then runs 3 s more to see whether it stays up), crashed, a lost vessel or the time limit.
        /// </summary>
        public static string PoweredLandingReport(double maxSeconds = 900, double touchdownSpeed = 2.0, double dt = 0.02)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var session = host != null ? host.Session : null;
            if (session == null || !session.TryPrimaryPhys(out var start, out var body))
                return "no session / no primary physics";
            if ((body.AtmosphereTopAltitude ?? 0.0) > 0.0)
                return "not an airless body: " + DescribeBodyBelow();
            if (session.IsLanded || session.IsCrashed)
                return "the primary is already landed or crashed: start from orbit (SpawnVesselInOrbit)";
            if (dt <= 0.0 || dt > 0.1) dt = 0.02;

            const double alignDegrees = 5.0;
            const double alignTimeout = 60.0;
            const double horizontalDone = 50.0;
            const double retroAbove = 5.0;
            const double gearAltitude = 2000.0;
            const double burnStartThrottle = 0.9;
            const double stageGap = 1.0;
            const double thrustDropFraction = 0.75;
            const double reportEvery = 10.0;
            const double settleSeconds = 3.0;
            var radius = body.EquatorialRadius ?? 0.0;
            var mu = body.Mu;
            var maxSteps = (int)System.Math.Round(maxSeconds / dt);
            var sb = new StringBuilder();
            sb.AppendLine($"PoweredLandingReport touchdown {touchdownSpeed:F1} m/s, limit {maxSeconds:F0} s, dt {dt:F3} s");
            sb.AppendLine("  " + DescribeBodyBelow());
            var startOrbit = AscentOrbit(start.Position, start.Velocity, mu, radius);
            var partsAtStart = PrimaryPartCount(session);
            sb.AppendLine($"start: Ap {FormatApsis(startOrbit.Apoapsis)} Pe {FormatApsis(startOrbit.Periapsis)} alt {(start.Position.Magnitude - radius) / 1000:F1} km, " +
                          $"mass {start.Mass:F0} kg, parts {partsAtStart}, stage counter {session.CurrentStage}, extended parts {LandingExtendedCount(session)}");

            session.StabilityAssistEnabled = true;
            session.StabilityHoldMode = Sim.Physics.StabilityHoldMode.Current;
            SetAscentControls(session, 0.0, false);

            double t = 0;
            var phase = 0; // 0 align, 1 deorbit burn, 2 descent
            double phaseStart = 0;
            var latched = false;
            var gearDone = false;
            double throttle = 0;
            double lastStageAt = -1000.0, throttleUpAt = -1000.0;
            var throttleWasUp = false;
            double peakMaxThrust = 0, lastMaxThrust = 0;
            var noEffectPresses = 0;
            var pendingEvaluation = false;
            var partsBeforePress = 0;
            string stageWhy = null;
            var partsPrev = partsAtStart;
            var partsLostUnexpected = 0;
            var lastImpact = session.LastImpact is { } i0 ? i0.Time : double.NaN;
            double nextReport = 0;
            double minClearance = double.PositiveInfinity;
            double lastVert = 0, lastHoriz = 0, lastH = double.NaN, lastRadar = double.NaN, lastLowest = double.NaN;
            string outcome = null;
            var stillOnContactsSeconds = 0.0;
            var landedAt = double.NaN;
            var lowestLogged = false;

            for (var step = 0; step < maxSteps; step++)
            {
                if (!session.TryPrimaryPhys(out var ph, out _))
                {
                    outcome = "lost the primary vessel";
                    break;
                }
                var pos = ph.Position;
                var up = pos.Normalized;
                var r = pos.Magnitude;
                var surfaceVelocity = ph.Velocity - Sim.Frames.BodyFixedFrame.SurfaceVelocity(pos, body.RotationPeriod);
                var vertical = Sim.Math.Vec3.Dot(surfaceVelocity, up); // up positive
                var horizontalVec = surfaceVelocity - up * vertical;
                var horizontal = horizontalVec.Magnitude;
                var descentRate = System.Math.Max(0.0, -vertical);
                var gravity = mu / (r * r);
                session.TryGetPrimaryAltitudes(out var radar, out _);
                // Lowest point of the craft above the ground: the centre of mass height minus how far the craft reaches below it.
                var lowestBelowCom = session.LowestPointBelowComMetres(up);
                var h = radar - lowestBelowCom;
                var nose = session.ControlAttitude.Rotate(Sim.Math.Vec3.UnitZ);
                var burning = session.BurningEnginePartIds.Count;
                if (session.ThrustForceNewtons > 1000.0) lastMaxThrust = session.ThrustForceNewtons;
                var accel = ph.Mass > 1e-6 ? lastMaxThrust / ph.Mass : 0.0;
                if (!session.IsLanded && !session.IsCrashed) minClearance = System.Math.Min(minClearance, h);

                if (!lowestLogged)
                {
                    lowestLogged = true;
                    sb.AppendLine($"  craft reaches {lowestBelowCom:F2} m below its centre of mass (lowest part box along local up)");
                }

                // Events.
                var partsNow = PrimaryPartCount(session);
                if (partsNow != partsPrev)
                {
                    if (t - lastStageAt >= 2.0)
                    {
                        partsLostUnexpected += partsPrev - partsNow;
                        sb.AppendLine($"  t={t:F1} s radar {radar:F1} m speed {surfaceVelocity.Magnitude:F1} m/s: PARTS LOST, parts {partsPrev} -> {partsNow}");
                    }
                    partsPrev = partsNow;
                }
                if (session.LastImpact is { } im && !(System.Math.Abs(im.Time - lastImpact) <= 1e-9))
                {
                    lastImpact = im.Time;
                    sb.AppendLine($"  t={t:F1} s radar {radar:F1} m speed {surfaceVelocity.Magnitude:F1} m/s: IMPACT {im.FormattedMessage}");
                }

                if (t >= nextReport)
                {
                    nextReport += reportEvery;
                    var fuel = session.PrimaryInventory?.PropellantMass("LiquidFuel") ?? double.NaN;
                    sb.AppendLine($"t={t:F0} s [{(phase == 0 ? "align" : phase == 1 ? "deorbit" : latched ? "burn" : "fall")}] radar {radar:F0} m h {h:F1} m " +
                                  $"down {descentRate:F1} m/s horiz {horizontal:F1} m/s throttle {throttle:F2} thrust {session.AppliedThrustNewtons / 1000.0:F1} kN " +
                                  $"a {accel:F2} g {gravity:F2} stage {session.CurrentStage} LiquidFuel {fuel:F0} kg parts {partsNow}");
                }

                if (session.IsCrashed)
                {
                    outcome = "crashed";
                    break;
                }
                // Plan 158 live run: on legs on the first moon the craft stood still on 4 loaded legs for 180 s while IsLanded
                // stayed false under synchronous stepping (it read true in the live loop afterwards). Standing still on
                // loaded contacts for 2 s also counts, and the report says which signal fired.
                if (!session.IsLanded && session.LastContactSummary.LoadedContactCount > 0
                    && System.Math.Abs(vertical) < 0.3 && horizontal < 0.3)
                    stillOnContactsSeconds += dt;
                else
                    stillOnContactsSeconds = 0;
                if (session.IsLanded || stillOnContactsSeconds >= 2.0)
                {
                    if (double.IsNaN(landedAt))
                        sb.AppendLine($"  landed signal: {(session.IsLanded ? "IsLanded" : "2 s still on loaded contacts (IsLanded still false)")}; contact decision: {session.LastContactDecision}");
                    if (double.IsNaN(landedAt))
                    {
                        landedAt = t;
                        sb.AppendLine($"  t={t:F1} s LANDED: last pre-contact vertical {lastVert:F2} m/s (down negative), horizontal {lastHoriz:F2} m/s, clearance then {lastH:F2} m");
                    }
                    if (t - landedAt >= settleSeconds)
                    {
                        outcome = "landed";
                        break;
                    }
                    SetAscentControls(session, 0.0, false);
                    session.Step(dt);
                    t += dt;
                    continue;
                }
                lastVert = vertical;
                lastHoriz = horizontal;
                lastH = h;
                lastRadar = radar;
                lastLowest = lowestBelowCom;

                // --- Phases.
                var wantDir = horizontal > retroAbove ? surfaceVelocity * -1.0 : up;
                var requiredThrottle = accel > 1e-6
                    ? ((descentRate * descentRate - touchdownSpeed * touchdownSpeed) / (2.0 * System.Math.Max(h, 0.5)) + gravity)
                      / (accel * System.Math.Max(0.5, Sim.Math.Vec3.Dot(nose, up)))
                    : 0.0;
                var stopNeeded = accel > 1e-6
                    ? (descentRate * descentRate / (2.0 * System.Math.Max(h, 0.5)) + gravity) / accel
                    : 0.0;
                if (phase == 0)
                {
                    throttle = 0.0;
                    LandingAimNose(session, horizontal > 1.0 ? surfaceVelocity * -1.0 : up);
                    var off = AngleDeg(nose, horizontal > 1.0 ? surfaceVelocity * -1.0 : up);
                    if (off <= alignDegrees || t - phaseStart > alignTimeout)
                    {
                        sb.AppendLine($"  t={t:F1} s nose {off:F1} deg from surface-retrograde after {t - phaseStart:F1} s: deorbit burn, horizontal {horizontal:F0} m/s");
                        phase = 1;
                        phaseStart = t;
                    }
                }
                else if (phase == 1)
                {
                    LandingAimNose(session, horizontal > 1.0 ? surfaceVelocity * -1.0 : up);
                    throttle = 1.0;
                    if (horizontal < horizontalDone || stopNeeded >= burnStartThrottle)
                    {
                        sb.AppendLine($"  t={t:F1} s deorbit burn done: horizontal {horizontal:F1} m/s, down {descentRate:F1} m/s, radar {radar:F0} m, burned {t - phaseStart:F1} s");
                        phase = 2;
                        phaseStart = t;
                        throttle = 0.0;
                    }
                }
                if (phase == 2)
                {
                    LandingAimNose(session, wantDir);
                    if (!gearDone && radar < gearAltitude)
                    {
                        gearDone = true;
                        var before = LandingExtendedCount(session);
                        var result = session.ExecuteAction(Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex, null, Sim.Presentation.DemoFreePlaySession.ActionToggleGear) ?? "ok";
                        var after = LandingExtendedCount(session);
                        // The key lowers when anything is up and raises only when all are down: undo a raise.
                        if (after < before)
                        {
                            session.ExecuteAction(Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex, null, Sim.Presentation.DemoFreePlaySession.ActionToggleGear);
                            result += " (it retracted, pressed again)";
                        }
                        sb.AppendLine($"  t={t:F1} s radar {radar:F0} m: gear toggled ({result}), extended parts {before} -> {LandingExtendedCount(session)}");
                    }
                    if (!latched && stopNeeded >= burnStartThrottle)
                    {
                        latched = true;
                        sb.AppendLine($"  t={t:F1} s suicide burn starts: radar {radar:F0} m h {h:F0} m down {descentRate:F1} m/s horiz {horizontal:F1} m/s a {accel:F2} g {gravity:F2} m/s2");
                    }
                    throttle = latched ? System.Math.Max(0.0, System.Math.Min(1.0, requiredThrottle)) : 0.0;
                }

                // --- Auto-stage (only while burning with intent).
                var stage = false;
                var want = throttle > 0.05;
                if (want && !throttleWasUp) throttleUpAt = t;
                throttleWasUp = want;
                if (lastMaxThrust > peakMaxThrust) peakMaxThrust = lastMaxThrust;
                if (want && t - lastStageAt >= stageGap)
                {
                    if (pendingEvaluation)
                    {
                        noEffectPresses = partsNow == partsBeforePress && burning <= 0 ? noEffectPresses + 1 : 0;
                        pendingEvaluation = false;
                    }
                    string why = null;
                    if (burning <= 0 && t - throttleUpAt >= 1.0) why = "no engine burning";
                    else if (peakMaxThrust > 0 && lastMaxThrust < thrustDropFraction * peakMaxThrust)
                        why = $"max thrust {lastMaxThrust / 1000.0:F0} kN fell under {thrustDropFraction:P0} of its {peakMaxThrust / 1000.0:F0} kN peak";
                    if (why != null)
                    {
                        var next = DeorbitNextRow(session);
                        if (noEffectPresses < 2 && next is { } row && row.ParachuteCount <= 0 && (row.EngineCount > 0 || row.DecouplerCount > 0)
                            && AscentStageAvailable(session))
                        {
                            stage = true;
                            stageWhy = why;
                            partsBeforePress = partsNow;
                            pendingEvaluation = true;
                            lastStageAt = t;
                            throttleUpAt = t;
                            peakMaxThrust = 0;
                        }
                    }
                }

                SetAscentControls(session, throttle, stage);
                session.Step(dt);
                t += dt;
                if (stage)
                {
                    sb.AppendLine($"  t={t:F1} s radar {radar:F0} m: STAGE ({stageWhy}): parts {partsNow} -> {PrimaryPartCount(session)}, counter {session.CurrentStage}");
                    partsPrev = PrimaryPartCount(session);
                }
                if (step == maxSteps - 1) outcome = "time up";
            }

            SetAscentControls(session, 0.0, false);

            // --- Final report.
            if (outcome == null) outcome = "time up";
            var tilt = double.NaN;
            var finalVertical = double.NaN;
            var finalHoriz = double.NaN;
            if (session.TryPrimaryPhys(out var end, out _))
            {
                var endUp = end.Position.Normalized;
                tilt = AngleDeg(session.EffectiveAttitude.Rotate(Sim.Math.Vec3.UnitZ), endUp);
                var endSurface = end.Velocity - Sim.Frames.BodyFixedFrame.SurfaceVelocity(end.Position, body.RotationPeriod);
                finalVertical = Sim.Math.Vec3.Dot(endSurface, endUp);
                finalHoriz = (endSurface - endUp * finalVertical).Magnitude;
            }
            var inventory = session.PrimaryInventory;
            sb.AppendLine($"touchdown (last step before contact): vertical {lastVert:F2} m/s, horizontal {lastHoriz:F2} m/s, clearance {lastH:F2} m " +
                          $"(radar {lastRadar:F2} m, craft reaches {lastLowest:F2} m below its centre of mass)");
            sb.AppendLine($"smallest lowest-point clearance seen: {minClearance:F2} m");
            sb.AppendLine($"after {(double.IsNaN(landedAt) ? 0.0 : settleSeconds):F0} s settle: tilt from local up {tilt:F1} deg, vertical {finalVertical:F2} m/s, horizontal {finalHoriz:F2} m/s, " +
                          $"landed={Yes(session.IsLanded)} crashed={Yes(session.IsCrashed)}");
            sb.AppendLine($"parts {partsAtStart} -> {PrimaryPartCount(session)} ({partsLostUnexpected} lost outside a stage press); " +
                          $"propellant left: LiquidFuel {(inventory?.PropellantMass("LiquidFuel") ?? double.NaN):F1} kg, Oxidizer {(inventory?.PropellantMass("Oxidizer") ?? double.NaN):F1} kg, " +
                          $"MonoPropellant {(inventory?.PropellantMass("MonoPropellant") ?? double.NaN):F1} kg; elapsed {t:F1} s");
            if (session.IsCrashed && session.LastImpact is { } lastIm)
                sb.AppendLine("impact: " + lastIm.FormattedMessage);
            sb.AppendLine("outcome: " + outcome);

            var text = sb.ToString();
            Debug.Log("[Periapsis.Harness] PoweredLandingReport\n" + text);
            return text;
        }

        /// <summary>Plan 128: the session's controls with a throttle and a stage request, zero rotation rates.</summary>
        private static void SetAscentControls(Periapsis.Sim.Presentation.DemoFreePlaySession session, double throttle, bool stage)
        {
            var c = session.CurrentControls;
            session.SetControls(new Sim.Physics.FlightControls(
                throttle, c.Attitude, 0.0, 0.0, 0.0,
                StageRequested: stage,
                TranslateRight: c.TranslateRight, TranslateUp: c.TranslateUp,
                TranslateForward: c.TranslateForward, Brake: c.Brake));
        }

        /// <summary>
        /// Plan 128: true while pressing stage would fire something useful: a stack row at or below the counter holding an
        /// engine or a decoupler (a parachute-only stage does not count).
        /// </summary>
        /// <summary>Plan 136: an engine burns and its applied thrust exceeds the craft's weight by 5 %.</summary>
        private static bool AscentCanLift(Periapsis.Sim.Presentation.DemoFreePlaySession session)
        {
            if (session.BurningEnginePartIds.Count <= 0) return false;
            if (!session.TryPrimaryPhys(out var phys, out var body)) return true;
            var weight = phys.Mass * body.Mu / phys.Position.SqrMagnitude;
            return session.AppliedThrustNewtons > 1.05 * weight;
        }

        private static bool AscentStageAvailable(Periapsis.Sim.Presentation.DemoFreePlaySession session)
        {
            if (!(session.BuildFlightHudSnapshot() is { } snap) || snap.StageStack == null)
                return session.CurrentStage > 0;
            foreach (var row in snap.StageStack)
                if (row.Stage <= session.CurrentStage && (row.EngineCount > 0 || row.DecouplerCount > 0))
                    return true;
            return false;
        }

        /// <summary>
        /// Plan 128: apoapsis and periapsis altitude (m), eccentricity and seconds to the next apoapsis from a body-relative
        /// state, by vis-viva. Apoapsis and time are +infinity on an escape orbit; time is 0 on a circle.
        /// </summary>
        private static (double Apoapsis, double Periapsis, double Eccentricity, double TimeToApoapsis) AscentOrbit(
            Sim.Math.Vec3 position, Sim.Math.Vec3 velocity, double mu, double radius)
        {
            var r = position.Magnitude;
            var energy = velocity.SqrMagnitude / 2.0 - mu / r;
            var h = Sim.Math.Vec3.Cross(position, velocity).Magnitude;
            if (energy >= 0.0)
            {
                var eHyper = System.Math.Sqrt(1.0 + 2.0 * energy * h * h / (mu * mu));
                return (double.PositiveInfinity, h * h / (mu * (1.0 + eHyper)) - radius, eHyper, double.PositiveInfinity);
            }
            var a = -mu / (2.0 * energy);
            var e = System.Math.Sqrt(System.Math.Max(0.0, 1.0 - h * h / (mu * a)));
            var timeToApoapsis = 0.0;
            if (e > 1e-6)
            {
                var p = a * (1.0 - e * e);
                var nu = System.Math.Acos(System.Math.Max(-1.0, System.Math.Min(1.0, (p / r - 1.0) / e)));
                if (Sim.Math.Vec3.Dot(position, velocity) < 0.0) nu = 2.0 * System.Math.PI - nu;
                var ecc = 2.0 * System.Math.Atan2(System.Math.Sqrt(1.0 - e) * System.Math.Sin(nu / 2.0),
                    System.Math.Sqrt(1.0 + e) * System.Math.Cos(nu / 2.0));
                var m = ecc - e * System.Math.Sin(ecc);
                m -= 2.0 * System.Math.PI * System.Math.Floor(m / (2.0 * System.Math.PI));
                var n = System.Math.Sqrt(mu / (a * a * a));
                timeToApoapsis = (m < System.Math.PI ? System.Math.PI - m : 3.0 * System.Math.PI - m) / n;
            }
            return (a * (1.0 + e) - radius, a * (1.0 - e) - radius, e, timeToApoapsis);
        }

        private static string FormatApsis(double metres) =>
            double.IsInfinity(metres) || double.IsNaN(metres) ? "none" : (metres / 1000.0).ToString("F1") + " km";

        /// <summary>
        /// Plan 137: bring the craft home from orbit through the real flight path, synchronously at 0.02 s, and report.
        /// Run it after <see cref="AscentToOrbitReport"/> (or from any orbit). Phases:
        /// (1) deorbit: stability assist on, hold retrograde; wait (up to 90 s) until the nose is within 5 degrees of
        /// retrograde (orbital or surface, whichever is nearer); full throttle until the periapsis is at or under
        /// <paramref name="targetPeriapsisMetres"/>; stage when no engine burns (1 s after throttle-up, 1 s apart) if a
        /// stage with an engine or decoupler is next, but never a press that would separate the crewed part;
        /// (2) strip to the capsule: throttle 0, press stage while the next stage holds an engine or decoupler and no
        /// chute, and stop before a press that would separate the crewed part or reaches the chute stage;
        /// (3) coast on hold retrograde (on-rails warp while more than 2 km above the atmosphere top and the per-step
        /// travel is a small part of that margin; physics warp x1 from there), press the chute stage once, when the
        /// altitude falls to <paramref name="chuteArmAltitudeMetres"/> (default 0.8 of the atmosphere top), so the
        /// session's safe-open gate (plan 119) decides when the canopy opens; a row every 10 s;
        /// (4) stop when landed, crashed, or <paramref name="maxSeconds"/> of game time has passed. Report: events,
        /// touchdown speed, parts left, whether the crewed part (or the root part on an uncrewed craft) is still part of
        /// the primary, peak g, peak heat ratio, overheats, part losses, chute open time, altitude and speed.
        /// "Crewed part" is the first key of the primary's crew map.
        /// </summary>
        public static string DeorbitAndLandReport(double targetPeriapsisMetres = 30000, double maxSeconds = 3600,
            double chuteArmAltitudeMetres = double.NaN, bool railsWarp = true)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var session = host != null ? host.Session : null;
            if (session == null || !session.TryPrimaryPhys(out var start, out var body))
                return "no session / no primary physics";

            const double dt = 0.02;
            const double reportEvery = 10.0;
            const double alignDegrees = 5.0;
            const double alignTimeout = 90.0;
            const double stageGap = 1.0;
            const double burnLimit = 900.0;
            const double railsMargin = 2000.0;
            var radius = body.EquatorialRadius ?? 0.0;
            var mu = body.Mu;
            var atmosphereTop = body.AtmosphereTopAltitude ?? 0.0;
            var chuteArmAltitude = double.IsNaN(chuteArmAltitudeMetres) ? 0.8 * atmosphereTop : chuteArmAltitudeMetres;
            var sb = new StringBuilder();
            var crewPartId = DeorbitCrewPartId(session, out var crewedFromRoster);
            var crewAtStart = session.PrimaryCrew.Values.Sum(n => n.Count);
            var startOrbit = AscentOrbit(start.Position, start.Velocity, mu, radius);
            var partsAtStart = PrimaryPartCount(session);
            sb.AppendLine($"DeorbitAndLandReport target Pe {targetPeriapsisMetres / 1000:F0} km, limit {maxSeconds:F0} s, chute press at {chuteArmAltitude / 1000:F1} km, " +
                          $"rails warp {(railsWarp ? "on" : "off")}");
            sb.AppendLine($"start: Ap {FormatApsis(startOrbit.Apoapsis)} Pe {FormatApsis(startOrbit.Periapsis)} e {startOrbit.Eccentricity:F4}, " +
                          $"alt {(start.Position.Magnitude - radius) / 1000:F1} km, parts {partsAtStart}, stage counter {session.CurrentStage}, " +
                          $"protected part {crewPartId ?? "(none)"} ({(crewedFromRoster ? "crew aboard: " + crewAtStart : "root part, nobody aboard")})");

            var tracker = new DeorbitTracker(session, sb, reportEvery);
            double t = 0;
            var lost = false;
            var timedOut = false;
            string note = null;

            session.StabilityAssistEnabled = true;
            session.StabilityHoldMode = Sim.Physics.StabilityHoldMode.Retrograde;
            SetAscentControls(session, 0.0, false);

            // --- 1. Deorbit: align, then burn.
            var burnNeeded = startOrbit.Periapsis > targetPeriapsisMetres;
            if (burnNeeded)
            {
                var alignStart = t;
                var aligned = false;
                while (t - alignStart < alignTimeout && t < maxSeconds)
                {
                    if (!tracker.Observe(session, t, "align", 1.0)) { lost = true; break; }
                    var off = DeorbitRetrogradeOffsetDegrees(session);
                    if (off <= alignDegrees)
                    {
                        aligned = true;
                        sb.AppendLine($"  t={t:F1} s nose {off:F1} deg from retrograde after {t - alignStart:F1} s: burn");
                        break;
                    }
                    session.Step(dt);
                    t += dt;
                }
                if (!aligned && !lost)
                    sb.AppendLine($"  t={t:F1} s nose still {DeorbitRetrogradeOffsetDegrees(session):F1} deg from retrograde after {alignTimeout:F0} s: burning anyway");
            }
            else
                sb.AppendLine("  periapsis already at or under the target: no burn");

            double burnStart = t;
            double throttleUpAt = t;
            double lastStageAt = t - 1000.0;
            double noEngineSince = -1.0;
            var noEffectPresses = 0;
            var pendingEvaluation = false;
            var partsBeforePress = 0;
            string burnEnd = null;
            var dvUsed = 0.0;
            while (burnNeeded && !lost && burnEnd == null)
            {
                if (t >= maxSeconds) { timedOut = true; burnEnd = "time limit"; break; }
                if (t - burnStart > burnLimit) { burnEnd = $"burn limit {burnLimit:F0} s"; break; }
                if (!tracker.Observe(session, t, "burn", 1.0)) { lost = true; break; }
                var orbit = tracker.Orbit;
                if (orbit.Periapsis <= targetPeriapsisMetres)
                {
                    burnEnd = $"periapsis {FormatApsis(orbit.Periapsis)} at or under the target";
                    break;
                }
                if (orbit.Eccentricity >= 1.0)
                {
                    burnEnd = "orbit became an escape orbit";
                    break;
                }
                if (session.IsCrashed || session.IsLanded) { burnEnd = "touched the ground during the burn"; break; }

                var burning = session.BurningEnginePartIds.Count;
                var stage = false;
                if (burning > 0) noEngineSince = -1.0;
                if (burning <= 0 && t - throttleUpAt >= 1.0 && t - lastStageAt >= stageGap)
                {
                    if (pendingEvaluation)
                    {
                        noEffectPresses = PrimaryPartCount(session) == partsBeforePress ? noEffectPresses + 1 : 0;
                        pendingEvaluation = false;
                    }
                    var next = DeorbitNextRow(session);
                    var allowed = noEffectPresses < 2 && next is { } row0 && row0.ParachuteCount <= 0
                                  && (row0.EngineCount > 0 || row0.DecouplerCount > 0);
                    if (allowed && DeorbitPressWouldDropCrew(session, crewPartId, out var dropDetail))
                    {
                        allowed = false;
                        sb.AppendLine($"  t={t:F1} s the next stage press would separate the crewed part ({dropDetail}): not pressed");
                    }
                    if (allowed)
                    {
                        stage = true;
                        partsBeforePress = PrimaryPartCount(session);
                        pendingEvaluation = true;
                        lastStageAt = t;
                        throttleUpAt = t;
                        tracker.LastPressAt = t;
                    }
                    else
                    {
                        if (noEngineSince < 0) noEngineSince = t;
                        if (t - noEngineSince > 1.5) { burnEnd = "no engine burning and no stage left to press"; break; }
                    }
                }
                SetAscentControls(session, 1.0, stage);
                if (session.TryPrimaryPhys(out var burnPhys, out _) && burnPhys.Mass > 1e-6)
                    dvUsed += session.AppliedThrustNewtons / burnPhys.Mass * dt;
                var countBefore = session.CurrentStage;
                session.Step(dt);
                t += dt;
                if (stage)
                    sb.AppendLine($"  t={t:F1} s alt {tracker.Altitude / 1000:F1} km: STAGE during the burn: parts {partsBeforePress} -> " +
                                  $"{PrimaryPartCount(session)}, counter {countBefore} -> {session.CurrentStage}, engines burning {session.BurningEnginePartIds.Count}");
            }
            SetAscentControls(session, 0.0, false);
            if (burnNeeded)
            {
                var afterBurn = session.TryPrimaryPhys(out var burnEndPhys, out _)
                    ? AscentOrbit(burnEndPhys.Position, burnEndPhys.Velocity, mu, radius)
                    : (Apoapsis: double.NaN, Periapsis: double.NaN, Eccentricity: double.NaN, TimeToApoapsis: double.NaN);
                sb.AppendLine($"  t={t:F1} s deorbit burn over after {t - burnStart:F1} s ({burnEnd ?? "ended"}): Ap {FormatApsis(afterBurn.Apoapsis)} " +
                              $"Pe {FormatApsis(afterBurn.Periapsis)}, delta-v by thrust over mass {dvUsed:F0} m/s");
            }

            // --- 2. Strip to the capsule.
            var presses = 0;
            var stuck = 0;
            string stripEnd = null;
            while (!lost && presses < 20 && stripEnd == null)
            {
                if (t >= maxSeconds) { timedOut = true; stripEnd = "time limit"; break; }
                var next = DeorbitNextRow(session);
                if (!(next is { } row)) { stripEnd = "no stageable parts left"; break; }
                if (row.ParachuteCount > 0) { stripEnd = $"stage {row.Stage} holds the chutes: kept for the descent"; break; }
                if (row.EngineCount <= 0 && row.DecouplerCount <= 0) { stripEnd = $"stage {row.Stage} holds nothing to separate"; break; }
                if (DeorbitPressWouldDropCrew(session, crewPartId, out var detail))
                {
                    stripEnd = $"the press of stage {session.CurrentStage} would separate the crewed part ({detail}): stopped before it";
                    break;
                }
                var partsBefore = PrimaryPartCount(session);
                var counterBefore = session.CurrentStage;
                presses++;
                tracker.LastPressAt = t;
                if (!tracker.Observe(session, t, "strip", 1.0)) { lost = true; break; }
                SetAscentControls(session, 0.0, true);
                session.Step(dt);
                t += dt;
                for (var i = 0; i < 25 && !lost; i++)
                {
                    if (!tracker.Observe(session, t, "strip", 1.0)) { lost = true; break; }
                    SetAscentControls(session, 0.0, false);
                    session.Step(dt);
                    t += dt;
                }
                sb.AppendLine($"  t={t:F1} s strip press {presses}: stage {counterBefore}, parts {partsBefore} -> {PrimaryPartCount(session)}, " +
                              $"counter {session.CurrentStage}, mass {(session.TryPrimaryPhys(out var stripPhys, out _) ? stripPhys.Mass : double.NaN):F0} kg");
                if (session.CurrentStage == counterBefore && PrimaryPartCount(session) == partsBefore)
                {
                    if (++stuck >= 2) stripEnd = "a press changed nothing twice";
                }
                else stuck = 0;
            }
            if (stripEnd == null) stripEnd = "press limit 20";
            sb.AppendLine($"  strip over after {presses} press(es): {stripEnd}; parts {PrimaryPartCount(session)}");

            // --- 3 and 4. Coast, re-enter, touchdown.
            session.StabilityAssistEnabled = true;
            session.StabilityHoldMode = Sim.Physics.StabilityHoldMode.Retrograde;
            var chutePressed = false;
            var chuteNote = false;
            var railsSeconds = 0.0;
            var descentStart = t;
            double touchdownSpeed = double.NaN, touchdownVertical = double.NaN;
            string end = null;
            while (!lost && end == null)
            {
                if (t >= maxSeconds) { timedOut = true; end = "time up"; break; }
                if (!tracker.Observe(session, t, "descent", tracker.LastWarp)) { lost = true; break; }
                touchdownSpeed = tracker.Airspeed;
                touchdownVertical = tracker.VerticalSpeed;
                if (session.IsCrashed) { end = "crashed"; break; }
                if (session.IsLanded && t - descentStart > 1.0) { end = "landed"; break; }

                var altitude = tracker.Altitude;
                var stage = false;
                if (!chutePressed && altitude <= chuteArmAltitude)
                {
                    var next = DeorbitNextRow(session);
                    if (next is { } row && row.ParachuteCount > 0)
                    {
                        if (DeorbitPressWouldDropCrew(session, crewPartId, out var chuteDrop))
                        {
                            chutePressed = true;
                            sb.AppendLine($"  t={t:F1} s the chute stage press would separate the crewed part ({chuteDrop}): not pressed");
                        }
                        else
                        {
                            stage = true;
                            chutePressed = true;
                            tracker.LastPressAt = t;
                            sb.AppendLine($"  t={t:F1} s alt {altitude / 1000:F1} km speed {tracker.Airspeed:F0} m/s: CHUTE STAGE pressed (stage {row.Stage}, {row.ParachuteCount} chute(s)), " +
                                          $"the safe-open gate decides when they open");
                        }
                    }
                    else if (!chuteNote)
                    {
                        chuteNote = true;
                        sb.AppendLine($"  t={t:F1} s alt {altitude / 1000:F1} km: the next stage is not the chute stage " +
                                      $"({(next is { } r2 ? "stage " + r2.Stage + ", engines " + r2.EngineCount + ", decouplers " + r2.DecouplerCount : "no row")}): chutes not pressed");
                    }
                }

                // On-rails warp only well above the air, in small steps against the margin.
                var rate = 1.0;
                if (railsWarp && !stage && !chutePressed && altitude > atmosphereTop + railsMargin)
                {
                    var room = altitude - atmosphereTop - railsMargin / 2.0;
                    var seconds = System.Math.Min(5.0, room / (2.0 * (System.Math.Abs(tracker.VerticalSpeed) + 50.0)));
                    var wanted = seconds / dt;
                    foreach (var rung in Sim.Time.TimeWarp.Steps)
                        if (rung > Sim.Time.TimeWarp.PhysicsMaxRate && rung <= wanted) rate = rung;
                }
                SetAscentControls(session, 0.0, stage);
                tracker.LastWarp = rate;
                session.Step(dt * rate, rate);
                t += dt * rate;
                if (rate > 1.0) railsSeconds += dt * rate;
            }
            // One last look for the events of the final step (an impact message, an overheat).
            tracker.Observe(session, t, "end", 1.0);
            SetAscentControls(session, 0.0, false);

            // --- Report.
            var crashed = session.IsCrashed;
            var landed = session.IsLanded && !crashed;
            var primaryParts = session.World.Vessels.Count > Periapsis.Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex
                ? session.World.Vessels[Periapsis.Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts
                : null;
            var crewPartAlive = crewPartId != null && primaryParts != null && primaryParts.Any(p => p.PartInstanceId == crewPartId);
            var crewNow = session.PrimaryCrew.Values.Sum(n => n.Count);
            sb.AppendLine($"touchdown: {(double.IsNaN(touchdownSpeed) ? "n/a" : touchdownSpeed.ToString("F1") + " m/s surface speed, vertical " + touchdownVertical.ToString("F1") + " m/s")}, " +
                          $"elapsed {t:F0} s ({railsSeconds:F0} s on rails, {t - descentStart:F0} s from the end of the strip)");
            if (session.LastImpact is { } im)
                sb.AppendLine($"last impact UT {im.Time:F1}: speed {im.Speed:F1} m/s, {im.FormattedMessage}");
            sb.AppendLine($"parts left: {PrimaryPartCount(session)} of {partsAtStart} at the start; protected part {crewPartId ?? "(none)"} " +
                          $"{(crewPartAlive ? "still on the primary" : "GONE")}; crew aboard {crewNow} of {crewAtStart}");
            sb.AppendLine($"peaks: {tracker.PeakG:F2} g, hottest part ratio {tracker.PeakHot:P0} ({tracker.PeakHotTitle}); " +
                          $"overheats {tracker.Overheats}, parts lost in flight {tracker.PartsLost}");
            sb.AppendLine(double.IsNaN(tracker.ChuteOpenAt)
                ? "chutes: none opened" + (chutePressed ? " (stage pressed)" : " (stage not pressed)")
                : $"chutes: first open at t={tracker.ChuteOpenAt:F0} s, alt {tracker.ChuteOpenAltitude / 1000:F1} km, speed {tracker.ChuteOpenSpeed:F0} m/s");
            if (note != null) sb.AppendLine("note: " + note);
            string outcome;
            if (lost) outcome = "lost the primary vessel";
            else if (crashed) outcome = "crashed";
            else if (landed) outcome = crewPartAlive && (crewAtStart == 0 || crewNow > 0) ? "landed, crewed part intact" : "landed, crewed part lost";
            else if (timedOut) outcome = "time up";
            else outcome = "ended";
            sb.AppendLine("outcome: " + outcome);

            var result = sb.ToString();
            Debug.Log("[Periapsis.Harness] DeorbitAndLandReport\n" + result);
            return result;
        }

        /// <summary>Plan 137: the part to protect: the first part with crew, else the root part (false for fromRoster).</summary>
        private static string DeorbitCrewPartId(Periapsis.Sim.Presentation.DemoFreePlaySession session, out bool fromRoster)
        {
            fromRoster = false;
            foreach (var pair in session.PrimaryCrew)
            {
                if (pair.Value.Count > 0)
                {
                    fromRoster = true;
                    return pair.Key;
                }
            }
            var index = Periapsis.Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex;
            if (session.World.Vessels.Count > index && session.World.Vessels[index].AssemblyParts is { } parts)
                foreach (var p in parts)
                    if (string.IsNullOrEmpty(p.ParentInstanceId)) return p.PartInstanceId;
            return null;
        }

        /// <summary>Plan 137: the stage row the next press fires or reaches: the highest row at or below the counter.</summary>
        private static Periapsis.Sim.Craft.StageStackRow? DeorbitNextRow(Periapsis.Sim.Presentation.DemoFreePlaySession session)
        {
            if (!(session.BuildFlightHudSnapshot() is { } snap) || snap.StageStack == null) return null;
            Periapsis.Sim.Craft.StageStackRow? best = null;
            foreach (var row in snap.StageStack)
                if (row.Stage <= session.CurrentStage && (!best.HasValue || row.Stage > best.Value.Stage))
                    best = row;
            return best;
        }

        /// <summary>
        /// Plan 137: true when pressing stage now would cut the crewed part off the primary. The press fires the parts of
        /// the stage the counter shows; the decouplers of that stage cut their parent edge, and the piece without the root
        /// leaves. So the crewed part is lost when it sits in the sub-tree of one of those decouplers, or the root part is
        /// itself in such a sub-tree (never the case for a root). Read from the primary's part tree and the part info's
        /// decoupler flag.
        /// </summary>
        private static bool DeorbitPressWouldDropCrew(Periapsis.Sim.Presentation.DemoFreePlaySession session, string crewPartId, out string detail)
        {
            detail = null;
            var index = Periapsis.Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex;
            if (crewPartId == null || session.World.Vessels.Count <= index || !(session.World.Vessels[index].AssemblyParts is { } parts))
                return false;
            var stage = session.CurrentStage;
            var parentOf = new Dictionary<string, string>();
            foreach (var p in parts) parentOf[p.PartInstanceId] = p.ParentInstanceId;
            var decouplers = new HashSet<string>();
            foreach (var p in parts)
            {
                if (!p.Stage.HasValue || p.Stage.Value != stage) continue;
                var info = session.GetPartInfo(index, p.PartInstanceId);
                if (info.HasValue && info.Value.IsDecoupler) decouplers.Add(p.PartInstanceId);
            }
            if (decouplers.Count == 0) return false;
            var cursor = crewPartId;
            var guard = 0;
            while (cursor != null && guard++ < 1000)
            {
                if (decouplers.Contains(cursor))
                {
                    detail = "it hangs below decoupler " + cursor;
                    return true;
                }
                parentOf.TryGetValue(cursor, out var up);
                cursor = string.IsNullOrEmpty(up) ? null : up;
            }
            return false;
        }

        /// <summary>Plan 137: angle (degrees) between the nose and retrograde, the nearer of the orbital and surface frames.</summary>
        private static double DeorbitRetrogradeOffsetDegrees(Periapsis.Sim.Presentation.DemoFreePlaySession session)
        {
            if (!session.TryPrimaryPhys(out var ph, out var body)) return 180.0;
            var nose = session.ControlAttitude.Rotate(Sim.Math.Vec3.UnitZ);
            var surface = ph.Velocity - Sim.Frames.BodyFixedFrame.SurfaceVelocity(ph.Position, body.RotationPeriod);
            var best = 180.0;
            if (ph.Velocity.Magnitude > 1.0) best = System.Math.Min(best, AngleDeg(nose, ph.Velocity * -1.0));
            if (surface.Magnitude > 1.0) best = System.Math.Min(best, AngleDeg(nose, surface * -1.0));
            return best;
        }

        /// <summary>
        /// Plan 137: the readings and tallies of <see cref="DeorbitAndLandReport"/>, taken before each step: altitude and
        /// speed, the orbit, peak g (proper acceleration from the velocity change, physics steps only and not within half a
        /// second of a stage press), peak heat, overheats, parts lost outside a press, impacts, chute phase changes, and a
        /// row every <c>reportEvery</c> seconds of game time.
        /// </summary>
        private sealed class DeorbitTracker
        {
            private readonly StringBuilder _sb;
            private readonly double _reportEvery;
            private readonly Dictionary<string, Sim.Craft.ParachutePhase> _chutePhases = new Dictionary<string, Sim.Craft.ParachutePhase>();
            private double _nextReport = -1.0;
            private Sim.Math.Vec3 _previousVelocity;
            private double _previousUt;
            private bool _havePrevious;
            private int _previousParts = -1;
            private double _lastOverheat;
            private double _lastImpact;

            public double Altitude, Airspeed, VerticalSpeed;
            public (double Apoapsis, double Periapsis, double Eccentricity, double TimeToApoapsis) Orbit;
            public double PeakG, PeakHot;
            public string PeakHotTitle = "-";
            public int Overheats, PartsLost;
            public double ChuteOpenAt = double.NaN, ChuteOpenAltitude, ChuteOpenSpeed;
            public double LastPressAt = -1000.0;
            public double LastWarp = 1.0;

            public DeorbitTracker(Periapsis.Sim.Presentation.DemoFreePlaySession session, StringBuilder sb, double reportEvery)
            {
                _sb = sb;
                _reportEvery = reportEvery;
                _lastOverheat = session.LastOverheat is { } o ? o.Time : double.NaN;
                _lastImpact = session.LastImpact is { } i ? i.Time : double.NaN;
            }

            public bool Observe(Periapsis.Sim.Presentation.DemoFreePlaySession session, double t, string label, double warp)
            {
                if (!session.TryPrimaryPhys(out var ph, out var body)) return false;
                var pos = ph.Position;
                var vel = ph.Velocity;
                var r = pos.Magnitude;
                var radius = body.EquatorialRadius ?? 0.0;
                Altitude = r - radius;
                var surfaceVelocity = vel - Sim.Frames.BodyFixedFrame.SurfaceVelocity(pos, body.RotationPeriod);
                Airspeed = surfaceVelocity.Magnitude;
                VerticalSpeed = Sim.Math.Vec3.Dot(pos, surfaceVelocity) / System.Math.Max(r, 1.0);
                Orbit = AscentOrbit(pos, vel, body.Mu, radius);

                var dUt = ph.UniversalTime - _previousUt;
                if (_havePrevious && warp < 1.5 && dUt > 1e-6 && dUt < 0.5 && t - LastPressAt > 0.5)
                {
                    var proper = (vel - _previousVelocity) * (1.0 / dUt) + pos * (body.Mu / (r * r * r));
                    PeakG = System.Math.Max(PeakG, proper.Magnitude / 9.80665);
                }
                _previousVelocity = vel;
                _previousUt = ph.UniversalTime;
                _havePrevious = true;

                var hottest = session.ThermalReadouts.Count > 0 ? session.ThermalReadouts[0] : default;
                if (session.HottestThermalRatio > PeakHot)
                {
                    PeakHot = session.HottestThermalRatio;
                    PeakHotTitle = hottest.Title ?? "-";
                }

                var parts = PrimaryPartCount(session);
                if (_previousParts >= 0 && parts < _previousParts && t - LastPressAt >= 2.0)
                {
                    PartsLost += _previousParts - parts;
                    _sb.AppendLine($"  t={t:F1} s alt {Altitude / 1000:F1} km speed {Airspeed:F0} m/s: PARTS LOST, parts {_previousParts} -> {parts}");
                }
                _previousParts = parts;
                if (session.LastOverheat is { } o && !(System.Math.Abs(o.Time - _lastOverheat) <= 1e-9))
                {
                    _lastOverheat = o.Time;
                    Overheats++;
                    _sb.AppendLine($"  t={t:F1} s alt {Altitude / 1000:F1} km speed {Airspeed:F0} m/s: OVERHEAT {o.Message}");
                }
                if (session.LastImpact is { } im && !(System.Math.Abs(im.Time - _lastImpact) <= 1e-9))
                {
                    _lastImpact = im.Time;
                    _sb.AppendLine($"  t={t:F1} s alt {Altitude / 1000:F1} km speed {Airspeed:F0} m/s: IMPACT {im.FormattedMessage}");
                }

                var chuteText = new StringBuilder();
                var chutes = session.ParachuteStates;
                if (chutes != null)
                {
                    foreach (var pair in chutes)
                    {
                        var phase = pair.Value.Phase;
                        var waiting = session.ChutesWaitingForSafeOpen.Contains(pair.Key);
                        if (!_chutePhases.TryGetValue(pair.Key, out var before) || before != phase)
                        {
                            if (_chutePhases.ContainsKey(pair.Key))
                                _sb.AppendLine($"  t={t:F1} s alt {Altitude / 1000:F1} km speed {Airspeed:F0} m/s: chute {pair.Key} {before} -> {phase}" +
                                               (waiting ? " (waiting for safe)" : ""));
                            _chutePhases[pair.Key] = phase;
                        }
                        if (double.IsNaN(ChuteOpenAt) && pair.Value.IsOpen)
                        {
                            ChuteOpenAt = t;
                            ChuteOpenAltitude = Altitude;
                            ChuteOpenSpeed = Airspeed;
                        }
                        if (chuteText.Length > 0) chuteText.Append(',');
                        chuteText.Append(phase).Append(waiting ? "(wait)" : "");
                    }
                }

                if (_nextReport < 0.0) _nextReport = t;
                if (t >= _nextReport)
                {
                    _nextReport = t + _reportEvery;
                    _sb.AppendLine($"t={t:F0} s [{label}] alt {Altitude / 1000:F1} km speed {Airspeed:F0} m/s vert {VerticalSpeed:F0} m/s " +
                                   $"Ap {FormatApsis(Orbit.Apoapsis)} Pe {FormatApsis(Orbit.Periapsis)} stage {session.CurrentStage} " +
                                   $"hottest {session.HottestThermalRatio:P0} ({hottest.Title} {hottest.Kelvin:F0} K) " +
                                   $"chutes [{(chuteText.Length > 0 ? chuteText.ToString() : "-")}] parts {parts} warp {warp:F0}x");
                }
                return true;
            }
        }

        /// <summary>
        /// Plan 092: the running mode of every two-mode engine of the primary as <c>partInstanceId=engineID</c>, joined
        /// by commas; <c>-</c> when no engine has two modes.
        /// </summary>
        private static string EngineModeSummary(Periapsis.Sim.Presentation.DemoFreePlaySession session)
        {
            var parts = new List<string>();
            foreach (var e in session.EngineReadouts())
            {
                if (e.ModeEngineId != null)
                    parts.Add(e.PartInstanceId + "=" + e.ModeEngineId);
            }
            return parts.Count == 0 ? "-" : string.Join(",", parts);
        }

        /// <summary>
        /// Plan 092: one line per engine of the primary vessel: part name and id, running mode (<c>engineID</c>, or
        /// <c>-</c> for a one-mode engine), auto-switch (on, off, or <c>-</c> when not offered), whether activated, the
        /// target (throttle times thrust limit), the output fraction (marked <c>spooled</c> when the engine has spool
        /// keys), current thrust in kN and the jet scale at the air of the last powered step.
        /// </summary>
        public static string DescribeEngines()
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var session = host != null ? host.Session : null;
            if (session == null)
                return "no session";

            var sb = new StringBuilder();
            var rows = session.EngineReadouts();
            foreach (var e in rows)
            {
                var auto = e.AutoSwitch.HasValue ? (e.AutoSwitch.Value ? "on" : "off") : "-";
                sb.AppendLine(
                    $"{e.PartName} [{e.PartInstanceId}] mode {e.ModeEngineId ?? "-"} auto-switch {auto} " +
                    $"activated={Yes(e.Activated)} target {e.Target:F3} output {e.Output:F3}{(e.Spooled ? " spooled" : "")} " +
                    $"thrust {e.ThrustNewtons / 1000.0:F1} kN jet scale {e.JetScale:F3}" +
                    (e.JetScaleUncapped - e.JetScale > 1e-6 ? $" (capped from {e.JetScaleUncapped:F3})" : ""));
            }
            if (rows.Count == 0)
                sb.AppendLine("no engines aboard");
            sb.AppendLine($"throttle {session.CurrentControls.Throttle:F2}, applied thrust {session.AppliedThrustNewtons / 1000.0:F1} kN");

            var result = sb.ToString();
            Debug.Log("[Periapsis.Harness] DescribeEngines\n" + result);
            return result;
        }

        /// <summary>
        /// Plan 092: put every engine of the primary whose part name or instance id equals <paramref name="partNameOrId"/>
        /// (case-insensitive) into its secondary (<paramref name="secondary"/> true) or primary mode, through the same
        /// part action the window uses. Auto-switch is left as it is, so with it on the mode may change back on the next
        /// powered step: turn it off with <see cref="SetEngineAutoSwitch"/> first. Returns one line per engine.
        /// </summary>
        public static string SetEngineMode(string partNameOrId, bool secondary)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var session = host != null ? host.Session : null;
            if (session == null)
                return "no session";

            var sb = new StringBuilder();
            var matched = 0;
            foreach (var e in session.EngineReadouts())
            {
                if (e.ModeEngineId == null || !MatchesPart(e.PartName, e.PartInstanceId, partNameOrId))
                    continue;
                matched++;
                var running = session.IsEngineSecondaryMode(Periapsis.Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex, e.PartInstanceId);
                var result = "unchanged";
                if (running != secondary)
                    result = session.ExecuteAction(
                        Periapsis.Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex, e.PartInstanceId,
                        Periapsis.Sim.Presentation.DemoFreePlaySession.ActionToggleEngineMode) ?? "ok";
                var now = session.IsEngineSecondaryMode(Periapsis.Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex, e.PartInstanceId);
                sb.AppendLine($"{e.PartName} [{e.PartInstanceId}] secondary={Yes(now)} ({result})");
            }
            if (matched == 0)
                sb.AppendLine($"no two-mode engine matches '{partNameOrId}'");
            return sb.ToString();
        }

        /// <summary>
        /// Plan 092: set auto-switch on or off for every two-mode engine of the primary whose part name or instance id
        /// equals <paramref name="partNameOrId"/> (case-insensitive), through the part action the window uses. An engine
        /// that does not offer auto-switch is reported and left alone. Returns one line per engine.
        /// </summary>
        public static string SetEngineAutoSwitch(string partNameOrId, bool on)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var session = host != null ? host.Session : null;
            if (session == null)
                return "no session";

            const int p = Periapsis.Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex;
            var sb = new StringBuilder();
            var matched = 0;
            foreach (var e in session.EngineReadouts())
            {
                if (e.ModeEngineId == null || !MatchesPart(e.PartName, e.PartInstanceId, partNameOrId))
                    continue;
                matched++;
                if (session.EngineAutoSwitchState(p, e.PartInstanceId) is not { } now)
                {
                    sb.AppendLine($"{e.PartName} [{e.PartInstanceId}] does not offer auto-switch");
                    continue;
                }
                var result = "unchanged";
                if (now != on)
                    result = session.ExecuteAction(
                        p, e.PartInstanceId, Periapsis.Sim.Presentation.DemoFreePlaySession.ActionToggleEngineAutoSwitch) ?? "ok";
                sb.AppendLine($"{e.PartName} [{e.PartInstanceId}] auto-switch {(session.EngineAutoSwitchState(p, e.PartInstanceId) == true ? "on" : "off")} ({result})");
            }
            if (matched == 0)
                sb.AppendLine($"no two-mode engine matches '{partNameOrId}'");
            return sb.ToString();
        }

        private static bool MatchesPart(string partName, string partInstanceId, string query) =>
            string.Equals(partName, query, System.StringComparison.OrdinalIgnoreCase)
            || string.Equals(partInstanceId, query, System.StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Plan 092: spool-up and spool-down. Holds <paramref name="throttleFrom"/> until the mean output fraction of
        /// the engines has stopped moving (changes under 1e-4 over a second, at most 120 s), then steps the session at
        /// 0.02 s with <paramref name="throttleTo"/> for <paramref name="seconds"/>, printing the time since the change,
        /// the mean output fraction of the engines and the applied thrust every 0.5 s. The throttle stays at
        /// <paramref name="throttleTo"/> afterwards. The engines must already be activated.
        /// </summary>
        public static string SpoolReport(double seconds, double throttleFrom, double throttleTo, bool brake = false)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var session = host != null ? host.Session : null;
            if (session == null)
                return "no session";

            const double dt = 0.02;
            double MeanOutput()
            {
                double sum = 0;
                var n = 0;
                foreach (var e in session.EngineReadouts())
                {
                    if (!e.Activated)
                        continue;
                    sum += e.Output;
                    n++;
                }
                return n == 0 ? 0.0 : sum / n;
            }

            // Plan 225: propellant left on the primary vessel, so a sample shows what the engines burned since the last.
            double Propellant()
            {
                var entry = session.World.Vessels[Periapsis.Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex];
                var sum = 0.0;
                if (entry.Inventory != null)
                    foreach (var tank in entry.Inventory.Tanks)
                        if (tank.Definition.Name != "ElectricCharge" && tank.Definition.Name != "IntakeAir")
                            sum += tank.Amount;
                return sum;
            }
            Sim.Physics.FlightControls Controls(double t)
            {
                var c = WithRates(session.CurrentControls, t, 0.0, 0.0, 0.0);
                return brake
                    ? new Sim.Physics.FlightControls(c.Throttle, c.Attitude, c.PitchRate, c.YawRate, c.RollRate,
                        StageRequested: c.StageRequested, TranslateRight: c.TranslateRight, TranslateUp: c.TranslateUp,
                        TranslateForward: c.TranslateForward, Brake: 1.0)
                    : c;
            }

            var sb = new StringBuilder();
            session.SetControls(Controls(throttleFrom));
            var settleSteps = (int)System.Math.Round(120.0 / dt);
            var window = (int)System.Math.Round(1.0 / dt);
            var previous = MeanOutput();
            for (var i = 0; i < settleSteps; i++)
            {
                session.Step(dt);
                if ((i + 1) % window == 0)
                {
                    var now = MeanOutput();
                    var steady = System.Math.Abs(now - previous) < 1e-4;
                    previous = now;
                    if (steady)
                        break;
                }
            }
            sb.AppendLine($"settled at throttle {throttleFrom:F2}: output {MeanOutput():F4}, thrust {session.AppliedThrustNewtons / 1000.0:F1} kN");

            session.SetControls(Controls(throttleTo));
            var steps = System.Math.Max(1, (int)System.Math.Round(seconds / dt));
            var every = System.Math.Max(1, (int)System.Math.Round(0.5 / dt));
            sb.AppendLine($"t=0.00s throttle {throttleTo:F2} output {MeanOutput():F4} thrust {session.AppliedThrustNewtons / 1000.0:F1} kN");
            var lastFuel = Propellant();
            for (var i = 1; i <= steps; i++)
            {
                session.Step(dt);
                if (i % every == 0 || i == steps)
                {
                    var fuel = Propellant();
                    sb.AppendLine($"t={i * dt:F2}s output {MeanOutput():F4} thrust {session.AppliedThrustNewtons / 1000.0:F1} kN propellant used {lastFuel - fuel:F4}");
                    lastFuel = fuel;
                }
                if (session.IsCrashed)
                {
                    sb.AppendLine("stopped early: crashed");
                    break;
                }
            }

            var result = sb.ToString();
            Debug.Log("[Periapsis.Harness] SpoolReport\n" + result);
            return result;
        }

        /// <summary>Copy of the session's current controls with the given throttle and rotation rates (SettleReport's pattern).</summary>
        private static Sim.Physics.FlightControls WithRates(
            Sim.Physics.FlightControls c0, double throttle, double pitch, double yaw, double roll) =>
            new Sim.Physics.FlightControls(
                throttle, c0.Attitude, pitch, yaw, roll,
                StageRequested: c0.StageRequested,
                TranslateRight: c0.TranslateRight, TranslateUp: c0.TranslateUp,
                TranslateForward: c0.TranslateForward, Brake: c0.Brake);

        /// <summary>
        /// Plan 089: step the sim synchronously for <paramref name="seconds"/> at <paramref name="throttle"/>, and
        /// once ground speed exceeds <paramref name="pitchAfterSpeed"/> apply <paramref name="pitchInput"/> as the
        /// pitch rate command. Every 0.5 s logs time, ground speed, height above the runway (CoM above contact),
        /// vertical speed, navball pitch and heading, loaded gear contacts and the crashed flag. Assumes one craft
        /// per play session, on the ground at the start.
        /// </summary>
        public static string TakeoffReport(double seconds, double throttle, double pitchAfterSpeed, double pitchInput)
        {
            if (!TryGround(out var session, out _))
                return "no session / no primary physics";

            const double dt = 0.02;
            var sb = new StringBuilder();
            var steps = System.Math.Max(1, (int)System.Math.Round(seconds / dt));
            var every = System.Math.Max(1, (int)System.Math.Round(0.5 / dt));
            var pitchOn = false;
            for (var i = 0; i <= steps; i++)
            {
                if (!TryGround(out _, out var g))
                    return sb.Append("lost the primary vessel").ToString();
                if (g.GroundSpeed > pitchAfterSpeed)
                    pitchOn = true;

                if (i % every == 0 || i == steps)
                {
                    var hud = session.BuildFlightHudSnapshot();
                    var verticalSpeed = session.TryPrimaryPhys(out var phys, out _)
                        ? Sim.Math.Vec3.Dot(phys.Velocity, phys.Position.Normalized)
                        : double.NaN;
                    sb.AppendLine(
                        $"t={i * dt:F1}s ground {g.GroundSpeed:F1} m/s height {g.HeightAboveContact:F2} m vspeed {verticalSpeed:F2} m/s " +
                        $"navball pitch {(hud.HasValue ? hud.Value.PitchDegrees : double.NaN):F1} heading {(hud.HasValue ? hud.Value.HeadingDegrees : double.NaN):F1} " +
                        $"gear {session.LastContactSummary.LoadedContactCount}/{session.ContactReadouts.Count} " +
                        $"crashed={Yes(session.IsCrashed)}");
                }

                if (i == steps)
                    break;
                session.SetControls(WithRates(session.CurrentControls, throttle, pitchOn ? pitchInput : 0.0, 0.0, 0.0));
                session.Step(dt);
            }

            // Leave the craft with no commanded rotation.
            session.SetControls(WithRates(session.CurrentControls, session.CurrentControls.Throttle, 0.0, 0.0, 0.0));
            var result = sb.ToString();
            Debug.Log("[Periapsis.Harness] TakeoffReport\n" + result);
            return result;
        }

        /// <summary>
        /// Plan 176: one line per control surface (part instance id, response to a full positive deflection in control
        /// axes pitch/yaw/roll in N·m, the signs it takes part with as e.g. <c>P- Y0 R+</c>, current deflection in
        /// degrees), then the last command. "no surfaces / no airflow" when the session holds no measurement.
        /// </summary>
        public static string DescribeControlSurfaces()
        {
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var session = host != null ? host.Session : null;
            if (session == null)
                return "no session";
            var m = session.ControlSurfaceMeasurement;
            if (m == null || m.Surfaces.Count == 0)
                return "no surfaces / no airflow";

            string Sg(double s) => s > 0 ? "+" : s < 0 ? "-" : "0";
            var sb = new StringBuilder();
            for (var i = 0; i < m.Surfaces.Count; i++)
            {
                var s = m.Surfaces[i];
                var r = m.Responses[i];
                var sign = m.Signs[i];
                var deg = session.ControlSurfaceDeflectionsRadians.TryGetValue(s.PartInstanceId, out var d)
                    ? d * 180.0 / System.Math.PI
                    : 0.0;
                sb.AppendLine(string.Format(ci,
                    "{0} response (P,Y,R) ({1:F1}, {2:F1}, {3:F1}) N.m signs P{4} Y{5} R{6} deflection {7:F2} deg",
                    s.PartInstanceId, r.X, r.Y, r.Z, Sg(sign.X), Sg(sign.Y), Sg(sign.Z), deg));
            }
            var cmd = session.ControlSurfaceReadout.Command;
            sb.AppendLine(string.Format(ci, "last command (P,Y,R) ({0:F3}, {1:F3}, {2:F3})", cmd.X, cmd.Y, cmd.Z));
            var result = sb.ToString();
            Debug.Log("[Periapsis.Harness] DescribeControlSurfaces\n" + result);
            return result;
        }

        /// <summary>
        /// Plan 176: <see cref="TakeoffReport"/>'s stepping (dt 0.02 s, a row every 0.5 s; pitch input applies once ground
        /// speed exceeds <paramref name="pitchAfterSpeed"/>) with, on each row: ground speed, each contact's short id (last
        /// 4 characters of the part id) and load in kN, the body angular velocity in the control frame (pitch, yaw, roll;
        /// rad/s, as <see cref="AxisResponseReport"/> computes it), and the ground sideslip in degrees (signed angle from the
        /// nose's ground-plane heading to the ground-velocity direction about radial up; NaN below 0.1 m/s).
        /// </summary>
        public static string GroundRollReport(double seconds, double throttle, double pitchAfterSpeed, double pitchInput)
        {
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            if (!TryGround(out var session, out _))
                return "no session / no primary physics";

            const double dt = 0.02;
            var sb = new StringBuilder();
            var steps = System.Math.Max(1, (int)System.Math.Round(seconds / dt));
            var every = System.Math.Max(1, (int)System.Math.Round(0.5 / dt));
            var pitchOn = false;
            for (var i = 0; i <= steps; i++)
            {
                if (!TryGround(out _, out var g))
                    return sb.Append("lost the primary vessel").ToString();
                if (g.GroundSpeed > pitchAfterSpeed)
                    pitchOn = true;

                if (i % every == 0 || i == steps)
                {
                    var omegaControl = session.ControlFrame.Inverse.Rotate(session.AngularVelocity);

                    var sideslip = double.NaN;
                    if (session.TryPrimaryPhys(out var phys, out var body))
                    {
                        var theta = body.RotationAngleAt(session.UniversalTime);
                        var rel = phys.Velocity - Sim.Frames.BodyFixedFrame.SurfaceVelocity(phys.Position, body.RotationPeriod);
                        var velBf = Sim.Math.Quat.FromAxisAngle(Sim.Math.Vec3.UnitZ, -theta).Rotate(rel);
                        var velT = velBf - g.RadialUp * Sim.Math.Vec3.Dot(velBf, g.RadialUp);
                        if (velT.Magnitude > 0.1)
                        {
                            var vDir = velT.Normalized;
                            sideslip = System.Math.Atan2(
                                Sim.Math.Vec3.Dot(Sim.Math.Vec3.Cross(g.ForwardBodyFixed, vDir), g.RadialUp),
                                Sim.Math.Vec3.Dot(g.ForwardBodyFixed, vDir)) * 180.0 / System.Math.PI;
                        }
                    }

                    var contacts = new StringBuilder();
                    foreach (var c in session.ContactReadouts)
                    {
                        var id = c.PartId ?? "";
                        if (contacts.Length > 0)
                            contacts.Append(' ');
                        contacts.Append(string.Format(ci, "{0}:{1:F1}kN",
                            id.Length > 4 ? id.Substring(id.Length - 4) : id, c.LoadNewtons / 1000.0));
                    }

                    sb.AppendLine(string.Format(ci,
                        "t={0:F1}s ground {1:F1} m/s contacts [{2}] omega(P,Y,R) ({3:F3}, {4:F3}, {5:F3}) rad/s sideslip {6:F2} deg crashed={7}",
                        i * dt, g.GroundSpeed, contacts.ToString(), omegaControl.X, omegaControl.Y, omegaControl.Z,
                        sideslip, Yes(session.IsCrashed)));
                }

                if (i == steps)
                    break;
                session.SetControls(WithRates(session.CurrentControls, throttle, pitchOn ? pitchInput : 0.0, 0.0, 0.0));
                session.Step(dt);
            }

            session.SetControls(WithRates(session.CurrentControls, session.CurrentControls.Throttle, 0.0, 0.0, 0.0));
            var result = sb.ToString();
            Debug.Log("[Periapsis.Harness] GroundRollReport\n" + result);
            return result;
        }

        private static double _attPitch = double.NaN;
        private static double _attYaw = double.NaN;
        private static double _attRoll = double.NaN;

        /// <summary>
        /// Plan 089: hold pitch, yaw and roll rate commands (each -1..1 times the host's rate) in the live loop,
        /// overriding the keyboard until released with <see cref="ReleaseAttitudeInputs"/>. For the synchronous
        /// <see cref="AxisResponseReport"/> this is not needed.
        /// </summary>
        /// <summary>
        /// Plan 150: the RCS smoke puffs alive this frame (world start = nozzle, end = exhaust tip), and for each the
        /// vessel-root-relative exhaust direction next to the thruster's push direction (they should be opposite).
        /// </summary>
        public static string DescribeRcsPuffs()
        {
            var viz = Object.FindFirstObjectByType<RcsThrusterVisualizer>();
            return viz == null ? "no RcsThrusterVisualizer" : viz.DescribePuffs();
        }

        public static string SetAttitudeInputs(double pitch, double yaw, double roll)
        {
            _attPitch = pitch;
            _attYaw = yaw;
            _attRoll = roll;
            return $"attitude inputs held: pitch {pitch}, yaw {yaw}, roll {roll}";
        }

        /// <summary>Hand pitch, yaw and roll back to the keyboard.</summary>
        public static string ReleaseAttitudeInputs()
        {
            _attPitch = _attYaw = _attRoll = double.NaN;
            return "attitude inputs released";
        }

        private static double _trRight = double.NaN;
        private static double _trUp = double.NaN;
        private static double _trForward = double.NaN;

        /// <summary>
        /// Plan 150: hold RCS translate commands (-1..1) in the live loop, as the keyboard would, until
        /// <see cref="ReleaseTranslateInputs"/>. Unlike <c>RcsRotationDrift</c> this lets frames render while firing.
        /// </summary>
        public static string SetTranslateInputs(double right, double up, double forward)
        {
            _trRight = right;
            _trUp = up;
            _trForward = forward;
            return $"translate inputs held: right {right}, up {up}, forward {forward}";
        }

        /// <summary>Hand translation back to the keyboard.</summary>
        public static string ReleaseTranslateInputs()
        {
            _trRight = _trUp = _trForward = double.NaN;
            return "translate inputs released";
        }

        internal static void ApplyTranslateOverrides(ref double right, ref double up, ref double forward)
        {
            if (!double.IsNaN(_trRight)) right = _trRight;
            if (!double.IsNaN(_trUp)) up = _trUp;
            if (!double.IsNaN(_trForward)) forward = _trForward;
        }

        /// <summary>Called by the host after it reads yaw and roll from the keyboard; pitch rides on the pitch argument.</summary>
        internal static void ApplyAttitudeOverrides(ref double pitch, ref double yaw, ref double roll)
        {
            if (!double.IsNaN(_attPitch)) pitch = _attPitch;
            if (!double.IsNaN(_attYaw)) yaw = _attYaw;
            if (!double.IsNaN(_attRoll)) roll = _attRoll;
        }

        /// <summary>
        /// Plan 089: step the sim synchronously for <paramref name="seconds"/> with the given pitch, yaw and roll
        /// rate commands (throttle unchanged), then report the change in navball heading, pitch and roll, the
        /// body-frame angular velocity, and the same angular velocity in the control frame (control X = pitch
        /// axis, Y = yaw axis, Z = roll axis). A plane's yaw input should move heading and leave roll alone.
        /// The rate commands are cleared afterwards.
        /// </summary>
        public static string AxisResponseReport(double pitch, double yaw, double roll, double seconds)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var session = host != null ? host.Session : null;
            if (session == null || !(session.BuildFlightHudSnapshot() is { } before))
                return "no session / no flight snapshot";

            const double dt = 0.02;
            var throttle = session.CurrentControls.Throttle;
            var steps = System.Math.Max(1, (int)System.Math.Round(seconds / dt));
            for (var i = 0; i < steps; i++)
            {
                session.SetControls(WithRates(session.CurrentControls, throttle, pitch, yaw, roll));
                session.Step(dt);
            }

            var omega = session.AngularVelocity;
            var omegaControl = session.ControlFrame.Inverse.Rotate(omega);
            session.SetControls(WithRates(session.CurrentControls, throttle, 0.0, 0.0, 0.0));
            if (!(session.BuildFlightHudSnapshot() is { } after))
                return "lost the flight snapshot";

            var dHeading = after.HeadingDegrees - before.HeadingDegrees;
            if (dHeading > 180.0) dHeading -= 360.0;
            if (dHeading < -180.0) dHeading += 360.0;
            var dRoll = after.RollDegrees - before.RollDegrees;
            if (dRoll > 180.0) dRoll -= 360.0;
            if (dRoll < -180.0) dRoll += 360.0;

            var result =
                $"inputs pitch {pitch} yaw {yaw} roll {roll} for {seconds:F1} s (attitude dynamics active={Yes(session.AttitudeDynamicsActive)})\n" +
                $"navball change: heading {dHeading:F2} deg, pitch {after.PitchDegrees - before.PitchDegrees:F2} deg, roll {dRoll:F2} deg " +
                $"(now heading {after.HeadingDegrees:F1} pitch {after.PitchDegrees:F1} roll {after.RollDegrees:F1})\n" +
                $"angular velocity body {BodyVec(omega)} rad/s, control frame (pitch, yaw, roll) {BodyVec(omegaControl)} rad/s\n";
            Debug.Log("[Periapsis.Harness] AxisResponseReport\n" + result);
            return result;
        }

        // ── plan 068 helpers ──

        private struct GroundReading
        {
            public Sim.Math.Vec3 ForwardBodyFixed;
            public Sim.Math.Vec3 ComBodyFixed;
            public Sim.Math.Vec3 RadialUp;
            public double HeightAboveContact;
            public double TiltDeg;
            public double RollDeg;
            public double PitchDeg;
            public double HeadingDeg;
            public double GroundSpeed;
        }

        private static bool TryGround(out Periapsis.Sim.Presentation.DemoFreePlaySession session, out GroundReading reading)
        {
            reading = default;
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            session = host != null ? host.Session : null;
            if (session == null || !session.TryPrimaryPhys(out var phys, out var body))
                return false;

            var theta = body.RotationAngleAt(session.UniversalTime);
            var com = Sim.Frames.BodyFixedFrame.FromInertial(phys.Position, theta);
            var (lat, lon, r) = Sim.Frames.BodyFixedFrame.ToElevationSpherical(com);
            var (up, north, east) = LocalBasis(lat, lon);
            var normal = session.ElevationSampler != null
                ? Sim.Bodies.SurfaceQuery.SurfaceNormal(body, session.ElevationSampler, lat, lon)
                : up;
            var contact = Sim.Bodies.SurfaceQuery.ContactRadius(body, session.ElevationSampler, lat, lon);

            var (vUp, vForward) = VesselGroundAxes(session);
            var toBodyFixed = (Sim.Math.Quat.FromAxisAngle(Sim.Math.Vec3.UnitZ, -theta) * session.EffectiveAttitude).Normalized;
            var upW = toBodyFixed.Rotate(vUp);
            var fwdW = toBodyFixed.Rotate(vForward);
            var fwdT = fwdW - normal * Sim.Math.Vec3.Dot(fwdW, normal);
            fwdT = fwdT.SqrMagnitude > 1e-12 ? fwdT.Normalized : north;
            var latT = Sim.Math.Vec3.Cross(normal, fwdT).Normalized;

            var surfaceVel = Sim.Frames.BodyFixedFrame.SurfaceVelocity(phys.Position, body.RotationPeriod);
            reading = new GroundReading
            {
                ComBodyFixed = com,
                ForwardBodyFixed = fwdT,
                RadialUp = up,
                HeightAboveContact = r - contact,
                TiltDeg = AngleDeg(upW, normal),
                RollDeg = System.Math.Atan2(Sim.Math.Vec3.Dot(upW, latT), Sim.Math.Vec3.Dot(upW, normal)) * 180 / System.Math.PI,
                PitchDeg = System.Math.Atan2(Sim.Math.Vec3.Dot(upW, fwdT), Sim.Math.Vec3.Dot(upW, normal)) * 180 / System.Math.PI,
                HeadingDeg = System.Math.Atan2(Sim.Math.Vec3.Dot(fwdT, east), Sim.Math.Vec3.Dot(fwdT, north)) * 180 / System.Math.PI,
                GroundSpeed = (phys.Velocity - surfaceVel).Magnitude,
            };
            return true;
        }

        /// <summary>Radial up, north and east at an elevation-map footprint, body-fixed.</summary>
        /// <summary>
        /// Local up/north/"east" at a body-fixed latitude/longitude. Caution: <c>East = up × north</c> points
        /// <b>against</b> the body's spin (spin is ω × r with ω on +Z, i.e. north × up) — it follows the
        /// elevation-longitude direction (<c>atan2(X, Y)</c>), which is mirrored. Headings built on it
        /// (PlaceOnSurface, FindSlope, PlaceFacingFacility) are therefore in that mirrored sense, consistently;
        /// anything that needs the physical spin direction (orbital placement) must use north × up instead.
        /// </summary>
        private static (Sim.Math.Vec3 Up, Sim.Math.Vec3 North, Sim.Math.Vec3 East) LocalBasis(double lat, double lon)
        {
            var up = Sim.Frames.BodyFixedFrame.FromElevationSpherical(lat, lon, 1.0);
            var north = Sim.Math.Vec3.UnitZ - up * up.Z;
            north = north.SqrMagnitude > 1e-12 ? north.Normalized : Sim.Math.Vec3.UnitX;
            return (up, north, Sim.Math.Vec3.Cross(up, north).Normalized);
        }

        /// <summary>Ground slope in degrees at a footprint, and the downhill heading (from north).</summary>
        private static double SlopeDeg(Sim.Bodies.BodyRecord body, Periapsis.Sim.Presentation.DemoFreePlaySession session,
            double lat, double lon, out double downhillDeg)
        {
            var (up, north, east) = LocalBasis(lat, lon);
            var normal = Sim.Bodies.SurfaceQuery.SurfaceNormal(body, session.ElevationSampler, lat, lon);
            // The normal leans towards the downhill side.
            var lean = normal - up * Sim.Math.Vec3.Dot(normal, up);
            downhillDeg = System.Math.Atan2(Sim.Math.Vec3.Dot(lean, east), Sim.Math.Vec3.Dot(lean, north)) * 180 / System.Math.PI;
            return AngleDeg(normal, up);
        }

        /// <summary>The vessel's ground up (minus the mean suspension axis) and forward, vessel frame.</summary>
        private static (Sim.Math.Vec3 Up, Sim.Math.Vec3 Forward) VesselGroundAxes(Periapsis.Sim.Presentation.DemoFreePlaySession session)
        {
            var up = Sim.Math.Vec3.UnitZ;
            var contacts = session.ContactReadouts;
            if (contacts.Count > 0)
            {
                var sum = Sim.Math.Vec3.Zero;
                foreach (var c in contacts)
                    sum += c.AxisVesselFrame;
                if (sum.SqrMagnitude > 1e-12)
                    up = -sum.Normalized;
            }

            var forward = Sim.Math.Vec3.UnitZ - up * Sim.Math.Vec3.Dot(Sim.Math.Vec3.UnitZ, up);
            if (forward.SqrMagnitude < 0.01)
                forward = -Sim.Math.Vec3.UnitY - up * Sim.Math.Vec3.Dot(-Sim.Math.Vec3.UnitY, up);
            return (up, forward.Normalized);
        }

        /// <summary>Rotation taking <paramref name="fromUp"/>/<paramref name="fromForward"/> onto <paramref name="toUp"/>/<paramref name="toForward"/>.</summary>
        private static Sim.Math.Quat AlignAxes(Sim.Math.Vec3 fromUp, Sim.Math.Vec3 fromForward, Sim.Math.Vec3 toUp, Sim.Math.Vec3 toForward)
        {
            var first = FromTo(fromUp, toUp);
            var turned = first.Rotate(fromForward);
            turned = (turned - toUp * Sim.Math.Vec3.Dot(turned, toUp)).Normalized;
            var angle = System.Math.Atan2(Sim.Math.Vec3.Dot(Sim.Math.Vec3.Cross(turned, toForward), toUp), Sim.Math.Vec3.Dot(turned, toForward));
            return (Sim.Math.Quat.FromAxisAngle(toUp, angle) * first).Normalized;
        }

        private static Sim.Math.Quat FromTo(Sim.Math.Vec3 a, Sim.Math.Vec3 b)
        {
            a = a.Normalized;
            b = b.Normalized;
            var axis = Sim.Math.Vec3.Cross(a, b);
            var dot = System.Math.Max(-1.0, System.Math.Min(1.0, Sim.Math.Vec3.Dot(a, b)));
            if (axis.SqrMagnitude < 1e-18)
            {
                if (dot > 0)
                    return Sim.Math.Quat.Identity;
                var perpendicular = System.Math.Abs(a.X) < 0.9 ? Sim.Math.Vec3.Cross(a, Sim.Math.Vec3.UnitX) : Sim.Math.Vec3.Cross(a, Sim.Math.Vec3.UnitY);
                return Sim.Math.Quat.FromAxisAngle(perpendicular.Normalized, System.Math.PI);
            }

            return Sim.Math.Quat.FromAxisAngle(axis.Normalized, System.Math.Acos(dot));
        }

        private static void Brake(Periapsis.Sim.Presentation.DemoFreePlaySession session, bool on)
        {
            var c = session.CurrentControls;
            session.SetControls(new Sim.Physics.FlightControls(
                c.Throttle, c.Attitude, 0, 0, c.RollRate,
                StageRequested: c.StageRequested,
                TranslateRight: c.TranslateRight, TranslateUp: c.TranslateUp,
                TranslateForward: c.TranslateForward, Brake: on ? 1.0 : 0.0));
        }

        private static void StepFor(Periapsis.Sim.Presentation.DemoFreePlaySession session, double seconds, double dt = 0.02)
        {
            var steps = (int)System.Math.Round(seconds / dt);
            for (var i = 0; i < steps; i++)
                session.Step(dt);
        }

        private static int PrimaryPartCount(Periapsis.Sim.Presentation.DemoFreePlaySession session)
        {
            var vessels = session.World.Vessels;
            var index = Periapsis.Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex;
            return vessels.Count > index && vessels[index].AssemblyParts != null ? vessels[index].AssemblyParts.Count : 0;
        }

        private static double AngleDeg(Sim.Math.Vec3 a, Sim.Math.Vec3 b) =>
            System.Math.Acos(System.Math.Max(-1.0, System.Math.Min(1.0, Sim.Math.Vec3.Dot(a.Normalized, b.Normalized)))) * 180 / System.Math.PI;

        private static double WrapDeg(double d)
        {
            while (d > 180) d -= 360;
            while (d < -180) d += 360;
            return d;
        }

        private static string Yes(bool b) => b ? "yes" : "no";

        public static string Describe()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== Periapsis flight state ===");

            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null)
            {
                sb.AppendLine("No DemoFreePlayHost in the scene — not in the world scene.");
                return sb.ToString();
            }

            sb.AppendLine($"mode            : {WorldState.CurrentMode}");
            sb.AppendLine($"site requested  : {_lastRequestedSite}");
            var session = host.Session;
            if (session == null)
            {
                sb.AppendLine("session         : NULL — nothing is stepping yet.");
                sb.AppendLine("                  Loading, or paused before the session was built.");
                sb.AppendLine("                  Any craft position read now is the raw spawn placement.");
                return sb.ToString();
            }

            sb.AppendLine($"UT              : {session.UniversalTime:F2}");
            sb.AppendLine($"vessels         : {session.VesselCount}");
            sb.AppendLine($"landed / crashed: {session.IsLanded} / {session.IsCrashed}");
            // Plan 062: last impact summary.
            if (session.LastImpact is { } impact)
            {
                sb.AppendLine(string.Format(
                    System.Globalization.CultureInfo.InvariantCulture,
                    "last impact   : {0:F1} m/s at UT {1:F2}: {2}",
                    impact.Speed, impact.Time, impact.FormattedMessage));
            }
            // restingOnPad first: it is the one that actually distinguishes pad from runway.
            sb.AppendLine($"restingOnPad    : {session.IsRestingOnPad}   " +
                          $"(spawnedOnPad flag is true for runway launches too — do not read it as the site)");
            sb.AppendLine($"aftClearance    : {session.AftClearance:F3} m");
            sb.AppendLine($"facility ready  : {session.FacilityCollisionReady}");
            sb.AppendLine($"resting surface : {session.RestingFacilitySurfaceRadiusMetres:F3} m " +
                          (session.RestingFacilitySurfaceRadiusMetres > 0 ? "(on a facility)" : "(none — terrain)"));

            if (session.TryGetPrimaryContactRadius(out var contact))
                sb.AppendLine($"contact radius  : {contact:F3} m");

            if (session.TryGetPrimaryRelativeState(out var rel, out _))
            {
                var r = rel.Position.Magnitude;
                sb.AppendLine($"vessel radius   : {r:F3} m");
                if (contact > 0)
                    sb.AppendLine($"  vessel - contact: {(r - contact):F3} m");
            }

            var spheres = session.GetVesselCollisionSpheres();
            sb.AppendLine($"collision spheres: {(spheres == null ? 0 : spheres.Count)}");
            // Plan 071: what is controlled and who is aboard.
            sb.AppendLine($"controlled kind  : {session.PrimaryKind}; crew aboard: " +
                          string.Join(", ", session.PrimaryCrew.Values.SelectMany(n => n)));

            if (session.IsGroundContactVessel)
            {
                var summary = session.LastContactSummary;
                sb.AppendLine($"contacts: loaded {summary.LoadedContactCount}/{session.ContactReadouts.Count} " +
                             $"drivable={session.IsDrivable.ToString()[0].ToString().ToLowerInvariant()} " +
                             $"view={session.EffectiveViewMode}");
            }

            sb.Append(DescribeGeometry(host));
            return sb.ToString();
        }

        /// <summary>
        /// The geometric half of <see cref="Describe"/>: how the craft's own rendered geometry sits
        /// against the nearest facility collision surface, measured along true local up. This is the
        /// question "is the craft inside the runway" in the form that can actually answer it.
        /// </summary>
        private static string DescribeGeometry(DemoFreePlayHost host)
        {
            var sb = new StringBuilder();
            var anchor = host.KscTransform;
            if (anchor == null)
                return "geometry        : no KSC anchor yet.\n";

            var vessel = Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                               .FirstOrDefault(t => t.name.StartsWith("Vessel_"));
            if (vessel == null)
                return "geometry        : no vessel root in the scene.\n";

            var up = anchor.up;
            var origin = vessel.position;

            // Lowest rendered point of the craft, relative to its root, along true up.
            var lowest = float.MaxValue;
            var lowestName = "";
            foreach (var r in vessel.GetComponentsInChildren<MeshRenderer>(false))
            {
                var b = r.bounds;
                for (var i = 0; i < 8; i++)
                {
                    var corner = new Vector3(
                        (i & 1) == 0 ? b.min.x : b.max.x,
                        (i & 2) == 0 ? b.min.y : b.max.y,
                        (i & 4) == 0 ? b.min.z : b.max.z);
                    var h = Vector3.Dot(corner - origin, up);
                    if (h < lowest) { lowest = h; lowestName = r.gameObject.name; }
                }
            }

            sb.AppendLine($"geometry (relative to the craft root, along true local up):");
            if (lowest < float.MaxValue)
                sb.AppendLine($"  lowest craft geometry : {lowest,8:F3} m  ({lowestName})");

            var mask = FacilityCollisionBuilder.CollisionLayerMask;
            if (mask == 0)
            {
                sb.AppendLine("  facility surface      : collision layer not configured.");
                return sb.ToString();
            }

            // Cast down from well above, so the ray starts outside anything and crosses every
            // surface on the way past the craft.
            var hits = Physics.RaycastAll(origin + up * 300f, -up, 600f, mask)
                              .OrderBy(x => x.distance).ToArray();
            if (hits.Length == 0)
            {
                sb.AppendLine("  facility surfaces     : none within +/-300 m (site not built?).");
                return sb.ToString();
            }

            // Every surface the vertical crosses, not just the nearest. Reporting only the nearest
            // is wrong wherever geometry is layered: on the pad it picks col_box_PadFXReceiver, an
            // effects box the craft legitimately overlaps, and then calls a healthy craft
            // "embedded". The interesting one is the highest surface BELOW the craft's underside —
            // that is what is holding it up.
            sb.AppendLine("  facility surfaces crossed (highest first):");
            foreach (var h in hits)
                sb.AppendLine($"      {300f - h.distance,8:F3} m  {h.collider.name}");

            if (lowest >= float.MaxValue)
                return sb.ToString();

            float? supporting = null;
            var supportingName = "";
            foreach (var h in hits)
            {
                var height = 300f - h.distance;
                if (height > lowest)
                    continue;               // above the craft's underside: not holding it up
                if (supporting == null || height > supporting.Value)
                {
                    supporting = height;
                    supportingName = h.collider.name;
                }
            }

            if (supporting == null)
            {
                sb.AppendLine("  => no surface below the craft's underside: every crossed surface is " +
                              "above it, so the craft is inside or under all of them.");
                return sb.ToString();
            }

            var gap = lowest - supporting.Value;
            sb.AppendLine($"  supporting surface    : {supporting.Value,8:F3} m  ({supportingName})");
            sb.AppendLine($"  => craft is {Mathf.Abs(gap):F3} m {(gap < 0 ? "EMBEDDED IN" : "clear of")} it");
            return sb.ToString();
        }

        private static bool TryParseSite(string site, out LaunchSite parsed)
        {
            parsed = LaunchSite.Pad;
            if (string.IsNullOrWhiteSpace(site))
                return true;
            switch (site.Trim().ToLowerInvariant())
            {
                case "pad": parsed = LaunchSite.Pad; return true;
                case "runway": parsed = LaunchSite.Runway; return true;
                default: return false;
            }
        }

        /// <summary>
        /// Absolute path if the file exists; otherwise resolve against the active game's
        /// Ships/VAB and Ships/SPH, then the content root, then the working directory.
        /// Null when nothing matches.
        /// </summary>
        private static string ResolveCraftPath(string craftPath)
        {
            if (string.IsNullOrWhiteSpace(craftPath))
                return null;
            if (System.IO.File.Exists(craftPath))
                return System.IO.Path.GetFullPath(craftPath);

            // Plan 060: check the active game's Ships/VAB and Ships/SPH.
            var slug = WorldState.ActiveGameSlug;
            if (!string.IsNullOrEmpty(slug))
            {
                var folder = GameSaveService.GetGameFolder();
                foreach (var dir in new[] { folder.ShipsVabPath(slug), folder.ShipsSphPath(slug) })
                {
                    if (!System.IO.Directory.Exists(dir)) continue;
                    var candidate = System.IO.Path.Combine(dir, craftPath);
                    if (System.IO.File.Exists(candidate))
                        return candidate;
                    // Try with .craft extension appended.
                    if (!candidate.EndsWith(".craft", System.StringComparison.OrdinalIgnoreCase))
                    {
                        var withExt = candidate + ".craft";
                        if (System.IO.File.Exists(withExt))
                            return withExt;
                    }
                }
            }

            var svc = ContentRootService.Instance;
            var roots = new[]
            {
                svc != null && svc.Roots != null ? svc.Roots.InstallRoot : null,
                System.IO.Directory.GetCurrentDirectory(),
            };
            foreach (var root in roots)
            {
                if (string.IsNullOrEmpty(root))
                    continue;
                var candidate = System.IO.Path.Combine(root, craftPath);
                if (System.IO.File.Exists(candidate))
                    return System.IO.Path.GetFullPath(candidate);
            }

            // Plan 081: a bare stock craft name ("Kerbal X") from the install's own Ships folders.
            var install = svc != null && svc.Roots != null ? svc.Roots.InstallRoot : null;
            if (!string.IsNullOrEmpty(install))
            {
                var file = craftPath.EndsWith(".craft", System.StringComparison.OrdinalIgnoreCase) ? craftPath : craftPath + ".craft";
                foreach (var sub in new[] { "VAB", "SPH" })
                {
                    var candidate = System.IO.Path.Combine(install, "Ships", sub, file);
                    if (System.IO.File.Exists(candidate))
                        return candidate;
                }
            }
            return null;
        }

        // --- Staging test support (plan 045) ---

        /// <summary>
        /// Request a stage activation on the next sim step. Returns false if no session exists.
        /// </summary>
        public static bool RequestStage()
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host?.Session == null)
            {
                Debug.LogError("[Periapsis.Harness] No flight session — launch first.");
                return false;
            }
            var c = host.Session.CurrentControls;
            // C# 9 compatible: cannot use 'with' on structs in Unity scripts
            host.Session.SetControls(new Sim.Physics.FlightControls(
                c.Throttle, c.Attitude, c.PitchRate, c.YawRate, c.RollRate,
                StageRequested: true,
                TranslateRight: c.TranslateRight, TranslateUp: c.TranslateUp,
                TranslateForward: c.TranslateForward, Brake: c.Brake));
            Debug.Log("[Periapsis.Harness] Stage requested.");
            return true;
        }

        // --- Flight-control test support (plan 049) ---

        // Live-loop input overrides (plan 049). DemoFreePlayHost rebuilds FlightControls from the
        // keyboard every frame, so a SetControls from here survives at most one frame. The host
        // calls ApplyInputOverrides while building the controls; these fields feed it.
        private static bool _stagePending;
        private static float _pulseStart = float.NaN;
        private static float _pulseEnd = float.NaN;
        private static double _pulsePitch;

        /// <summary>
        /// Schedule a pitch input of <paramref name="pitch"/> for <paramref name="durationSeconds"/>
        /// game seconds, starting <paramref name="delaySeconds"/> from now. Timed in the host's frame
        /// loop, so the pulse length does not depend on MCP call latency.
        /// </summary>
        public static void SchedulePitchPulse(float delaySeconds, float durationSeconds, double pitch = 1.0)
        {
            _pulseStart = Time.time + delaySeconds;
            _pulseEnd = _pulseStart + durationSeconds;
            _pulsePitch = pitch;
        }

        /// <summary>Press the stage key once, on the next frame of the live loop.</summary>
        public static void PressStage() => _stagePending = true;

        /// <summary>The thruster groups the physics flies, with their feed tanks (diagnostic).</summary>
        public static string DescribeEngineFeed()
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null) return "no session";
            return "unlimited=" + host.Session.UnlimitedPropellant + " rcs=" + host.Session.RcsEnabled + " | " + host.Session.DescribeEngineFeed();
        }

        /// <summary>Plan 087: per vessel, landed or not, CoM height above the pad deck and the terrain, distance from the pad.</summary>
        public static string DescribeVesselRest()
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null) return "no session";
            return host.Session.DescribeVesselRest();
        }

        /// <summary>
        /// Plan 095: per part of one vessel, height above the pad deck plane (metres, along local up) of its origin,
        /// its collision sphere's bottom, its drag-cube box's bottom (sim), and its rendered mesh's bottom (the sim
        /// origin plus the drawn mesh's reach below the drawn origin, so the renderer's root shift does not enter).
        /// Lowest box first, then the minimum of each column.
        /// </summary>
        public static string RestHeights(int vesselIndex = 0, int maxLines = 10)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host?.Session == null) return "no session";
            var text = host.Session.DescribePartRestHeights(vesselIndex);
            var lines = text.Split(new[] { '\n' }, System.StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length < 2) return text;
            var renderer = host.GetComponent<PartVesselRenderer>();
            var siteGo = GameObject.Find("KSC_Site");
            var bodies = host.GetComponent<BodyRenderer>();
            if (renderer == null || siteGo == null || bodies == null || !bodies.TryGetBodyTransform(host.Session.PadBodyId, out var body))
                return "no renderer, site or body transform";
            var up = (siteGo.transform.position - body.position).normalized;
            var clones = new Dictionary<string, GameObject>();
            if (host.LastFrame != null)
            {
                foreach (var vessel in host.LastFrame.Vessels)
                {
                    if (vessel.Index != vesselIndex || vessel.Parts == null) continue;
                    var children = renderer.GetVesselChildren(vessel.Index);
                    if (children == null) continue;
                    for (var p = 0; p < vessel.Parts.Count && p < children.Count; p++)
                        if (!string.IsNullOrEmpty(vessel.Parts[p].PartInstanceId) && children[p] != null)
                            clones[vessel.Parts[p].PartInstanceId] = children[p];
                }
            }
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            var rows = new List<(double Box, string Line)>();
            double minOrigin = double.MaxValue, minSphere = double.MaxValue, minBox = double.MaxValue, minMesh = double.MaxValue;
            for (var i = 1; i < lines.Length; i++)
            {
                var f = lines[i].TrimEnd('\r').Split('\t');
                if (f.Length < 5) continue;
                var origin = double.Parse(f[2], ci);
                var sphere = f[3] == "-" ? double.NaN : double.Parse(f[3], ci);
                var box = f[4] == "-" ? double.NaN : double.Parse(f[4], ci);
                var mesh = double.NaN;
                if (clones.TryGetValue(f[0], out var clone))
                {
                    var lowest = float.MaxValue;
                    foreach (var mr in clone.GetComponentsInChildren<MeshRenderer>())
                    {
                        if (!mr.enabled) continue;
                        var mf = mr.GetComponent<MeshFilter>();
                        if (mf == null || mf.sharedMesh == null) continue;
                        var verts = mf.sharedMesh.vertices;
                        var m = mr.transform.localToWorldMatrix;
                        for (var v = 0; v < verts.Length; v++)
                        {
                            var d = Vector3.Dot(m.MultiplyPoint3x4(verts[v]), up);
                            if (d < lowest) lowest = d;
                        }
                    }
                    if (lowest < float.MaxValue)
                        mesh = origin + (lowest - Vector3.Dot(clone.transform.position, up));
                }
                minOrigin = System.Math.Min(minOrigin, origin);
                if (!double.IsNaN(sphere)) minSphere = System.Math.Min(minSphere, sphere);
                if (!double.IsNaN(box)) minBox = System.Math.Min(minBox, box);
                if (!double.IsNaN(mesh)) minMesh = System.Math.Min(minMesh, mesh);
                rows.Add((double.IsNaN(box) ? origin : box, string.Format(ci, "  {0,-22} origin {1,7:F3}  sphere {2,7:F3}  box {3,7:F3}  mesh {4,7:F3}",
                    f[1], origin, sphere, box, mesh)));
            }
            rows.Sort((a, b) => a.Box.CompareTo(b.Box));
            var sb = new StringBuilder();
            sb.AppendLine("vessel " + vesselIndex + " " + lines[0].TrimEnd('\r'));
            for (var i = 0; i < rows.Count && i < maxLines; i++) sb.AppendLine(rows[i].Line);
            System.Func<double, string> col = x => x == double.MaxValue ? "-" : x.ToString("F3", ci);
            sb.AppendLine("lowest above deck: origin " + col(minOrigin) + "  sphere " + col(minSphere) + "  box " + col(minBox) + "  mesh " + col(minMesh));
            return sb.ToString();
        }

        /// <summary>Switch RCS on or off and report the thrusters, how many fired last step, and monopropellant.</summary>
        public static string Rcs(bool? on = null)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null) return "no session";
            var s = host.Session;
            if (on.HasValue) s.RcsEnabled = on.Value;
            int Firing(double[] a) { var n = 0; if (a != null) foreach (var v in a) if (v > 1e-6) n++; return n; }
            double mono = 0;
            if (s.PrimaryInventory != null)
                foreach (var t in s.PrimaryInventory.Tanks)
                    if (t.Definition.Name == "MonoPropellant") mono += t.Amount;
            return "rcs=" + s.RcsEnabled + " thrusters=" + (s.LastRcsThrusters?.Count ?? 0)
                + " firingTorque=" + Firing(s.LastRcsTorqueFiringThrusters)
                + " firingTranslate=" + Firing(s.LastRcsTranslationFiringThrusters)
                + " mono=" + mono.ToString("F3");
        }

        /// <summary>
        /// Plan 148: one line per RCS thruster of the primary vessel (index, CoM-relative position, thrust, and the
        /// direction or OMNI), then "directional N of M".
        /// </summary>
        public static string DescribeRcsThrusters()
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null) return "no session";
            var list = host.Session.LastRcsThrusters;
            if (list == null) return "no RCS thrusters yet (LastRcsThrusters is null before the first step)";
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            var directional = 0;
            for (var i = 0; i < list.Count; i++)
            {
                var t = list[i];
                var d = t.Direction;
                var omni = d.X * d.X + d.Y * d.Y + d.Z * d.Z < 1e-12;
                if (!omni) directional++;
                sb.AppendLine(string.Format(ci, "  [{0}] pos ({1:F3}, {2:F3}, {3:F3})  thrust {4:F1} N  {5}", i,
                    t.ComRelativePosition.X, t.ComRelativePosition.Y, t.ComRelativePosition.Z, t.ThrustNewtons,
                    omni ? "OMNI" : string.Format(ci, "dir ({0:F3}, {1:F3}, {2:F3})", d.X, d.Y, d.Z)));
            }
            sb.AppendLine("directional " + directional + " of " + list.Count);
            return sb.ToString();
        }

        /// <summary>
        /// Plan 142: hold a full rotation command about <paramref name="axis"/> ("pitch", "yaw" or "roll") for
        /// <paramref name="seconds"/> of sim time on the current primary vessel, with RCS on and stability assist off,
        /// stepping the session synchronously at 0.02 s, then release. Reports the velocity change (total, the part gravity
        /// accounts for, and the remainder attributable to the rotation firing, in inertial axes and in the vessel frame at
        /// the start attitude: forward, up, right), the angular rate reached, the RCS propellant used, and the orbit
        /// before and after. RCS state, stability assist and the commands are restored afterwards; the spin the run
        /// built up is NOT nulled (assist is back on, so it damps).
        /// Plan 143: <paramref name="axis"/> may also be a full translate command, "forward", "back", "up", "down",
        /// "right" or "left"; the remainder is then the translation firing.
        /// </summary>
        public static string RcsRotationDrift(string axis, double seconds)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var session = host != null ? host.Session : null;
            if (session == null || !session.TryPrimaryPhys(out var start, out var body))
                return "no session / no primary physics";
            var key = axis == null ? "" : axis.Trim().ToLowerInvariant();
            var tForward = key == "forward" ? 1.0 : key == "back" ? -1.0 : 0.0;
            var tUp = key == "up" ? 1.0 : key == "down" ? -1.0 : 0.0;
            var tRight = key == "right" ? 1.0 : key == "left" ? -1.0 : 0.0;
            var translating = System.Math.Abs(tForward) + System.Math.Abs(tUp) + System.Math.Abs(tRight) > 0.5;
            if (key != "pitch" && key != "yaw" && key != "roll" && !translating)
                return "axis must be pitch, yaw, roll, forward, back, up, down, right or left";

            const double dt = 0.02;
            var rate = Sim.Physics.FlightControls.AttitudeHoldCivilityCeilingRadPerSec;
            var pitch = key == "pitch" ? rate : 0.0;
            var yaw = key == "yaw" ? rate : 0.0;
            var roll = key == "roll" ? rate : 0.0;
            var mu = body.Mu;
            var radius = body.EquatorialRadius ?? 0.0;

            var rcsBefore = session.RcsEnabled;
            var assistBefore = session.StabilityAssistEnabled;
            var c0 = session.CurrentControls;
            var throttle = c0.Throttle;
            var monoBefore = RcsPropellantKg(session);
            var orbitBefore = AscentOrbit(start.Position, start.Velocity, mu, radius);
            var attitude0 = c0.Attitude;
            var forward = attitude0.Rotate(Sim.Math.Vec3.UnitZ);
            var up = attitude0.Rotate(Sim.Math.Vec3.UnitY);
            var right = attitude0.Rotate(Sim.Math.Vec3.UnitX);

            session.RcsEnabled = true;
            session.StabilityAssistEnabled = false;

            var steps = System.Math.Max(1, (int)System.Math.Round(seconds / dt));
            var gravityDv = Sim.Math.Vec3.Zero;
            var peakRate = 0.0;
            var firingSeen = 0;
            for (var i = 0; i < steps; i++)
            {
                if (session.TryPrimaryPhys(out var before, out _))
                {
                    var r = before.Position.Magnitude;
                    if (r > 0.0)
                        gravityDv = gravityDv + before.Position * (-mu / (r * r * r) * dt);
                }
                session.SetControls(WithTranslate(WithRates(session.CurrentControls, throttle, pitch, yaw, roll), tRight, tUp, tForward));
                session.Step(dt);
                var w = session.AngularVelocity.Magnitude;
                if (w > peakRate) peakRate = w;
                var fired = translating ? session.LastRcsTranslationFiringThrusters : session.LastRcsTorqueFiringThrusters;
                if (fired != null)
                    foreach (var f in fired)
                        if (f > 1e-6) { firingSeen++; break; }
            }

            var omega = session.AngularVelocity;
            var omegaControl = session.ControlFrame.Inverse.Rotate(omega);
            session.SetControls(WithTranslate(WithRates(session.CurrentControls, throttle, 0.0, 0.0, 0.0), 0.0, 0.0, 0.0));
            session.RcsEnabled = rcsBefore;
            session.StabilityAssistEnabled = assistBefore;

            if (!session.TryPrimaryPhys(out var end, out _))
                return "lost the primary vessel";
            var orbitAfter = AscentOrbit(end.Position, end.Velocity, mu, radius);
            var dvTotal = end.Velocity - start.Velocity;
            var dvRcs = dvTotal - gravityDv;
            var monoUsed = monoBefore - RcsPropellantKg(session);
            var ci = System.Globalization.CultureInfo.InvariantCulture;

            string Split(Sim.Math.Vec3 v) =>
                "forward " + Sim.Math.Vec3.Dot(v, forward).ToString("F4", ci)
                + " up " + Sim.Math.Vec3.Dot(v, up).ToString("F4", ci)
                + " right " + Sim.Math.Vec3.Dot(v, right).ToString("F4", ci);

            var sb = new StringBuilder();
            sb.AppendLine("RcsRotationDrift " + key + " for " + (steps * dt).ToString("F1", ci) + " s (RCS on, assist off, throttle "
                + throttle.ToString("F2", ci) + ", command " + (translating ? "translate " + key : rate.ToString("F4", ci) + " rad/s") + ", thrusters "
                + (session.LastRcsThrusters != null ? session.LastRcsThrusters.Count : 0) + ", steps with torque thrusters firing "
                + firingSeen + "/" + steps + (translating ? ", translate command" : "") + ")");
            sb.AppendLine("dv total  " + dvTotal.Magnitude.ToString("F4", ci) + " m/s");
            sb.AppendLine("dv gravity (sum of g*dt) " + gravityDv.Magnitude.ToString("F4", ci) + " m/s");
            sb.AppendLine("dv " + (translating ? "translation" : "rotation") + " firing (total minus gravity) " + dvRcs.Magnitude.ToString("F4", ci)
                + " m/s, vessel frame at start: " + Split(dvRcs));
            sb.AppendLine("angular rate: peak " + peakRate.ToString("F4", ci) + " rad/s, end " + omega.Magnitude.ToString("F4", ci)
                + " rad/s, body " + BodyVec(omega) + ", control frame (pitch, yaw, roll) " + BodyVec(omegaControl));
            sb.AppendLine("RCS propellant used " + monoUsed.ToString("F3", ci) + " kg (" + monoBefore.ToString("F3", ci) + " -> "
                + RcsPropellantKg(session).ToString("F3", ci) + ")");
            sb.AppendLine("orbit before: Ap " + FormatApsis(orbitBefore.Apoapsis) + " Pe " + FormatApsis(orbitBefore.Periapsis)
                + " e " + orbitBefore.Eccentricity.ToString("F5", ci));
            sb.AppendLine("orbit after:  Ap " + FormatApsis(orbitAfter.Apoapsis) + " Pe " + FormatApsis(orbitAfter.Periapsis)
                + " e " + orbitAfter.Eccentricity.ToString("F5", ci));
            var result = sb.ToString();
            Debug.Log("[Periapsis.Harness] RcsRotationDrift\n" + result);
            return result;
        }

        /// <summary>Plan 143: <paramref name="c0"/> with the three translate commands replaced.</summary>
        private static Sim.Physics.FlightControls WithTranslate(Sim.Physics.FlightControls c0, double right, double up, double forward) =>
            new Sim.Physics.FlightControls(
                c0.Throttle, c0.Attitude, c0.PitchRate, c0.YawRate, c0.RollRate,
                StageRequested: c0.StageRequested,
                TranslateRight: right, TranslateUp: up,
                TranslateForward: forward, Brake: c0.Brake);

        /// <summary>Plan 142: total monopropellant mass (kg) on the primary vessel.</summary>
        private static double RcsPropellantKg(Periapsis.Sim.Presentation.DemoFreePlaySession session)
        {
            double kg = 0;
            if (session.PrimaryInventory != null)
                foreach (var t in session.PrimaryInventory.Tanks)
                    if (t.Definition.Name == "MonoPropellant") kg += t.Amount * t.Definition.DensityKgPerUnit;
            return kg;
        }

        /// <summary>
        /// Hold a spring slider in the docked tool (by GameObject name, e.g. "Slider_prograde") at a
        /// deflection in -1..1 for some real seconds, as a held drag would.
        /// </summary>
        public static string HoldDockedSlider(string sliderName, float deflection, float seconds)
        {
            var hud = Object.FindObjectOfType<FlightHud>();
            var rail = hud != null ? hud.GetComponentInChildren<UiToolRail>(true) : null;
            var panel = rail != null ? rail.DockedPanelRoot : null;
            if (panel == null || !panel.gameObject.activeInHierarchy) return "nothing docked";
            foreach (var sp in panel.GetComponentsInChildren<UiSpringSlider>())
            {
                if (sp.name != sliderName) continue;
                sp.HoldFor(deflection, seconds);
                return "holding " + sliderName + " at " + deflection + " (rate " + sp.RateFor(deflection).ToString("F3") + "/s)";
            }
            return "no slider " + sliderName;
        }

        /// <summary>
        /// Every game with its save-point and craft counts. With <paramref name="deleteEmpty"/>, deletes the
        /// "Sandbox" games that hold no save points and no craft (the ones Editor Play and harness launches
        /// used to leave behind), except the active one.
        /// </summary>
        public static string ListGames(bool deleteEmpty = false)
        {
            var folder = GameSaveService.GetGameFolder();
            var sb = new StringBuilder();
            int deleted = 0;
            foreach (var g in folder.EnumerateGames())
            {
                var saves = folder.ListSavePoints(g.Slug).Count;
                var craft = folder.ListCraft(g.Slug, "VAB").Count + folder.ListCraft(g.Slug, "SPH").Count;
                var empty = saves == 0 && craft == 0
                    && string.Equals(g.Info.Name, GameSaveService.SandboxName, System.StringComparison.OrdinalIgnoreCase)
                    && g.Slug != WorldState.ActiveGameSlug;
                if (deleteEmpty && empty)
                {
                    folder.DeleteGame(g.Slug);
                    deleted++;
                    continue;
                }
                sb.AppendLine($"{g.Slug}  name='{g.Info.Name}' saves={saves} craft={craft}{(empty ? "  (empty sandbox)" : "")}");
            }
            if (deleteEmpty) sb.AppendLine("deleted " + deleted + " empty sandbox game(s)");
            return sb.ToString();
        }

        /// <summary>Delete every game named "Sandbox" except <paramref name="keepSlug"/>. Other games are never touched.</summary>
        public static string DeleteSandboxesExcept(string keepSlug)
        {
            var folder = GameSaveService.GetGameFolder();
            if (folder.TryGetGame(keepSlug) == null) return "keep game '" + keepSlug + "' not found; nothing deleted";
            int n = 0;
            foreach (var g in folder.EnumerateGames())
            {
                if (g.Slug == keepSlug) continue;
                if (!string.Equals(g.Info.Name, GameSaveService.SandboxName, System.StringComparison.OrdinalIgnoreCase)) continue;
                folder.DeleteGame(g.Slug);
                n++;
            }
            return "deleted " + n + " sandbox game(s), kept " + keepSlug;
        }

        /// <summary>Turn the session's unlimited-propellant developer toggle on or off.</summary>
        public static string SetUnlimitedPropellant(bool on)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null) return "no session";
            host.Session.UnlimitedPropellant = on;
            return "unlimited propellant " + (on ? "on" : "off");
        }

        private static double _throttleOverride = double.NaN;

        /// <summary>
        /// Hold the throttle at <paramref name="throttle"/> (0–1) in the live loop; a negative value
        /// hands it back to the keyboard.
        /// </summary>
        public static string HoldThrottle(double throttle)
        {
            _throttleOverride = throttle < 0 ? double.NaN : System.Math.Min(1.0, throttle);
            return double.IsNaN(_throttleOverride) ? "throttle released" : "throttle held at " + _throttleOverride;
        }

        /// <summary>Called by the host after it reads the throttle from the keyboard.</summary>
        internal static void ApplyThrottleOverride(ref double throttle)
        {
            if (!double.IsNaN(_throttleOverride)) throttle = _throttleOverride;
        }

        /// <summary>Called by the host while it builds FlightControls from the keyboard.</summary>
        internal static void ApplyInputOverrides(ref double pitch, ref bool stageRequested)
        {
            if (_stagePending)
            {
                stageRequested = true;
                _stagePending = false;
            }
            var t = Time.time;
            if (!float.IsNaN(_pulseStart) && t >= _pulseStart && t < _pulseEnd)
                pitch = _pulsePitch;
        }

        /// <summary>
        /// Set throttle [0, 1] and pitch input [-1, 1], keeping every other control. Returns false
        /// if no session exists. The live game loop keeps stepping; read the result from the F6 log.
        /// </summary>
        public static bool SetControls(double throttle, double pitchInput)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host?.Session == null)
            {
                Debug.LogError("[Periapsis.Harness] No flight session — launch first.");
                return false;
            }
            var c = host.Session.CurrentControls;
            host.Session.SetControls(new Sim.Physics.FlightControls(
                throttle, c.Attitude, pitchInput, c.YawRate, c.RollRate,
                StageRequested: c.StageRequested,
                TranslateRight: c.TranslateRight, TranslateUp: c.TranslateUp,
                TranslateForward: c.TranslateForward, Brake: c.Brake));
            return true;
        }

        /// <summary>Plan 205: set the stability assist hold mode by name (Current, Prograde, Retrograde, ...).</summary>
        public static string SetStabilityHoldMode(string mode)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host?.Session == null)
                return "no session";
            if (!System.Enum.TryParse<Sim.Physics.StabilityHoldMode>(mode, true, out var m))
                return "unknown mode " + mode;
            host.Session.StabilityHoldMode = m;
            return "hold mode " + m;
        }

        /// <summary>Turn stability assist on or off. Returns false if no session exists.</summary>
        public static bool SetStabilityAssist(bool enabled)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host?.Session == null)
                return false;
            host.Session.StabilityAssistEnabled = enabled;
            return true;
        }

        /// <summary>Start or stop the F6 flight-data CSV. Returns the log path, or null with no host.</summary>
        public static string SetFlightLog(bool enabled)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null)
                return null;
            host.logFlightData = enabled;
            if (!enabled)
                host.CloseFlightLog();
            return host.FlightLogPath;
        }

        /// <summary>
        /// Step the sim <paramref name="count"/> times at <paramref name="dt"/> seconds each.
        /// Returns false if no session exists.
        /// </summary>
        public static bool StepSim(int count = 1, double dt = 0.02)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host?.Session == null)
            {
                Debug.LogError("[Periapsis.Harness] No flight session — launch first.");
                return false;
            }
            for (var i = 0; i < count; i++)
                host.Session.Step(dt);
            return true;
        }

        /// <summary>
        /// Report vessel count, part counts, and assembly part positions for every vessel.
        /// Used to verify that staging preserves geometry and splits the right parts.
        /// </summary>
        public static string DescribeStaging()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== Staging state ===");

            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host?.Session == null)
            {
                sb.AppendLine("No flight session.");
                return sb.ToString();
            }

            var session = host.Session;
            sb.AppendLine($"UT              : {session.UniversalTime:F2}");
            sb.AppendLine($"vessels         : {session.VesselCount}");
            sb.AppendLine($"currentStage    : {session.PrimaryInventory?.CurrentStage ?? -1}");

            var frame = session.CaptureFrame();
            if (frame == null || frame.Vessels == null)
            {
                sb.AppendLine("No frame captured.");
                return sb.ToString();
            }

            for (var v = 0; v < frame.Vessels.Count; v++)
            {
                var fv = frame.Vessels[v];
                var partCount = fv.Parts?.Count ?? 0;
                sb.AppendLine($"  vessel[{v}] '{fv.Name}' parts={partCount}");
                if (fv.Parts != null)
                {
                    foreach (var p in fv.Parts)
                    {
                        sb.AppendLine($"    {p.PartName,-24} pos=({p.VesselBodyLocalPosition.X:F3}, {p.VesselBodyLocalPosition.Y:F3}, {p.VesselBodyLocalPosition.Z:F3})");
                    }
                }
            }

            // Also report World-level assembly parts for geometry verification
            var world = session.World;
            if (world != null)
            {
                sb.AppendLine("  --- World assembly parts ---");
                for (var v = 0; v < world.Vessels.Count; v++)
                {
                    var wv = world.Vessels[v];
                    var asmParts = wv.AssemblyParts;
                    sb.AppendLine($"  vessel[{v}] '{wv.Vessel.Name}' assemblyParts={asmParts?.Count ?? 0}");
                    if (asmParts != null)
                    {
                        foreach (var ap in asmParts)
                        {
                            sb.AppendLine($"    {ap.PartInstanceId,-20} {ap.PartName,-20} pos=({ap.LocalPose.Position.X:F3}, {ap.LocalPose.Position.Y:F3}, {ap.LocalPose.Position.Z:F3}) parent={ap.ParentInstanceId ?? "(root)"}");
                        }
                    }
                }
            }

            return sb.ToString();
        }

        /// <summary>
        /// Plan 083: the primary's stage layout — every part with its stage (istg), parent and the tanks it owns
        /// (resource, tank stage, amount) — plus tanks with no owner, and the inventory's current stage.
        /// </summary>
        public static string DescribeStageLayout(int vesselIndex = 0)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host?.Session == null) return "no session";
            var world = host.Session.World;
            if (vesselIndex < 0 || vesselIndex >= world.Vessels.Count) return "no vessel " + vesselIndex;
            var wv = world.Vessels[vesselIndex];
            var sb = new StringBuilder();
            var inv = wv.Inventory;
            sb.AppendLine("vessel " + vesselIndex + " '" + wv.Vessel.Name + "' currentStage=" + (inv != null ? inv.CurrentStage.ToString() : "-")
                + " tanks=" + (inv != null ? inv.Tanks.Count : 0) + " parts=" + (wv.AssemblyParts?.Count ?? 0));
            var byOwner = new Dictionary<string, List<string>>(System.StringComparer.Ordinal);
            var unowned = new List<string>();
            if (inv != null)
            {
                foreach (var t in inv.Tanks)
                {
                    var label = t.Definition.Name + "@" + t.Stage + " " + t.Amount.ToString("F0") + "/" + t.MaxAmount.ToString("F0");
                    if (t.OwnerPartInstanceId == null) { unowned.Add(label); continue; }
                    if (!byOwner.TryGetValue(t.OwnerPartInstanceId, out var list)) byOwner[t.OwnerPartInstanceId] = list = new List<string>();
                    list.Add(label);
                }
            }
            if (wv.AssemblyParts != null)
            {
                foreach (var p in wv.AssemblyParts)
                {
                    byOwner.TryGetValue(p.PartInstanceId, out var tanks);
                    sb.AppendLine("  " + p.PartInstanceId + " " + p.PartName + " stage=" + (p.Stage.HasValue ? p.Stage.Value.ToString() : "-")
                        + " parent=" + (p.ParentInstanceId ?? "(root)") + (tanks != null ? " tanks[" + string.Join(", ", tanks) + "]" : ""));
                    byOwner.Remove(p.PartInstanceId);
                }
            }
            foreach (var kv in byOwner) sb.AppendLine("  tanks of absent part " + kv.Key + ": " + string.Join(", ", kv.Value));
            if (unowned.Count > 0) sb.AppendLine("  unowned tanks: " + string.Join(", ", unowned));
            return sb.ToString();
        }

        /// <summary>
        /// Plan 083: press stage <paramref name="presses"/> times on the already launched craft at zero throttle,
        /// stepping the sim <paramref name="stepsBetween"/> times after each press, and report the conservation
        /// line after each one: the stage counter, the vessel count, per vessel its parts, tanks and kind, the
        /// LiquidFuel and Oxidizer summed over every vessel, and whether vessel 0 still holds the part that was
        /// its root when the report started (the command part on a stock craft). Launch first with
        /// <see cref="LaunchStock"/> and wait for the session; this method does not launch. The summed
        /// propellant must not change at a press, since staging may move fuel to a dropped piece but never delete it.
        /// </summary>
        public static string StageSequenceReport(int presses, int stepsBetween = 10)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host?.Session == null) return "no session";
            var session = host.Session;
            var world = session.World;

            HoldThrottle(0);
            SetControls(0, 0);

            string rootId = null;
            if (world.Vessels.Count > 0 && world.Vessels[0].AssemblyParts != null)
            {
                foreach (var p in world.Vessels[0].AssemblyParts)
                {
                    if (p.ParentInstanceId == null) { rootId = p.PartInstanceId; break; }
                }
            }

            var sb = new StringBuilder();
            sb.AppendLine("root of vessel 0 at start: " + (rootId ?? "(none)"));
            sb.AppendLine(StageSequenceLine("start", session, rootId));
            for (var i = 1; i <= presses; i++)
            {
                RequestStage();
                StepSim(stepsBetween, 0.02);
                sb.AppendLine(StageSequenceLine("press " + i, session, rootId));
            }
            return sb.ToString();
        }

        private static string StageSequenceLine(string label, Sim.Presentation.DemoFreePlaySession session, string rootId)
        {
            var world = session.World;
            double lf = 0, ox = 0;
            var perVessel = new List<string>();
            for (var v = 0; v < world.Vessels.Count; v++)
            {
                var wv = world.Vessels[v];
                var tankCount = 0;
                if (wv.Inventory != null)
                {
                    tankCount = wv.Inventory.Tanks.Count;
                    foreach (var t in wv.Inventory.Tanks)
                    {
                        if (t.Definition.Name == "LiquidFuel") lf += t.Amount;
                        else if (t.Definition.Name == "Oxidizer") ox += t.Amount;
                    }
                }
                perVessel.Add("[" + v + "] parts=" + (wv.AssemblyParts?.Count ?? 0) + " tanks=" + tankCount + " kind=" + wv.Kind);
            }

            var rootOnPrimary = false;
            if (rootId != null && world.Vessels.Count > 0 && world.Vessels[0].AssemblyParts != null)
            {
                foreach (var p in world.Vessels[0].AssemblyParts)
                {
                    if (p.PartInstanceId == rootId) { rootOnPrimary = true; break; }
                }
            }

            return label + ": counter=" + session.CurrentStage + " vessels=" + world.Vessels.Count
                + " " + string.Join(" ", perVessel)
                + " | LF=" + lf.ToString("F3") + " Ox=" + ox.ToString("F3")
                + " | vessel0 holds root=" + rootOnPrimary;
        }

        /// <summary>
        /// Plan 090: press stage once on the launched craft at zero throttle, then step synchronously at
        /// <paramref name="dt"/> for <paramref name="seconds"/> and log, right after the stage step and every
        /// 0.25 s, each non-primary, non-fixture vessel: index, first part, distance from the primary's CoM,
        /// horizontal distance from the pad centre, height above the pad deck, speed relative to the primary
        /// and whether it is still exempt from colliding with the primary. Ends with the pad-centre distance
        /// difference of every pair of pieces that start with the same part. Launch first; does not launch.
        /// </summary>
        public static string SeparationReport(double seconds, double dt = 0.02)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host?.Session == null) return "no session";
            var session = host.Session;

            HoldThrottle(0);
            SetControls(0, 0);
            var sb = new StringBuilder();
            RequestStage();
            StepSim(1, dt);
            var lastPadDistance = new Dictionary<int, double>();
            sb.AppendLine(SeparationLines("t=0.00", session, lastPadDistance));

            var steps = Mathf.Max(1, (int)System.Math.Round(seconds / dt));
            var logEvery = Mathf.Max(1, (int)System.Math.Round(0.25 / dt));
            for (var i = 1; i <= steps; i++)
            {
                StepSim(1, dt);
                if (i % logEvery == 0 || i == steps)
                    sb.AppendLine(SeparationLines("t=" + (i * dt + dt).ToString("F2"), session, lastPadDistance));
            }

            var world = session.World;
            var byName = new Dictionary<string, List<int>>(System.StringComparer.Ordinal);
            foreach (var kv in lastPadDistance)
            {
                var name = FirstPartName(world.Vessels[kv.Key]);
                if (!byName.TryGetValue(name, out var list))
                    byName[name] = list = new List<int>();
                list.Add(kv.Key);
            }
            foreach (var kv in byName)
            {
                for (var a = 0; a < kv.Value.Count; a++)
                {
                    for (var b = a + 1; b < kv.Value.Count; b++)
                    {
                        sb.AppendLine("pair " + kv.Key + " [" + kv.Value[a] + "] vs [" + kv.Value[b] + "]: padDistance differs by "
                            + System.Math.Abs(lastPadDistance[kv.Value[a]] - lastPadDistance[kv.Value[b]]).ToString("F2") + " m");
                    }
                }
            }

            var report = sb.ToString();
            Debug.Log("[Periapsis.Harness] SeparationReport\n" + report);
            return report;
        }

        private static string FirstPartName(Sim.World.WorldVessel entry) =>
            entry.AssemblyParts != null && entry.AssemblyParts.Count > 0 ? entry.AssemblyParts[0].PartName : "(none)";

        private static string SeparationLines(string label, Sim.Presentation.DemoFreePlaySession session,
            Dictionary<int, double> padDistances)
        {
            var world = session.World;
            var sb = new StringBuilder();
            sb.Append(label).Append(" separating=").Append(session.SeparatingPieceCount).AppendLine();
            if (world.Vessels.Count == 0 || !session.TryPrimaryPhys(out _, out var body))
                return sb.ToString();
            var core = world.Vessels[0].Vessel.RelativeState(body.Mu);
            var deck = session.PadBodyFixedPosition.Magnitude;
            padDistances.Clear();
            for (var i = 1; i < world.Vessels.Count; i++)
            {
                var entry = world.Vessels[i];
                if (entry.Kind == Sim.World.VesselKind.GroundFixture)
                    continue;
                var state = entry.Vessel.RelativeState(body.Mu);
                var bodyFixed = Sim.Frames.BodyFixedFrame.FromInertial(
                    state.Position, body.RotationAngleAt(entry.Vessel.UniversalTime));
                var padFixed = session.PadBodyFixedPosition;
                var angle = System.Math.Acos(System.Math.Clamp(
                    Sim.Math.Vec3.Dot(padFixed.Normalized, bodyFixed.Normalized), -1.0, 1.0));
                var padDistance = padFixed.Magnitude * angle;
                padDistances[i] = padDistance;
                sb.Append("  [").Append(i).Append("] ").Append(FirstPartName(entry))
                    .Append(" dCoM=").Append((state.Position - core.Position).Magnitude.ToString("F2"))
                    .Append(" padDistance=").Append(padDistance.ToString("F2"))
                    .Append(" aboveDeck=").Append((state.Position.Magnitude - deck).ToString("F2"))
                    .Append(" relSpeed=").Append((state.Velocity - core.Velocity).Magnitude.ToString("F2"))
                    .Append(" separating=").Append(session.IsSeparating(i))
                    .AppendLine();
            }
            return sb.ToString();
        }

        /// <summary>
        /// Plan 084: the primary's fuel lines (source part -> target part, and whether both are still aboard),
        /// each thruster group's engine count and the distinct stages of the tanks in its feed set, and the
        /// LiquidFuel remaining per tank stage.
        /// </summary>
        public static string FuelLineReport()
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host?.Session == null) return "no session";
            var world = host.Session.World;
            if (world.Vessels.Count == 0) return "no vessel";
            var wv = world.Vessels[0];
            var sb = new StringBuilder();
            var aboard = new HashSet<string>(System.StringComparer.Ordinal);
            if (wv.AssemblyParts != null)
            {
                foreach (var p in wv.AssemblyParts) aboard.Add(p.PartInstanceId);
            }
            var lines = 0;
            var live = 0;
            if (wv.AssemblyParts != null)
            {
                foreach (var p in wv.AssemblyParts)
                {
                    if (p.FuelLineTargetInstanceId == null) continue;
                    lines++;
                    var sourceAboard = p.ParentInstanceId != null && aboard.Contains(p.ParentInstanceId);
                    var targetAboard = aboard.Contains(p.FuelLineTargetInstanceId);
                    if (sourceAboard && targetAboard) live++;
                    sb.AppendLine("  line " + p.PartInstanceId + ": " + (p.ParentInstanceId ?? "(none)") + " -> "
                        + p.FuelLineTargetInstanceId + " sourceAboard=" + sourceAboard + " targetAboard=" + targetAboard);
                }
            }
            sb.Insert(0, "fuel lines=" + lines + " live=" + live + System.Environment.NewLine);
            sb.AppendLine("engine feed: " + host.Session.DescribeEngineFeed().TrimEnd());
            sb.AppendLine("LiquidFuel by tank stage: " + FuelByStage(wv.Inventory, "LiquidFuel"));
            return sb.ToString();
        }

        /// <summary>
        /// Plan 085: what the flight HUD draws for the stage stack. Builds the same snapshot the HUD reads
        /// (<c>Session.BuildFlightHudSnapshot</c>) and lists each row's stage, engine / activated / burning
        /// counts, <c>FuelFraction</c> (next-drop tank group, the bar beside the row), <c>FeedFuelFraction</c>
        /// (whole feed set, the dry icon), next-to-fire flag and Δv, plus the snapshot's
        /// <c>CurrentStageFuelFraction</c>.
        /// </summary>
        public static string DescribeStageStack()
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host?.Session == null) return "no session";
            var maybeSnapshot = host.Session.BuildFlightHudSnapshot();
            if (maybeSnapshot == null) return "no snapshot";
            var snapshot = maybeSnapshot.Value;
            var sb = new StringBuilder();
            sb.AppendLine("CurrentStageFuelFraction=" + snapshot.CurrentStageFuelFraction.ToString("F3")
                + " rows=" + snapshot.StageStack.Count);
            foreach (var row in snapshot.StageStack)
            {
                sb.AppendLine("  stage " + row.Stage
                    + " engines=" + row.EngineCount
                    + " activated=" + row.ActivatedEngineCount
                    + " burning=" + row.BurningEngineCount
                    + " fuel=" + row.FuelFraction.ToString("F3")
                    + " feedFuel=" + row.FeedFuelFraction.ToString("F3")
                    + " next=" + row.IsNextStageToFire
                    + " dv=" + row.DeltaVMetresPerSecond.ToString("F0"));
            }
            return sb.ToString();
        }

        /// <summary>"stage:amount/max" per tank stage (highest first), summed over tanks of one resource.</summary>
        private static string FuelByStage(Sim.Resources.ResourceInventory inv, string resource)
        {
            if (inv == null) return "(no inventory)";
            var amount = new SortedDictionary<int, double>();
            var max = new SortedDictionary<int, double>();
            foreach (var t in inv.Tanks)
            {
                if (t.Definition.Name != resource) continue;
                amount.TryGetValue(t.Stage, out var a);
                max.TryGetValue(t.Stage, out var m);
                amount[t.Stage] = a + t.Amount;
                max[t.Stage] = m + t.MaxAmount;
            }
            var parts = new List<string>();
            foreach (var stage in amount.Keys.Reverse())
                parts.Add(stage + ":" + amount[stage].ToString("F1") + "/" + max[stage].ToString("F1"));
            return parts.Count == 0 ? "(none)" : string.Join(" ", parts);
        }

        /// <summary>
        /// Plan 084: burn at full throttle for <paramref name="seconds"/> of sim time on the already launched and
        /// staged craft, and report LiquidFuel and Oxidizer per tank stage before and after, plus the total
        /// consumed. Uses <see cref="SetControls"/>: <see cref="HoldThrottle"/> only reaches the live frame loop,
        /// so a <see cref="StepSim"/> burn that relied on it would burn nothing.
        /// </summary>
        public static string BurnReport(double seconds, double dt = 0.02)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host?.Session == null) return "no session";
            var inv0 = host.Session.PrimaryInventory;
            if (inv0 == null) return "no inventory";
            var sb = new StringBuilder();
            sb.AppendLine("before: LF " + FuelByStage(inv0, "LiquidFuel") + " | Ox " + FuelByStage(inv0, "Oxidizer"));
            var lf0 = TotalOf(inv0, "LiquidFuel");
            var ox0 = TotalOf(inv0, "Oxidizer");

            SetControls(1, 0);
            StepSim(Mathf.Max(1, (int)System.Math.Round(seconds / dt)), dt);
            SetControls(0, 0);

            var inv1 = host.Session.PrimaryInventory;
            if (inv1 == null) return sb + "no inventory after the burn";
            sb.AppendLine("after " + seconds.ToString("F1") + " s: LF " + FuelByStage(inv1, "LiquidFuel") + " | Ox " + FuelByStage(inv1, "Oxidizer"));
            sb.AppendLine("consumed: LF " + (lf0 - TotalOf(inv1, "LiquidFuel")).ToString("F1") + " Ox " + (ox0 - TotalOf(inv1, "Oxidizer")).ToString("F1"));
            return sb.ToString();
        }

        /// <summary>"stage: n tanks, amount/max, fill min..max" per tank stage (highest first) for one resource.</summary>
        private static string FillBalanceByStage(Sim.Resources.ResourceInventory inv, string resource)
        {
            var stages = new SortedDictionary<int, double[]>();
            foreach (var t in inv.Tanks)
            {
                if (t.Definition.Name != resource || t.MaxAmount <= 0) continue;
                var fill = t.Amount / t.MaxAmount;
                if (!stages.TryGetValue(t.Stage, out var s))
                {
                    s = new double[] { 0, 0, 0, double.MaxValue, double.MinValue };
                    stages[t.Stage] = s;
                }
                s[0] += 1;
                s[1] += t.Amount;
                s[2] += t.MaxAmount;
                if (fill < s[3]) s[3] = fill;
                if (fill > s[4]) s[4] = fill;
            }
            var sb = new StringBuilder();
            foreach (var stage in stages.Keys.Reverse())
            {
                var s = stages[stage];
                sb.AppendLine("  stage " + stage + ": " + s[0].ToString("F0") + " tanks, "
                    + s[1].ToString("F1") + "/" + s[2].ToString("F1")
                    + ", fill min " + s[3].ToString("F4") + " max " + s[4].ToString("F4")
                    + ", spread " + (s[4] - s[3]).ToString("F4"));
            }
            return sb.Length == 0 ? "  (none)\n" : sb.ToString();
        }

        /// <summary>
        /// Plan 086: burn at full throttle with stability assist off for <paramref name="seconds"/> of sim time
        /// and report, per tank stage, the LiquidFuel tank count, summed amount/max and the min and max fill
        /// fraction across that stage's tanks (equal stages drain together, so the spread stays near zero),
        /// plus the attitude change in degrees and the final angular speed. Stability assist is restored.
        /// </summary>
        public static string DrainBalanceReport(double seconds, double dt = 0.02)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host?.Session == null) return "no session";
            var session = host.Session;
            var inv0 = session.PrimaryInventory;
            if (inv0 == null) return "no inventory";
            var sb = new StringBuilder();
            sb.AppendLine("before:");
            sb.Append(FillBalanceByStage(inv0, "LiquidFuel"));

            var sasBefore = session.StabilityAssistEnabled;
            var attitude0 = session.EffectiveAttitude;
            SetStabilityAssist(false);
            SetControls(1, 0);
            StepSim(Mathf.Max(1, (int)System.Math.Round(seconds / dt)), dt);
            SetControls(0, 0);

            var inv1 = session.PrimaryInventory;
            var attitude1 = session.EffectiveAttitude;
            var spin = session.AngularVelocity.Magnitude;
            session.StabilityAssistEnabled = sasBefore;
            if (inv1 == null) return sb + "no inventory after the burn";

            sb.AppendLine("after " + seconds.ToString("F1") + " s:");
            sb.Append(FillBalanceByStage(inv1, "LiquidFuel"));
            var cos = Sim.Math.Vec3.Dot(attitude0.Rotate(Sim.Math.Vec3.UnitZ), attitude1.Rotate(Sim.Math.Vec3.UnitZ));
            var angle = System.Math.Acos(System.Math.Max(-1.0, System.Math.Min(1.0, cos))) * 180.0 / System.Math.PI;
            sb.AppendLine("nose attitude change: " + angle.ToString("F2") + " deg, |angular velocity| at end: "
                + spin.ToString("F4") + " rad/s, SAS restored to " + (sasBefore ? "on" : "off"));
            return sb.ToString();
        }

        private static double TotalOf(Sim.Resources.ResourceInventory inv, string resource)
        {
            double total = 0;
            foreach (var t in inv.Tanks)
            {
                if (t.Definition.Name == resource) total += t.Amount;
            }
            return total;
        }

        /// <summary>
        /// Plan 072a: pick a part at the given screen point. Returns a description of the hit,
        /// or "no hit" when nothing is under the cursor.
        /// </summary>
        public static string PickPartAtScreenPoint(float screenX, float screenY)
        {
            var windows = Object.FindObjectOfType<PartActionWindows>();
            if (windows == null)
                return "no PartActionWindows component found";
            var hit = windows.PickAtScreenPoint(new Vector2(screenX, screenY));
            if (hit == null)
                return "no hit";
            var (vesselIndex, partId) = hit.Value;
            return $"vessel={vesselIndex} part={partId}";
        }

        /// <summary>
        /// Plan 072a: describe a part's info snapshot (read-only).
        /// </summary>
        public static string DescribePartInfo(int vesselIndex, string partInstanceId)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null)
                return "no session";
            var info = host.Session.GetPartInfo(vesselIndex, partInstanceId);
            if (info == null)
                return "part not found";
            var sb = new StringBuilder();
            var snap = info.Value;
            sb.AppendLine($"Part: {snap.DisplayName} ({snap.PartName})");
            sb.AppendLine($"  instance: {snap.PartInstanceId}");
            if (snap.Tanks.Count > 0)
            {
                foreach (var t in snap.Tanks)
                    sb.AppendLine($"  tank: {t.ResourceName} {t.Amount:F1}/{t.MaxAmount:F1}");
            }
            if (snap.TemperatureKelvin.HasValue)
                sb.AppendLine($"  temp: {snap.TemperatureKelvin.Value:F0} K / {snap.TemperatureLimitKelvin:F0} K");
            if (snap.CrewNames.Count > 0)
                sb.AppendLine($"  crew: {string.Join(", ", snap.CrewNames)}");
            if (snap.Engine.HasValue)
            {
                var e = snap.Engine.Value;
                sb.AppendLine($"  engine: {e.MaxThrustNewtons:F0} N max, {(e.IsActive ? "active" : "inactive")}{(e.IsFlamedOut ? " [flamed out]" : "")}{(e.ElectricChargePerSecondAtFullThrust > 0 ? $", {e.ElectricChargePerSecondAtFullThrust:F2} EC/s at full thrust" : "")}");
            }
            if (snap.ParachutePhase.HasValue)
                sb.AppendLine($"  parachute: {snap.ParachutePhase.Value}");
            if (snap.IsDecoupler) sb.AppendLine("  [decoupler]");
            if (snap.IsDockingPort) sb.AppendLine("  [docking port]");
            if (snap.IsDeployablePanel) sb.AppendLine("  [deployable panel]");
            if (snap.IsLandingLeg) sb.AppendLine("  [landing leg]");
            return sb.ToString();
        }

        /// <summary>
        /// Plan 072a: for every pick marker, project its collider centre to the screen, pick there and
        /// report whether the pick returned that same part. Occluded parts can legitimately hit a
        /// neighbour, so the count is "self-hits of N visible", plus the per-part lines.
        /// Also sums each part's tank amounts per resource and compares with the vessel inventory.
        /// </summary>
        public static string PickSweep()
        {
            var windows = Object.FindObjectOfType<PartActionWindows>();
            var cam = Camera.main;
            if (windows == null || cam == null) return "no PartActionWindows or camera";
            var sb = new StringBuilder();
            int visible = 0, self = 0, total = 0;
            foreach (var m in Object.FindObjectsOfType<PartPickMarker>())
            {
                total++;
                var box = m.GetComponent<BoxCollider>();
                var world = box != null ? m.transform.TransformPoint(box.center) : m.transform.position;
                var sp = cam.WorldToScreenPoint(world);
                if (sp.z <= 0 || sp.x < 0 || sp.y < 0 || sp.x > Screen.width || sp.y > Screen.height)
                {
                    sb.AppendLine($"  v{m.VesselIndex} {m.PartInstanceId}: off-screen");
                    continue;
                }
                visible++;
                var hit = windows.PickAtScreenPoint(new Vector2(sp.x, sp.y));
                var ok = hit.HasValue && hit.Value.VesselIndex == m.VesselIndex
                    && hit.Value.PartInstanceId == m.PartInstanceId;
                if (ok) self++;
                sb.AppendLine($"  v{m.VesselIndex} {m.PartInstanceId} layer={m.gameObject.layer} box={(box != null ? box.size.ToString("F2") : "none")} @({sp.x:F0},{sp.y:F0}) -> "
                    + (hit.HasValue ? $"v{hit.Value.VesselIndex} {hit.Value.PartInstanceId}" : "no hit") + (ok ? " OK" : ""));
            }
            sb.Insert(0, $"markers={total} visible={visible} selfHits={self}/{visible}\n");
            return sb.ToString();
        }

        /// <summary>
        /// Plan 072a: per-resource sum over every part's snapshot tanks on a vessel versus the
        /// vessel inventory totals (what the HUD shows). Lines end in OK when they agree.
        /// </summary>
        public static string CompareTankTotals(int vesselIndex)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null) return "no session";
            var entry = host.Session.World.Vessels[vesselIndex];
            if (entry.AssemblyParts == null || entry.Inventory == null) return "no parts/inventory";
            var fromParts = new Dictionary<string, double>();
            foreach (var p in entry.AssemblyParts)
            {
                var info = host.Session.GetPartInfo(vesselIndex, p.PartInstanceId);
                if (info == null) continue;
                foreach (var t in info.Value.Tanks)
                    fromParts[t.ResourceName] = (fromParts.TryGetValue(t.ResourceName, out var v) ? v : 0) + t.Amount;
            }
            var fromInv = new Dictionary<string, double>();
            foreach (var t in entry.Inventory.Tanks)
                fromInv[t.Definition.Name] = (fromInv.TryGetValue(t.Definition.Name, out var v) ? v : 0) + t.Amount;
            var sb = new StringBuilder();
            foreach (var kv in fromInv)
            {
                var parts = fromParts.TryGetValue(kv.Key, out var pv) ? pv : 0;
                sb.AppendLine($"  {kv.Key}: parts={parts:F2} vessel={kv.Value:F2}{(System.Math.Abs(parts - kv.Value) < 1e-6 ? " OK" : " MISMATCH")}");
            }
            return sb.ToString();
        }

        /// <summary>Plan 072a: toggle the window for the part at a screen point (bottom-left origin).</summary>
        public static string TogglePartWindowAt(float screenX, float screenY)
        {
            var windows = Object.FindObjectOfType<PartActionWindows>();
            return windows == null ? "no PartActionWindows" : windows.ToggleWindowAt(new Vector2(screenX, screenY));
        }

        /// <summary>
        /// Plan 094: press the Docking tool's "orbit pair" button (through the host method it calls): two
        /// copies of the docking craft 40 m apart, the second targeted. Returns <see cref="DescribeVessels"/>.
        /// </summary>
        public static string SpawnDockingPair()
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null) return "no session";
            host.SpawnOrbitalDockingPair();
            return DescribeVessels();
        }

        /// <summary>
        /// Plan 094: every vessel with its index, name, kind, part count, distance from the primary (vessel 0),
        /// and a marker on the one the session has targeted.
        /// </summary>
        public static string DescribeVessels()
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null) return "no session";
            var s = host.Session;
            var sb = new StringBuilder();
            sb.AppendLine("vessels=" + s.World.Vessels.Count + " target=" +
                (s.TargetVesselIndex.HasValue ? s.TargetVesselIndex.Value.ToString() : "none"));
            for (var i = 0; i < s.World.Vessels.Count; i++)
            {
                var v = s.World.Vessels[i];
                var dist = i == Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex
                    ? "primary"
                    : DistanceToVessel(i).ToString("F1") + " m";
                var mark = s.TargetVesselIndex == i ? "  <- TARGET" : "";
                sb.AppendLine("  [" + i + "] '" + v.Vessel.Name + "' kind=" + v.Kind +
                    " parts=" + (v.AssemblyParts != null ? v.AssemblyParts.Count : 0) +
                    " dist=" + dist + mark);
            }
            return sb.ToString();
        }

        /// <summary>
        /// Plan 094: step the session at 0.02 s for up to <paramref name="seconds"/> and dock with the target the
        /// moment it is inside the dock gate (<c>TryDockWithTarget</c>; a collision auto-capture also counts).
        /// Prints distance and relative speed every 2 s, then the result and <see cref="DescribeVessels"/>.
        /// </summary>
        public static string DockReport(double seconds)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null) return "no session";
            var s = host.Session;
            var sb = new StringBuilder();
            const double dt = 0.02;
            var steps = (int)System.Math.Round(seconds / dt);
            var startVessels = s.World.Vessels.Count;
            var result = "no dock within " + seconds.ToString("F0") + " s";
            for (var i = 0; i <= steps; i++)
            {
                var t = i * dt;
                if (i % 100 == 0 && s.BuildFlightHudSnapshot() is { } hud)
                {
                    sb.AppendLine("t=" + t.ToString("F1") + " s  distance=" +
                        (hud.TargetDistanceMetres.HasValue ? hud.TargetDistanceMetres.Value.ToString("F2") : "-") +
                        " m  relSpeed=" +
                        (hud.TargetRelativeSpeedMetresPerSecond.HasValue ? hud.TargetRelativeSpeedMetresPerSecond.Value.ToString("F2") : "-") +
                        " m/s  canDock=" + hud.CanDock);
                }
                if (s.World.Vessels.Count < startVessels)
                {
                    result = "docked (auto-capture) at t=" + t.ToString("F1") + " s";
                    break;
                }
                if (s.TargetVesselIndex.HasValue && s.BuildFlightHudSnapshot() is { CanDock: true })
                {
                    result = s.TryDockWithTarget()
                        ? "docked at t=" + t.ToString("F1") + " s"
                        : "dock failed at t=" + t.ToString("F1") + " s: " + s.LastDockFailureReason;
                    break;
                }
                if (i < steps)
                    s.Step(dt);
            }
            sb.AppendLine(result);
            sb.Append(DescribeVessels());
            return sb.ToString();
        }

        /// <summary>
        /// Plan 114: after <see cref="SpawnDockingPair"/>, shift the primary <paramref name="lateralMetres"/> sideways
        /// (perpendicular to the line between the two craft and to local up) so it closes past the target instead of
        /// port to port, then step at 0.02 s for <paramref name="seconds"/>. Logs every step where the relative
        /// velocity jumps by more than 0.02 m/s (a collision), the closest centre distance, the old bounding-sphere
        /// sum for comparison, and whether the pair docked. With <paramref name="manualDock"/> false the dock gate is
        /// not used: only the collision/magnet auto-capture can dock. <paramref name="startDistanceMetres"/> above 0 first
        /// moves the primary along the line so the two centres start that far apart.
        /// </summary>
        public static string CollisionPassReport(double lateralMetres, double seconds, bool manualDock = false,
            double startDistanceMetres = 0)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null) return "no session";
            var s = host.Session;
            if (!s.TargetVesselIndex.HasValue) return "no target (SpawnDockingPair first)";
            var target = s.TargetVesselIndex.Value;
            if (!s.TryPrimaryPhys(out var phys, out var body)) return "primary not in physics";
            var toTarget = s.World.Vessels[target].Vessel.RelativeState(body.Mu).Position - phys.Position;
            var side = Sim.Math.Vec3.Cross(toTarget, phys.Position).Normalized;
            // A 40 m approach drifts ~6 m sideways from relative orbital motion before it closes, so a head-on
            // test starts close: move the primary along the line until the centres are startDistanceMetres apart.
            var along = startDistanceMetres > 0
                ? toTarget.Normalized * (toTarget.Magnitude - startDistanceMetres)
                : Sim.Math.Vec3.Zero;
            s.NudgePrimary(side * lateralMetres + along, Sim.Math.Vec3.Zero);
            var sphereSum = Sim.Physics.VesselActivationRanges.CollisionRadius(
                    s.World.Vessels[Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts)
                + Sim.Physics.VesselActivationRanges.CollisionRadius(s.World.Vessels[target].AssemblyParts);

            var sb = new StringBuilder();
            sb.AppendLine("lateral=" + lateralMetres.ToString("F2") + " m  oldSphereSum=" + sphereSum.ToString("F2") + " m");
            const double dt = 0.02;
            var steps = (int)System.Math.Round(seconds / dt);
            var startVessels = s.World.Vessels.Count;
            var minDist = double.MaxValue;
            var minAt = 0.0;
            var contacts = 0;
            Sim.Math.Vec3? lastRel = null;
            var result = "no dock within " + seconds.ToString("F0") + " s";
            for (var i = 0; i <= steps; i++)
            {
                var t = i * dt;
                if (s.World.Vessels.Count < startVessels)
                {
                    result = "docked (auto-capture) at t=" + t.ToString("F2") + " s";
                    break;
                }
                if (!s.TryPrimaryPhys(out phys, out body)) { result = "primary left physics"; break; }
                var other = s.World.Vessels[target].Vessel.RelativeState(body.Mu);
                var d = (other.Position - phys.Position).Magnitude;
                if (d < minDist) { minDist = d; minAt = t; }
                var rel = other.Velocity - phys.Velocity;
                if (lastRel.HasValue && (rel - lastRel.Value).Magnitude > 0.02)
                {
                    contacts++;
                    if (contacts <= 8)
                    {
                        var pair = s.LastVesselPartContact is { } c
                            ? PartNameOf(Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex, c.PartA) + " / " +
                              PartNameOf(target, c.PartB) + " depth=" + c.Depth.ToString("F3")
                            : "sphere";
                        sb.AppendLine("contact t=" + t.ToString("F2") + " s  dist=" + d.ToString("F2") +
                            " m  dv=" + (rel - lastRel.Value).Magnitude.ToString("F3") + " m/s  " + pair);
                    }
                }
                lastRel = rel;
                if (manualDock && s.BuildFlightHudSnapshot() is { CanDock: true })
                {
                    result = s.TryDockWithTarget()
                        ? "docked (manual) at t=" + t.ToString("F2") + " s"
                        : "dock failed: " + s.LastDockFailureReason;
                    break;
                }
                if (i < steps)
                    s.Step(dt);
            }
            sb.AppendLine("contacts=" + contacts + "  minDist=" + minDist.ToString("F2") + " m at t=" + minAt.ToString("F2") +
                " s  relSpeedEnd=" + (lastRel.HasValue ? lastRel.Value.Magnitude.ToString("F3") : "-") + " m/s");
            sb.AppendLine(result);
            return sb.ToString();
        }

        private static string PartNameOf(int vesselIndex, string partInstanceId)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var parts = host != null && host.Session != null ? host.Session.World.Vessels[vesselIndex].AssemblyParts : null;
            if (parts != null)
                foreach (var p in parts)
                    if (p.PartInstanceId == partInstanceId)
                        return p.PartName;
            return partInstanceId;
        }

        /// <summary>
        /// Plan 094: "undock here" on a port of the controlled vessel, through the session's part action (the
        /// path the part window takes). <paramref name="partNameOrId"/> is a part instance id, or a part name
        /// fragment (the first docking port whose joint is docked wins when several match). Returns the result
        /// and <see cref="DescribeVessels"/>.
        /// </summary>
        public static string UndockAt(string partNameOrId)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null) return "no session";
            var s = host.Session;
            var parts = s.World.Vessels[Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts;
            if (parts == null) return "no parts";
            string id = null;
            foreach (var p in parts)
            {
                if (p.PartInstanceId == partNameOrId) { id = p.PartInstanceId; break; }
            }
            if (id == null)
            {
                foreach (var p in parts)
                {
                    if (p.PartName.IndexOf(partNameOrId, System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if (s.ExecuteAction(Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex, p.PartInstanceId,
                            Sim.Presentation.DemoFreePlaySession.ActionUndockHere) == null)
                        return "undocked at " + p.PartInstanceId + System.Environment.NewLine + DescribeVessels();
                }
                return "no docked port matching '" + partNameOrId + "'";
            }
            var err = s.ExecuteAction(Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex, id,
                Sim.Presentation.DemoFreePlaySession.ActionUndockHere);
            return (err ?? "undocked at " + id) + System.Environment.NewLine + DescribeVessels();
        }

        /// <summary>
        /// Plan 072b: dock a lone copy of a port onto the controlled vessel's port
        /// <paramref name="hostPortId"/>, facing it <paramref name="gapMetres"/> out, through the
        /// session's own dock (target + TryDockWithTarget). Sets up a live "undock here" check.
        /// </summary>
        public static string DockLonePortAt(string hostPortId, double gapMetres = 0.3)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null) return "no session";
            var s = host.Session;
            if (!s.TryPrimaryPhys(out var phys, out var body)) return "no physics";
            var entry = s.World.Vessels[Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex];
            var parts = entry.AssemblyParts;
            if (parts == null) return "no parts";
            Sim.Craft.CraftAssemblyPart? hostPort = null;
            foreach (var p in parts) if (p.PartInstanceId == hostPortId) hostPort = p;
            if (hostPort == null) return "no part " + hostPortId;

            // The host port's body-frame arm and outward axis, as the dock merge itself sees it.
            var ports = Sim.Physics.DockingMagnet.PortsOn(parts);
            Sim.Physics.DockingMagnet.Port? hp = null;
            foreach (var port in ports) if (port.PartInstanceId == hostPortId) hp = port;
            if (hp == null) return "not a docking port";
            var att = s.EffectiveAttitude;
            var outWorld = att.Rotate(hp.Value.BodyOut);
            var portWorld = phys.Position + att.Rotate(hp.Value.BodyPosition);

            // A one-part target: its port at its CoM, identity part pose (outward = body +Z), turned
            // to face the host port.
            var targetAtt = Sim.Physics.DockingMagnet.RotationFromTo(Sim.Math.Vec3.UnitZ, outWorld * -1.0);
            var targetPos = portWorld + outWorld * gapMetres;
            var targetPart = new Sim.Craft.CraftAssemblyPart("dockTarget_1", hostPort.Value.PartName,
                new Sim.Math.Pose(Sim.Math.Vec3.Zero, Sim.Math.Quat.Identity), hostPort.Value.MassKg ?? 50);
            var el = Sim.Orbit.TwoBody.ElementsFromState(body.Mu,
                new Sim.Orbit.StateVector(targetPos, phys.Velocity), phys.UniversalTime, body.Id);
            var rails = new Sim.Vessel.RailsVessel(body.Id, el, phys.UniversalTime, "Dock target");
            s.World.AddVessel(rails, null, new[] { hostPort.Value.PartName }, entry.Sit,
                new[] { targetPart }, targetAtt, onRails: true);

            var targetIndex = s.World.Vessels.Count - 1;
            for (var k = 0; k < s.World.Vessels.Count && s.TargetVesselIndex != targetIndex; k++)
                s.CycleTarget();
            if (s.TargetVesselIndex != targetIndex) return "could not target";
            return s.TryDockWithTarget() ? "docked, vessels=" + s.World.Vessels.Count : "dock failed: " + s.LastDockFailureReason;
        }

        /// <summary>Plan 072b: open a part's window by id (for parts the camera cannot see).</summary>
        public static string OpenPartWindow(int vesselIndex, string partInstanceId)
        {
            var windows = Object.FindObjectOfType<PartActionWindows>();
            return windows == null ? "no PartActionWindows" : windows.OpenWindowFor(vesselIndex, partInstanceId);
        }

        /// <summary>Plan 072a: a click at a screen point (bottom-left origin), as the mouse would deliver it.</summary>
        public static string ClickAt(float screenX, float screenY, bool rightButton)
        {
            var windows = Object.FindObjectOfType<PartActionWindows>();
            return windows == null ? "no PartActionWindows" : windows.HandleClick(new Vector2(screenX, screenY), rightButton);
        }

        /// <summary>Plan 072a: pin or unpin a part's window.</summary>
        public static bool SetPartWindowPinned(int vesselIndex, string partInstanceId, bool pinned)
        {
            var windows = Object.FindObjectOfType<PartActionWindows>();
            return windows != null && windows.SetPinned(vesselIndex, partInstanceId, pinned);
        }

        /// <summary>Plan 072a: list open part windows.</summary>
        public static string DescribePartWindows()
        {
            var windows = Object.FindObjectOfType<PartActionWindows>();
            return windows == null ? "no PartActionWindows" : windows.DescribeWindows();
        }

        /// <summary>Plan 072b: execute an action on a part. Returns null on success, error string on failure.</summary>
        public static string ExecutePartAction(int vesselIndex, string partInstanceId, string actionId, double value = 0)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null) return "no session";
            var result = host.Session.ExecuteAction(vesselIndex, partInstanceId, actionId, value);
            return result ?? "ok";
        }

        /// <summary>Plan 072b: list available actions for a part.</summary>
        public static string DescribePartActions(int vesselIndex, string partInstanceId)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null) return "no session";
            var actions = host.Session.GetAvailableActions(vesselIndex, partInstanceId);
            var sb = new StringBuilder();
            sb.AppendFormat("actions={0}\n", actions.Count);
            foreach (var a in actions)
                sb.AppendFormat("  {0} '{1}' enabled={2}{3}\n",
                    a.ActionId, a.Label, a.Enabled,
                    a.DisabledReason != null ? " reason='" + a.DisabledReason + "'" : "");
            return sb.ToString();
        }

        /// <summary>Plan 072b: read the thrust limit for an engine part.</summary>
        public static double GetPartThrustLimit(int vesselIndex, string partInstanceId)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null) return 1.0;
            return host.Session.GetThrustLimit(vesselIndex, partInstanceId);
        }

        /// <summary>
        /// Plan 072b/c: every part on a vessel with its kind flags, deploy state and thrust limit,
        /// so a live check can find the ids to act on.
        /// </summary>
        public static string ListParts(int vesselIndex = 0)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null) return "no session";
            var s = host.Session;
            if (vesselIndex < 0 || vesselIndex >= s.World.Vessels.Count) return "no vessel " + vesselIndex;
            var entry = s.World.Vessels[vesselIndex];
            var sb = new StringBuilder();
            sb.AppendFormat("vessel[{0}] '{1}' parts={2} vessels={3}\n", vesselIndex, entry.Vessel.Name,
                entry.AssemblyParts?.Count ?? 0, s.World.Vessels.Count);
            if (entry.AssemblyParts == null) return sb.ToString();
            foreach (var p in entry.AssemblyParts)
            {
                var info = s.GetPartInfo(vesselIndex, p.PartInstanceId);
                if (info == null) continue;
                var i = info.Value;
                var flags = new List<string>();
                if (i.Engine != null) flags.Add("engine limit=" + s.GetThrustLimit(vesselIndex, p.PartInstanceId).ToString("F2"));
                if (i.IsDecoupler) flags.Add("decoupler");
                if (i.IsDockingPort) flags.Add("port");
                if (i.ParachutePhase != null) flags.Add("chute=" + i.ParachutePhase.Value);
                if (i.IsDeployablePanel || i.IsLandingLeg || i.IsDeployableAntenna)
                {
                    var d = s.DeployStateOf(entry, p.PartInstanceId);
                    flags.Add((i.IsLandingLeg ? "leg=" : i.IsDeployableAntenna ? "antenna=" : "panel=") + d.Phase + ":" + d.Progress.ToString("F2"));
                }
                if (i.CrewNames.Count > 0) flags.Add("crew=" + string.Join("|", i.CrewNames));
                sb.AppendFormat("  {0,-28} {1,-28} parent={2} {3}\n", p.PartInstanceId, p.PartName,
                    p.ParentInstanceId ?? "(root)", string.Join(" ", flags));
            }
            return sb.ToString();
        }

        /// <summary>
        /// Plan 209: every variant part of a vessel (the primary by default) with the variant it is built in, the drag-cube
        /// label it flies and its mass, next to the config mass plus the variant's delta, so a live check can compare them.
        /// </summary>
        public static string PartVariantReport(int vesselIndex = 0)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null) return "no session";
            var s = host.Session;
            var readouts = s.PartVariantReadouts(vesselIndex);
            var sb = new StringBuilder();
            sb.AppendFormat("vessel[{0}] variant parts={1}\n", vesselIndex, readouts.Count);
            foreach (var r in readouts)
                sb.AppendFormat("  {0,-28} {1,-26} variant={2} (#{3}) label={4} massKg={5} configDryKg={6}\n",
                    r.PartInstanceId, r.PartName, r.Variant, r.VariantIndex, r.DragLabel ?? "(none)",
                    r.MassKg.HasValue ? r.MassKg.Value.ToString("F3") : "-",
                    r.ConfigDryMassKg.HasValue ? r.ConfigDryMassKg.Value.ToString("F3") : "-");
            return sb.ToString();
        }

        /// <summary>
        /// Plan 072b: set the throttle, step the sim, and report thrust, mass and thrust/mass
        /// acceleration (the figure the thrust limit must scale). Throttle stays set afterwards.
        /// </summary>
        public static string MeasureThrust(double throttle = 1.0, int steps = 25, double dt = 0.02)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null) return "no session";
            var s = host.Session;
            SetControls(throttle, 0);
            for (var k = 0; k < steps; k++) s.Step(dt);
            var mass = s.PrimaryInventory?.TotalMassKg ?? 0;
            var f = s.ThrustForceNewtons;
            return string.Format("throttle={0:F2} thrust={1:F1}N mass={2:F1}kg accel={3:F4}m/s2 UT={4:F2}",
                throttle, f, mass, mass > 0 ? f / mass : 0, s.UniversalTime);
        }

        /// <summary>
        /// Plan 072c: the electric charge rate on the controlled vessel over a short run, units/s.
        /// </summary>
        public static string MeasureChargeRate(double seconds = 2.0, double dt = 0.02)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null) return "no session";
            var s = host.Session;
            double Ec() => s.EcState.Ec;
            var before = Ec();
            var ut0 = s.UniversalTime;
            var n = Mathf.Max(1, Mathf.RoundToInt((float)(seconds / dt)));
            for (var k = 0; k < n; k++) s.Step(dt);
            var after = Ec();
            var el = s.UniversalTime - ut0;
            return string.Format("ec {0:F3} -> {1:F3} over {2:F2}s rate={3:F4}/s", before, after, el,
                el > 0 ? (after - before) / el : 0);
        }

        /// <summary>
        /// Plan 076: the controlled vessel's EC pool and every EC tank (stage, owner, amount/max), plus the
        /// vessel's current stage — to check charge order and capacity after staging.
        /// </summary>
        public static string DescribeEc()
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null) return "no session";
            var s = host.Session;
            var inv = s.PrimaryInventory;
            if (inv == null) return "no inventory";
            var sb = new System.Text.StringBuilder();
            sb.AppendFormat("pool={0:F3}/{1:F3} gen={2:F4}/s draw={3:F4}/s currentStage={4} tanks={5}\n",
                s.EcState.Ec, s.EcState.MaxEc, s.LastEcGenerationRate, s.LastEcDrawRate,
                inv.CurrentStage, inv.Tanks.Count);
            double sumMax = 0;
            foreach (var t in inv.Tanks)
            {
                if (t.Definition.Name != "ElectricCharge") continue;
                sumMax += t.MaxAmount;
                sb.AppendFormat("  stage={0} owner={1} {2:F3}/{3:F3} flow={4}\n",
                    t.Stage, t.OwnerPartInstanceId, t.Amount, t.MaxAmount, t.EcFlowMode);
            }
            sb.AppendFormat("inventory EC max sum={0:F3}\n", sumMax);
            var sun = s.LastEcSunDirectionBody;
            sb.AppendFormat("sunBody=({0:F3},{1:F3},{2:F3}) shadow={3}\n", sun.X, sun.Y, sun.Z, s.LastEcInShadow);
            if (s.TryPrimaryPhys(out var ecPhys, out _))
            {
                var sunId = -1;
                foreach (var b in s.World.Bodies) if (b.ParentId == null) { sunId = b.Id; break; }
                sb.AppendFormat("homeBodyId={0} distScale={1:F4}\n", Sim.Resources.ElectricalSystem.HomeBodyId,
                    Sim.Resources.ElectricalSystem.SunDistanceScale(s.World,
                        // PhysicsState.Position is relative to the dominant body; the scale needs world position.
                        s.World.BodyPositions.TryGetValue(ecPhys.DominantBodyId, out var dom) ? dom + ecPhys.Position : ecPhys.Position,
                        sunId));
            }
            var snap = s.EcSnapshot;
            if (snap != null)
            {
                sb.AppendFormat("constGen={0:F4}/s constDraw={1:F4}/s wheels={2}\n",
                    snap.ConstantGenerationRate, snap.ConstantDrawRate, snap.VariableConsumers.Count);
                foreach (var g in snap.VariableGenerators)
                {
                    var n = g.NormalBodyFrame;
                    var tr = s.EcPanelTracking != null ? s.EcPanelTracking.Get(g.PartInstanceId) : null;
                    sb.AppendFormat("  panel {0} rate={1:F3} track={2} deploy={3} n0=({4:F3},{5:F3},{6:F3}) cos0={7:F3} angle={8}\n",
                        g.PartInstanceId, g.ChargeRate, g.IsTracking, g.IsDeployable, n.X, n.Y, n.Z,
                        n.X * sun.X + n.Y * sun.Y + n.Z * sun.Z,
                        tr.HasValue ? (tr.Value.CurrentAngleRadians * Mathf.Rad2Deg).ToString("F1") + "deg" : "-");
                    // Part axes in the body frame, to identify the facing axis against the mount direction.
                    var parts = s.World.Vessels[0].AssemblyParts;
                    if (parts == null) continue;
                    foreach (var p in parts)
                    {
                        if (p.PartInstanceId != g.PartInstanceId) continue;
                        var r = p.LocalPose.Rotation;
                        var ax = r.Rotate(Periapsis.Sim.Math.Vec3.UnitX);
                        var az = r.Rotate(Periapsis.Sim.Math.Vec3.UnitZ);
                        var pos = p.LocalPose.Position;
                        sb.AppendFormat("    pos=({0:F2},{1:F2},{2:F2}) X->({3:F2},{4:F2},{5:F2}) Z->({6:F2},{7:F2},{8:F2})\n",
                            pos.X, pos.Y, pos.Z, ax.X, ax.Y, ax.Z, az.X, az.Y, az.Z);
                    }
                }
            }
            return sb.ToString();
        }

        /// <summary>
        /// Plan 121: take <paramref name="units"/> of electric charge out of the primary's pool (at least down to zero),
        /// as a drained probe for the control-loss check. Pass a large number to empty it. Returns the pool before
        /// and after.
        /// </summary>
        public static string DrainCharge(double units)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var session = host != null ? host.Session : null;
            if (session == null)
                return "no session";
            var before = session.EcState.Ec;
            session.SetPooledEc(System.Math.Max(0.0, before - units));
            return string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "pool {0:F3} -> {1:F3} of {2:F3}", before, session.EcState.Ec, session.EcState.MaxEc);
        }

        /// <summary>
        /// Plan 121: switch every light on the primary on or off through the part action the window uses. Returns how
        /// many it switched, the first refusal if any (an empty pool refuses "on"), and the EC draw so far.
        /// </summary>
        public static string SetLights(bool on)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var session = host != null ? host.Session : null;
            if (session == null)
                return "no session";
            var result = session.SetAllLights(Periapsis.Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex, on);
            return string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "lights {0}: switched {1}, refusal={2}, draw={3:F4}/s (after the next step)",
                on ? "on" : "off", result.Switched, result.Refusal ?? "none", session.LastEcDrawRate);
        }

        /// <summary>
        /// Plan 124: every Unity Light on a ModuleLight part (type, colour, intensity, range, angle, enabled), against
        /// the session's switch for that part, and the count of model lights that are not on a ModuleLight part
        /// (those stay disabled).
        /// </summary>
        public static string DescribeLights()
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var session = host != null ? host.Session : null;
            var sb = new System.Text.StringBuilder();
            var presenters = Object.FindObjectsByType<PartLightPresenter>(FindObjectsSortMode.None);
            var inPresenter = new System.Collections.Generic.HashSet<Light>();
            foreach (var p in presenters)
            {
                var sessionOn = session != null && p.PartInstanceId != null && session.IsLightOn(p.VesselIndex, p.PartInstanceId);
                foreach (var l in p.Lights)
                {
                    if (l == null) continue;
                    inPresenter.Add(l);
                    var c = l.color;
                    sb.AppendFormat(inv,
                        "v{0} {1} [{2}] light '{3}': type={4} colour=({5:F3},{6:F3},{7:F3}) intensity={8:F3} range={9:F1} angle={10:F1} enabled={11} sessionOn={12} shadows={13}\n",
                        p.VesselIndex, p.PartName, p.PartInstanceId, l.name, l.type, c.r, c.g, c.b, l.intensity, l.range,
                        l.type == LightType.Spot ? l.spotAngle : 0f, l.enabled, sessionOn, l.shadows);
                }
            }
            var other = 0;
            var otherEnabled = 0;
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (l.GetComponentInParent<PartPickMarker>() == null || inPresenter.Contains(l)) continue;
                other++;
                if (l.enabled) otherEnabled++;
            }
            sb.AppendFormat(inv, "{0} ModuleLight part light(s); {1} other part-model light(s), {2} enabled\n", inPresenter.Count, other, otherEnabled);
            return sb.ToString();
        }

        /// <summary>
        /// Plan 195: every resource converter (fuel cell) on the primary vessel: on/off, the output fraction of the last
        /// electrical step, EC/s, and the pool and the propellant tanks it draws from.
        /// </summary>
        public static string DescribeConverters()
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var session = host != null ? host.Session : null;
            if (session == null)
                return "no session";
            var vi = Periapsis.Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex;
            var entry = session.World.Vessels[vi];
            var sb = new System.Text.StringBuilder();
            var count = 0;
            if (entry.AssemblyParts != null)
            {
                foreach (var part in entry.AssemblyParts)
                {
                    var status = session.GetConverterStatus(vi, part.PartInstanceId);
                    if (!status.HasValue) continue;
                    count++;
                    sb.AppendFormat(inv, "{0} [{1}]: on={2} f={3:F4} ec={4:F4}/s (full {5:F4}/s)\n",
                        part.PartName, part.PartInstanceId, status.Value.On, status.Value.Fraction,
                        status.Value.EcPerSecond, status.Value.EcPerSecondAtFull);
                }
            }
            sb.AppendFormat(inv, "{0} converter(s); pool {1:F3}/{2:F3} gen={3:F4}/s draw={4:F4}/s\n",
                count, session.EcState.Ec, session.EcState.MaxEc, session.LastEcGenerationRate, session.LastEcDrawRate);
            if (entry.Inventory != null)
            {
                foreach (var tank in entry.Inventory.Tanks)
                {
                    var n = tank.Definition.Name;
                    if (n == "LiquidFuel" || n == "Oxidizer")
                        sb.AppendFormat(inv, "  {0}: {1:F4}/{2:F4}\n", n, tank.Amount, tank.MaxAmount);
                }
            }
            return sb.ToString();
        }

        /// <summary>
        /// Plan 197: every command part on the primary vessel that can hibernate: the two flags, whether it is
        /// hibernating now, its draw multiplier and its draw, then the vessel's control authority and EC draw.
        /// </summary>
        public static string DescribeHibernation()
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var session = host != null ? host.Session : null;
            if (session == null)
                return "no session";
            var vi = Periapsis.Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex;
            var entry = session.World.Vessels[vi];
            var sb = new System.Text.StringBuilder();
            var count = 0;
            if (entry.AssemblyParts != null)
            {
                foreach (var part in entry.AssemblyParts)
                {
                    var status = session.GetHibernationStatus(vi, part.PartInstanceId);
                    if (!status.HasValue) continue;
                    count++;
                    sb.AppendFormat(inv, "{0} [{1}]: asleep={2} onWarp={3} hibernating={4} mult={5} ec={6:F6}/s\n",
                        part.PartName, part.PartInstanceId, status.Value.Asleep, status.Value.OnWarp,
                        status.Value.Hibernating, status.Value.DrawMultiplier, status.Value.EcPerSecond);
                }
            }
            sb.AppendFormat(inv, "{0} hibernation part(s); control={1} pool {2:F3}/{3:F3} draw={4:F6}/s\n",
                count, session.HasControlAuthority, session.EcState.Ec, session.EcState.MaxEc, session.LastEcDrawRate);
            return sb.ToString();
        }

        /// <summary>
        /// Plan 197: put every hibernation-capable command part on the primary to sleep or wake it (the Hibernate /
        /// Wake action on each), and set hibernate in warp on all of them to <paramref name="onWarp"/>.
        /// </summary>
        public static string SetHibernation(bool asleep, bool onWarp = false)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var session = host != null ? host.Session : null;
            if (session == null)
                return "no session";
            var vi = Periapsis.Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex;
            var entry = session.World.Vessels[vi];
            var switched = 0;
            if (entry.AssemblyParts != null)
            {
                foreach (var part in entry.AssemblyParts)
                {
                    if (!session.GetHibernationStatus(vi, part.PartInstanceId).HasValue) continue;
                    if (session.SetHibernation(vi, part.PartInstanceId, asleep) == null
                        && session.SetHibernateOnWarp(vi, part.PartInstanceId, onWarp) == null)
                        switched++;
                }
            }
            return switched + " part(s) " + (asleep ? "asleep" : "awake") + ", hibernate in warp " + (onWarp ? "on" : "off");
        }

        /// <summary>Plan 195: switch every fuel cell (a converter whose output is charge only) on the primary on or off (the Start / Stop action on each).</summary>
        public static string SetConverters(bool on)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var session = host != null ? host.Session : null;
            if (session == null)
                return "no session";
            var vi = Periapsis.Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex;
            var entry = session.World.Vessels[vi];
            var switched = 0;
            if (entry.AssemblyParts != null)
            {
                foreach (var part in entry.AssemblyParts)
                {
                    // Plan 208: the ore processors are converters too; only the fuel cells (full EC output above 0) are touched here.
                    var status = session.GetConverterStatus(vi, part.PartInstanceId);
                    if (!status.HasValue || status.Value.EcPerSecondAtFull <= 0) continue;
                    if (session.SetConverter(vi, part.PartInstanceId, on) == null) switched++;
                }
            }
            return switched + " converter(s) " + (on ? "on" : "off");
        }

        private static bool PartMatches(string partName, string partInstanceId, string key) =>
            string.Equals(partName, key, System.StringComparison.OrdinalIgnoreCase)
            || string.Equals(partInstanceId, key, System.StringComparison.Ordinal);

        /// <summary>Plan 208: every surface drill on the primary: switch, deployed, landed, abundance, fraction f, ore/s and EC/s.</summary>
        public static string DrillReport()
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var session = host != null ? host.Session : null;
            if (session == null)
                return "no session";
            var vi = Periapsis.Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex;
            var entry = session.World.Vessels[vi];
            var sb = new StringBuilder();
            var count = 0;
            if (entry.AssemblyParts != null)
            {
                foreach (var part in entry.AssemblyParts)
                {
                    var d = session.GetDrillStatus(vi, part.PartInstanceId);
                    if (!d.HasValue) continue;
                    count++;
                    sb.AppendFormat(inv, "{0} [{1}]: on={2} deployed={3} landed={4} abundance={5:F4} f={6:F4} ore={7:F5}/s ec={8:F4}/s\n",
                        part.PartName, part.PartInstanceId, d.Value.On, d.Value.Deployed, d.Value.Landed,
                        d.Value.Abundance, d.Value.Fraction, d.Value.OrePerSecond, d.Value.EcPerSecond);
                }
            }
            sb.AppendFormat(inv, "{0} drill(s); pool {1:F3}/{2:F3} gen={3:F4}/s draw={4:F4}/s\n",
                count, session.EcState.Ec, session.EcState.MaxEc, session.LastEcGenerationRate, session.LastEcDrawRate);
            return sb.ToString();
        }

        /// <summary>
        /// Plan 208: deploy (or retract) and switch on (or off) every drill on the primary whose part name or id is
        /// <paramref name="partNameOrId"/>; the same actions the part window runs.
        /// </summary>
        public static string SetDrill(string partNameOrId, bool deploy, bool on)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var session = host != null ? host.Session : null;
            if (session == null)
                return "no session";
            var vi = Periapsis.Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex;
            var entry = session.World.Vessels[vi];
            var sb = new StringBuilder();
            if (entry.AssemblyParts != null)
            {
                foreach (var part in entry.AssemblyParts)
                {
                    if (!PartMatches(part.PartName, part.PartInstanceId, partNameOrId) || !session.IsDrillPart(part.PartName)) continue;
                    string deployResult = null;
                    if (session.IsAnimationGroupDeployPart(part.PartName))
                        deployResult = session.ExecuteAction(vi, part.PartInstanceId, deploy
                            ? Periapsis.Sim.Presentation.DemoFreePlaySession.ActionDeployDrill
                            : Periapsis.Sim.Presentation.DemoFreePlaySession.ActionRetractDrill);
                    var onResult = session.SetDrill(vi, part.PartInstanceId, on);
                    sb.AppendLine(part.PartName + " [" + part.PartInstanceId + "]: " + (deploy ? "deploy" : "retract") + "=" + (deployResult ?? "ok")
                        + ", " + (on ? "on" : "off") + "=" + (onResult ?? "ok"));
                }
            }
            return sb.Length == 0 ? "no drill matches '" + partNameOrId + "'" : sb.ToString();
        }

        /// <summary>
        /// Plan 208: switch converter <paramref name="converterName"/> (the name the part window shows, or its module index) of
        /// every primary part named or id'd <paramref name="partName"/> on or off.
        /// </summary>
        public static string SetConversion(string partName, string converterName, bool on)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var session = host != null ? host.Session : null;
            if (session == null)
                return "no session";
            var vi = Periapsis.Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex;
            var entry = session.World.Vessels[vi];
            var sb = new StringBuilder();
            if (entry.AssemblyParts != null)
            {
                foreach (var part in entry.AssemblyParts)
                {
                    if (!PartMatches(part.PartName, part.PartInstanceId, partName)) continue;
                    var modules = session.GetConversionStatuses(vi, part.PartInstanceId);
                    if (modules == null) continue;
                    foreach (var module in modules)
                    {
                        if (!string.Equals(module.Name, converterName, System.StringComparison.OrdinalIgnoreCase)
                            && !string.Equals(module.ModuleIndex.ToString(System.Globalization.CultureInfo.InvariantCulture), converterName, System.StringComparison.Ordinal))
                            continue;
                        var err = session.SetConverter(vi, part.PartInstanceId, on, module.ModuleIndex);
                        sb.AppendLine(part.PartName + " [" + part.PartInstanceId + "] #" + module.ModuleIndex + " '" + module.Name + "': "
                            + (on ? "on" : "off") + "=" + (err ?? "ok"));
                    }
                }
            }
            return sb.Length == 0 ? "no converter '" + converterName + "' on '" + partName + "'" : sb.ToString();
        }

        /// <summary>Plan 208: every converter module on the primary (name, switch, f, input and output rates), then the pool.</summary>
        public static string ConversionReport()
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var session = host != null ? host.Session : null;
            if (session == null)
                return "no session";
            var vi = Periapsis.Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex;
            var entry = session.World.Vessels[vi];
            var sb = new StringBuilder();
            var count = 0;
            if (entry.AssemblyParts != null)
            {
                foreach (var part in entry.AssemblyParts)
                {
                    var modules = session.GetConversionStatuses(vi, part.PartInstanceId);
                    if (modules == null) continue;
                    foreach (var m in modules)
                    {
                        count++;
                        sb.AppendFormat(inv, "{0} [{1}] #{2} '{3}': on={4} f={5:F4} in:", part.PartName, part.PartInstanceId, m.ModuleIndex, m.Name, m.On, m.Fraction);
                        foreach (var r in m.Inputs) sb.AppendFormat(inv, " {0}={1:F5}/s", r.Resource, r.PerSecond);
                        sb.Append(" out:");
                        foreach (var r in m.Outputs) sb.AppendFormat(inv, " {0}={1:F5}/s", r.Resource, r.PerSecond);
                        sb.AppendLine();
                    }
                }
            }
            sb.AppendFormat(inv, "{0} converter module(s); pool {1:F3}/{2:F3} gen={3:F4}/s draw={4:F4}/s\n",
                count, session.EcState.Ec, session.EcState.MaxEc, session.LastEcGenerationRate, session.LastEcDrawRate);
            return sb.ToString();
        }

        /// <summary>Plan 208: totals per resource on the primary (tanks, with ElectricCharge from the pool): amount / capacity.</summary>
        public static string ResourceAmounts()
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var session = host != null ? host.Session : null;
            if (session == null)
                return "no session";
            var entry = session.World.Vessels[Periapsis.Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex];
            var amounts = new SortedDictionary<string, double>(System.StringComparer.Ordinal);
            var capacities = new Dictionary<string, double>(System.StringComparer.Ordinal);
            if (entry.Inventory != null)
            {
                foreach (var tank in entry.Inventory.Tanks)
                {
                    var n = tank.Definition.Name;
                    amounts[n] = (amounts.TryGetValue(n, out var a) ? a : 0.0) + tank.Amount;
                    capacities[n] = (capacities.TryGetValue(n, out var c) ? c : 0.0) + tank.MaxAmount;
                }
            }
            // The pool is the charge the session steps; the inventory may hold none of it as a tank.
            amounts["ElectricCharge"] = session.EcState.Ec;
            capacities["ElectricCharge"] = session.EcState.MaxEc;
            var sb = new StringBuilder();
            foreach (var kv in amounts)
                sb.AppendFormat(inv, "{0}: {1:F4} / {2:F4}\n", kv.Key, kv.Value, capacities[kv.Key]);
            return sb.ToString();
        }

        /// <summary>
        /// Plan 208: write a landed-craft test for drills and ore processors into the active game's Ships/VAB (or
        /// <paramref name="path"/>): probe core, ore tank (<c>SmallTank</c>, empty) with a <c>RadialDrill</c>, an RTG and a battery
        /// on it, the processor named by <paramref name="processor"/> (<c>MiniISRU</c> or <c>ISRU</c>), and an empty
        /// LiquidFuel/Oxidizer tank. Part names that the install does not have are reported and skipped. Returns the path;
        /// then <c>Launch(path)</c>. Call <c>UseGame()</c> first when no game is active.
        /// </summary>
        public static string WriteDrillTestCraft(string path = null, string processor = "MiniISRU")
        {
            var content = ContentRootService.Instance != null ? ContentRootService.Instance : Object.FindFirstObjectByType<ContentRootService>();
            if (content == null || content.Roots == null) return "no content root";
            var gameData = System.IO.Path.Combine(content.Roots.InstallRoot, "GameData");
            var (catalogue, _) = Periapsis.Data.Parts.PartCatalogue.FromDirectory(gameData);
            if (string.IsNullOrEmpty(path))
            {
                var slug = WorldState.ActiveGameSlug;
                if (string.IsNullOrEmpty(slug)) return "no active game: call UseGame() first or pass a path";
                var dir = GameSaveService.GetGameFolder().ShipsVabPath(slug);
                System.IO.Directory.CreateDirectory(dir);
                path = System.IO.Path.Combine(dir, "DrillTest208.craft");
            }

            var report = new StringBuilder();
            Periapsis.Data.Parts.PartDefinition Find(params string[] names)
            {
                foreach (var n in names)
                    if (catalogue.TryGet(n, out var d) && d != null) return d;
                report.AppendLine("missing part: " + string.Join("/", names));
                return null;
            }

            var probe = Find("probeCoreOcto.v2", "probeCoreOcto_v2", "probeCoreOcto", "probeCoreOcto2", "probeCoreCube", "probeCoreSphere", "probeStackSmall", "mk1pod.v2")
                        ?? catalogue.Parts.FirstOrDefault(p => p.Name.StartsWith("probeCore", System.StringComparison.OrdinalIgnoreCase));
            var oreTank = Find("SmallTank");
            var drill = Find("RadialDrill");
            var rtg = Find("rtg");
            var battery = Find("batteryBankMini", "batteryBank", "batteryPack");
            var isru = Find(processor);
            var fuelTank = Find("fuelTankSmallFlat", "fuelTankSmall");
            if (probe == null || oreTank == null || isru == null || fuelTank == null)
                return "cannot build: " + report;

            var sbCraft = new StringBuilder();
            sbCraft.Append("ship = Drill Test 208\nversion = periapsis-test\ntype = VAB\nsize = 1,4,1\n");
            var seq = 1000;
            string Id(Periapsis.Data.Parts.PartDefinition d) => d.Name + "_" + (seq++);
            var probeId = Id(probe);
            var oreId = Id(oreTank);
            var isruId = Id(isru);
            var fuelId = Id(fuelTank);
            var radials = new List<(Periapsis.Data.Parts.PartDefinition Def, string Id, double X)>();
            if (drill != null) radials.Add((drill, Id(drill), 0.6));
            if (rtg != null) radials.Add((rtg, Id(rtg), -0.6));
            if (battery != null) radials.Add((battery, Id(battery), 0.0));

            void Resources(Periapsis.Data.Parts.PartDefinition d)
            {
                foreach (var node in d.SourceNode.Nodes)
                {
                    if (!string.Equals(node.Name, "RESOURCE", System.StringComparison.Ordinal)) continue;
                    var nm = node.GetValues("name");
                    var mx = node.GetValues("maxAmount");
                    if (nm.Count == 0 || mx.Count == 0) continue;
                    var name = nm[0].Trim();
                    // Ore and the two propellants start empty so the check watches them fill.
                    var amount = name == "Ore" || name == "LiquidFuel" || name == "Oxidizer"
                        ? "0"
                        : (node.GetValues("amount").Count > 0 ? node.GetValues("amount")[0].Trim() : mx[0].Trim());
                    sbCraft.Append("\tRESOURCE\n\t{\n\t\tname = ").Append(name).Append("\n\t\tamount = ").Append(amount)
                        .Append("\n\t\tmaxAmount = ").Append(mx[0].Trim()).Append("\n\t}\n");
                }
            }

            void Part(string id, double y, string[] links, string[] attN, string srfN, Periapsis.Data.Parts.PartDefinition d, double x = 0.0)
            {
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                sbCraft.Append("PART\n{\n\tpart = ").Append(id).Append('\n');
                sbCraft.Append("\tpos = ").Append(x.ToString("R", inv)).Append(',').Append(y.ToString("R", inv)).Append(",0\n");
                sbCraft.Append("\trot = 0,0,0,1\n");
                foreach (var l in links) sbCraft.Append("\tlink = ").Append(l).Append('\n');
                foreach (var a in attN) sbCraft.Append("\tattN = ").Append(a).Append('\n');
                if (srfN != null) sbCraft.Append("\tsrfN = srfAttach,").Append(srfN).Append('\n');
                sbCraft.Append("\tistg = -1\n\tattm = ").Append(srfN != null ? "1" : "0").Append('\n');
                Resources(d);
                sbCraft.Append("}\n");
            }

            // Stack, top to bottom: probe, ore tank (radials on it), processor, propellant tank. One metre apart.
            Part(probeId, 0, new[] { oreId }, new[] { "bottom," + oreId }, null, probe);
            var oreLinks = new List<string> { isruId };
            oreLinks.AddRange(radials.Select(r => r.Id));
            Part(oreId, -1, oreLinks.ToArray(), new[] { "top," + probeId, "bottom," + isruId }, null, oreTank);
            Part(isruId, -2, new[] { fuelId }, new[] { "top," + oreId, "bottom," + fuelId }, null, isru);
            Part(fuelId, -3, new string[0], new[] { "top," + isruId }, null, fuelTank);
            foreach (var r in radials)
                Part(r.Id, -1, new string[0], new string[0], oreId, r.Def, r.X);

            System.IO.File.WriteAllText(path, sbCraft.ToString());
            return path + "\n" + report;
        }

        /// <summary>
        /// Plan 121: whether the primary can be steered, why not, the throttle the step holds, the pool and draw, and which
        /// lights are on.
        /// </summary>
        public static string ControlStatus()
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var session = host != null ? host.Session : null;
            if (session == null)
                return "no session";
            var sb = new System.Text.StringBuilder();
            sb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture,
                "authority={0} reason={1} throttle={2:F3} assist={3} pool={4:F3}/{5:F3} draw={6:F4}/s gen={7:F4}/s\n",
                session.HasControlAuthority, session.ControlLostReason ?? "none", session.CurrentControls.Throttle,
                session.StabilityAssistEnabled, session.EcState.Ec, session.EcState.MaxEc,
                session.LastEcDrawRate, session.LastEcGenerationRate);
            var lights = session.World.Vessels[Periapsis.Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex].LightStates;
            sb.Append("lights on: ");
            if (lights == null || lights.Count == 0)
                sb.Append("none");
            else
                sb.Append(string.Join(", ", lights.Keys));
            sb.AppendLine();
            return sb.ToString();
        }

        /// <summary>
        /// Plan 076: advance time in <paramref name="count"/> warp chunks of <paramref name="hoursPerStep"/>
        /// hours and print, per chunk, UT, pool, generation, draw, shadow and the body-frame sun direction —
        /// a day/night sweep that also exercises the rails EC path. Leaves the pool half full first so
        /// neither clamp hides a rate. Plan 082: each line shows the pool before and after the chunk, and a
        /// pool pushed back to half after a clamp is marked on that line, so a reset cannot be read as the
        /// pool halving (the net rate of the following line starts from the reset value, not the old one).
        /// </summary>
        public static string EcSunSweep(double hoursPerStep = 1.0, int count = 8, double warpRate = 100.0)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null) return "no session";
            var s = host.Session;
            var before = s.EcState.Ec;
            s.SetPooledEc(s.EcState.MaxEc * 0.5);
            var sb = new System.Text.StringBuilder();
            sb.AppendFormat("start: pool {0:F2} -> {1:F2} (reset to 50% of {2:F2})\n", before, s.EcState.Ec, s.EcState.MaxEc);
            for (var i = 0; i < count; i++)
            {
                var ec0 = s.EcState.Ec;
                var ut0 = s.UniversalTime;
                StepWarp(hoursPerStep * 3600.0, warpRate);
                var el = s.UniversalTime - ut0;
                var sun = s.LastEcSunDirectionBody;
                // The pool as the chunk left it, before any reset below.
                var ec1 = s.EcState.Ec;
                sb.AppendFormat("UT={0:F0} ec={1:F2} -> {2:F2} net={3:F4}/s gen={4:F4}/s draw={5:F4}/s shadow={6} sun=({7:F2},{8:F2},{9:F2}) mode={10} landed={11} crashed={12} frozen={13}",
                    s.UniversalTime, ec0, ec1, el > 0 ? (ec1 - ec0) / el : 0,
                    s.LastEcGenerationRate, s.LastEcDrawRate, s.LastEcInShadow, sun.X, sun.Y, sun.Z, s.FlightMode,
                    s.IsLanded, s.IsCrashed, s.Frozen);
                if (ec1 <= 0 || ec1 >= s.EcState.MaxEc)
                {
                    s.SetPooledEc(s.EcState.MaxEc * 0.5);
                    sb.AppendFormat("  [RESET: pool hit {0}, set to {1:F2}]", ec1 <= 0 ? "empty" : "full", s.EcState.Ec);
                }
                sb.Append('\n');
            }
            return sb.ToString();
        }

        /// <summary>
        /// Plan 082: burn an electric engine at full throttle for <paramref name="seconds"/> and report what it
        /// cost: xenon used, EC used net of generation (generation and gross draw reported separately), speed gain,
        /// and mean EC/s and thrust. Then empty the EC pool, step one second and report thrust and the burning
        /// engines (an engine on a craft with panels may chop on and off at the rate the panels recharge).
        /// Place the craft first (for the ion probe: <see cref="PlaceInCircularOrbit"/>). Throttle is left at 0.
        /// </summary>
        public static string IonBurnReport(double seconds = 10.0, double dt = 0.02)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null) return "no session";
            var s = host.Session;

            // One idle step so the EC snapshot exists, then look for an engine that burns electric charge.
            SetControls(0, 0);
            s.Step(dt);
            var snap = s.EcSnapshot;
            if (snap == null || snap.ElectricEngines.Count == 0)
                return "no electric engine on the controlled vessel";

            double Xenon() => TankTotal(s, "XenonGas");
            double Speed()
            {
                if (!s.TryPrimaryPhys(out var ph, out _)) return 0;
                return ph.Velocity.Magnitude;
            }

            var sb = new System.Text.StringBuilder();
            var xe0 = Xenon();
            var ec0 = s.EcState.Ec;
            var v0 = Speed();
            var mass0 = s.PrimaryInventory != null ? s.PrimaryInventory.TotalMassKg : 0;
            double gen = 0, draw = 0;
            var burningSteps = 0;
            var n = Mathf.Max(1, Mathf.RoundToInt((float)(seconds / dt)));

            SetControls(1.0, 0);
            var ut0 = s.UniversalTime;
            for (var k = 0; k < n; k++)
            {
                s.Step(dt);
                gen += s.LastEcGenerationRate * dt;
                draw += s.LastEcDrawRate * dt;
                if (s.BurningEnginePartIds.Count > 0) burningSteps++;
            }
            var el = s.UniversalTime - ut0;
            var xenonUsed = Xenon() - xe0;
            var ecNet = ec0 - s.EcState.Ec;
            var mass1 = s.PrimaryInventory != null ? s.PrimaryInventory.TotalMassKg : 0;
            var dv = Speed() - v0;
            sb.AppendFormat("burn {0:F2}s ({1}/{2} steps with a burning engine): xenon used {3:F3} units, EC used (net) {4:F2}, " +
                            "EC generated {5:F2}, EC drawn (gross) {6:F2}, speed gain {7:F3} m/s, mean EC draw {8:F3}/s (net {9:F3}/s), " +
                            "mean thrust {10:F1} N (from dv, mass {11:F1} -> {12:F1} kg), nameplate {13:F1} N\n",
                el, burningSteps, n, -xenonUsed, ecNet, gen, draw, dv, el > 0 ? draw / el : 0, el > 0 ? ecNet / el : 0,
                el > 0 ? 0.5 * (mass0 + mass1) * dv / el : 0, mass0, mass1, s.ThrustForceNewtons);

            // Flat battery: the engine must stop (and xenon must stop being drawn).
            s.SetPooledEc(0);
            var xeFlat = Xenon();
            var vFlat = Speed();
            var burning = new System.Collections.Generic.HashSet<string>();
            double genFlat = 0;
            var utFlat = s.UniversalTime;
            var nFlat = Mathf.Max(1, Mathf.RoundToInt((float)(1.0 / dt)));
            var thrustingSteps = 0;
            for (var k = 0; k < nFlat; k++)
            {
                s.Step(dt);
                genFlat += s.LastEcGenerationRate * dt;
                if (s.IsThrusting) thrustingSteps++;
                foreach (var id in s.BurningEnginePartIds) burning.Add(id);
            }
            var elFlat = s.UniversalTime - utFlat;
            sb.AppendFormat("pool emptied, {0:F2}s: thrusting {1}/{2} steps, burning engines [{3}], xenon used {4:F4} units, " +
                            "speed gain {5:F4} m/s, EC generated {6:F3} (pool now {7:F3}), starved={8}\n",
                elFlat, thrustingSteps, nFlat, string.Join(", ", burning), xeFlat - Xenon(), Speed() - vFlat, genFlat,
                s.EcState.Ec, s.AreEnginesStarved);
            SetControls(0, 0);
            return sb.ToString();
        }

        private static double TankTotal(Sim.Presentation.DemoFreePlaySession s, string resource)
        {
            var inv = s.PrimaryInventory;
            if (inv == null) return 0;
            double total = 0;
            foreach (var t in inv.Tanks)
                if (t.Definition.Name == resource) total += t.Amount;
            return total;
        }

        /// <summary>Plan 076: names of the reference install's stock craft (VAB and SPH), for <see cref="LaunchStock"/>.</summary>
        public static string ListStockCraft()
        {
            var content = ContentRootService.Instance != null ? ContentRootService.Instance : Object.FindFirstObjectByType<ContentRootService>();
            // A scene copy may not have run Awake yet (play entered straight into the start menu); initialisation is idempotent.
            if (content != null) content.EnsureInitialized();
            var install = content?.Roots?.InstallRoot;
            if (string.IsNullOrEmpty(install)) return "no configured install";
            var sb = new System.Text.StringBuilder();
            foreach (var sub in new[] { "VAB", "SPH" })
            {
                var dir = System.IO.Path.Combine(install, "Ships", sub);
                if (!System.IO.Directory.Exists(dir)) continue;
                foreach (var f in System.IO.Directory.GetFiles(dir, "*.craft"))
                    sb.Append(sub).Append(": ").Append(System.IO.Path.GetFileNameWithoutExtension(f)).Append('\n');
            }
            return sb.ToString();
        }

        /// <summary>
        /// Plan 072c: set the controlled vessel's pooled electric charge to a fraction of capacity
        /// (a full battery hides any generation). Returns the new pooled amount.
        /// </summary>
        /// <summary>
        /// Plan 231: set every tank of <paramref name="resourceName"/> (all non-charge, non-air resources when null) on the
        /// controlled vessel to <paramref name="fraction"/> of its capacity, e.g. to fly at half fuel. Returns the new totals.
        /// </summary>
        public static string SetPropellantFraction(double fraction, string resourceName = null)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null) return "no session";
            var world = host.Session.World;
            var index = Periapsis.Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex;
            var inv = world.Vessels[index].Inventory;
            if (inv == null) return "no inventory";
            var f = System.Math.Max(0.0, System.Math.Min(1.0, fraction));
            var tanks = new List<Periapsis.Sim.Resources.ResourceTank>(inv.Tanks);
            for (var i = 0; i < tanks.Count; i++)
            {
                var n = tanks[i].Definition.Name;
                var match = resourceName != null
                    ? string.Equals(n, resourceName, System.StringComparison.Ordinal)
                    : n != "ElectricCharge" && n != "IntakeAir";
                if (match) tanks[i] = tanks[i].WithAmount(tanks[i].MaxAmount * f);
            }
            world.ReplaceInventory(index, inv.WithTanks(tanks));
            host.Session.RefreshLiveMass(force: true);
            return ResourceAmounts();
        }

        /// <summary>
        /// Plan 232: the controlled vessel's mass properties as the physics reads them: total mass, centre of mass
        /// (assembly frame), scalar inertia, and the five heaviest parts with their dry and current mass.
        /// </summary>
        public static string DescribeMassProperties()
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null) return "no session";
            return host.Session.DescribeMassProperties();
        }

        public static string SetChargeFraction(double fraction)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null) return "no session";
            var s = host.Session;
            s.SetPooledEc(s.EcState.MaxEc * fraction);
            return string.Format("ec={0:F3}/{1:F3}", s.EcState.Ec, s.EcState.MaxEc);
        }

        /// <summary>
        /// Plan 072b/c: press a named button inside an open part window (e.g. "Act_UndockHere",
        /// "DeployToggle"), through the button's own onClick — the same path a mouse click takes.
        /// Returns the button label pressed, or why it could not be pressed.
        /// </summary>
        public static string ClickPartWindowButton(int vesselIndex, string partInstanceId, string buttonName)
        {
            if (!UiWindows.Exists) return "no windows";
            var key = vesselIndex + ":" + partInstanceId;
            foreach (var w in UiWindows.Instance.Windows)
            {
                if (!(w.UserData is string ud) || ud != key || w.Content == null) continue;
                var names = new List<string>();
                foreach (var b in w.Content.GetComponentsInChildren<Button>(true))
                {
                    names.Add(b.name);
                    if (b.name != buttonName) continue;
                    if (!b.interactable) return "button not interactable: " + LabelOf(b);
                    b.onClick.Invoke();
                    return "pressed '" + LabelOf(b) + "'";
                }
                return "no button " + buttonName + " (have: " + string.Join(", ", names) + ")";
            }
            return "no window for " + key;
        }

        /// <summary>
        /// Plan 075: drag a slider in an open part window (flight or editor) to
        /// <paramref name="value"/> (0–1), through the slider's own value change — so it snaps like a
        /// drag does. <paramref name="windowKey"/> is the window's id: "vessel:partId" in flight, the
        /// draft entry id in the editor. Slider names: "ThrustSlider", "Res_&lt;resource&gt;".
        /// Returns the value after snapping and the label shown.
        /// </summary>
        public static string SetPartWindowSlider(string windowKey, string sliderName, float value)
        {
            if (!UiWindows.Exists) return "no windows";
            foreach (var w in UiWindows.Instance.Windows)
            {
                if (w.CloseRequested || !(w.UserData is string ud) || ud != windowKey || w.Content == null) continue;
                var t = w.Content.Find(sliderName);
                var slider = t != null ? t.GetComponent<Slider>() : null;
                if (slider == null) return "no slider " + sliderName;
                slider.value = value;
                var label = t.Find("Label");
                var tmp = label != null ? label.GetComponent<TextMeshProUGUI>() : null;
                return string.Format("value={0:F2} label='{1}'", slider.value, tmp != null ? tmp.text : "");
            }
            return "no window " + windowKey;
        }

        private static string LabelOf(Button b)
        {
            var t = b.GetComponentInChildren<TextMeshProUGUI>(true);
            return t != null ? t.text : b.name;
        }

        // ── Plan 073a — UI audit ──────────────────────────────────────────

        /// <summary>
        /// List every active canvas with its mode, sort order, screen rect, and
        /// whether it looks like a window or a docked panel.
        /// </summary>
        public static string DescribeUi()
        {
            var sb = new StringBuilder();
            var canvases = Object.FindObjectsOfType<Canvas>();
            sb.AppendLine($"Canvases: {canvases.Length}");
            foreach (var c in canvases.OrderBy(x => x.sortingOrder))
            {
                var rect = c.GetComponent<RectTransform>();
                var screenRect = rect != null
                    ? $"{rect.rect.width:F0}×{rect.rect.height:F0} @ {rect.anchoredPosition}"
                    : "(no rect)";
                var scaler = c.GetComponent<CanvasScaler>();
                var res = scaler != null
                    ? $"{scaler.referenceResolution.x:F0}×{scaler.referenceResolution.y:F0}"
                    : "n/a";
                sb.AppendLine($"  [{c.sortingOrder,3}] {c.gameObject.name}  mode={c.renderMode}  ref={res}  rect={screenRect}");
            }
            return sb.ToString();
        }

        /// <summary>
        /// Audit every uGUI surface for theme compliance. Reports:
        /// <list type="bullet">
        ///   <item>Graphics whose colour does not match any UiTheme token</item>
        ///   <item>TMP font sizes not on the type scale</item>
        ///   <item>Duplicate sort orders</item>
        /// </list>
        /// Each count is reported with a denominator (e.g. "3 of 412 graphics off-theme").
        /// </summary>
        private static string UiPath(Transform t)
        {
            var p = t.name;
            for (var x = t.parent; x != null; x = x.parent)
                p = x.name + "/" + p;
            return p;
        }

        public static string UiAudit()
        {
            var sb = new StringBuilder();

            // Every public Color and every font size on UiTheme (all partial files), by reflection,
            // so a token added anywhere is allowed without editing this list.
            var themeColours = new HashSet<Color> { new Color(0f, 0f, 0f, 0f) };
            foreach (var f in typeof(UiTheme).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static))
                if (f.FieldType == typeof(Color))
                    themeColours.Add((Color)f.GetValue(null));
            var fontScale = new HashSet<float>(UiTheme.FontScale);

            // Graphics audit
            var graphics = Object.FindObjectsOfType<Graphic>();
            var offTheme = 0;
            var offenders = new StringBuilder();
            foreach (var g in graphics)
            {
                // Images showing a texture or sprite other than the kit's plain one carry their own
                // colours (icons, the navball); only their tint is ours, and white is a theme value.
                if (themeColours.Contains(g.color) || g is RawImage)
                    continue;
                if (g.GetComponentInParent<DebugOverlay>() != null)
                    continue;
                offTheme++;
                if (offTheme <= 25)
                    offenders.AppendLine($"    colour {g.color} {UiPath(g.transform)}");
            }
            sb.AppendLine($"Graphics: {offTheme} of {graphics.Length} off-theme");
            sb.Append(offenders);

            // Font size audit
            var tmpTexts = Object.FindObjectsOfType<TextMeshProUGUI>();
            var offScale = 0;
            var sizeOffenders = new StringBuilder();
            foreach (var t in tmpTexts)
            {
                if (fontScale.Contains(t.fontSize))
                    continue;
                offScale++;
                if (offScale <= 25)
                    sizeOffenders.AppendLine($"    size {t.fontSize} {UiPath(t.transform)}");
            }
            sb.AppendLine($"Font sizes: {offScale} of {tmpTexts.Length} off-scale");
            sb.Append(sizeOffenders);

            // Duplicate sort orders
            var canvases = Object.FindObjectsOfType<Canvas>();
            var byOrder = new Dictionary<int, List<string>>();
            foreach (var c in canvases)
            {
                if (!byOrder.TryGetValue(c.sortingOrder, out var list))
                {
                    list = new List<string>();
                    byOrder[c.sortingOrder] = list;
                }
                list.Add(c.gameObject.name);
            }
            var dupes = 0;
            foreach (var kv in byOrder)
            {
                if (kv.Value.Count > 1)
                {
                    dupes++;
                    sb.AppendLine($"  Duplicate sort order {kv.Key}: {string.Join(", ", kv.Value)}");
                }
            }
            sb.AppendLine($"Sort orders: {dupes} duplicate(s) across {canvases.Length} canvases");

            return sb.ToString();
        }

        /// <summary>
        /// Simulate pressing Escape through <see cref="UiInput"/>.
        /// Returns "escape pressed" for confirmation.
        /// </summary>
        public static string PressEscape()
        {
            // A real key press through the Input System: queued down now, up two frames
            // later, so every Escape listener sees wasPressedThisFrame exactly once.
            if (UnityEngine.InputSystem.Keyboard.current == null)
                return "no keyboard";
            var go = new GameObject("HarnessKeyTap");
            go.hideFlags = HideFlags.HideAndDontSave;
            go.AddComponent<HarnessKeyTap>().Key = UnityEngine.InputSystem.Key.Escape;
            return "escape queued";
        }

        // ── Tool rail (plan 077) ──────────────────────────────────

        /// <summary>
        /// Describe the current state of the flight tool rail: buttons, lit state, badges,
        /// docked tool, popped-out tools, and screen rectangles.
        /// </summary>
        public static string DescribeToolRail()
        {
            var hud = Object.FindObjectOfType<FlightHud>();
            if (hud == null) return "no FlightHud";
            var rail = hud.GetComponentInChildren<UiToolRail>(true);
            if (rail == null) return "no UiToolRail on FlightHud";

            var sb = new StringBuilder();
            sb.AppendLine($"Docked: {rail.DockedToolId ?? "(none)"}");
            sb.AppendLine($"Rail rect: {rail.RailScreenRect}");
            sb.AppendLine($"Docked rect: {rail.DockedScreenRect}");
            var popped = rail.PoppedOutToolIds;
            sb.AppendLine($"Popped out: {popped.Count} ({string.Join(", ", popped)})");
            foreach (var line in rail.DescribeButtons())
                sb.AppendLine("  " + line);
            // The same raycast UiInput.PointerOverUi does, at the centre of each surface.
            var docked = rail.DockedScreenRect;
            sb.AppendLine($"Blocks world: rail={RaycastsUi(rail.RailScreenRect.center)} docked={(docked.width > 0f ? RaycastsUi(docked.center).ToString() : "n/a")}");
            return sb.ToString();
        }

        /// <summary>Click a rail button through the real pointer path (<see cref="ClickAt"/>).</summary>
        public static string ClickToolButton(string toolId)
        {
            var hud = Object.FindObjectOfType<FlightHud>();
            var rail = hud != null ? hud.GetComponentInChildren<UiToolRail>(true) : null;
            if (rail == null) return "no UiToolRail";
            var r = rail.ButtonScreenRect(toolId);
            if (r.width <= 0f) return "no button " + toolId;
            return UiClickAt(r.center.x, r.center.y);
        }

        /// <summary>Click the docked panel's pin (pop) or × (close) through the real pointer path.</summary>
        public static string ClickDockedTitleButton(bool pin)
        {
            var hud = Object.FindObjectOfType<FlightHud>();
            var rail = hud != null ? hud.GetComponentInChildren<UiToolRail>(true) : null;
            if (rail == null) return "no UiToolRail";
            var r = rail.DockedTitleButtonScreenRect(pin);
            if (r.width <= 0f) return "no docked panel";
            return UiClickAt(r.center.x, r.center.y);
        }

        /// <summary>
        /// A left click at a screen point the way the event system would route it: UI under the
        /// point gets the click (pointer click on the topmost raycast hit); only when nothing
        /// UI is there does it fall through to the world (<see cref="ClickAt"/>).
        /// </summary>
        public static string UiClickAt(float screenX, float screenY)
        {
            var es = UnityEngine.EventSystems.EventSystem.current;
            if (es == null) return "no EventSystem";
            var data = new UnityEngine.EventSystems.PointerEventData(es) { position = new Vector2(screenX, screenY) };
            var hits = new List<UnityEngine.EventSystems.RaycastResult>();
            es.RaycastAll(data, hits);
            if (hits.Count == 0) return "world: " + ClickAt(screenX, screenY, false);
            var target = UnityEngine.EventSystems.ExecuteEvents.GetEventHandler<UnityEngine.EventSystems.IPointerClickHandler>(hits[0].gameObject);
            if (target == null) return "ui (no handler): " + hits[0].gameObject.name;
            data.pointerPressRaycast = hits[0];
            data.pointerCurrentRaycast = hits[0];
            UnityEngine.EventSystems.ExecuteEvents.Execute(target, data, UnityEngine.EventSystems.ExecuteEvents.pointerClickHandler);
            return "ui: " + target.name;
        }

        /// <summary>Click a popped-out tool window's × through the real pointer path.</summary>
        public static string ClickToolWindowClose(string toolId)
        {
            var hud = Object.FindObjectOfType<FlightHud>();
            var rail = hud != null ? hud.GetComponentInChildren<UiToolRail>(true) : null;
            var win = rail != null ? rail.PoppedOutWindow(toolId) : null;
            if (win == null) return "no window for " + toolId;
            foreach (var b in win.Root.GetComponentsInChildren<Button>())
            {
                if (b.name != "Close") continue;
                var c = new Vector3[4];
                ((RectTransform)b.transform).GetWorldCorners(c);
                return UiClickAt((c[0].x + c[2].x) * 0.5f, (c[0].y + c[2].y) * 0.5f);
            }
            return "no close button";
        }

        private static bool RaycastsUi(Vector2 screen)
        {
            var es = UnityEngine.EventSystems.EventSystem.current;
            if (es == null) return false;
            var hits = new List<UnityEngine.EventSystems.RaycastResult>();
            es.RaycastAll(new UnityEngine.EventSystems.PointerEventData(es) { position = screen }, hits);
            return hits.Count > 0;
        }

        /// <summary>Plan 077: every text in the docked tool panel, in order, one per line.</summary>
        public static string DescribeDockedTool()
        {
            var hud = Object.FindObjectOfType<FlightHud>();
            var rail = hud != null ? hud.GetComponentInChildren<UiToolRail>(true) : null;
            if (rail == null) return "no UiToolRail";
            var panel = rail.DockedPanelRoot;
            if (panel == null || !panel.gameObject.activeInHierarchy) return "nothing docked";
            var sb = new StringBuilder();
            sb.AppendLine("docked " + rail.DockedToolId);
            foreach (var t in panel.GetComponentsInChildren<TextMeshProUGUI>())
                if (!string.IsNullOrEmpty(t.text)) sb.AppendLine("  [" + t.transform.parent.name + "/" + t.name + "] " + t.text.Replace('\n', ' '));
            return sb.ToString();
        }

        /// <summary>
        /// Plan 077: click the <paramref name="index"/>-th button named <paramref name="buttonName"/>
        /// inside the docked tool panel (real pointer path).
        /// </summary>
        public static string ClickDockedButton(string buttonName, int index = 0)
        {
            var hud = Object.FindObjectOfType<FlightHud>();
            var rail = hud != null ? hud.GetComponentInChildren<UiToolRail>(true) : null;
            var panel = rail != null ? rail.DockedPanelRoot : null;
            if (panel == null || !panel.gameObject.activeInHierarchy) return "nothing docked";
            var n = 0;
            foreach (var b in panel.GetComponentsInChildren<Button>())
            {
                if (b.name != buttonName || n++ != index) continue;
                var c = new Vector3[4];
                ((RectTransform)b.transform).GetWorldCorners(c);
                return UiClickAt((c[0].x + c[2].x) * 0.5f, (c[0].y + c[2].y) * 0.5f);
            }
            return "no button " + buttonName + "[" + index + "]";
        }

        /// <summary>Plan 077: the session's resource summary, for comparison with DescribeEc and the inventory.</summary>
        public static string DescribeResourceSummary()
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null) return "no session";
            var s = host.Session.BuildResourceSummary();
            var sb = new StringBuilder();
            sb.AppendLine($"thisStage={s.ThisStage} badge={s.BadgeLevel} ecNet={s.EcNetRate:F3} steady={s.EcSteady} toEmpty={s.EcTimeToEmpty?.ToString("F0") ?? "-"} toFull={s.EcTimeToFull?.ToString("F0") ?? "-"}");
            foreach (var r in s.Rows)
                sb.AppendLine($"  {r.Name}: whole {r.WholeAmount:F2}/{r.WholeCapacity:F2} ({r.WholeLevel}) {r.WholeMassKg:F1} kg; stage {r.StageAmount:F2}/{r.StageCapacity:F2} ({r.StageLevel})");
            var dep = host.Session.PlannedTransferDepartureUt;
            sb.AppendLine($"transferDeparture={(dep.HasValue ? (dep.Value - host.Session.UniversalTime).ToString("F0") + " s" : "-")} nodes={host.Session.ManoeuvrePlan.Count} selected={host.Session.ManoeuvrePlan.SelectedIndex}");
            return sb.ToString();
        }

        /// <summary>
        /// Plan 270 parity: the Godot <c>manoeuvre</c> scenario's burn, flown the same way on the Unity session. Needs a launched craft
        /// already in a circular orbit (<see cref="PlaceInCircularOrbit"/>, 100 km). Adds a node <paramref name="nodeOffsetSeconds"/> ahead
        /// with <paramref name="prograde"/> m/s prograde, then the player's law: assist on, Manoeuvre hold, stage; wait for the nose to be
        /// within 1 degree of the burn direction; warp up the ladder (a twelfth of the countdown); full throttle when the countdown reaches
        /// zero; throttle down at 60 m/s left (1/s ramp); cut when the node is gone. Steps the session itself at 1/60 s (the host loop does
        /// not run during the call). Returns planned and final apoapsis/periapsis altitudes.
        /// </summary>
        public static string ParityManoeuvreBurn(double nodeOffsetSeconds, double prograde)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var session = host != null ? host.Session : null;
            if (session == null) return "no session";
            const double dt = 1.0 / 60.0;
            var plan = session.ManoeuvrePlan;
            while (plan.Count > 0) { plan.SelectIndex(0); session.RemoveSelectedManoeuvre(); }
            if (!session.TryAddManoeuvreNodeAtUt(session.UniversalTime + nodeOffsetSeconds, out var reason))
                return "node failed: " + reason;
            session.SetManoeuvreNodeDeltaV(prograde, 0, 0);
            var node = plan.Nodes[0];

            // The sim's own post-burn orbit, for the planned numbers.
            var world = session.World;
            var vessel = world.Vessels[0].Vessel;
            var body = default(Sim.Bodies.BodyRecord);
            foreach (var b in world.Bodies) if (b.Id == vessel.DominantBodyId) body = b;
            var post = Sim.Vessel.RailsPropagator.PreviewManoeuvre(vessel, world.Bodies, world.BodyPositions, node, 10.0, world.BodyVelocities);
            var radius = body.EquatorialRadius ?? 0.0;
            var plannedAp = post.Elements.SemiMajorAxis * (1 + post.Elements.Eccentricity) - radius;
            var plannedPe = post.Elements.SemiMajorAxis * (1 - post.Elements.Eccentricity) - radius;

            session.StabilityAssistEnabled = true;
            session.StabilityHoldMode = Sim.Physics.StabilityHoldMode.Manoeuvre;
            var throttle = 0.0;
            var warp = 1.0;
            var phase = 0; // 0 stage, 1 align, 2 coast, 3 burn, 4 settle
            var aligned = 0.0;
            double startUt = double.NaN, cutUt = double.NaN, minRemaining = 1e9, settle = 0;
            var staged = false;
            var log = new StringBuilder();
            for (var i = 0; i < 400000; i++)
            {
                var snap = session.BuildFlightHudSnapshot();
                if (snap == null) return "no snapshot at step " + i;
                var stage = false;
                if (phase == 0)
                {
                    if (!staged) { stage = true; staged = true; phase = 1; log.AppendLine("stage " + session.CurrentStage + " at UT " + session.UniversalTime.ToString("F1")); }
                }
                else if (phase == 1)
                {
                    var nr = snap.Value.NavReference;
                    var ok = false;
                    if (nr.ManoeuvreDirection is Sim.Math.Vec3 d)
                    {
                        var cos = Sim.Math.Vec3.Dot(nr.VesselForward.Normalized, d.Normalized);
                        ok = System.Math.Acos(System.Math.Max(-1, System.Math.Min(1, cos))) * 180 / System.Math.PI <= 1.0;
                    }
                    aligned = ok ? aligned + dt : 0;
                    if (aligned >= 1.0) { phase = 2; log.AppendLine("aligned at UT " + session.UniversalTime.ToString("F1")); }
                }
                else if (phase == 2)
                {
                    var countdown = snap.Value.BurnCountdownSeconds ?? 0.0;
                    var limit = countdown / 12.0;
                    var best = 1.0;
                    foreach (var rate in Sim.Time.TimeWarp.Steps)
                        if (rate <= limit && rate <= 100.0 && session.ClampWarpRate(rate) >= rate - 1e-9) best = rate;
                    warp = best;
                    if (countdown <= 0.0) { phase = 3; warp = 1.0; throttle = 1.0; startUt = session.UniversalTime; log.AppendLine("throttle up at UT " + startUt.ToString("F1")); }
                }
                else if (phase == 3)
                {
                    var rem = snap.Value.BurnRemainingDeltaV ?? snap.Value.ManoeuvreNodeRemainingDeltaV;
                    if (rem.HasValue) minRemaining = System.Math.Min(minRemaining, rem.Value);
                    if (snap.Value.ManoeuvreNodeCount == 0 || (rem.HasValue && rem.Value <= 0.5))
                    {
                        throttle = 0; cutUt = session.UniversalTime; phase = 4;
                    }
                    else if (rem.HasValue && rem.Value <= 60.0 && throttle > 0.15)
                        throttle = System.Math.Max(0.0, throttle - dt);
                }
                else
                {
                    settle += dt;
                    if (settle >= 1.0) break;
                }
                var c = session.CurrentControls;
                session.SetControls(new Sim.Physics.FlightControls(throttle, c.Attitude, 0, 0, 0, StageRequested: stage));
                session.Step(dt * warp, warp);
            }
            var hud = session.BuildFlightHudSnapshot();
            return "node UT offset " + nodeOffsetSeconds.ToString("F3") + ", dv " + prograde + "; planned Ap " + plannedAp.ToString("F1") + " Pe " + plannedPe.ToString("F1")
                + "; final Ap " + (hud.HasValue && hud.Value.ApoapsisAltitudeMetres.HasValue ? hud.Value.ApoapsisAltitudeMetres.Value.ToString("F1") : "-")
                + " Pe " + (hud.HasValue ? hud.Value.PeriapsisAltitudeMetres.ToString("F1") : "-")
                + "; burn start UT " + startUt.ToString("F1") + " cut UT " + cutUt.ToString("F1") + " (" + (cutUt - startUt).ToString("F1") + " s), min remaining " + minRemaining.ToString("F2")
                + ", nodes left " + plan.Count + "\n" + log;
        }

        /// <summary>Plan 077: add a manoeuvre node a quarter period ahead with this prograde dv.</summary>
        public static string AddManoeuvreNode(double prograde)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null) return "no session";
            return host.Session.TryAddManoeuvreNode(prograde, 0, 0, out var reason)
                ? "added, nodes=" + host.Session.ManoeuvrePlan.Count
                : "failed: " + reason;
        }

        /// <summary>
        /// Plan 077: plan a transfer straight through the session (the baseline the Transfer tool's
        /// result must match), then remove the node it added so the plan is unchanged.
        /// </summary>
        public static string PlanTransferDirect(int targetBodyId)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null) return "no session";
            if (!host.Session.TryPlanHohmannTo(targetBodyId, out var reason, out var wait, out var dv))
                return "failed: " + reason;
            host.Session.RemoveSelectedManoeuvre();
            return $"wait={wait:F1} s dv={dv:F1} m/s";
        }

        /// <summary>Plan 077: eligible transfer targets (id list) for the primary vessel.</summary>
        public static string ListTransferTargets()
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null) return "no session";
            var sb = new StringBuilder();
            foreach (var b in host.Session.GetEligibleHohmannTargets()) sb.Append(b.Id).Append(' ');
            return sb.ToString();
        }

        /// <summary>
        /// Plan 077: the open flight tool remembered in the settings file. A non-null
        /// <paramref name="set"/> writes it first ("" clears it).
        /// </summary>
        public static string SavedFlightTool(string set = null)
        {
            if (set != null)
            {
                var file = Periapsis.Data.Settings.GameSettingsStore.Load();
                var ui = string.IsNullOrEmpty(set) ? null : new Periapsis.Data.Settings.UiSettings { OpenFlightToolId = set };
                Periapsis.Data.Settings.GameSettingsStore.Save(file.WithUi(ui));
            }
            return Periapsis.Data.Settings.GameSettingsStore.Load().Ui?.OpenFlightToolId ?? "(none)";
        }

        /// <summary>Switch the camera into or out of map view.</summary>
        public static string SetMapView(bool on)
        {
            var cam = Object.FindObjectOfType<SolarSystemCamera>();
            if (cam == null) return "no SolarSystemCamera";
            if (cam.IsMapView != on) cam.ToggleMapView();
            return "map=" + cam.IsMapView;
        }

        /// <summary>
        /// Plan 269: the orbit lines and Ap/Pe markers as drawn now, for before/after readings of the shared line sampler. One row per
        /// active LineRenderer under the orbit renderer (name, point count), then the Ap and Pe marker display positions, the distance
        /// between them divided by the world scale (= apoapsis radius + periapsis radius in metres). Independent of where the origin is.
        /// </summary>
        public static string DescribeMapOrbit()
        {
            var orbit = Object.FindFirstObjectByType<OrbitLineRenderer>();
            if (orbit == null) return "no OrbitLineRenderer";
            var sb = new StringBuilder();
            sb.AppendLine("factor=" + WorldScale.Factor.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
            foreach (var lr in orbit.GetComponentsInChildren<LineRenderer>(false))
                sb.AppendLine($"line {lr.name} points={lr.positionCount}");
            Transform ap = null, pe = null;
            foreach (var t in orbit.GetComponentsInChildren<Transform>(false))
            {
                if (t.name == "ApMarker") ap = t;
                if (t.name == "PeMarker") pe = t;
            }
            if (ap == null || pe == null) { sb.AppendLine("markers: none active"); return sb.ToString(); }
            var f = (double)WorldScale.Factor;
            sb.AppendLine($"ap local {ap.localPosition} pe local {pe.localPosition}");
            sb.AppendLine("ap-pe metres=" + ((ap.localPosition - pe.localPosition).magnitude / f).ToString("F1", System.Globalization.CultureInfo.InvariantCulture));
            return sb.ToString();
        }

        /// <summary>Open a tool in the docked panel by id.</summary>
        public static string OpenTool(string toolId)
        {
            var hud = Object.FindObjectOfType<FlightHud>();
            if (hud == null) return "no FlightHud";
            var rail = hud.GetComponentInChildren<UiToolRail>(true);
            if (rail == null) return "no UiToolRail";
            rail.OpenDocked(toolId);
            return $"opened {toolId}, docked={rail.DockedToolId ?? "(none)"}";
        }

        /// <summary>Close the docked tool.</summary>
        public static string CloseTool(string toolId)
        {
            var hud = Object.FindObjectOfType<FlightHud>();
            if (hud == null) return "no FlightHud";
            var rail = hud.GetComponentInChildren<UiToolRail>(true);
            if (rail == null) return "no UiToolRail";
            if (rail.DockedToolId == toolId)
                rail.CloseDocked();
            return $"closed {toolId}, docked={rail.DockedToolId ?? "(none)"}";
        }

        /// <summary>Pop the docked tool out into a floating window.</summary>
        public static string PopOutTool(string toolId)
        {
            var hud = Object.FindObjectOfType<FlightHud>();
            if (hud == null) return "no FlightHud";
            var rail = hud.GetComponentInChildren<UiToolRail>(true);
            if (rail == null) return "no UiToolRail";
            if (rail.DockedToolId == toolId)
                rail.PopOutDocked();
            var popped = rail.PoppedOutToolIds;
            return $"popped {toolId}, popped={string.Join(",", popped)}";
        }

        /// <summary>
        /// Capture a screenshot of the game view. Returns the path written.
        /// </summary>
        /// <summary>
        /// Plan 074: every deploy presenter on a vessel — part index, instance id, sim deploy state,
        /// clip, fraction, and each animated transform's local pose against the sampler's value
        /// (dPos/dRot are 0 when the transform shows exactly the sampled pose; wheel offsets on
        /// shared transforms and tracking on the pivot show up as non-zero there).
        /// </summary>
        public static string DescribeDeploy(int vesselIndex = 0, string match = null)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null) return "no session";
            var renderer = host.GetComponent<PartVesselRenderer>();
            var map = renderer != null ? renderer.DeployPresentersOf(vesselIndex) : null;
            if (map == null) return "no deploy presenters on vessel " + vesselIndex;
            var entry = host.Session.World.Vessels[vesselIndex];
            var sun = renderer.LastSunWorld(vesselIndex);
            var sb = new StringBuilder();
            sb.AppendFormat("vessel[{0}] presenters={1} sunWorld={2}\n", vesselIndex, map.Count,
                sun.HasValue ? sun.Value.ToString("F3") : "null");
            foreach (var kv in map.OrderBy(k => k.Key))
            {
                var id = PartIdAt(entry, kv.Key);
                if (!Matches(kv.Value, id, match)) continue;
                var d = host.Session.DeployStateOf(entry, id);
                var box = kv.Value.GetComponent<BoxCollider>();
                sb.AppendFormat("[{0}] {1} sim={2}:{3:F2}{4} box={5} ", kv.Key, id, d.Phase, d.Progress,
                    kv.Value.OverrideFraction.HasValue ? " OVERRIDE=" + kv.Value.OverrideFraction.Value.ToString("F2") : "",
                    box != null ? box.size.ToString("F2") : "-");
                sb.Append(kv.Value.Describe(sun));
            }
            return sb.ToString();
        }

        private static string PartIdAt(Sim.World.WorldVessel entry, int index) =>
            entry.AssemblyParts != null && index < entry.AssemblyParts.Count
                ? entry.AssemblyParts[index].PartInstanceId : "?";

        private static bool Matches(DeployAnimationPresenter p, string id, string match) =>
            string.IsNullOrEmpty(match)
            || (p.PartName ?? "").IndexOf(match, System.StringComparison.OrdinalIgnoreCase) >= 0
            || (id ?? "").IndexOf(match, System.StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>
        /// Plan 074: force the deploy fraction of every presenter whose part name or instance id
        /// contains <paramref name="match"/> (null/empty: all). A negative fraction clears the override.
        /// </summary>
        public static string SetDeployOverride(string match, double fraction, int vesselIndex = 0)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null) return "no session";
            var map = host.GetComponent<PartVesselRenderer>()?.DeployPresentersOf(vesselIndex);
            if (map == null) return "no deploy presenters";
            var entry = host.Session.World.Vessels[vesselIndex];
            var n = 0;
            foreach (var kv in map)
            {
                if (!Matches(kv.Value, PartIdAt(entry, kv.Key), match)) continue;
                kv.Value.OverrideFraction = fraction < 0 ? (double?)null : fraction;
                n++;
            }
            return "overrides set on " + n;
        }

        /// <summary>
        /// Plan 074: run the real deploy/retract part action on every matching deployable part
        /// (the sim path, not an override).
        /// </summary>
        public static string DeployAll(bool deploy, string match = null, int vesselIndex = 0)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null) return "no session";
            var s = host.Session;
            var entry = s.World.Vessels[vesselIndex];
            var sb = new StringBuilder();
            foreach (var p in entry.AssemblyParts)
            {
                if (!string.IsNullOrEmpty(match) && p.PartName.IndexOf(match, System.StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                foreach (var a in s.GetAvailableActions(vesselIndex, p.PartInstanceId))
                {
                    if (a.ActionId.Contains("Parachute")) continue;
                    var want = deploy ? a.ActionId.StartsWith("Deploy") : a.ActionId.StartsWith("Retract");
                    if (!want) continue;
                    var err = s.ExecuteAction(vesselIndex, p.PartInstanceId, a.ActionId, 0);
                    sb.AppendFormat("{0} {1}: {2}\n", p.PartInstanceId, a.ActionId, err ?? "ok");
                }
            }
            return sb.Length == 0 ? "nothing to do" : sb.ToString();
        }

        /// <summary>
        /// Plan 074: set the tracking axes ([H] constants) and a tracking-rate scale for quick
        /// settling in tests. Axes are "x", "y", "z", "-x", "-y", "-z".
        /// </summary>
        public static string SetTrackingAxes(string axis, string facing, double rateScale = 1.0)
        {
            DeployAnimationPresenter.TrackingAxisLocal = ParseAxis(axis);
            DeployAnimationPresenter.FacingAxisLocal = ParseAxis(facing);
            DeployAnimationPresenter.TrackingRateScale = rateScale;
            return "axis=" + DeployAnimationPresenter.TrackingAxisLocal + " facing=" + DeployAnimationPresenter.FacingAxisLocal + " scale=" + rateScale;
        }

        private static Vector3 ParseAxis(string a)
        {
            var neg = a.StartsWith("-");
            var name = a.TrimStart('-').ToLowerInvariant();
            var v = name == "x" ? Vector3.right : name == "z" ? Vector3.forward : Vector3.up;
            return neg ? -v : v;
        }

        /// <summary>
        /// Plan 074: dump the transform hierarchy (name, local pose) of the first presenter part per
        /// matching part name, flagging names containing "pivot" or "sun", the candidates for a
        /// panel's tracking pivot.
        /// </summary>
        public static string DumpPartHierarchy(string partNameContains, int vesselIndex = 0)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null) return "no session";
            var sb = new StringBuilder();
            var map = host.GetComponent<PartVesselRenderer>()?.DeployPresentersOf(vesselIndex);
            var seen = new HashSet<string>();
            if (map != null)
            {
                foreach (var kv in map)
                {
                    var pn = kv.Value.PartName ?? "";
                    if (pn.IndexOf(partNameContains ?? "", System.StringComparison.OrdinalIgnoreCase) < 0 || !seen.Add(pn))
                        continue;
                    sb.AppendLine(pn + " clip=" + kv.Value.ClipName);
                    DumpTransform(kv.Value.transform, 0, sb);
                }
            }
            // Plan 078 Block C: parts without a deploy presenter (launch clamps) match by clone name.
            var root = host.GetComponent<PartVesselRenderer>()?.GetVesselRootTransform(vesselIndex);
            if (root != null)
            {
                for (var i = 0; i < root.childCount; i++)
                {
                    var c = root.GetChild(i);
                    if (c.name.IndexOf(partNameContains ?? "", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                    sb.AppendLine(c.name + " (no deploy presenter)");
                    DumpTransform(c, 0, sb);
                }
            }
            return sb.ToString();
        }

        /// <summary>
        /// Plan 078 Block C: the transform of a vessel part, by deploy presenter first, then by clone name
        /// for parts without one (launch clamps have no deploy animation spec of their own).
        /// </summary>
        private static Transform FindPartTransform(DemoFreePlayHost host, int vesselIndex, Sim.World.WorldVessel entry, string match)
        {
            var renderer = host.GetComponent<PartVesselRenderer>();
            var map = renderer != null ? renderer.DeployPresentersOf(vesselIndex) : null;
            if (map != null)
            {
                foreach (var kv in map.OrderBy(k => k.Key))
                    if (Matches(kv.Value, PartIdAt(entry, kv.Key), match)) return kv.Value.transform;
            }
            var root = renderer != null ? renderer.GetVesselRootTransform(vesselIndex) : null;
            if (root == null) return null;
            for (var i = 0; i < root.childCount; i++)
            {
                var c = root.GetChild(i);
                if (c.name.IndexOf(match ?? "", System.StringComparison.OrdinalIgnoreCase) >= 0) return c;
            }
            return null;
        }

        /// <summary>
        /// Plan 078 Block C: sample a part's clip (e.g. the launch clamp's <c>launchclamp</c>) at fractions
        /// 0, 0.5 and 1 with <see cref="Periapsis.Sim.Presentation.ClipPose"/>, the sampler the deploy presenter
        /// uses, applying each pose to the clone's targeted transforms. Saves an isolated iso capture per
        /// fraction (Temp/captures/&lt;tag&gt;-0.png, -05.png, -1.png) and returns the target paths, curve counts
        /// and the local poses of the named transforms. Rest poses are restored at the end.
        /// </summary>
        public static string ProbeClipPose(string match, string clipName, string tag, int vesselIndex = 0)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null) return "no session";
            var entry = host.Session.World.Vessels[vesselIndex];
            var part = FindPartTransform(host, vesselIndex, entry, match);
            if (part == null) return "no clone for " + match;

            var partName = part.name.Replace("(Clone)", "").Trim();
            if (!PartRegistry.Instance.TryGetTemplate(partName, out var template) || template == null || template.Model == null)
                return "no template model for " + partName;
            Periapsis.Data.Model.AnimationClip clip = null;
            foreach (var anim in template.Model.Animations)
            {
                clip = anim.FindClip(clipName);
                if (clip != null) break;
            }
            if (clip == null) return "clip " + clipName + " not found";

            var sb = new StringBuilder();
            var curves = 0;
            var curvesTransform = 0;
            var paths = new List<string>();
            foreach (var curve in clip.Curves)
            {
                curves++;
                if (curve.Kind != Periapsis.Data.Model.AnimationCurveKind.Transform || curve.Keys.Count == 0) continue;
                curvesTransform++;
                if (!paths.Contains(curve.TargetPath)) paths.Add(curve.TargetPath);
            }
            sb.AppendLine("clip " + clipName + " duration=" + clip.Duration + " curves=" + curves
                + " transformCurves=" + curvesTransform + " targetPaths=" + paths.Count);

            // Rest poses from the clone, captured before anything is applied.
            var targets = new Dictionary<string, Transform>(System.StringComparer.Ordinal);
            var rest = new Dictionary<string, Periapsis.Sim.Presentation.ClipTransformPose>(System.StringComparer.Ordinal);
            foreach (var path in paths)
            {
                var leaf = path.Contains("/") ? path.Substring(path.LastIndexOf('/') + 1) : path;
                var t = DeployAnimationPresenter.FindDeep(part, leaf);
                if (t == null) { sb.AppendLine("  target " + path + " NOT FOUND"); continue; }
                targets[path] = t;
                rest[path] = new Periapsis.Sim.Presentation.ClipTransformPose(
                    new Periapsis.Sim.Math.Vec3(t.localPosition.x, t.localPosition.y, t.localPosition.z),
                    new Periapsis.Sim.Math.Quat(t.localRotation.x, t.localRotation.y, t.localRotation.z, t.localRotation.w),
                    new Periapsis.Sim.Math.Vec3(t.localScale.x, t.localScale.y, t.localScale.z));
                sb.AppendLine("  target " + path + " -> " + PathUnder(t, part));
            }

            var named = new[] { "launchclamp", "base", "obj_ground", "obj_girdercap", "obj_girder" };
            var fractions = new[] { (0.0, "0"), (0.5, "05"), (1.0, "1") };
            foreach (var f in fractions)
            {
                var sampled = Periapsis.Sim.Presentation.ClipPose.SampleAll(clip, f.Item1 * clip.Duration, rest, out _);
                foreach (var kv in targets)
                {
                    if (!sampled.TryGetValue(kv.Key, out var pose)) continue;
                    kv.Value.localPosition = new Vector3((float)pose.Position.X, (float)pose.Position.Y, (float)pose.Position.Z);
                    kv.Value.localRotation = new Quaternion((float)pose.Rotation.X, (float)pose.Rotation.Y, (float)pose.Rotation.Z, (float)pose.Rotation.W);
                    kv.Value.localScale = new Vector3((float)pose.Scale.X, (float)pose.Scale.Y, (float)pose.Scale.Z);
                }
                sb.AppendLine("fraction " + f.Item1 + " (clipTime " + (f.Item1 * clip.Duration).ToString("F3") + ")");
                foreach (var n in named)
                {
                    var t = DeployAnimationPresenter.FindDeep(part, n);
                    if (t == null) { sb.AppendLine("  " + n + " absent"); continue; }
                    sb.AppendLine("  " + n + " localPos=" + t.localPosition.ToString("F3") + " localEuler=" + t.localRotation.eulerAngles.ToString("F1")
                        + " localScale=" + t.localScale.ToString("F3") + " worldPos=" + t.position.ToString("F3"));
                }
                sb.AppendLine("  saved " + SaveIsolatedIso(part, tag + "-" + f.Item2 + ".png"));
            }

            // Restore rest poses so the clone is left as it was spawned.
            foreach (var kv in targets)
            {
                if (!rest.TryGetValue(kv.Key, out var r)) continue;
                kv.Value.localPosition = new Vector3((float)r.Position.X, (float)r.Position.Y, (float)r.Position.Z);
                kv.Value.localRotation = new Quaternion((float)r.Rotation.X, (float)r.Rotation.Y, (float)r.Rotation.Z, (float)r.Rotation.W);
                kv.Value.localScale = new Vector3((float)r.Scale.X, (float)r.Scale.Y, (float)r.Scale.Z);
            }
            return sb.ToString();
        }

        /// <summary>
        /// Plan 078 Block D: for each part whose name contains <paramref name="filter"/> and that has a
        /// <c>node_attach</c>, list the node's position and direction in the part frame, the part's mesh
        /// centroid in that frame, and the sign the editor's surface heuristic would take (dot of centroid
        /// with the node direction: positive → the mesh lies along the node, so the node points out).
        /// </summary>
        public static string DescribeAttachNodes(string filter)
        {
            // The static Instance is lost on play-mode recompiles; the component itself is still in the scene.
            var registry = PartRegistry.Instance != null ? PartRegistry.Instance : Object.FindObjectOfType<PartRegistry>();
            if (registry == null) return "no registry";
            var field = typeof(PartRegistry).GetField("_availableParts", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (field == null) return "no _availableParts field";
            var names = field.GetValue(registry) as List<string>;
            if (names == null) { registry.ScanAvailableParts(); names = field.GetValue(registry) as List<string>; }
            // The part index is empty in flight (no GameData index): an exact part name is loaded directly.
            if (names == null || names.Count == 0)
                names = string.IsNullOrEmpty(filter) ? new List<string>() : new List<string> { filter };
            var sb = new StringBuilder();
            foreach (var name in names)
            {
                if (name.IndexOf(filter ?? "", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                var inst = registry.LoadPart(name);
                sb.AppendLine("  load " + name + " -> " + (inst == null ? "null" : (inst.GameObject == null ? "no GameObject" : (inst.Config == null ? "no Config" : "ok"))));
                if (inst == null || inst.GameObject == null || inst.Config == null) continue;
                Periapsis.Data.Parts.PartDefinition def = null;
                foreach (var node in inst.Config.Nodes)
                {
                    if (node.Name == Periapsis.Data.Parts.PartDefinition.NodeName
                        && Periapsis.Data.Parts.PartDefinition.TryParse(node, out var parsed))
                    { def = parsed; break; }
                }
                if (def == null) continue;
                var attach = new List<Periapsis.Data.Parts.AttachmentNode>();
                foreach (var n in def.GetAttachmentNodes())
                    if (n.Key == "node_attach") attach.Add(n);
                if (attach.Count == 0) continue;

                var root = inst.GameObject.transform;
                var renderers = root.GetComponentsInChildren<Renderer>();
                var sum = Vector3.zero;
                var count = 0;
                foreach (var r in renderers)
                {
                    sum += root.InverseTransformPoint(r.bounds.center);
                    count++;
                }
                var centroid = count > 0 ? sum / count : Vector3.zero;
                sb.AppendLine(name + " (" + def.Title + ") centroid=" + centroid.ToString("F3") + " renderers=" + count);
                foreach (var n in attach)
                {
                    var dir = new Vector3((float)n.DirX, (float)n.DirY, (float)n.DirZ);
                    var pos = new Vector3((float)n.PosX, (float)n.PosY, (float)n.PosZ);
                    var dot = Vector3.Dot(centroid.normalized, dir.normalized);
                    sb.AppendLine("  node_attach pos=" + pos.ToString("F3") + " dir=" + dir.ToString("F3")
                        + " dot(centroid,dir)=" + dot.ToString("F3")
                        + " -> heuristic " + (dot > 0 ? "+normal (node out)" : "-normal (node in)"));
                }
            }
            return sb.Length == 0 ? "no matching parts with node_attach" : sb.ToString();
        }

        /// <summary>
        /// Plan 093: how big each distinct part of a vessel is drawn, and whether stack joints leave a gap.
        /// <c>DescribePartSizes(vesselIndex = 0)</c> returns text, one line per distinct part name, then one per
        /// stack joint:
        /// <code>
        /// part liquidEngine2 x2 scale=0.1 rescale=- nodeScale=0.125 modelScale=1.250 width x=1.250 z=1.250 stackY=[-0.372..0.902] nodes top=0.902 bottom=-0.718 (metres)
        /// joint fuelTank(node_stack_bottom) -> liquidEngine2(node_stack_top) gap=0.000 m
        /// </code>
        /// Width is the x/z extent of the enabled renderers' vertices in the clone's part frame (clone-local space
        /// times the clone root's local scale, so the model scale is included and the vessel's display scale is not).
        /// A joint's gap is measured along the nodes: how far the parent's mesh reaches past its node toward the
        /// child plus how far the child's mesh reaches past its node toward the parent, negated; positive is air
        /// between the meshes, negative is overlap.
        /// </summary>
        public static string DescribePartSizes(int vesselIndex = 0)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null) return "no session";
            var renderer = host.GetComponent<PartVesselRenderer>();
            var children = renderer != null ? renderer.GetVesselChildren(vesselIndex) : null;
            if (children == null) return "no part clones on vessel " + vesselIndex;
            var entry = host.Session.World.Vessels[vesselIndex];
            var parts = entry.AssemblyParts;
            if (parts == null) return "vessel " + vesselIndex + " has no assembly parts";
            var ci = System.Globalization.CultureInfo.InvariantCulture;

            var verts = new Dictionary<string, List<Vector3>>();
            var defs = new Dictionary<string, Periapsis.Data.Parts.PartDefinition>();
            var counts = new Dictionary<string, int>();
            var order = new List<string>();
            for (var i = 0; i < parts.Count && i < children.Count; i++)
            {
                var name = parts[i].PartName;
                if (children[i] == null) continue;
                if (counts.ContainsKey(name)) { counts[name]++; continue; }
                counts[name] = 1;
                order.Add(name);
                var root = children[i].transform;
                var list = new List<Vector3>();
                foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
                {
                    var mr = mf.GetComponent<MeshRenderer>();
                    if (mr == null || !mr.enabled || mf.sharedMesh == null) continue;
                    foreach (var v in mf.sharedMesh.vertices)
                        list.Add(Vector3.Scale(root.InverseTransformPoint(mf.transform.TransformPoint(v)), root.localScale));
                }
                verts[name] = list;
                if (PartRegistry.Instance != null && PartRegistry.Instance.TryGetTemplate(name, out var template)
                    && template != null && template.Config != null)
                {
                    foreach (var node in template.Config.Nodes)
                    {
                        if (node.Name == Periapsis.Data.Parts.PartDefinition.NodeName
                            && Periapsis.Data.Parts.PartDefinition.TryParse(node, out var parsed))
                        { defs[name] = parsed; break; }
                    }
                }
            }

            string F(double d) => d.ToString("F3", ci);
            string KeyOrDash(Periapsis.Data.Parts.PartDefinition d, string k)
            {
                var vals = d.SourceNode.GetValues(k);
                return vals.Count > 0 ? vals[0] : "-";
            }
            string NodeY(Periapsis.Data.Parts.PartDefinition d, string k)
            {
                if (d == null) return "-";
                foreach (var n in d.GetAttachmentNodes())
                    if (n.Key == k) return F(n.PosY);
                return "-";
            }

            var sb = new StringBuilder();
            foreach (var name in order)
            {
                var vs = verts[name];
                defs.TryGetValue(name, out var def);
                var keys = def == null
                    ? "no definition"
                    : "scale=" + KeyOrDash(def, "scale") + " rescale=" + KeyOrDash(def, "rescaleFactor")
                        + " nodeScale=" + F(def.NodeScale) + " modelScale=" + F(def.ModelScale);
                if (vs.Count == 0) { sb.AppendLine("part " + name + " x" + counts[name] + " " + keys + " no mesh"); continue; }
                Vector3 mn = vs[0], mx = vs[0];
                foreach (var v in vs) { mn = Vector3.Min(mn, v); mx = Vector3.Max(mx, v); }
                sb.AppendLine("part " + name + " x" + counts[name] + " " + keys
                    + " width x=" + F(mx.x - mn.x) + " z=" + F(mx.z - mn.z)
                    + " stackY=[" + F(mn.y) + ".." + F(mx.y) + "]"
                    + " nodes top=" + NodeY(def, "node_stack_top") + " bottom=" + NodeY(def, "node_stack_bottom") + " (metres)");
            }

            var indexById = new Dictionary<string, int>();
            for (var i = 0; i < parts.Count; i++) indexById[parts[i].PartInstanceId] = i;
            Periapsis.Data.Parts.AttachmentNode? NodeOf(string partName, string key)
            {
                if (!defs.TryGetValue(partName, out var d)) return null;
                foreach (var n in d.GetAttachmentNodes()) if (n.Key == key) return n;
                return null;
            }
            // How far the part's mesh reaches past a node, along the node's direction (part frame).
            float Reach(string partName, Periapsis.Data.Parts.AttachmentNode node)
            {
                var dir = new Vector3((float)node.DirX, (float)node.DirY, (float)node.DirZ).normalized;
                var at = new Vector3((float)node.PosX, (float)node.PosY, (float)node.PosZ);
                var best = float.MinValue;
                foreach (var v in verts[partName]) best = Mathf.Max(best, Vector3.Dot(v - at, dir));
                return best;
            }
            foreach (var child in parts)
            {
                if (string.IsNullOrEmpty(child.ParentInstanceId) || !indexById.TryGetValue(child.ParentInstanceId, out var pi)) continue;
                var parent = parts[pi];
                if (child.AttachLinks == null || parent.AttachLinks == null) continue;
                foreach (var cl in child.AttachLinks)
                {
                    if (cl.IsSurface || cl.OtherInstanceId != parent.PartInstanceId) continue;
                    string parentKey = null;
                    foreach (var pl in parent.AttachLinks)
                        if (!pl.IsSurface && pl.OtherInstanceId == child.PartInstanceId) { parentKey = pl.NodeKey; break; }
                    var cn = NodeOf(child.PartName, cl.NodeKey);
                    var pn = parentKey != null ? NodeOf(parent.PartName, parentKey) : null;
                    if (cn == null || pn == null || !verts.ContainsKey(child.PartName) || !verts.ContainsKey(parent.PartName)
                        || verts[child.PartName].Count == 0 || verts[parent.PartName].Count == 0)
                    {
                        sb.AppendLine("joint " + parent.PartName + " -> " + child.PartName + " not measurable (node or mesh missing)");
                        continue;
                    }
                    var gap = -(Reach(parent.PartName, pn.Value) + Reach(child.PartName, cn.Value));
                    sb.AppendLine("joint " + parent.PartName + "(" + parentKey + ") -> " + child.PartName + "(" + cl.NodeKey + ") gap="
                        + F(gap) + " m");
                }
            }
            return sb.ToString();
        }

        /// <summary>
        /// Plan 078 Block D: the same readout as <see cref="DescribeAttachNodes"/>, but over the VAB part
        /// catalogue (the census's source), which holds every part. Use it in the VAB.
        /// </summary>
        public static string DescribeAttachNodesCatalogue(string filter)
        {
            var registry = PartRegistry.Instance != null ? PartRegistry.Instance : Object.FindObjectOfType<PartRegistry>();
            var catalogueUI = Object.FindObjectOfType<PartCatalogueUI>();
            if (registry == null || catalogueUI == null || catalogueUI.Catalogue == null) return "need a part registry and catalogue (VAB)";
            var sb = new StringBuilder();
            foreach (var def in catalogueUI.Catalogue.Parts)
            {
                if (def.Name.IndexOf(filter ?? "", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                var attach = new List<Periapsis.Data.Parts.AttachmentNode>();
                foreach (var n in def.GetAttachmentNodes())
                    if (n.Key == "node_attach") attach.Add(n);
                if (attach.Count == 0) continue;
                var inst = registry.LoadPart(def.Name);
                if (inst == null || inst.GameObject == null) { sb.AppendLine(def.Name + ": no model"); continue; }
                var root = inst.GameObject.transform;
                var renderers = root.GetComponentsInChildren<Renderer>();
                var sum = Vector3.zero;
                foreach (var r in renderers) sum += root.InverseTransformPoint(r.bounds.center);
                var centroid = renderers.Length > 0 ? sum / renderers.Length : Vector3.zero;
                sb.AppendLine(def.Name + " (" + def.Title + ") centroid=" + centroid.ToString("F3") + " renderers=" + renderers.Length);
                foreach (var n in attach)
                {
                    var dir = new Vector3((float)n.DirX, (float)n.DirY, (float)n.DirZ);
                    var pos = new Vector3((float)n.PosX, (float)n.PosY, (float)n.PosZ);
                    var dot = Vector3.Dot(centroid.normalized, dir.normalized);
                    sb.AppendLine("  node_attach pos=" + pos.ToString("F3") + " dir=" + dir.ToString("F3")
                        + " dot(centroid,dir)=" + dot.ToString("F3")
                        + " -> heuristic " + (dot > 0 ? "+normal (node out)" : "-normal (node in)"));
                }
            }
            return sb.Length == 0 ? "no matching catalogue parts with node_attach" : sb.ToString();
        }

        /// <summary>
        /// Plan 078 Block C: every rendered launch clamp of the primary vessel: head H, ground G, the height of H
        /// above G along radial up, truss scale, and the anchor position. Up is radial from the body centre.
        /// </summary>
        public static string DescribeClamps()
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null) return "no session";
            var renderer = host.GetComponent<PartVesselRenderer>();
            var bodies = host.GetComponent<BodyRenderer>();
            if (renderer == null || bodies == null || !bodies.TryGetBodyTransform(host.Session.PadBodyId, out var body))
                return "no renderer or body transform";
            var sb = new StringBuilder();
            // Every vessel: the primary craft's clamps and any released fixtures (each has its own root).
            for (var v = 0; v < host.Session.World.Vessels.Count; v++)
            {
                var root = renderer.GetVesselRootTransform(v);
                if (root == null) continue;
                var up = (root.position - body.position).normalized;
                sb.AppendLine("vessel " + v + " (" + host.Session.World.Vessels[v].Kind + ") radial up=" + up.ToString("F3"));
                for (var c = 0; c < root.childCount; c++)
                {
                    var clamp = root.GetChild(c).GetComponent<LaunchClampPresenter>();
                    if (clamp == null) continue;
                    var head = clamp.HeadWorld;
                    var ground = clamp.GroundWorld;
                    sb.AppendLine("  " + root.GetChild(c).name + " unfolded=" + clamp.HasUnfolded + " released=" + clamp.ReleasePlayed
                        + " head=" + head.ToString("F3") + " ground=" + ground.ToString("F3")
                        + " headAboveGround=" + Vector3.Dot(head - ground, up).ToString("F3") + " m"
                        + " trussScale=" + clamp.TrussScale.ToString("F3")
                        + " anchor=" + clamp.Anchor.position.ToString("F3"));
                }
            }
            return sb.ToString();
        }

        /// <summary>
        /// Plan 078 Block C: side view of the first launch clamp on <paramref name="vesselIndex"/> with the craft
        /// in frame. A camera stands beside the clamp, outward from the craft and level with its radial up,
        /// looking at the clamp's middle. Saves Temp/captures/&lt;tag&gt;.png and returns the path and the framing.
        /// </summary>
        public static string CaptureClampSide(string tag, int vesselIndex = 0, float distanceMetres = 6f)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null) return "no session";
            var renderer = host.GetComponent<PartVesselRenderer>();
            var bodies = host.GetComponent<BodyRenderer>();
            var root = renderer != null ? renderer.GetVesselRootTransform(vesselIndex) : null;
            if (root == null || bodies == null || !bodies.TryGetBodyTransform(host.Session.PadBodyId, out var body))
                return "no vessel root or body";
            LaunchClampPresenter clamp = null;
            for (var c = 0; c < root.childCount && clamp == null; c++)
                clamp = root.GetChild(c).GetComponent<LaunchClampPresenter>();
            if (clamp == null) return "no clamp presenter on vessel " + vesselIndex;

            var up = (root.position - body.position).normalized;
            var clampT = clamp.transform;
            var outward = Vector3.ProjectOnPlane(clampT.position - root.position, up).normalized;
            if (outward.sqrMagnitude < 1e-6f) outward = Vector3.ProjectOnPlane(root.right, up).normalized;
            var side = Vector3.Cross(up, outward).normalized;
            var mid = (clamp.HeadWorld + clamp.GroundWorld) * 0.5f + up * 0.6f;
            var camPos = mid + outward * distanceMetres + side * 1.5f;

            var go = new GameObject("HarnessClampSideCam");
            go.hideFlags = HideFlags.HideAndDontSave;
            var cam = go.AddComponent<Camera>();
            var main = Camera.main;
            if (main != null) cam.CopyFrom(main);
            cam.fieldOfView = 40f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 5000f;
            cam.transform.position = camPos;
            cam.transform.LookAt(mid, up);
            const int w = 1024, h = 768;
            var rt = new RenderTexture(w, h, 24);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = null;
            var dirPath = System.IO.Path.Combine(Application.dataPath, "..", "Temp", "captures");
            if (!System.IO.Directory.Exists(dirPath)) System.IO.Directory.CreateDirectory(dirPath);
            var path = System.IO.Path.Combine(dirPath, tag + ".png");
            System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.Destroy(tex);
            rt.Release();
            Object.Destroy(rt);
            Object.Destroy(go);
            return path + " camDist=" + distanceMetres + " camPos=" + camPos.ToString("F2") + " target=" + mid.ToString("F2");
        }

        /// <summary>
        /// Plan 078 Block C diagnostic: the inputs of the renderer's clamp join for one part name (definition found,
        /// clamp data parsed, template model present) and whether its clone carries a presenter.
        /// </summary>
        public static string DiagClampAttach(string partName)
        {
            var registry = PartRegistry.Instance != null ? PartRegistry.Instance : Object.FindObjectOfType<PartRegistry>();
            if (registry == null) return "no registry";
            var inst = registry.LoadPart(partName);
            if (inst == null || inst.Config == null) return "no template config for " + partName;
            Periapsis.Data.Parts.PartDefinition def = null;
            foreach (var node in inst.Config.Nodes)
            {
                if (node.Name == Periapsis.Data.Parts.PartDefinition.NodeName
                    && Periapsis.Data.Parts.PartDefinition.TryParse(node, out var parsed))
                { def = parsed; break; }
            }
            var sb = new StringBuilder();
            sb.AppendLine(partName + ": definition=" + (def != null) + " clampData="
                + (def != null && Periapsis.Data.Parts.LaunchClampData.TryParse(def, out var e)) + " templateModel=" + (inst.Model != null));
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var renderer = host != null ? host.GetComponent<PartVesselRenderer>() : null;
            var root = renderer != null ? renderer.GetVesselRootTransform(0) : null;
            if (root != null)
            {
                for (var c = 0; c < root.childCount; c++)
                {
                    if (!root.GetChild(c).name.StartsWith(partName)) continue;
                    var p = root.GetChild(c).GetComponent<LaunchClampPresenter>();
                    sb.AppendLine(root.GetChild(c).name + " presenter=" + (p != null));
                }
            }
            return sb.ToString();
        }

        /// <summary>
        /// Plan 078 Block C scenario: launch <paramref name="craftPath"/> on the pad, read the clamp unfold, hold
        /// full throttle for <paramref name="holdSeconds"/> and measure displacement, stage the clamps, step, and
        /// count the fixtures left behind with their positions and the craft's position after the release.
        /// </summary>
        public static string LaunchClampTest(string craftPath, double holdSeconds = 10, double throttle = 1.0)
        {
            var sb = new StringBuilder();
            if (!Launch(craftPath, "pad")) return "launch failed";
            StepSim(20, 0.02);
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null) return "no flight session after launch";
            sb.AppendLine("== unfold ==");
            sb.AppendLine(DescribeClamps());

            var fixturesBefore = host.Session.World.Vessels.Count;
            sb.AppendLine("== hold throttle " + throttle.ToString("F2") + " for " + holdSeconds + " s ==");
            MarkPosition();
            // SetControls, not HoldThrottle: HoldThrottle only reaches the live frame loop, so a StepSim burn
            // with it burns nothing (plan 084).
            SetControls(throttle, 0);
            StepSim((int)(holdSeconds / 0.02), 0.02);
            sb.AppendLine("displacement after hold: " + DistanceFromMark());
            sb.AppendLine(DescribeResourceSummary());
            SetControls(0, 0);
            StepSim(10, 0.02);

            sb.AppendLine("== release ==");
            MarkPosition();
            // The first press fires the stage above the clamps (it cut nothing here); press until a piece splits.
            for (var press = 0; press < 3; press++)
            {
                RequestStage();
                StepSim(5, 0.02);
                if (host.Session.World.Vessels.Count > 1) break;
            }
            var fixtures = 0;
            for (var i = 0; i < host.Session.World.Vessels.Count; i++)
            {
                if (host.Session.World.Vessels[i].Kind != Periapsis.Sim.World.VesselKind.GroundFixture) continue;
                fixtures++;
                sb.AppendLine("fixture vessel " + i + " body=" + host.Session.World.Vessels[i].Vessel.DominantBodyId);
            }
            sb.AppendLine("fixtures after release: " + fixtures + " (vessel count before stage " + fixturesBefore + ", now " + host.Session.World.Vessels.Count + ")");
            SetControls(throttle, 0);
            StepSim((int)(10.0 / 0.02), 0.02);
            sb.AppendLine("craft displacement 10 s after release: " + DistanceFromMark());
            SetControls(0, 0);
            sb.AppendLine("== clamps after release ==");
            sb.AppendLine(DescribeClamps());
            return sb.ToString();
        }

        /// <summary>
        /// Plan 095: release the launch clamps of a craft standing on the pad at zero throttle, step
        /// <paramref name="seconds"/>, and report how far the primary's centre of mass moved radially (body-fixed
        /// radius, metres), then <see cref="PartJumpReport"/> and <see cref="RestHeights"/>. Needs a clamped craft on
        /// the pad (<see cref="Launch"/> first). Nothing that rests on the deck should move.
        /// </summary>
        public static string ReleaseReport(double seconds = 3.0)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null) return "no flight session";
            if (!TryGround(out _, out var before)) return "no ground state";
            var sb = new StringBuilder();
            var vesselsBefore = host.Session.World.Vessels.Count;
            sb.AppendLine("CoM " + before.HeightAboveContact.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)
                + " m above contact before release, " + vesselsBefore + " vessels");
            MarkPartPositions();
            SetControls(0, 0);
            var radiusBefore = before.ComBodyFixed.Magnitude;
            // The first press fires the stage above the clamps (it may cut nothing); press until a piece splits.
            for (var press = 0; press < 3; press++)
            {
                RequestStage();
                StepSim(5, 0.02);
                if (host.Session.World.Vessels.Count > vesselsBefore) break;
            }
            if (host.Session.World.Vessels.Count <= vesselsBefore)
                sb.AppendLine("no piece split off: no clamps released (is this a clamped craft on the pad?)");
            StepSim((int)System.Math.Ceiling(seconds / 0.02), 0.02);
            if (!TryGround(out _, out var after)) return sb.Append("no ground state after release").ToString();
            var move = after.ComBodyFixed.Magnitude - radiusBefore;
            sb.AppendLine("primary radial CoM move over release + " + seconds.ToString("F1", System.Globalization.CultureInfo.InvariantCulture)
                + " s: " + move.ToString("F3", System.Globalization.CultureInfo.InvariantCulture) + " m ("
                + host.Session.World.Vessels.Count + " vessels now)");
            sb.AppendLine("== part jumps ==");
            sb.AppendLine(PartJumpReport(6));
            sb.AppendLine("== rest heights ==");
            sb.AppendLine(RestHeights(0, 6));
            return sb.ToString();
        }

        private static string PathUnder(Transform t, Transform root)
        {
            var path = t.name;
            for (var p = t.parent; p != null && p != root; p = p.parent) path = p.name + "/" + path;
            return path;
        }

        /// <summary>Plan 078 Block C: isolated iso capture of one part's renderers, saved to Temp/captures.</summary>
        private static string SaveIsolatedIso(Transform part, string fileName)
        {
            var renderers = part.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return "no renderers";
            var b = renderers[0].bounds;
            foreach (var r in renderers) b.Encapsulate(r.bounds);
            const int isolateLayer = 31;
            var layers = new List<(GameObject Go, int Layer)>();
            foreach (var r in renderers) { layers.Add((r.gameObject, r.gameObject.layer)); r.gameObject.layer = isolateLayer; }
            var go = new GameObject("HarnessClipCam");
            go.hideFlags = HideFlags.HideAndDontSave;
            var cam = go.AddComponent<Camera>();
            cam.fieldOfView = 40f;
            var radius = Mathf.Max(b.extents.magnitude, 0.3f);
            var dir = Quaternion.Euler(25f, 35f, 0f) * Vector3.back;
            cam.transform.position = b.center - dir * radius * 3.0f;
            cam.transform.LookAt(b.center, Vector3.up);
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 2000f;
            var rt = new RenderTexture(1024, 768, 24);
            cam.targetTexture = rt;
            cam.cullingMask = 1 << isolateLayer;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.55f, 0.6f, 0.65f);
            cam.Render();
            foreach (var (lgo, layer) in layers) lgo.layer = layer;
            RenderTexture.active = rt;
            var tex = new Texture2D(1024, 768, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1024, 768), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = null;
            var dirPath = System.IO.Path.Combine(Application.dataPath, "..", "Temp", "captures");
            if (!System.IO.Directory.Exists(dirPath)) System.IO.Directory.CreateDirectory(dirPath);
            var path = System.IO.Path.Combine(dirPath, fileName);
            System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.Destroy(tex);
            rt.Release();
            Object.Destroy(rt);
            Object.Destroy(go);
            return path;
        }

        private static void DumpTransform(Transform t, int depth, StringBuilder sb)
        {
            var n = t.name.ToLowerInvariant();
            var flag = n.Contains("pivot") || n.Contains("sun") ? "  <==" : "";
            sb.AppendFormat("{0}{1} pos={2} rot={3}{4}\n", new string(' ', depth * 2), t.name,
                t.localPosition.ToString("F3"), t.localRotation.eulerAngles.ToString("F1"), flag);
            for (var i = 0; i < t.childCount; i++)
                DumpTransform(t.GetChild(i), depth + 1, sb);
        }

        /// <summary>
        /// Plan 074: render a close-up of the first deploy-presenter part matching
        /// <paramref name="match"/> with a temporary camera, framed on the part's renderer bounds
        /// from the given azimuth/elevation (degrees, around world up). Returns the PNG path.
        /// </summary>
        public static string CapturePart(string match, string tag, float azimuthDeg = 0f, float elevationDeg = 20f,
            float distanceScale = 2.2f, int vesselIndex = 0)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null) return "no session";
            var entry = host.Session.World.Vessels[vesselIndex];
            var target = FindPartTransform(host, vesselIndex, entry, match);
            if (target == null) return "no match";

            var renderers = target.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return "no renderers";
            var b = renderers[0].bounds;
            foreach (var r in renderers) b.Encapsulate(r.bounds);

            // Look from outside the vessel: start from the outward (vessel root -> part) bearing,
            // then add the requested azimuth and elevation. Other parts are hidden while rendering.
            var up = Vector3.up;
            var vesselRoot = target.parent != null ? target.parent : target;
            var outward = Vector3.ProjectOnPlane(b.center - vesselRoot.position, up);
            if (outward.sqrMagnitude < 1e-4f) outward = Vector3.forward;
            var inward = Quaternion.AngleAxis(azimuthDeg, up) * (-outward.normalized);
            var side = Vector3.Cross(up, inward).normalized;
            var dir = Quaternion.AngleAxis(elevationDeg, side) * inward;
            // Render only the part: move its renderers to a spare layer the camera alone culls to.
            const int isolateLayer = 31;
            var layers = new List<(GameObject Go, int Layer)>();
            foreach (var r in renderers) { layers.Add((r.gameObject, r.gameObject.layer)); r.gameObject.layer = isolateLayer; }
            var go = new GameObject("HarnessPartCam");
            go.hideFlags = HideFlags.HideAndDontSave;
            var cam = go.AddComponent<Camera>();
            var main = Camera.main;
            if (main != null) cam.CopyFrom(main);
            cam.fieldOfView = 40f;
            var radius = Mathf.Max(b.extents.magnitude, 0.3f);
            cam.transform.position = b.center - dir * radius * distanceScale;
            cam.transform.LookAt(b.center, up);
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = Mathf.Max(radius * 20f, 1000f);

            const int w = 1024, h = 768;
            var rt = new RenderTexture(w, h, 24);
            cam.targetTexture = rt;
            cam.cullingMask = 1 << isolateLayer;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.55f, 0.6f, 0.65f);
            cam.Render();
            foreach (var (lgo, layer) in layers) lgo.layer = layer;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = null;

            var dirPath = System.IO.Path.Combine(Application.dataPath, "..", "Temp", "captures");
            if (!System.IO.Directory.Exists(dirPath)) System.IO.Directory.CreateDirectory(dirPath);
            var path = System.IO.Path.Combine(dirPath, "part-" + tag + ".png");
            System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.Destroy(tex);
            rt.Release();
            Object.Destroy(rt);
            Object.Destroy(go);
            return path;
        }

        /// <summary>
        /// Plan 229: render the whole scene looking at facility <paramref name="facilityName"/> (a <c>KSC_Site</c> child,
        /// matched by substring) from <paramref name="distanceMetres"/> out, at site heading <paramref name="azimuthDeg"/>
        /// (0 = site +Z, clockwise) and <paramref name="elevationDeg"/> above its horizon, aimed at the centre of its
        /// renderers' bounds. Writes Temp/captures/facility-{tag}.png and returns the path.
        /// </summary>
        public static string CaptureFacility(string facilityName, string tag, float azimuthDeg = 0f, float elevationDeg = 20f,
            float distanceMetres = 150f)
        {
            var siteGo = GameObject.Find("KSC_Site");
            if (siteGo == null) return "no KSC_Site";
            var site = siteGo.transform;
            Transform target = null;
            foreach (Transform child in site)
                if (child.name.IndexOf(facilityName, System.StringComparison.OrdinalIgnoreCase) >= 0) { target = child; break; }
            if (target == null) return "no facility matching " + facilityName;
            var renderers = target.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return "no renderers";
            var b = renderers[0].bounds;
            foreach (var r in renderers) b.Encapsulate(r.bounds);

            var metre = Mathf.Max(site.lossyScale.x, 1e-12f);
            var dirLocal = Quaternion.Euler(elevationDeg, azimuthDeg, 0f) * Vector3.forward; // looks down at the facility
            var go = new GameObject("HarnessFacilityCam");
            go.hideFlags = HideFlags.HideAndDontSave;
            var cam = go.AddComponent<Camera>();
            var main = Camera.main;
            if (main != null) cam.CopyFrom(main);
            cam.fieldOfView = 45f;
            cam.transform.position = b.center - site.rotation * dirLocal * (distanceMetres * metre);
            cam.transform.LookAt(b.center, site.up);
            cam.nearClipPlane = 0.5f * metre;
            cam.farClipPlane = 5000f * metre;

            const int w = 1280, h = 800;
            var rt = new RenderTexture(w, h, 24);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = null;

            var dirPath = System.IO.Path.Combine(Application.dataPath, "..", "Temp", "captures");
            if (!System.IO.Directory.Exists(dirPath)) System.IO.Directory.CreateDirectory(dirPath);
            var path = System.IO.Path.Combine(dirPath, "facility-" + tag + ".png");
            System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.Destroy(tex);
            rt.Release();
            Object.Destroy(rt);
            Object.Destroy(go);
            return path;
        }

        /// <summary>
        /// Plan 229 (diagnostic): set shadow casting on every <c>KSC_Site</c> renderer whose material shader name contains
        /// <paramref name="shaderFragment"/>. Returns how many renderers changed. Not persistent across a site rebuild.
        /// </summary>
        public static string SetSiteShadowCasting(string shaderFragment, bool cast)
        {
            var site = GameObject.Find("KSC_Site");
            if (site == null) return "no KSC_Site";
            var n = 0;
            foreach (var r in site.GetComponentsInChildren<Renderer>(true))
            {
                var hit = false;
                foreach (var m in r.sharedMaterials)
                    if (m != null && m.shader != null
                        && m.shader.name.IndexOf(shaderFragment, System.StringComparison.OrdinalIgnoreCase) >= 0) hit = true;
                if (!hit) continue;
                r.shadowCastingMode = cast ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
                n++;
            }
            return n + " renderer(s) cast=" + cast;
        }

        /// <summary>
        /// Plan 229: shadow-casting census of the <c>KSC_Site</c> renderers under facilities whose name contains
        /// <paramref name="facilityFragment"/> (empty = whole site): per shader, renderer counts by cast mode
        /// (On / Off / TwoSided / ShadowsOnly), plus the number of shadow proxies ("shadow proxy" children).
        /// </summary>
        public static string DescribeSiteShadowCasters(string facilityFragment = "")
        {
            var site = GameObject.Find("KSC_Site");
            if (site == null) return "no KSC_Site";
            var perShader = new System.Collections.Generic.SortedDictionary<string, int[]>();
            var proxies = 0;
            var total = 0;
            foreach (Transform facility in site.transform)
            {
                if (!string.IsNullOrEmpty(facilityFragment)
                    && facility.name.IndexOf(facilityFragment, System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                foreach (var r in facility.GetComponentsInChildren<Renderer>(true))
                {
                    total++;
                    if (r.gameObject.name == "shadow proxy") proxies++;
                    var mode = (int)r.shadowCastingMode; // Off 0, On 1, TwoSided 2, ShadowsOnly 3
                    foreach (var shaderName in System.Linq.Enumerable.Distinct(System.Linq.Enumerable.Select(r.sharedMaterials,
                                 m => m != null && m.shader != null ? m.shader.name : "(none)")))
                    {
                        if (!perShader.TryGetValue(shaderName, out var counts)) perShader[shaderName] = counts = new int[4];
                        counts[mode]++;
                    }
                }
            }
            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"{total} renderer(s), {proxies} shadow proxy(ies); per shader (renderer counts):");
            foreach (var kv in perShader)
                sb.AppendLine($"  {kv.Key}: On={kv.Value[1]} Off={kv.Value[0]} TwoSided={kv.Value[2]} ShadowsOnly={kv.Value[3]}");
            return sb.ToString();
        }

        /// <summary>
        /// Plan 224: render the whole scene from a camera <paramref name="heightMetres"/> above the ground beside
        /// vessel <paramref name="vesselIndex"/>, offset <paramref name="rightMetres"/>/<paramref name="forwardMetres"/>
        /// in the space-centre site frame (X right, Z forward), looking along site heading
        /// <paramref name="yawDeg"/> and <paramref name="pitchDeg"/> below the horizon. For close-ups of the ground
        /// (texture grain, seams). Writes Temp/captures/ground-{tag}.png and returns the path.
        /// </summary>
        public static string CaptureGround(string tag, float heightMetres = 3f, float pitchDeg = 30f, float yawDeg = 0f,
            float rightMetres = 0f, float forwardMetres = 0f, int vesselIndex = 0)
        {
            var siteGo = GameObject.Find("KSC_Site");
            var rootGo = GameObject.Find("Vessel_" + vesselIndex);
            if (siteGo == null || rootGo == null) return "no KSC_Site or vessel root";
            var site = siteGo.transform;
            var metre = Mathf.Max(site.lossyScale.x, 1e-12f);
            var local = site.InverseTransformPoint(rootGo.transform.position);
            local.x += rightMetres;
            local.z += forwardMetres;
            local.y += heightMetres;

            var go = new GameObject("HarnessGroundCam");
            go.hideFlags = HideFlags.HideAndDontSave;
            var cam = go.AddComponent<Camera>();
            var main = Camera.main;
            if (main != null) cam.CopyFrom(main);
            cam.fieldOfView = 50f;
            cam.transform.position = site.TransformPoint(local);
            cam.transform.rotation = site.rotation * Quaternion.Euler(pitchDeg, yawDeg, 0f);
            cam.nearClipPlane = 0.1f * metre;
            cam.farClipPlane = 5000f * metre;

            const int w = 1024, h = 768;
            var rt = new RenderTexture(w, h, 24);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = null;

            var dirPath = System.IO.Path.Combine(Application.dataPath, "..", "Temp", "captures");
            if (!System.IO.Directory.Exists(dirPath)) System.IO.Directory.CreateDirectory(dirPath);
            var path = System.IO.Path.Combine(dirPath, "ground-" + tag + ".png");
            System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.Destroy(tex);
            rt.Release();
            Object.Destroy(rt);
            Object.Destroy(go);
            return path;
        }

        /// <summary>
        /// Plan 240 block 5: the sky from the KSC site frame, <paramref name="heightMetres"/> above the pad, looking
        /// <paramref name="pitchDeg"/> below the horizon (negative looks up). The far plane reaches 2000 km, so an
        /// atmosphere shell is in frame at any altitude used here. Writes Temp/captures/atmo-{tag}.png.
        /// </summary>
        public static string CaptureSky(string tag, float heightMetres = 2f, float pitchDeg = 0f, float yawDeg = 0f)
        {
            var siteGo = GameObject.Find("KSC_Site");
            if (siteGo == null) return "no KSC_Site";
            var site = siteGo.transform;
            var metre = Mathf.Max(site.lossyScale.x, 1e-12f);
            var rootGo = GameObject.Find("Vessel_0");
            var local = rootGo != null ? site.InverseTransformPoint(rootGo.transform.position) : Vector3.zero;
            local.y += heightMetres;
            return RenderAtmosphereView(site.TransformPoint(local),
                site.rotation * Quaternion.Euler(pitchDeg, yawDeg, 0f),
                metre, 2000000f * metre, "atmo-" + tag);
        }

        /// <summary>
        /// Plan 240 block 5: the orbit limb of one body, from a camera <paramref name="distanceFactor"/> outer radii from
        /// its centre, on the side at right angles to the sun, so the sunlit limb is in view. Writes Temp/captures/atmo-{tag}.png.
        /// </summary>
        public static string CaptureLimb(int bodyId, string tag, float distanceFactor = 2.2f)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var bodyRenderer = host != null ? host.GetComponent<BodyRenderer>() : null;
            if (host?.Session == null || bodyRenderer == null || !bodyRenderer.TryGetBodyTransform(bodyId, out var spin))
                return "no session, body renderer or body " + bodyId;

            var light = Object.FindFirstObjectByType<Light>();
            var towardsSun = light != null ? -light.transform.forward : Vector3.up;
            var centre = spin.position;
            var radiusWorld = spin.lossyScale.x * 0.5f;
            var ratio = 1.0;
            foreach (var b in host.Session.World.Bodies)
            {
                if (b.Id != bodyId) continue;
                if (b.AtmosphereTopAltitude is double top && b.EquatorialRadius is double r && r > 0.0)
                    ratio = (r + top) / r;
                break;
            }
            var outer = radiusWorld * (float)ratio;

            var side = Vector3.Cross(towardsSun, Vector3.up);
            if (side.sqrMagnitude < 1e-4f) side = Vector3.right;
            side.Normalize();
            var camPos = centre + side * (outer * distanceFactor);
            return RenderAtmosphereView(camPos, Quaternion.LookRotation(centre - camPos, Vector3.up),
                radiusWorld * 0.001f, outer * distanceFactor * 4f + radiusWorld * 2f, "atmo-" + tag);
        }

        /// <summary>
        /// Plan 240 block 5: the atmosphere capture set, in steps. Changing the time and capturing in the same call
        /// captured the old sun: the light and the frame snapshot only move on the next frame (plan 240 review, the
        /// first "sunset" set showed the noon sun). So each step captures what the previous step set up, then sets up
        /// the next. Call with step 0, then with the returned step in a later call, until it returns -1:
        /// 0 sets noon; 1 captures ground noon and sets sunset; 2 captures sunset (four yaws) and sets noon;
        /// 3 captures ascent at 20/40/70/100 km, a limb swatch of every atmosphere body plus one airless body, and lists
        /// which bodies own a shell.
        /// </summary>
        public static string CaptureAtmosphereSet(int step, out int nextStep)
        {
            nextStep = -1;
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host?.Session == null) return "no session";
            var lines = new List<string>();
            switch (step)
            {
                case 0:
                    lines.Add(SetDaytime(70, morning: true));
                    nextStep = 1;
                    break;
                case 1:
                    lines.Add(CaptureSky("ground-noon-up", GroundCaptureHeight, -25f, 0f));
                    lines.Add(CaptureSky("ground-noon-horizon", GroundCaptureHeight, 0f, 0f));
                    lines.Add(CaptureSky("ground-noon-down", GroundCaptureHeight, 25f, 0f));
                    lines.Add(SetDaytime(2, morning: false));
                    nextStep = 2;
                    break;
                case 2:
                    foreach (var yaw in new[] { 0f, 90f, 180f, 270f })
                        lines.Add(CaptureSky("ground-sunset-yaw" + yaw.ToString("F0"), GroundCaptureHeight, -5f, yaw));
                    lines.Add(SetDaytime(70, morning: true));
                    nextStep = 3;
                    break;
                case 3:
                    foreach (var h in new[] { 20000f, 40000f, 70000f, 100000f })
                        lines.Add(CaptureSky("ascent-" + (h / 1000f).ToString("F0") + "km", h, 10f, 0f));
                    // Before the swatches: their shells are destroyed only at the end of the frame.
                    lines.Add(DescribeAtmosphereShells());
                    var airlessDone = false;
                    foreach (var b in host.Session.World.Bodies)
                    {
                        if (b.ParentId == null) continue; // the star
                        if (b.AtmosphereVisual != null)
                            lines.Add(CaptureLimbSwatch(b.Id, "limb-" + (b.Name ?? b.Id.ToString())));
                        else if (!airlessDone)
                        {
                            airlessDone = true;
                            lines.Add(CaptureLimbSwatch(b.Id, "limb-airless-" + (b.Name ?? b.Id.ToString())));
                        }
                    }
                    break;
                default:
                    return "unknown step " + step;
            }
            return string.Join("\n", lines);
        }

        /// <summary>Height of the ground sky captures above the vessel: 15 m, so the craft (a tail fin at 2 m) does not hide a low sun (owner note).</summary>
        private const float GroundCaptureHeight = 15f;

        /// <summary>
        /// Plan 242: stages once (synchronously, as <see cref="StageSequenceReport"/> does) and then holds
        /// <paramref name="throttle"/> in the live frame loop, so engines burn over real frames (smoke needs frames to
        /// build up). On a clamped stock craft the press also releases the clamps. Returns the engine summary line.
        /// </summary>
        public static string IgniteAndHold(double throttle = 1.0)
        {
            StageSequenceReport(1, 5);
            HoldThrottle(throttle);
            var engines = DescribeEngines();
            var last = engines.TrimEnd().LastIndexOf('\n');
            return last >= 0 ? engines.Substring(last + 1).Trim() : engines.Trim();
        }

        /// <summary>
        /// Plan 245: per primary-vessel part, the solar output (sun %, EC/s) and the most a reaction wheel or drive motor
        /// can draw, as the part window shows them. One line per part that has either.
        /// </summary>
        public static string DescribePartPower()
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var session = host != null ? host.Session : null;
            if (session == null) return "no session";
            var vessel = session.World.Vessels[Periapsis.Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex];
            var sb = new StringBuilder();
            foreach (var part in vessel.AssemblyParts)
            {
                var id = part.PartInstanceId;
                var sun = session.GetSolarPanelExposure(Periapsis.Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex, id);
                var draw = session.GetElectricDrawMax(Periapsis.Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex, id);
                if (sun.HasValue)
                    sb.AppendLine(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                        "{0}: sun {1:0}% -> {2:0.000} EC/s{3}", part.PartName, sun.Value.Fraction * 100.0, sun.Value.EcPerSecond,
                        sun.Value.Retracted ? " (retracted)" : ""));
                if (draw.HasValue)
                    sb.AppendLine(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                        "{0}: {1} up to {2:0.000} EC/s", part.PartName, draw.Value.Kind, draw.Value.MaxEcPerSecond));
            }
            return sb.Length == 0 ? "no panels, wheels or motors" : sb.ToString();
        }

        /// <summary>Plan 242: live smoke puffs and active plumes.</summary>
        public static string DescribeSmoke()
        {
            var smoke = Object.FindFirstObjectByType<SmokeEffects>();
            return "smoke puffs " + (smoke != null ? smoke.ParticleCount : 0) + ", active plumes " + EngineExhaustEffect.Active.Count;
        }

        /// <summary>
        /// Plan 252: sets the active game's space-centre tier (1-3), saves it in game.json and rebuilds the site. Check the
        /// rebuild with <see cref="DescribeSiteBuild"/> a few frames later (warm when the LoadingScene prewarmed every tier).
        /// </summary>
        public static string SetFacilityTier(int tier)
        {
            var sc = Object.FindFirstObjectByType<SpaceCenterController>();
            if (sc == null) return "no space centre";
            return sc.SetFacilityTier(tier) ?? ("tier " + tier + " set; site rebuilding");
        }

        /// <summary>
        /// Plan 251: the largest plume of the controlled craft alone (layer 31, own camera, other plumes hidden), side by
        /// side at 1, 0.3 and 0 atm on sky-like backgrounds: the sea-level cells and diamonds, the straight column, the
        /// vacuum bloom. Writes Temp/captures/plume-regimes-{tag}.png.
        /// </summary>
        public static string CapturePlumeRegimes(string tag)
        {
            var plumes = Object.FindObjectsByType<EngineExhaustEffect>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            if (plumes.Length == 0) return "no plumes";
            var p = plumes[0];
            foreach (var q in plumes) if (q.NozzleRadiusMetres > p.NozzleRadiusMetres) p = q;
            var atms = new[] { 1.0, 0.3, 0.0 };
            const int w = 384, h = 768;
            var sheet = new Texture2D(w * atms.Length, h, TextureFormat.RGB24, false);
            var layers = new int[plumes.Length];
            for (var i = 0; i < plumes.Length; i++) { layers[i] = plumes[i].gameObject.layer; plumes[i].gameObject.layer = 31; }
            foreach (var q in plumes) if (q != p) q.GetComponent<Renderer>().enabled = false;
            p.UpdateEffect(1f, true, 0.0);
            var b0 = p.GetComponent<Renderer>().bounds;
            var size = b0.extents.magnitude * 2.2f;
            for (var k = 0; k < atms.Length; k++)
            {
                p.UpdateEffect(1f, true, atms[k]);
                var go = new GameObject("HarnessPlumeRegimeCam") { hideFlags = HideFlags.HideAndDontSave };
                var cam = go.AddComponent<Camera>();
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = Color.Lerp(new Color(0.01f, 0.01f, 0.02f), new Color(0.35f, 0.5f, 0.7f), (float)atms[k]);
                cam.cullingMask = 1 << 31;
                cam.fieldOfView = 30f;
                cam.transform.position = b0.center + Vector3.Cross(p.transform.up, Vector3.forward).normalized * size;
                cam.transform.LookAt(b0.center, p.transform.up);
                cam.nearClipPlane = size * 0.01f;
                cam.farClipPlane = size * 10f;
                var rt = new RenderTexture(w, h, 24);
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply();
                RenderTexture.active = null;
                cam.targetTexture = null;
                sheet.SetPixels(k * w, 0, w, h, tex.GetPixels());
                Object.DestroyImmediate(tex);
                Object.DestroyImmediate(go);
                rt.Release();
                Object.DestroyImmediate(rt);
            }
            foreach (var q in plumes) q.GetComponent<Renderer>().enabled = true;
            for (var i = 0; i < plumes.Length; i++) plumes[i].gameObject.layer = layers[i];
            sheet.Apply();
            var dirPath = System.IO.Path.Combine(Application.dataPath, "..", "Temp", "captures");
            if (!System.IO.Directory.Exists(dirPath)) System.IO.Directory.CreateDirectory(dirPath);
            var path = System.IO.Path.Combine(dirPath, "plume-regimes-" + tag + ".png");
            System.IO.File.WriteAllBytes(path, sheet.EncodeToPNG());
            Object.DestroyImmediate(sheet);
            return path;
        }

        /// <summary>
        /// Plan 241: forces every engine plume on with <paramref name="throttle"/> at <paramref name="pressureAtm"/> and
        /// renders the vessel from the side, framed on its plumes, in the same call (so the sim does not need to burn).
        /// The next frame's normal update puts the plumes back. Writes Temp/captures/plume-{tag}.png; returns the path
        /// and the plume count.
        /// </summary>
        public static string CapturePlumes(string tag, float throttle = 1f, double pressureAtm = 1.0,
            float azimuthDeg = 90f, float distanceScale = 1f)
        {
            var plumes = Object.FindObjectsByType<EngineExhaustEffect>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            if (plumes.Length == 0) return "no plumes";
            var bounds = new Bounds();
            var any = false;
            foreach (var plume in plumes)
            {
                plume.UpdateEffect(throttle, true, pressureAtm);
                var r = plume.GetComponent<Renderer>();
                if (r == null) continue;
                if (!any) { bounds = r.bounds; any = true; } else bounds.Encapsulate(r.bounds);
            }
            // Frame on the plumes and their own engine parts, not the whole vessel: a lifted vessel's launch clamps
            // stretch to the ground and would push the camera far away.
            foreach (var plume in plumes)
            {
                var part = plume.transform;
                while (part.parent != null && !part.parent.name.StartsWith("Vessel")) part = part.parent;
                foreach (var r in part.GetComponentsInChildren<Renderer>())
                    if (r.GetComponent<EngineExhaustEffect>() == null) bounds.Encapsulate(r.bounds);
            }
            var size = bounds.extents.magnitude * 2.2f * distanceScale;
            var go = new GameObject("HarnessPlumeCam");
            go.hideFlags = HideFlags.HideAndDontSave;
            var cam = go.AddComponent<Camera>();
            if (Camera.main != null) cam.CopyFrom(Camera.main);
            cam.fieldOfView = 40f;
            var up = plumes[0].transform.up; // the plume's axis (the tube runs along its −Y)
            var side = Vector3.Cross(up, Vector3.forward);
            if (side.sqrMagnitude < 1e-4f) side = Vector3.Cross(up, Vector3.right);
            side = Quaternion.AngleAxis(azimuthDeg, up) * side.normalized;
            cam.transform.position = bounds.center + side * size;
            cam.transform.LookAt(bounds.center, up);
            cam.nearClipPlane = size * 0.01f;
            // Far enough for the atmosphere shell behind the vessel (as CaptureSky: 2000 km in site metres).
            var siteForScale = GameObject.Find("KSC_Site");
            var metreScale = siteForScale != null ? Mathf.Max(siteForScale.transform.lossyScale.x, 1e-12f) : 1f;
            cam.farClipPlane = Mathf.Max(size * 2000f, 2000000f * metreScale);
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var br = host != null ? host.GetComponent<BodyRenderer>() : null;
            if (br != null) br.RefreshAtmospheresFor(cam);
            const int w = 768, h = 768;
            var rt = new RenderTexture(w, h, 24);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = null;
            var dirPath = System.IO.Path.Combine(Application.dataPath, "..", "Temp", "captures");
            if (!System.IO.Directory.Exists(dirPath)) System.IO.Directory.CreateDirectory(dirPath);
            var path = System.IO.Path.Combine(dirPath, "plume-" + tag + ".png");
            System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            rt.Release();
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(go);
            return path + " plumes=" + plumes.Length;
        }

        /// <summary>Layer the limb swatch is drawn on, so no scene object reaches its camera.</summary>
        private const int SwatchLayer = 31;

        /// <summary>
        /// Plan 240 review: the limb of one body in isolation. The in-scene <see cref="CaptureLimb"/> only works for the
        /// focused body, because every other body is hidden or span-culled while a craft has focus. This builds that
        /// body's shell (the same <see cref="AtmosphereShell"/> the game uses) around a black sphere of radius 1, on its
        /// own layer, lit from the camera's right, and renders it with its own camera over black. A body without an
        /// atmosphere gets no shell, so its swatch is the black sphere alone. Writes Temp/captures/atmo-{tag}.png and
        /// returns the path, whether a shell was built, and the mean colour of the lit rim.
        /// </summary>
        public static string CaptureLimbSwatch(int bodyId, string tag)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host?.Session == null) return "no session";
            var body = default(Periapsis.Sim.Bodies.BodyRecord);
            var found = false;
            foreach (var b in host.Session.World.Bodies)
                if (b.Id == bodyId) { body = b; found = true; break; }
            if (!found) return "no body " + bodyId;

            var origin = new Vector3(0f, -1e5f, 0f);
            var root = new GameObject("HarnessLimbSwatch");
            root.hideFlags = HideFlags.HideAndDontSave;
            root.transform.position = origin;
            root.transform.localScale = Vector3.one * 2f; // unit primitive radius 0.5 -> body radius 1
            var planet = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.Destroy(planet.GetComponent<Collider>());
            planet.transform.SetParent(root.transform, false);
            var black = new Material(Shader.Find("Unlit/Color"));
            black.color = Color.black;
            planet.GetComponent<Renderer>().sharedMaterial = black;

            AtmosphereShell shell = null;
            if (body.AtmosphereVisual != null && body.EquatorialRadius is double r && r > 0.0)
                shell = AtmosphereShell.TryCreate(root.transform, body.AtmosphereVisual, r);
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = SwatchLayer;

            var camGo = new GameObject("HarnessLimbSwatchCam");
            camGo.hideFlags = HideFlags.HideAndDontSave;
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.cullingMask = 1 << SwatchLayer;
            cam.fieldOfView = 40f;
            cam.nearClipPlane = 0.01f;
            cam.farClipPlane = 100f;
            const float camDistance = 4f;
            cam.transform.position = origin + new Vector3(0f, 0f, -camDistance);
            cam.transform.LookAt(origin);
            // Sun from the camera's right and a little behind the planet: a lit rim on the right, the terminator left.
            var towardsSun = (Vector3.right * 0.8f + Vector3.forward * 0.6f).normalized;
            if (shell != null) shell.Refresh(cam, towardsSun);

            const int w = 512, h = 512;
            var rt = new RenderTexture(w, h, 24);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = null;

            // Mean rim colour: a thin ring just outside the disc, right half only (the lit side).
            var discRadiusPx = (h * 0.5f) / Mathf.Tan(20f * Mathf.Deg2Rad) * Mathf.Tan(Mathf.Asin(1f / camDistance));
            var sum = Vector3.zero;
            var count = 0;
            for (var y = 0; y < h; y++)
            for (var x = w / 2; x < w; x++)
            {
                var dx = x - w * 0.5f;
                var dy = y - h * 0.5f;
                var d = Mathf.Sqrt(dx * dx + dy * dy);
                if (d < discRadiusPx * 1.01f || d > discRadiusPx * 1.10f) continue;
                var c = tex.GetPixel(x, y);
                sum += new Vector3(c.r, c.g, c.b);
                count++;
            }
            var mean = count > 0 ? sum / count : Vector3.zero;

            var dirPath = System.IO.Path.Combine(Application.dataPath, "..", "Temp", "captures");
            if (!System.IO.Directory.Exists(dirPath)) System.IO.Directory.CreateDirectory(dirPath);
            var path = System.IO.Path.Combine(dirPath, "atmo-" + tag + ".png");
            System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());

            var hadShell = shell != null;
            var inputs = "";
            if (shell != null)
            {
                var block = shell.GameObject.GetComponent<Renderer>().sharedMaterial;
                inputs = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    " invW4={0} KrESun={1:F5} KmESun={2:F5} outer={3:F4} cam={4} sun={5} density={6:F3}",
                    (Vector3)block.GetVector("_InvWavelength4"), block.GetFloat("_KrESun"), block.GetFloat("_KmESun"),
                    block.GetFloat("_OuterRadius"), (Vector3)block.GetVector("_CameraPosLocal"),
                    (Vector3)block.GetVector("_SunDirLocal"), body.AtmosphereVisual.DensityScale);
            }
            // Immediate, not Object.Destroy: a deferred destroy left this swatch's shell on the swatch layer until the end
            // of the frame, so every later swatch in the same call drew it too (plan 240 review: all rims came out the
            // same white, several shells stacked).
            Object.DestroyImmediate(tex);
            rt.Release();
            Object.DestroyImmediate(rt);
            var shellMaterial = shell != null ? shell.GameObject.GetComponent<Renderer>().sharedMaterial : null;
            Object.DestroyImmediate(root); // the planet and the shell are children
            if (shellMaterial != null) Object.DestroyImmediate(shellMaterial);
            Object.DestroyImmediate(black);
            Object.DestroyImmediate(camGo);
            return string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "{0} shell={1} rim mean RGB=({2:F3}, {3:F3}, {4:F3}){5}", path, hadShell ? "yes" : "no", mean.x, mean.y, mean.z, inputs);
        }

        /// <summary>
        /// Plan 240 review: the bodies that own an atmosphere shell in the scene, by the name of the shell's
        /// grandparent (the body's anchor). Expected: the atmosphere bodies loaded so far, and no airless body.
        /// </summary>
        public static string DescribeAtmosphereShells()
        {
            var names = new List<string>();
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (r.gameObject.name != "AtmosphereShell") continue;
                var anchor = r.transform.parent != null ? r.transform.parent.parent : null;
                names.Add(anchor != null ? anchor.name : "?");
            }
            names.Sort(System.StringComparer.Ordinal);
            return "shells in scene (" + names.Count + "): " + string.Join(", ", names);
        }

        /// <summary>
        /// Renders one view with its own camera (copied from the main camera), refreshing the atmosphere shells from it
        /// first, and writes it as Temp/captures/{fileName}.png.
        /// </summary>
        private static string RenderAtmosphereView(Vector3 position, Quaternion rotation, float near, float far, string fileName)
        {
            var go = new GameObject("HarnessAtmosphereCam");
            go.hideFlags = HideFlags.HideAndDontSave;
            var cam = go.AddComponent<Camera>();
            var main = Camera.main;
            if (main != null) cam.CopyFrom(main);
            cam.fieldOfView = 60f;
            cam.transform.SetPositionAndRotation(position, rotation);
            cam.nearClipPlane = near;
            cam.farClipPlane = far;

            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var bodyRenderer = host != null ? host.GetComponent<BodyRenderer>() : null;
            if (bodyRenderer != null) bodyRenderer.RefreshAtmospheresFor(cam);

            const int w = 1024, h = 768;
            var rt = new RenderTexture(w, h, 24);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = null;

            var dirPath = System.IO.Path.Combine(Application.dataPath, "..", "Temp", "captures");
            if (!System.IO.Directory.Exists(dirPath)) System.IO.Directory.CreateDirectory(dirPath);
            var path = System.IO.Path.Combine(dirPath, fileName + ".png");
            System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.Destroy(tex);
            rt.Release();
            Object.Destroy(rt);
            Object.Destroy(go);
            return path;
        }

        /// <summary>
        /// Plan 074: capture a part at deploy fractions 0, 0.5 and 1 (override, two frames apart),
        /// then clear the override. Files are part-{tag}-0/-05/-1.png in Temp/captures.
        /// </summary>
        public static string CaptureDeploySeries(string match, string tag, float azimuthDeg = 0f,
            float elevationDeg = 15f, float distanceScale = 2.2f)
        {
            var go = new GameObject("HarnessDeploySeries");
            go.hideFlags = HideFlags.HideAndDontSave;
            var c = go.AddComponent<HarnessDeploySeries>();
            c.Match = match; c.Tag = tag; c.Azimuth = azimuthDeg; c.Elevation = elevationDeg; c.Distance = distanceScale;
            return "started";
        }

        /// <summary>Plan 076: tile size of a <see cref="DumpPanelPivotCandidates"/> contact sheet.</summary>
        public const int PivotTileWidth = 400, PivotTileHeight = 300;

        /// <summary>Plan 076: how far a candidate pivot is turned for its test tiles (degrees).</summary>
        public const float PivotTestAngleDeg = 60f;

        /// <summary>
        /// Plan 076 Block A (docs/21 §6.1): for every deployable solar panel in the loaded catalogue
        /// (<c>ModuleDeployableSolarPanel</c> with <c>animationName</c>), build the part alone, pose it
        /// fully extended, and render a contact sheet: row 0 is the extended pose from four angles;
        /// each further row is one pivot candidate (transforms named like "pivot"/"sun", plus the
        /// module's <c>breakName</c>/<c>pivotName</c> targets) turned <see cref="PivotTestAngleDeg"/>
        /// about its local X, Y and Z, beside the untouched pose. Writes
        /// <c>Temp/captures/panel-pivots/&lt;part&gt;.png</c> and an <c>index.md</c> naming every row.
        /// Works in any scene with a part registry and a catalogue (the VAB).
        /// </summary>
        public static string DumpPanelPivotCandidates()
        {
            var registry = PartRegistry.Instance;
            var catalogueUI = Object.FindObjectOfType<PartCatalogueUI>();
            if (registry == null || catalogueUI == null || catalogueUI.Catalogue == null) return "need a part registry and catalogue (VAB)";
            var dir = System.IO.Path.Combine(Application.dataPath, "..", "Temp", "captures", "panel-pivots");
            System.IO.Directory.CreateDirectory(dir);
            var index = new StringBuilder();
            index.AppendLine("# Deployable panel pivot candidates (plan 076, docs/21 §6.1)");
            index.AppendLine();
            index.AppendLine("Each sheet: row 0 = fully extended, four views. Rows 1+ = one candidate each:");
            index.AppendLine("columns = untouched, turned " + PivotTestAngleDeg + "° about local X, local Y, local Z.");
            index.AppendLine();
            var done = 0;
            foreach (var def in catalogueUI.Catalogue.Parts)
            {
                if (Periapsis.Sim.Craft.CraftDeployStates.DeployableModuleName(def) != "ModuleDeployableSolarPanel") continue;
                if (!Periapsis.Data.Parts.DeployAnimationData.TryParse(def, out var spec) || spec == null) continue;
                var template = registry.LoadPart(def.Name);
                var clone = registry.LoadForSlot(def.Name);
                if (template == null || clone == null) { index.AppendLine("- " + def.Name + ": could not load"); continue; }
                clone.transform.position = new Vector3(0f, 5000f, 0f);
                clone.transform.rotation = Quaternion.identity;
                var presenter = DeployAnimationPresenter.Attach(clone, spec.Value, template.Model, def.Name, 1.0);
                if (presenter != null) presenter.Apply(1.0, null, 0f);

                // Candidates: names like pivot/sun, plus the module's named transforms.
                var named = new List<string>();
                foreach (var node in def.SourceNode.Nodes)
                {
                    if (node.Name != "MODULE" || node.GetValues("name").Count == 0
                        || node.GetValues("name")[0].Trim() != "ModuleDeployableSolarPanel") continue;
                    foreach (var key in new[] { "pivotName", "breakName", "secondaryTransformName", "raycastTransformName" })
                        foreach (var v in node.GetValues(key)) named.Add(key + "=" + v.Trim());
                }
                var candidates = new List<Transform>();
                foreach (var t in clone.GetComponentsInChildren<Transform>(true))
                {
                    var n = t.name.ToLowerInvariant();
                    var byName = n.Contains("pivot") || n.Contains("sun");
                    var byKey = named.Any(k => k.EndsWith("=" + t.name, System.StringComparison.Ordinal));
                    if ((byName || byKey) && t != clone.transform && !candidates.Contains(t)) candidates.Add(t);
                }

                var rows = 1 + candidates.Count;
                var sheet = new Texture2D(PivotTileWidth * 4, PivotTileHeight * rows, TextureFormat.RGB24, false);
                var renderers = clone.GetComponentsInChildren<Renderer>();
                // Row 0 at the top of the image (textures are bottom-up).
                for (var c = 0; c < 4; c++)
                    BlitTile(sheet, RenderIsolated(renderers, c * 90f, 20f), c, rows - 1);
                index.AppendLine("## " + def.Name + "  (" + (def.Title ?? "") + ")");
                index.AppendLine("module keys: " + (named.Count > 0 ? string.Join(", ", named) : "(none)"));
                for (var r = 0; r < candidates.Count; r++)
                {
                    var t = candidates[r];
                    var rest = t.localRotation;
                    var axes = new[] { Vector3.zero, Vector3.right, Vector3.up, Vector3.forward };
                    for (var c = 0; c < 4; c++)
                    {
                        t.localRotation = c == 0 ? rest : rest * Quaternion.AngleAxis(PivotTestAngleDeg, axes[c]);
                        BlitTile(sheet, RenderIsolated(renderers, 30f, 20f), c, rows - 2 - r);
                    }
                    t.localRotation = rest;
                    index.AppendLine("- row " + (r + 1) + ": `" + PathOf(t, clone.transform) + "`");
                }
                sheet.Apply();
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, def.Name + ".png"), sheet.EncodeToPNG());
                Object.Destroy(sheet);
                index.AppendLine();
                registry.ReleaseCloneImmediate(clone);
                done++;
            }
            System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "index.md"), index.ToString());
            return done + " panels -> " + dir;
        }

        /// <summary>
        /// Plan 076 Block A: sweep one candidate pivot. Builds <paramref name="partName"/> alone, fully
        /// extended, and renders a sheet whose rows (top down) turn the transform named
        /// <paramref name="transformName"/> by 0, step, 2·step … about its local <paramref name="axis"/>
        /// ("x", "y" or "z"), and whose four columns view the part from azimuth 0, 90, 180, 270.
        /// Writes <c>Temp/captures/panel-pivots/sweep-&lt;part&gt;-&lt;transform&gt;-&lt;axis&gt;.png</c>.
        /// </summary>
        public static string SweepPanelPivot(string partName, string transformName, string axis, float stepDeg = 45f)
        {
            var registry = PartRegistry.Instance;
            var catalogueUI = Object.FindObjectOfType<PartCatalogueUI>();
            if (registry == null || catalogueUI == null || catalogueUI.Catalogue == null) return "need a part registry and catalogue (VAB)";
            if (!catalogueUI.Catalogue.ByName.TryGetValue(partName, out var def)) return "no part " + partName;
            if (!Periapsis.Data.Parts.DeployAnimationData.TryParse(def, out var spec) || spec == null) return "no deploy animation";
            var template = registry.LoadPart(partName);
            var clone = registry.LoadForSlot(partName);
            if (template == null || clone == null) return "could not load";
            clone.transform.position = new Vector3(0f, 5000f, 0f);
            clone.transform.rotation = Quaternion.identity;
            var presenter = DeployAnimationPresenter.Attach(clone, spec.Value, template.Model, partName, 1.0);
            if (presenter != null) presenter.Apply(1.0, null, 0f);
            Transform target = null;
            foreach (var t in clone.GetComponentsInChildren<Transform>(true))
                if (t.name == transformName) { target = t; break; }
            if (target == null) { registry.ReleaseCloneImmediate(clone); return "no transform " + transformName; }
            var a = (axis ?? "y").Trim().ToLowerInvariant();
            var axisVec = a == "x" ? Vector3.right : a == "z" ? Vector3.forward : Vector3.up;

            var rows = Mathf.Max(1, Mathf.RoundToInt(360f / Mathf.Max(1f, stepDeg)));
            var sheet = new Texture2D(PivotTileWidth * 4, PivotTileHeight * rows, TextureFormat.RGB24, false);
            var renderers = clone.GetComponentsInChildren<Renderer>();
            var rest = target.localRotation;
            for (var r = 0; r < rows; r++)
            {
                target.localRotation = rest * Quaternion.AngleAxis(r * stepDeg, axisVec);
                for (var c = 0; c < 4; c++)
                    BlitTile(sheet, RenderIsolated(renderers, c * 90f, 20f), c, rows - 1 - r);
            }
            target.localRotation = rest;
            sheet.Apply();
            var dir = System.IO.Path.Combine(Application.dataPath, "..", "Temp", "captures", "panel-pivots");
            System.IO.Directory.CreateDirectory(dir);
            var path = System.IO.Path.Combine(dir, "sweep-" + partName + "-" + transformName + "-" + a + ".png");
            System.IO.File.WriteAllBytes(path, sheet.EncodeToPNG());
            Object.Destroy(sheet);
            registry.ReleaseCloneImmediate(clone);
            return path;
        }

        /// <summary>
        /// Plan 078 Block A census: for every catalogue part with a <c>LaunchClamp</c> module, list each
        /// module key's value and, for each named transform, whether a transform of that name exists in the
        /// part's template model (with its path under the model root and its depth). Read-only: it loads the
        /// templates but spawns no clones. Works in the VAB, where the part registry and catalogue exist.
        /// </summary>
        public static string LaunchClampCensus()
        {
            var registry = PartRegistry.Instance;
            var catalogueUI = Object.FindObjectOfType<PartCatalogueUI>();
            if (registry == null || catalogueUI == null || catalogueUI.Catalogue == null) return "need a part registry and catalogue (VAB)";
            var byName = Periapsis.Data.Parts.LaunchClampData.BuildByPartName(catalogueUI.Catalogue.Parts);
            var sb = new StringBuilder();
            sb.AppendLine("# Launch clamp census (plan 078 Block A)");
            var count = 0;
            foreach (var def in catalogueUI.Catalogue.Parts)
            {
                if (!byName.TryGetValue(def.JoinKey, out var e)) continue;
                count++;
                sb.AppendLine("## " + def.Name + "  (" + (def.Title ?? "") + ")");
                sb.AppendLine("  anim_decouple_name = " + (e.DecoupleAnimationName ?? "(absent)"));
                var template = registry.LoadPart(def.Name);
                var root = template != null && template.GameObject != null ? template.GameObject.transform : null;
                var transforms = root != null ? root.GetComponentsInChildren<Transform>(true) : new Transform[0];
                AppendTrfLine(sb, transforms, root, "trf_towerPivot_name", e.TowerPivotName);
                AppendTrfLine(sb, transforms, root, "trf_towerStretch_name", e.TowerStretchName);
                AppendTrfLine(sb, transforms, root, "trf_anchor_name", e.AnchorName);
                AppendTrfLine(sb, transforms, root, "trf_animationRoot_name", e.AnimationRootName);
            }
            sb.AppendLine(count + " parts with LaunchClamp");
            return sb.ToString();
        }

        private static void AppendTrfLine(StringBuilder sb, Transform[] transforms, Transform root, string key, string value)
        {
            if (value == null)
            {
                sb.AppendLine("  " + key + " = (absent)");
                return;
            }
            Transform found = null;
            var matches = 0;
            foreach (var t in transforms)
            {
                if (t.name != value) continue;
                matches++;
                if (found == null) found = t;
            }
            if (found == null)
            {
                sb.AppendLine("  " + key + " = " + value + "  -> NOT in model");
                return;
            }
            var depth = 0;
            for (var p = found.parent; p != null; p = p.parent) depth++;
            var parentName = found.parent != null ? found.parent.name : "(none)";
            sb.AppendLine("  " + key + " = " + value + "  -> found, depth " + depth + ", parent " + parentName
                + ", path " + PathOf(found, root) + (matches > 1 ? ", " + matches + " matches" : ""));
        }

        private static string PathOf(Transform t, Transform root)
        {
            var path = t.name;
            for (var p = t.parent; p != null && p != root; p = p.parent) path = p.name + "/" + path;
            return path;
        }

        private static void BlitTile(Texture2D sheet, Texture2D tile, int col, int row)
        {
            sheet.SetPixels(col * PivotTileWidth, row * PivotTileHeight, PivotTileWidth, PivotTileHeight, tile.GetPixels());
            Object.Destroy(tile);
        }

        /// <summary>Render only <paramref name="renderers"/> from an azimuth/elevation around their bounds.</summary>
        private static Texture2D RenderIsolated(Renderer[] renderers, float azimuthDeg, float elevationDeg)
        {
            var b = renderers[0].bounds;
            foreach (var r in renderers) b.Encapsulate(r.bounds);
            const int isolateLayer = 31;
            var layers = new List<(GameObject Go, int Layer)>();
            foreach (var r in renderers) { layers.Add((r.gameObject, r.gameObject.layer)); r.gameObject.layer = isolateLayer; }
            var go = new GameObject("HarnessPivotCam");
            go.hideFlags = HideFlags.HideAndDontSave;
            var cam = go.AddComponent<Camera>();
            cam.fieldOfView = 40f;
            var radius = Mathf.Max(b.extents.magnitude, 0.3f);
            var dir = Quaternion.Euler(elevationDeg, azimuthDeg, 0f) * Vector3.forward;
            cam.transform.position = b.center - dir * radius * 2.4f;
            cam.transform.LookAt(b.center, Vector3.up);
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = radius * 20f + 10f;
            var rt = new RenderTexture(PivotTileWidth, PivotTileHeight, 24);
            cam.targetTexture = rt;
            cam.cullingMask = 1 << isolateLayer;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.55f, 0.6f, 0.65f);
            cam.Render();
            foreach (var (lgo, layer) in layers) lgo.layer = layer;
            RenderTexture.active = rt;
            var tex = new Texture2D(PivotTileWidth, PivotTileHeight, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, PivotTileWidth, PivotTileHeight), 0, 0);
            tex.Apply();
            RenderTexture.active = null;
            cam.targetTexture = null;
            rt.Release();
            Object.Destroy(rt);
            Object.Destroy(go);
            return tex;
        }

        /// <summary>
        /// Plan 074: set a trial tracking pivot by transform name on every matching tracking part
        /// (panels name no pivot; docs/21 §6.1). For the owner's pivot choice, not a default.
        /// </summary>
        public static string SetTrialPivot(string match, string pivotName, int vesselIndex = 0)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            if (host == null || host.Session == null) return "no session";
            var map = host.GetComponent<PartVesselRenderer>()?.DeployPresentersOf(vesselIndex);
            if (map == null) return "no deploy presenters";
            var entry = host.Session.World.Vessels[vesselIndex];
            var n = 0;
            foreach (var kv in map)
                if (Matches(kv.Value, PartIdAt(entry, kv.Key), match) && kv.Value.SetTrialPivot(pivotName)) n++;
            return "pivot set on " + n;
        }

        public static string CaptureScreenshot(string tag)
        {
            var dir = System.IO.Path.Combine(Application.dataPath, "..", "Temp", "captures");
            if (!System.IO.Directory.Exists(dir))
                System.IO.Directory.CreateDirectory(dir);
            var path = System.IO.Path.Combine(dir, $"capture-{tag}.png");
            // The ScreenCapture module is not in this project; read the back buffer at
            // end of frame instead, which includes the overlay canvases.
            var go = new GameObject("HarnessScreenGrab");
            go.hideFlags = HideFlags.HideAndDontSave;
            go.AddComponent<HarnessScreenGrab>().Path = path;
            return path;
        }

        /// <summary>
        /// Plan 098: aim the flight camera through the focused craft at the star (offset sideways by
        /// <paramref name="yawOffsetDegrees"/> so the craft is not in front of it) and set the zoom. The camera applies
        /// pitch, yaw and zoom on its next frame, so read the result with <see cref="SunProbeReport"/> in a later call.
        /// Returns the star's elevation above the horizon in degrees.
        /// </summary>
        public static string SunProbe(float orbitMetres, float yawOffsetDegrees = 25f)
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var cam = Object.FindObjectOfType<SolarSystemCamera>();
            if (host?.Session == null || cam == null) return "no session or camera";
            var bodies = host.GetComponent<BodyRenderer>();
            var siteGo = GameObject.Find("KSC_Site");
            if (bodies == null || siteGo == null
                || !bodies.TryGetBodyTransform(host.Session.PadBodyId, out var body)
                || !bodies.TryGetStarTransform(out var star))
                return "no body renderer, KSC_Site, body or star";
            if (!cam.HasCraftFocus) return "camera has no craft focus";
            // The renderer names each vessel root "Vessel_<index>" under the host.
            var rootGo = GameObject.Find("Vessel_" + cam.focusVesselIndex);
            var root = rootGo != null ? rootGo.transform : null;
            if (root == null) return "no focused vessel root";
            var up = (siteGo.transform.position - body.position).normalized;
            var toStar = (star.position - root.position).normalized;
            var d = Quaternion.Inverse(Quaternion.FromToRotation(Vector3.up, up)) * toStar;
            var pitch = -Mathf.Asin(Mathf.Clamp(d.y, -1f, 1f)) * Mathf.Rad2Deg;
            var yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg + yawOffsetDegrees;
            cam.pitch = pitch;
            cam.yaw = yaw;
            cam.orbitMetres = orbitMetres;
            var elevation = Mathf.Asin(Mathf.Clamp(Vector3.Dot(toStar, up), -1f, 1f)) * Mathf.Rad2Deg;
            return string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "star elevation {0:F1} deg; pitch {1:F1} yaw {2:F1} orbitMetres {3}", elevation, pitch, yaw, orbitMetres);
        }

        /// <summary>
        /// Plan 098: after <see cref="SunProbe"/> and a rendered frame, render the flight camera at its own pixel size and
        /// read the pixel at the star's viewport point. Reports near, far, star distance, viewport point and colour.
        /// </summary>
        public static string SunProbeReport()
        {
            var host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            var camera = Object.FindObjectOfType<SolarSystemCamera>();
            var bodies = host != null ? host.GetComponent<BodyRenderer>() : null;
            if (camera == null || camera.UnityCamera == null || bodies == null || !bodies.TryGetStarTransform(out var star))
                return "no camera, body renderer or star";
            var cam = camera.UnityCamera;
            var w = Mathf.Max(cam.pixelWidth, 1);
            var h = Mathf.Max(cam.pixelHeight, 1);
            var vp = cam.WorldToViewportPoint(star.position);
            var dist = Vector3.Distance(cam.transform.position, star.position);
            var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32);
            var previousTarget = cam.targetTexture;
            var previousActive = RenderTexture.active;
            Color pixel = Color.black;
            var onScreen = vp.z > 0f && vp.x >= 0f && vp.x <= 1f && vp.y >= 0f && vp.y <= 1f;
            try
            {
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                if (onScreen)
                {
                    var px = Mathf.Clamp(Mathf.RoundToInt(vp.x * (w - 1)), 0, w - 1);
                    var py = Mathf.Clamp(Mathf.RoundToInt(vp.y * (h - 1)), 0, h - 1);
                    var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                    tex.ReadPixels(new Rect(px, py, 1, 1), 0, 0);
                    pixel = tex.GetPixel(0, 0);
                    Object.DestroyImmediate(tex);
                }
            }
            finally
            {
                cam.targetTexture = previousTarget;
                RenderTexture.active = previousActive;
                RenderTexture.ReleaseTemporary(rt);
            }
            var drawn = onScreen && pixel.r > 0.8f && pixel.g > 0.6f;
            return string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "near {0:F3} far {1:F0} starDist {2:F0} viewport ({3:F2}, {4:F2}, z {5:F0}) pixel ({6:F2}, {7:F2}, {8:F2}){9}{10}",
                cam.nearClipPlane, cam.farClipPlane, dist, vp.x, vp.y, vp.z, pixel.r, pixel.g, pixel.b,
                onScreen ? "" : " (star off screen)", drawn ? " sun drawn" : "");
        }

        // ── Editor part window (plan 075 Block D) ─────────────────

        /// <summary>Plan 075: open the editor part window for a draft entry by id.</summary>
        /// <param name="x">Top-left x in screen pixels; negative centres the window.</param>
        /// <param name="y">Top-left y in screen pixels (origin bottom-left).</param>
        public static string EditorOpenPartWindow(string entryId, float x = -1f, float y = -1f)
        {
            var controller = Object.FindObjectOfType<VesselEditorController>();
            if (controller == null) return "no VesselEditorController";
            var catalogueUI = Object.FindObjectOfType<PartCatalogueUI>();
            if (catalogueUI == null || catalogueUI.Catalogue == null) return "no catalogue";
            var win = EditorPartWindow.OpenForEntry(controller, catalogueUI.Catalogue, entryId,
                x < 0f ? (Vector2?)null : new Vector2(x, y));
            return win != null ? "opened" : "already open or cap reached";
        }

        /// <summary>Plan 075: set deploy state (Extended/Retracted/Unset) on a draft entry.</summary>
        public static string EditorSetDeployState(string entryId, string state)
        {
            var controller = Object.FindObjectOfType<VesselEditorController>();
            if (controller == null) return "no VesselEditorController";
            var idx = FindDraftEntryIndex(controller, entryId);
            if (idx < 0) return "entry not found: " + entryId;
            var entry = controller.Draft.Entries[idx];
            var settings = entry.LaunchSettings ?? default;
            var choice = settings.Deploy;
            if (string.Equals(state, "Extended", System.StringComparison.OrdinalIgnoreCase))
                choice = Periapsis.Sim.Craft.PartLaunchSettings.DeployChoice.Extended;
            else if (string.Equals(state, "Retracted", System.StringComparison.OrdinalIgnoreCase))
                choice = Periapsis.Sim.Craft.PartLaunchSettings.DeployChoice.Retracted;
            else
                choice = Periapsis.Sim.Craft.PartLaunchSettings.DeployChoice.Unset;
            controller.Draft.SetLaunchSettings(entryId, settings.WithDeploy(choice));
            controller.RebuildPreview();
            return "deploy=" + choice;
        }

        /// <summary>Plan 075: set a resource fill amount on a draft entry.</summary>
        public static string EditorSetResourceFill(string entryId, string resourceName, double amount)
        {
            var controller = Object.FindObjectOfType<VesselEditorController>();
            if (controller == null) return "no VesselEditorController";
            var idx = FindDraftEntryIndex(controller, entryId);
            if (idx < 0) return "entry not found: " + entryId;
            var entry = controller.Draft.Entries[idx];
            var settings = entry.LaunchSettings ?? default;
            controller.Draft.SetLaunchSettings(entryId, settings.WithResourceFill(resourceName, amount));
            controller.RebuildPreview();
            return string.Format("fill {0}={1:F1}", resourceName, amount);
        }

        /// <summary>Plan 075: set thrust limit (0–1, null for 100%) on a draft entry.</summary>
        public static string EditorSetThrustLimit(string entryId, double limit)
        {
            var controller = Object.FindObjectOfType<VesselEditorController>();
            if (controller == null) return "no VesselEditorController";
            var idx = FindDraftEntryIndex(controller, entryId);
            if (idx < 0) return "entry not found: " + entryId;
            var entry = controller.Draft.Entries[idx];
            var settings = entry.LaunchSettings ?? default;
            var clamped = System.Math.Max(0.0, System.Math.Min(1.0, limit));
            controller.Draft.SetLaunchSettings(entryId,
                settings.WithThrustLimit(clamped >= 1.0 ? (double?)null : clamped));
            controller.RebuildPreview();
            return string.Format("thrust={0:F2}", clamped);
        }

        /// <summary>Plan 075: describe launch settings for every draft entry.</summary>
        public static string EditorDescribeDraftSettings()
        {
            var controller = Object.FindObjectOfType<VesselEditorController>();
            if (controller == null) return "no VesselEditorController";
            var entries = controller.Draft.Entries;
            var sb = new StringBuilder();
            sb.AppendFormat("entries={0}\n", entries.Count);
            for (var i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                var s = e.LaunchSettings;
                if (s == null || s.Value.IsEmpty)
                {
                    sb.AppendFormat("  [{0}] {1} id={2} (defaults)\n", i, e.PartName, e.EntryId);
                    continue;
                }
                var sv = s.Value;
                sb.AppendFormat("  [{0}] {1} id={2}", i, e.PartName, e.EntryId);
                if (sv.Deploy != Periapsis.Sim.Craft.PartLaunchSettings.DeployChoice.Unset)
                    sb.AppendFormat(" deploy={0}", sv.Deploy);
                if (sv.ThrustLimit.HasValue)
                    sb.AppendFormat(" thrust={0:F2}", sv.ThrustLimit.Value);
                if (sv.ResourceFills != null && sv.ResourceFills.Count > 0)
                {
                    sb.Append(" fills={");
                    var first = true;
                    foreach (var kv in sv.ResourceFills)
                    {
                        if (!first) sb.Append(", ");
                        sb.AppendFormat("{0}={1:F1}", kv.Key, kv.Value);
                        first = false;
                    }
                    sb.Append("}");
                }
                sb.Append("\n");
            }
            return sb.ToString();
        }

        /// <summary>Plan 075: the editor's dV/TWR readout as displayed (footer + per-stage rows).</summary>
        public static string EditorDescribeReadout()
        {
            var ui = Object.FindObjectOfType<EditorStagingUI>();
            return ui != null ? ui.DescribeReadout() : "no EditorStagingUI";
        }

        /// <summary>
        /// Plan 081: the editor draft's stage assignment per entry (stage, part, whether the catalogue resolves it),
        /// and the stage analysis re-run here from the editor's own catalogue and the install's densities, so a
        /// readout that disagrees with it points at the UI rather than the analysis.
        /// </summary>
        public static string EditorDescribeStages()
        {
            var controller = Object.FindObjectOfType<VesselEditorController>();
            var catalogueUI = Object.FindObjectOfType<PartCatalogueUI>();
            if (controller == null || catalogueUI == null || catalogueUI.Catalogue == null) return "no editor";
            var draft = controller.Draft;
            var cat = catalogueUI.Catalogue;
            var sb = new StringBuilder();
            sb.AppendLine("stages=" + draft.StageCount + " entries=" + draft.Entries.Count
                + " registryPath='" + (PartRegistry.Instance != null ? PartRegistry.Instance.GameDataPath : "(no registry)") + "'");
            var byStage = new SortedDictionary<int, List<string>>();
            foreach (var e in draft.Entries)
            {
                var key = e.Stage ?? -1;
                if (!byStage.TryGetValue(key, out var list)) byStage[key] = list = new List<string>();
                list.Add(e.PartName + (cat.TryGet(e.PartName, out _) ? "" : "(?)"));
            }
            foreach (var kv in byStage)
                sb.AppendLine("  stage " + kv.Key + ": " + string.Join(", ", kv.Value));
            var gameData = PartRegistry.Instance != null ? PartRegistry.Instance.GameDataPath : null;
            var densities = string.IsNullOrEmpty(gameData) ? null
                : Periapsis.Sim.Config.ResourceDefinitionConfig.DensitiesKgPerUnitFromDirectory(gameData);
            var dec = new HashSet<string>(System.StringComparer.Ordinal);
            var par = new HashSet<string>(System.StringComparer.Ordinal);
            foreach (var def in cat.Parts)
            {
                if (Periapsis.Sim.Presentation.PartStagingEligibility.IsDecouplerOrClamp(def)) dec.Add(def.Name);
                if (Periapsis.Sim.Presentation.PartStagingEligibility.IsParachute(def)) par.Add(def.Name);
            }
            sb.AppendLine("densities=" + (densities?.Count ?? 0));
            foreach (var row in Periapsis.Sim.Craft.EditorStageAnalysis.Analyse(draft, cat.ByName, densities, 3.5316e12, 600000, dec, par))
                sb.AppendLine(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "  analysis S{0}: dV={1:F1} TWR={2:F3}", row.Stage, row.DeltaVMetresPerSecond, row.ThrustToWeightRatio));
            return sb.ToString();
        }

        /// <summary>
        /// Plan 075: write the current editor draft to <paramref name="path"/> through the same
        /// writer Save and Launch use. Returns the path, or an error.
        /// </summary>
        public static string EditorSaveCraft(string path, string shipName = "Harness Craft")
        {
            var controller = Object.FindObjectOfType<VesselEditorController>();
            if (controller == null) return "no VesselEditorController";
            var catalogueUI = Object.FindObjectOfType<PartCatalogueUI>();
            if (catalogueUI == null || catalogueUI.Catalogue == null) return "no catalogue";
            var facility = controller.Draft.Facility == Periapsis.Data.Scene.EditorFacility.SPH ? "SPH" : "VAB";
            var doc = Periapsis.Sim.Craft.EditorAssemblyDraftCraftWriter.Write(
                controller.Draft, catalogueUI.Catalogue, shipName, "", facility);
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path)));
            Periapsis.Data.Config.ConfigWriter.WriteFile(doc.ToConfigFile(), path);
            return path;
        }

        /// <summary>
        /// Plan 075: load <paramref name="craftPath"/> into the editor draft through the same
        /// loader the Load button uses. A relative path resolves against the content root.
        /// </summary>
        public static string EditorLoadCraft(string craftPath)
        {
            var controller = Object.FindObjectOfType<VesselEditorController>();
            if (controller == null) return "no VesselEditorController";
            var catalogueUI = Object.FindObjectOfType<PartCatalogueUI>();
            if (catalogueUI == null || catalogueUI.Catalogue == null) return "no catalogue";
            var resolved = ResolveCraftPath(craftPath);
            if (resolved == null) return "craft not found: " + craftPath;
            var parsed = Periapsis.Data.Config.ConfigParser.ParseFile(resolved);
            if (!parsed.Success || parsed.File == null) return "parse failed: " + resolved;
            var result = Periapsis.Sim.Craft.EditorAssemblyDraftCraftLoader.Load(
                Periapsis.Data.Craft.CraftDocument.Parse(parsed.File), catalogueUI.Catalogue);
            if (result is Periapsis.Sim.Craft.EditorAssemblyDraftCraftLoader.LoadResult.Success ok)
            {
                controller.ReplaceDraft(ok.Draft);
                return "loaded " + resolved + " entries=" + ok.Draft.Entries.Count;
            }
            return result is Periapsis.Sim.Craft.EditorAssemblyDraftCraftLoader.LoadResult.Failure f
                ? "load failed: " + string.Join("; ", f.Problems) : "load failed";
        }

        /// <summary>
        /// Plan 081: load every <c>Ships/VAB</c> and <c>Ships/SPH</c> craft of the configured install
        /// through the editor's own loader and catalogue, without touching the draft being edited.
        /// Returns "N of M loaded", one line per failure with its first problem, and the warning total.
        /// </summary>
        public static string EditorLoadStockCensus()
        {
            var catalogueUI = Object.FindObjectOfType<PartCatalogueUI>();
            if (catalogueUI == null || catalogueUI.Catalogue == null) return "no catalogue (open the editor first)";
            var content = ContentRootService.Instance != null ? ContentRootService.Instance : Object.FindFirstObjectByType<ContentRootService>();
            if (content != null) content.EnsureInitialized();
            var install = content?.Roots?.InstallRoot;
            if (string.IsNullOrEmpty(install)) return "no configured install";
            var loaded = 0;
            var total = 0;
            var warnings = 0;
            var failures = new System.Text.StringBuilder();
            foreach (var sub in new[] { "VAB", "SPH" })
            {
                var dir = System.IO.Path.Combine(install, "Ships", sub);
                if (!System.IO.Directory.Exists(dir)) continue;
                foreach (var f in System.IO.Directory.GetFiles(dir, "*.craft"))
                {
                    total++;
                    var label = sub + "/" + System.IO.Path.GetFileName(f);
                    var parsed = Periapsis.Data.Config.ConfigParser.ParseFile(f);
                    if (!parsed.Success || parsed.File == null)
                    {
                        failures.Append(label).Append(": parse failed\n");
                        continue;
                    }
                    var result = Periapsis.Sim.Craft.EditorAssemblyDraftCraftLoader.Load(
                        Periapsis.Data.Craft.CraftDocument.Parse(parsed.File), catalogueUI.Catalogue);
                    if (result is Periapsis.Sim.Craft.EditorAssemblyDraftCraftLoader.LoadResult.Success ok)
                    {
                        loaded++;
                        warnings += ok.Warnings.Count;
                    }
                    else
                    {
                        var problems = (result as Periapsis.Sim.Craft.EditorAssemblyDraftCraftLoader.LoadResult.Failure)?.Problems;
                        failures.Append(label).Append(": ").Append(problems != null && problems.Count > 0 ? problems[0] : "load failed").Append('\n');
                    }
                }
            }
            return loaded + " of " + total + " loaded, " + warnings + " warnings\n" + failures;
        }

        /// <summary>
        /// Plan 081: open the assembly building ("VAB") or the spaceplane hangar ("SPH") scene, the same
        /// scene load the space centre's building click performs (it hands no other state over).
        /// Returns before the scene exists; the caller polls.
        /// </summary>
        public static string OpenEditor(string facility = "VAB")
        {
            var sph = string.Equals(facility, "SPH", System.StringComparison.OrdinalIgnoreCase);
            SceneManager.LoadScene(sph ? "VesselEditorSPH" : "VesselEditorVAB");
            return "loading " + (sph ? "VesselEditorSPH" : "VesselEditorVAB");
        }

        /// <summary>
        /// Plan 075: replace the editor draft with a small staged test craft that has one of every
        /// launch-setting kind: pod → tank → engine (engine on stage 0), plus a 2-way symmetric pair
        /// each of landing legs and deployable solar panels on the tank. Returns the entry list.
        /// Radial poses are placed by hand around the tank (assembly +Y up), not by the placement
        /// controller, so the scenario does not depend on mouse input.
        /// </summary>
        public static string EditorBuildTestCraft(
            string pod = "mk1pod_v2", string tank = "fuelTank", string engine = "liquidEngine",
            string leg = "landingLeg1", string panel = "solarPanels4", string sideGear = null)
        {
            var controller = Object.FindObjectOfType<VesselEditorController>();
            if (controller == null) return "no VesselEditorController";
            var catalogueUI = Object.FindObjectOfType<PartCatalogueUI>();
            if (catalogueUI == null || catalogueUI.Catalogue == null) return "no catalogue";
            var cat = catalogueUI.Catalogue;
            foreach (var n in new[] { pod, tank, engine, leg, panel })
                if (!cat.TryGet(n, out _))
                {
                    var stem = n.Length > 5 ? n.Substring(0, 5) : n;
                    return "part not in catalogue: " + n + " (similar: " + string.Join(", ",
                        cat.ByName.Keys.Where(k => k.IndexOf(stem, System.StringComparison.OrdinalIgnoreCase) >= 0).Take(20)) + ")";
                }

            Periapsis.Data.Parts.AttachmentNode Node(string part, string key)
            {
                // GetAttachmentNodes applies the part's scale (old parts declare nodes at scale 0.1),
                // the same nodes the placement controller mates.
                foreach (var a in (cat.TryGet(part, out var nodeDef) ? nodeDef! : throw new System.ArgumentException(part)).GetAttachmentNodes())
                    if (a.Key == key) return a;
                throw new System.InvalidOperationException(part + " has no " + key);
            }

            var draft = new Periapsis.Sim.Craft.EditorAssemblyDraft();
            var podId = draft.PlaceRoot(pod);
            var tankId = draft.Attach(podId, Node(pod, "node_stack_bottom"), tank, Node(tank, "node_stack_top"));
            var engId = draft.Attach(tankId, Node(tank, "node_stack_bottom"), engine, Node(engine, "node_stack_top"));
            draft.AddStage();
            draft.AssignStage(engId, 0);

            draft.TryGetEntry(tankId, out var tankEntry);
            var srf = new Periapsis.Data.Parts.AttachmentNode("node_attach", 0, 0, 0, 0, 1, 0, null);
            string Radial(string part, double angleDeg, double radius, double height)
            {
                var rot = Periapsis.Sim.Math.Quat.FromAxisAngle(
                    new Periapsis.Sim.Math.Vec3(0, 1, 0), angleDeg * System.Math.PI / 180.0);
                var offset = rot.Rotate(new Periapsis.Sim.Math.Vec3(radius, height, 0));
                var pose = tankEntry.AssemblyPose.Compose(new Periapsis.Sim.Math.Pose(offset, rot));
                return draft.AttachAt(tankId, srf, part, Node(part, "node_attach"), pose);
            }
            var legA = Radial(leg, 0, 0.65, -0.6);
            var legB = Radial(leg, 180, 0.65, -0.6);
            draft.FormGroup(new[] { legA, legB });
            var panA = Radial(panel, 90, 0.65, 0.4);
            var panB = Radial(panel, 270, 0.65, 0.4);
            draft.FormGroup(new[] { panA, panB });
            // Plan 105: one gear on one side only (the hull-plus-one-wheel case); no symmetry group.
            if (!string.IsNullOrEmpty(sideGear) && cat.TryGet(sideGear, out _))
                Radial(sideGear, 45, 0.65, -0.3);

            controller.ReplaceDraft(draft);
            return EditorDescribeDraftSettings();
        }

        /// <summary>
        /// Plan 134: read-only report of why <paramref name="partName"/> would or would not snap onto each
        /// attach node of entry <paramref name="entryId"/> (occupancy and occupant, mating node,
        /// compatibility, world position). Changes nothing. Call it before and after
        /// <see cref="EditorSaveCraft"/> + <see cref="EditorLoadCraft"/> and compare.
        /// </summary>
        public static string EditorDiagnoseAttach(string partName, string entryId)
        {
            var placement = Object.FindObjectOfType<PlacementController>();
            if (placement == null) return "no PlacementController";
            return placement.DiagnoseAttach(partName, entryId);
        }

        /// <summary>
        /// Plan 075: perform the still-right-click on entry <paramref name="entryId"/>'s preview part,
        /// through the placement controller's own raycast, at that part's render-bounds centre on
        /// screen. Returns which entry the click resolved to (the window opens for that one).
        /// </summary>
        public static string EditorRightClickPart(string entryId)
        {
            var controller = Object.FindObjectOfType<VesselEditorController>();
            var placement = Object.FindObjectOfType<PlacementController>();
            var preview = controller != null ? controller.GetComponent<EditorPreviewRenderer>() : null;
            if (placement == null || preview == null || Camera.main == null) return "no editor";
            var idx = FindDraftEntryIndex(controller, entryId);
            if (idx < 0 || idx >= preview.Instances.Count || preview.Instances[idx] == null) return "no instance for " + entryId;
            var renderers = preview.Instances[idx].GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return "no renderers";
            var b = renderers[0].bounds;
            foreach (var r in renderers) b.Encapsulate(r.bounds);
            var screen = Camera.main.WorldToScreenPoint(b.center);
            var hit = placement.OpenPartWindowAt(new Vector2(screen.x, screen.y));
            return string.Format("clicked ({0:F0},{1:F0}) -> {2}", screen.x, screen.y, hit ?? "nothing");
        }

        /// <summary>Plan 075: point the editor camera at the craft's render bounds, for screenshots.</summary>
        public static string EditorFrameCraft(float distance = 8f, float yaw = -30f, float pitch = 10f)
        {
            var cam = Object.FindObjectOfType<EditorOrbitCamera>();
            var controller = Object.FindObjectOfType<VesselEditorController>();
            var preview = controller != null ? controller.GetComponent<EditorPreviewRenderer>() : null;
            if (cam == null || preview == null) return "no editor camera/preview";
            var any = false;
            var bounds = new Bounds();
            foreach (var go in preview.Instances)
            {
                if (go == null) continue;
                if (!any) { bounds = new Bounds(go.transform.position, Vector3.zero); any = true; }
                else bounds.Encapsulate(go.transform.position);
            }
            if (!any) return "no parts";
            cam.CentreOnWorldPoint(bounds.center);
            cam.distanceMetres = distance;
            cam.yaw = yaw;
            cam.pitch = pitch;
            return "framed " + bounds.center;
        }

        /// <summary>Plan 075: describe open editor part windows.</summary>
        public static string EditorDescribePartWindows()
        {
            return EditorPartWindow.DescribeWindows();
        }

        /// <summary>
        /// Plan 227: press a part-window action button of a draft entry (e.g. <c>ToggleWheelSteering</c>) as the editor
        /// window would. Returns the button label before and after.
        /// </summary>
        public static string EditorPartWindowAction(string entryId, string actionId)
        {
            var controller = Object.FindObjectOfType<VesselEditorController>();
            if (controller == null) return "no VesselEditorController";
            var catalogueUI = Object.FindObjectOfType<PartCatalogueUI>();
            if (catalogueUI == null || catalogueUI.Catalogue == null) return "no catalogue";
            return EditorPartWindow.InvokeAction(controller, catalogueUI.Catalogue, entryId, actionId);
        }

        /// <summary>Plan 227: the editor draft's entry ids whose part name contains <paramref name="partNameFragment"/>, one per line.</summary>
        public static string EditorListEntries(string partNameFragment = "")
        {
            var controller = Object.FindObjectOfType<VesselEditorController>();
            if (controller == null) return "no VesselEditorController";
            var sb = new StringBuilder();
            foreach (var e in controller.Draft.Entries)
                if (string.IsNullOrEmpty(partNameFragment)
                    || (e.PartName ?? "").IndexOf(partNameFragment, System.StringComparison.OrdinalIgnoreCase) >= 0)
                    sb.AppendLine(e.EntryId + " " + e.PartName);
            return sb.ToString();
        }

        // ── Plan 281: the asymmetric-craft readings (the Godot head's asymmetric-physics scenario) ───────────────

        /// <summary>
        /// Plan 281: writes the craft the Godot head's <c>asymmetric-physics</c> scenario flies (a structural tank with an RCS block and a heavy tank on
        /// the file's +X, the craft's right, and a solid booster turned 30 degrees about the file's Z axis, which turns its thrust axis toward the file's
        /// -X, the craft's left) into <paramref name="directory"/> and returns the path. Launch it (<see cref="Launch"/>, with <see cref="UseSavesRoot"/>
        /// pointed at a temp folder first), put it in orbit (<see cref="PlaceInCircularOrbit"/>), then take the three readings below.
        /// </summary>
        public static string AsymmetricCraftFile(string directory)
        {
            System.IO.Directory.CreateDirectory(directory);
            var path = System.IO.Path.Combine(directory, "asymmetric-physics.craft");
            System.IO.File.WriteAllText(path, string.Join("\n",
                "ship = Asymmetric Physics", "version = periapsis-harness", "type = VAB",
                "PART", "{", "\tpart = fuelTankSmall_1", "\tpos = 0,0,0", "\trot = 0,0,0,1", "\tistg = -1", "\tlink = solidBooster.v2_2", "\tlink = fuelTank_3", "\tlink = RCSBlock_4", "}",
                "PART", "{", "\tpart = solidBooster.v2_2", "\tpos = 0,-1.6,0", "\trot = 0,0,0.258819045,0.965925826", "\tistg = 0", "\tlink = fuelTankSmall_1", "}",
                "PART", "{", "\tpart = fuelTank_3", "\tpos = 1.5,0,0", "\trot = 0,0,0,1", "\tistg = -1", "\tlink = fuelTankSmall_1", "}",
                "PART", "{", "\tpart = RCSBlock_4", "\tpos = 2.6,0.5,0", "\trot = 0,0,0,1", "\tistg = -1", "\tlink = fuelTankSmall_1", "}",
                ""));
            return path;
        }

        /// <summary>
        /// Plan 281: the vessel root of the primary, its part clones and the rendered snapshot, with the display transform the sim's inertial vectors take
        /// (swap, then the root's parent). Null with the reason when something is missing.
        /// </summary>
        private static string AsymmetricContext(out DemoFreePlayHost host, out Transform root, out IReadOnlyList<GameObject> children,
            out IReadOnlyList<Sim.Presentation.RenderPartSnapshot> parts)
        {
            host = Object.FindFirstObjectByType<DemoFreePlayHost>();
            root = null;
            children = null;
            parts = null;
            if (host == null || host.Session == null || host.LastFrame == null)
                return "no session or no frame yet";
            var renderer = host.GetComponent<PartVesselRenderer>();
            root = renderer != null ? renderer.GetVesselRootTransform(0) : null;
            children = renderer != null ? renderer.GetVesselChildren(0) : null;
            if (root == null || children == null)
                return "no vessel root or part clones";
            foreach (var v in host.LastFrame.Vessels)
                if (v.Index == 0 && v.Parts != null)
                    parts = v.Parts;
            return parts == null ? "the snapshot has no parts" : null;
        }

        private static Vector3 AsymmetricToDisplayWorld(DemoFreePlayHost host, Transform root, Periapsis.Sim.Math.Vec3 inertial)
        {
            var d = DisplayScale.SimDirToDisplay(new Periapsis.Sim.Math.Float3((float)inertial.X, (float)inertial.Y, (float)inertial.Z), double.NaN);
            return root.parent != null ? root.parent.TransformDirection(d) : d;
        }

        /// <summary>
        /// Plan 281: where the sim puts each part (its body-frame offset from the centre of mass turned by the attitude, then the display map) against where the
        /// part clone is in the world, metres, and the heavy tank's side of the craft by both (the craft's right in this left-handed display is the root's
        /// right, up x nose). Agreement is the claim: the sim holds the craft as drawn.
        /// </summary>
        public static string AsymmetricPlacementReport()
        {
            var why = AsymmetricContext(out var host, out var root, out var children, out var parts);
            if (why != null) return why;
            var att = host.Session.EffectiveAttitude;
            var sb = new StringBuilder();
            var worst = 0.0;
            var worstName = "";
            var tankDrawn = double.NaN;
            var tankSim = double.NaN;
            for (var i = 0; i < parts.Count && i < children.Count; i++)
            {
                // The sim's side by its own right-handed numbers: the offset against nose x up (the craft's right), all inertial.
                var simOffset = att.Rotate(parts[i].VesselBodyLocalPosition);
                var simRight = Periapsis.Sim.Math.Vec3.Cross(att.Rotate(Periapsis.Sim.Math.Vec3.UnitZ), att.Rotate(Periapsis.Sim.Math.Vec3.UnitY));
                var drawn = children[i].transform.position - root.position;
                var side = Vector3.Dot(drawn, root.right);
                var simSide = Periapsis.Sim.Math.Vec3.Dot(simOffset, simRight);
                var error = System.Math.Abs(side - simSide);
                if (error > worst) { worst = error; worstName = parts[i].PartName; }
                if (parts[i].PartName.StartsWith("fuelTank", System.StringComparison.Ordinal) && parts[i].PartName != "fuelTankSmall")
                { tankDrawn = side; tankSim = simSide; }
                sb.AppendLine(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "  {0,-16} drawn toward right {1:F4} m, sim {2:F4} m, error {3:F4} m", parts[i].PartName, side, simSide, error));
            }
            sb.AppendLine(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "worst error {0:F4} m ({1}); heavy tank toward the right: drawn {2:F4}, sim {3:F4}; pass {4}",
                worst, worstName, tankDrawn, tankSim, worst < 0.01 && tankDrawn > 0 && tankSim > 0));
            return sb.ToString();
        }

        /// <summary>
        /// Plan 281: with the booster burning (stage, full throttle, a second or two in the live loop), the direction the sim accelerates the craft
        /// (<c>ThrustAcceleration</c>) against the booster clone's own +Y axis in the world, and the side of the craft each leans to (right = the root's right).
        /// The booster is turned toward the craft's left, so both must lean left, and agree.
        /// </summary>
        public static string AsymmetricThrustReport()
        {
            var why = AsymmetricContext(out var host, out var root, out var children, out var parts);
            if (why != null) return why;
            Sim.Presentation.RenderVesselSnapshot? vessel = null;
            foreach (var v in host.LastFrame.Vessels) if (v.Index == 0) vessel = v;
            if (vessel == null || vessel.Value.ForceSnapshot == null || vessel.Value.ForceSnapshot.Value.ThrustAcceleration.SqrMagnitude < 1e-12)
                return "no thrust in the last frame (stage and throttle first, and wait a frame)";
            var index = -1;
            for (var i = 0; i < parts.Count; i++) if (parts[i].PartName.StartsWith("solidBooster", System.StringComparison.Ordinal)) index = i;
            if (index < 0 || index >= children.Count) return "no booster in the craft";
            // The sim's side by its own numbers (nose x up, inertial); the drawn axis in the world against the root's right.
            var att = host.Session.EffectiveAttitude;
            var thrust = vessel.Value.ForceSnapshot.Value.ThrustAcceleration.Normalized;
            var simRight = Periapsis.Sim.Math.Vec3.Cross(att.Rotate(Periapsis.Sim.Math.Vec3.UnitZ), att.Rotate(Periapsis.Sim.Math.Vec3.UnitY));
            var simLateral = Periapsis.Sim.Math.Vec3.Dot(thrust, simRight);
            var axis = children[index].transform.TransformDirection(Vector3.up).normalized;
            var axisLateral = Vector3.Dot(axis, root.right);
            return string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "sim thrust toward the right {0:F4}, drawn booster axis toward the right {1:F4}; pass {2}",
                simLateral, axisLateral, axisLateral < -0.3 && simLateral < -0.3 && System.Math.Abs(axisLateral - simLateral) < 0.05);
        }

        /// <summary>
        /// Plan 281: with RCS on and translate forward held (<c>session.RcsEnabled = true</c>, <see cref="SetTranslateInputs"/> 0, 0, 1; wait a frame or two),
        /// the net force along the nose and the yaw torque about up (positive = a turn to the left) from the sim's firing thrusters, and from the drawn lever
        /// arm (the block clone's offset from the root) with the pushed directions in the display world. A block on the right pushing forward turns the craft
        /// left: both signs must be positive. The display world is left-handed, so the drawn torque's turn sense is the negative of the numeric cross
        /// product along the display up.
        /// </summary>
        public static string AsymmetricRcsReport()
        {
            var why = AsymmetricContext(out var host, out var root, out var children, out var parts);
            if (why != null) return why;
            var session = host.Session;
            var thrusters = session.LastRcsThrusters;
            if (thrusters == null || thrusters.Count == 0) return "no RCS thrusters (turn RCS on, hold translate forward)";
            var duty = Sim.Presentation.RcsPuffRules.CombineDuty(session.LastRcsTranslationFiringThrusters, session.LastRcsTorqueFiringThrusters, thrusters.Count);
            var index = -1;
            for (var i = 0; i < parts.Count; i++) if (parts[i].PartName.StartsWith("RCSBlock", System.StringComparison.Ordinal)) index = i;
            if (index < 0 || index >= children.Count) return "no RCS block in the craft";
            var att = session.EffectiveAttitude;
            // The drawn lever arm in the root's own frame (what the clone is placed at), the pushed directions carried there by the root's reflection.
            var blockOffset = children[index].transform.localPosition;
            var upDisplay = Vector3.up;
            var noseDisplay = Vector3.forward;
            var torqueSim = Periapsis.Sim.Math.Vec3.Zero;
            var drawnCross = Vector3.zero;
            var noseForce = 0.0;
            for (var i = 0; i < thrusters.Count; i++)
            {
                if (!Sim.Presentation.RcsPuffRules.IsFiring(duty[i])) continue;
                var t = thrusters[i];
                var force = t.Direction * (t.ThrustNewtons * duty[i]);
                torqueSim += Periapsis.Sim.Math.Vec3.Cross(t.ComRelativePosition, force);
                var forceDisplay = PartVesselRenderer.BodyToRootLocal(force);
                drawnCross += Vector3.Cross(blockOffset, forceDisplay);
                noseForce += Vector3.Dot(forceDisplay, noseDisplay);
            }
            // Counterclockwise about up in the sim's right-handed frame is a left turn.
            var simUp = att.Rotate(Periapsis.Sim.Math.Vec3.UnitY);
            var simYaw = Periapsis.Sim.Math.Vec3.Dot(att.Rotate(torqueSim), simUp);
            var drawnYaw = -Vector3.Dot(drawnCross, upDisplay);
            return string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "net force along the nose {0:F1} N; yaw torque about up, left positive: sim {1:F1}, drawn lever arm {2:F1}; pass {3}",
                noseForce, simYaw, drawnYaw, noseForce > 0 && simYaw > 0 && drawnYaw > 0);
        }

        // ── Plan 274 block 0: scripted placement build ───────────────────────────────

        /// <summary>
        /// Plan 274: builds a fixed test craft through the placement controller's own pipeline (catalogue pick, hover
        /// candidate, ghost pose, commit with symmetry) with a scripted cursor, then saves it to <paramref name="outPath"/>.
        /// Parts: mk1pod_v2 (root), fuelTank and liquidEngine stacked below it; radialDecoupler x3 radial copies on the tank
        /// with a fuelTankSmall surface-mounted on each; basicFin as a mirror pair near the tank bottom; one solarPanels4
        /// surface-mounted on the pod. Needs the VAB editor scene running (<see cref="OpenEditor"/>) and an empty draft.
        /// Returns a log: one line per step plus the saved path.
        /// </summary>
        public static string EditorScriptedBuild(string outPath, int aimSteps = 0)
        {
            var controller = Object.FindObjectOfType<VesselEditorController>();
            var placement = Object.FindObjectOfType<PlacementController>();
            var catalogueUI = Object.FindObjectOfType<PartCatalogueUI>();
            var preview = controller != null ? controller.GetComponent<EditorPreviewRenderer>() : null;
            var cam = Camera.main;
            if (controller == null || placement == null || catalogueUI == null || catalogueUI.Catalogue == null || preview == null || cam == null)
                return "editor not ready";
            var cat = catalogueUI.Catalogue;
            var ic = System.Globalization.CultureInfo.InvariantCulture;
            var log = new StringBuilder();
            // A fresh draft: the editor may have restored an earlier one, and the build must start from nothing.
            placement.DiscardInHand();
            controller.ReplaceDraft(new Periapsis.Sim.Craft.EditorAssemblyDraft(controller.Draft.Facility));
            var draft = controller.Draft;

            Vector3 NodeLocal(string part, string key)
            {
                foreach (var a in cat.ByName[part].GetAttachmentNodes())
                    if (a.Key == key) return new Vector3((float)a.PosX, (float)a.PosY, (float)a.PosZ);
                throw new System.InvalidOperationException(part + " has no " + key);
            }
            Transform Inst(string entryId)
            {
                for (var i = 0; i < draft.Entries.Count; i++)
                    if (draft.Entries[i].EntryId == entryId && i < preview.Instances.Count && preview.Instances[i] != null)
                        return preview.Instances[i].transform;
                return null;
            }
            string Last() => draft.Entries[draft.Entries.Count - 1].EntryId;
            void Frame()
            {
                var orbit = Object.FindObjectOfType<EditorOrbitCamera>();
                var any = false; var c = Vector3.zero; var n = 0;
                foreach (var go in preview.Instances) if (go != null) { c += go.transform.position; n++; any = true; }
                if (any && orbit != null) { orbit.CentreOnWorldPoint(c / n); orbit.distanceMetres = 12f; orbit.yaw = -30f; orbit.pitch = 10f; }
            }
            string Step(string label, string result)
            {
                log.Append(label).Append(": ").Append(result).Append(" | entries=").Append(draft.Entries.Count).Append('\n');
                return result;
            }
            string Hover(Vector3 world, Vector3 fromDir)
            {
                // The camera is put where the shot needs it (the orbit camera moves it back on the next frame), so the
                // result does not depend on where the player's camera happens to be.
                cam.transform.position = world + fromDir.normalized * 7f;
                cam.transform.LookAt(world);
                Physics.SyncTransforms(); // colliders of parts committed in this same call
                var sp = cam.WorldToScreenPoint(world);
                placement.HarnessSetCursor(new Vector2(sp.x, sp.y));
                return placement.HarnessHover();
            }
            Vector3 Front = new Vector3(0f, 0.15f, -1f);
            Vector3 Az(float degrees) => new Vector3(Mathf.Cos(degrees * Mathf.Deg2Rad), 0.15f, Mathf.Sin(degrees * Mathf.Deg2Rad));
            void Sym(Periapsis.Sim.Craft.EditorSymmetryMethod method, int count) { draft.ToolMethod = method; draft.RadialCount = count; }

            Sym(Periapsis.Sim.Craft.EditorSymmetryMethod.Mirror, 1);
            Step("root", placement.HarnessBeginPlace("mk1pod_v2"));
            Frame();

            // Stack parts: aim the cursor so the in-hand node sits on the parent's node.
            foreach (var (part, parentId, parentNode, childNode) in new[]
            {
                ("fuelTank", draft.Entries[0].EntryId, "node_stack_bottom", "node_stack_top"),
            })
            {
                Step("begin " + part, placement.HarnessBeginPlace(part));
                var t = Inst(parentId);
                Step("hover " + part, Hover(t.TransformPoint(NodeLocal(draft.Entries[0].PartName, parentNode)) - NodeLocal(part, childNode), Front));
                Step("commit " + part, placement.HarnessCommit());
            }
            Frame();
            var tankId = Last();
            Step("begin liquidEngine", placement.HarnessBeginPlace("liquidEngine"));
            Step("hover liquidEngine", Hover(Inst(tankId).TransformPoint(NodeLocal("fuelTank", "node_stack_bottom")) - NodeLocal("liquidEngine", "node_stack_top"), Front));
            Step("commit liquidEngine", placement.HarnessCommit());
            Frame();

            // Three radial decouplers on the tank's hull (Mirror method, count 3 = even split about the tank axis).
            Sym(Periapsis.Sim.Craft.EditorSymmetryMethod.Mirror, 3);
            var tankT = Inst(tankId);
            Step("begin radialDecoupler", placement.HarnessBeginPlace("radialDecoupler"));
            Step("hover radialDecoupler", Hover(tankT.position + new Vector3(0f, 0.3f, 0f), Az(-45f)));
            Step("commit radialDecoupler", placement.HarnessCommit());
            Frame();
            var decouplerId = Last();
            // Boosters: one fuelTankSmall on the decoupler, copied to its two siblings.
            Step("begin booster", placement.HarnessBeginPlace("fuelTankSmall"));
            Step("hover booster", Hover(Inst(decouplerId).position, Az(-45f)));
            Step("commit booster", placement.HarnessCommit());
            Frame();

            // A mirror pair (Radial method, count 2) of fins near the tank's bottom.
            Sym(Periapsis.Sim.Craft.EditorSymmetryMethod.Radial, 2);
            Step("begin fin", placement.HarnessBeginPlace("basicFin"));
            Step("hover fin", Hover(tankT.position + new Vector3(0f, -0.6f, 0f), Az(135f)));
            Step("commit fin", placement.HarnessCommit());
            Frame();

            // One surface part, no symmetry, on the pod.
            Sym(Periapsis.Sim.Craft.EditorSymmetryMethod.Mirror, 1);
            Step("begin panel", placement.HarnessBeginPlace("solarPanels4"));
            Step("hover panel", Hover(Inst(draft.Entries[0].EntryId).position + new Vector3(0f, 0.1f, 0f), Az(225f)));
            Step("commit panel", placement.HarnessCommit());
            placement.HarnessSetCursor(null);

            foreach (var e in draft.Entries)
                log.Append(string.Format(ic, "  {0} {1} parent={2} pn={3} cn={4} grp={5} pos=({6:F4},{7:F4},{8:F4}) rot=({9:F4},{10:F4},{11:F4},{12:F4})\n",
                    e.EntryId, e.PartName, e.ParentEntryId, e.ParentNodeKey, e.ChildNodeKey, e.SymmetryGroupId,
                    e.AssemblyPose.Position.X, e.AssemblyPose.Position.Y, e.AssemblyPose.Position.Z,
                    e.AssemblyPose.Rotation.X, e.AssemblyPose.Rotation.Y, e.AssemblyPose.Rotation.Z, e.AssemblyPose.Rotation.W));
            log.Append("saved ").Append(EditorSaveCraft(outPath, "Plan274 Baseline")).Append('\n');
            return log.ToString();
        }

        /// <summary>
        /// Plan 276: the gizmo parity probe. On the scripted build (<see cref="EditorScriptedBuild"/>), the camera is put at the first fuelTankSmall's position plus (2, 1, -6) in the assembly frame, looking at it, 50 degrees
        /// vertical field of view at 16:9; then each case of the fixed table (the same table the Godot <c>editor-gizmo</c> scenario runs) drags one gizmo handle from one cursor pixel to another (pixels of a 1600 x 900
        /// view, origin top left) through the gizmo's own drag code, reads the stored poses of every fuelTankSmall, and puts the draft back. Returns one line per case: the selected part's position and rotation after the
        /// drag, the amount dragged, then the two other boosters' positions. With <paramref name="onlyCase"/> (a case name) just that case runs.
        /// </summary>
        public static string EditorGizmoParityProbe(string onlyCase = null)
        {
            var controller = Object.FindObjectOfType<VesselEditorController>();
            var gizmo = Object.FindObjectOfType<EditorOffsetGizmo>();
            var preview = controller != null ? controller.GetComponent<EditorPreviewRenderer>() : null;
            var cam = Camera.main;
            if (controller == null || gizmo == null || preview == null || cam == null) return "editor not ready";
            var ic = System.Globalization.CultureInfo.InvariantCulture;
            var draft = controller.Draft;
            var root = controller.PresentationRoot;
            var ids = new List<string>();
            foreach (var e in draft.Entries) if (e.PartName == "fuelTankSmall") ids.Add(e.EntryId);
            if (ids.Count == 0) return "no fuelTankSmall in the draft";
            var cases = new[]
            {
                // name, rotate, axis, grab px, grab py, now px, now py
                ("moveX", false, 0, 800f, 450f, 880f, 450f),
                ("moveY", false, 1, 800f, 450f, 800f, 390f),
                ("moveZ", false, 2, 800f, 450f, 850f, 480f),
                ("moveXfar", false, 0, 800f, 450f, 1400f, 450f),
                ("rotY", true, 1, 850f, 450f, 800f, 400f),
                ("rotZ", true, 2, 850f, 450f, 850f, 350f),
                ("rotX", true, 0, 800f, 500f, 760f, 420f),
            };
            var snapshot = new Periapsis.Sim.Craft.EditorAssemblyDraftEntry[draft.Entries.Count];
            for (var i = 0; i < snapshot.Length; i++) snapshot[i] = draft.Entries[i];
            var sb = new StringBuilder();
            draft.TryGetEntry(ids[0], out var start);
            var target = start.AssemblyPose.Position;
            var camAssembly = new Vector3((float)target.X + 2f, (float)target.Y + 1f, (float)target.Z - 6f);
            var targetAssembly = new Vector3((float)target.X, (float)target.Y, (float)target.Z);
            cam.fieldOfView = 50f;
            cam.aspect = 16f / 9f;
            cam.transform.position = root.TransformPoint(camAssembly);
            cam.transform.LookAt(root.TransformPoint(targetAssembly), root.TransformDirection(Vector3.up));
            sb.AppendLine("start " + ids[0] + " pos=" + Fmt(start.AssemblyPose.Position) + " camera(assembly)=" + camAssembly + " looking at " + targetAssembly);
            foreach (var c in cases)
            {
                if (!string.IsNullOrEmpty(onlyCase) && onlyCase != c.Item1) continue;
                // The cursor ray built from the camera's own axes (the engine's ViewportPointToRay read a stale pose in the same frame as the move).
                Ray RayAt(float px, float py)
                {
                    var t = cam.transform;
                    var tan = Mathf.Tan(25f * Mathf.Deg2Rad);
                    var x = (px / 1600f - 0.5f) * 2f * tan * (16f / 9f);
                    var y = (0.5f - py / 900f) * 2f * tan;
                    return new Ray(t.position, (t.forward + t.right * x + t.up * y).normalized);
                }
                var result = gizmo.HarnessDrag(ids[0], c.Item2, c.Item3, RayAt(c.Item4, c.Item5), RayAt(c.Item6, c.Item7));
                draft.TryGetEntry(ids[0], out var e);
                var p = e.AssemblyPose;
                sb.Append(c.Item1).Append(": ").Append(result)
                  .Append(" pos=").Append(Fmt(p.Position))
                  .Append(" rot=").Append(p.Rotation.X.ToString("F6", ic)).Append(',').Append(p.Rotation.Y.ToString("F6", ic)).Append(',').Append(p.Rotation.Z.ToString("F6", ic)).Append(',').Append(p.Rotation.W.ToString("F6", ic));
                for (var k = 1; k < ids.Count; k++)
                {
                    draft.TryGetEntry(ids[k], out var o);
                    sb.Append(" | sib").Append(k).Append('=').Append(Fmt(o.AssemblyPose.Position));
                }
                sb.AppendLine();
                gizmo.ClearSelection();
                draft.ResetAssemblyPoses(snapshot);
                controller.RebuildPreview(); // the old drag read the drawn instance's pose, so it must follow the draft back
            }
            controller.RebuildPreview();
            return sb.ToString();
        }

        private static string Fmt(Periapsis.Sim.Math.Vec3 v)
        {
            var ic = System.Globalization.CultureInfo.InvariantCulture;
            return v.X.ToString("F6", ic) + "," + v.Y.ToString("F6", ic) + "," + v.Z.ToString("F6", ic);
        }

        /// <summary>
        /// Plan 275: swaps in an empty draft, so the staging panel starts watching it. Call <see cref="EditorStageProbeFill"/> in a LATER frame: parts
        /// added to a draft the panel has already seen are auto-staged (a draft that arrives with its parts counts as staged by its file).
        /// </summary>
        public static string EditorStageProbeBegin()
        {
            var controller = Object.FindObjectOfType<VesselEditorController>();
            if (controller == null) return "no VesselEditorController";
            controller.ReplaceDraft(new Periapsis.Sim.Craft.EditorAssemblyDraft(controller.Draft.Facility));
            return "empty draft";
        }

        /// <summary>Plan 275: adds the parts of a craft file to the current (empty, already watched) draft, as placing them would, for the auto-staging probe.</summary>
        public static string EditorStageProbeFill(string craftPath)
        {
            var controller = Object.FindObjectOfType<VesselEditorController>();
            var catalogueUI = Object.FindObjectOfType<PartCatalogueUI>();
            if (controller == null || catalogueUI == null || catalogueUI.Catalogue == null) return "no editor";
            var parsed = Periapsis.Data.Config.ConfigParser.ParseFile(craftPath);
            if (!parsed.Success || parsed.File == null) return "parse failed: " + craftPath;
            var result = Periapsis.Sim.Craft.EditorAssemblyDraftCraftLoader.Load(
                Periapsis.Data.Craft.CraftDocument.Parse(parsed.File), catalogueUI.Catalogue);
            if (!(result is Periapsis.Sim.Craft.EditorAssemblyDraftCraftLoader.LoadResult.Success ok)) return "load failed";
            controller.Draft.RestoreEntries(ok.Draft.Entries, true);
            return "filled " + controller.Draft.Entries.Count;
        }

        /// <summary>
        /// Plan 275: puts a person (or "(empty)" / "(default)") in a seat of a crewed part (the part's index in the draft) as presses of the crew window's seat button
        /// would, publishing the manifest. Returns the seat's choice after.
        /// </summary>
        public static string EditorSeatCrew(int partIndex, int seatIndex, string choice)
        {
            var ui = Object.FindObjectOfType<EditorCrewUI>();
            return ui != null ? ui.SeatCrew(partIndex, seatIndex, choice) : "no EditorCrewUI";
        }

        /// <summary>Plan 275: the crew manifest that would go with a launch, one line per crewed part by name (the form the Godot head's harness writes).</summary>
        public static string EditorDescribeCrew()
        {
            var ui = Object.FindObjectOfType<EditorCrewUI>();
            return ui != null ? ui.DescribeManifest() : "no EditorCrewUI";
        }

        /// <summary>
        /// Plan 275: re-stages the draft as drops on the staging panel would (the shared <c>EditorStaging.DropPart</c>): a new stage on top and the first part named
        /// <paramref name="partName"/> dropped into it. For the file the Godot head opens to check the Unity-staged craft.
        /// </summary>
        public static string EditorStageIntoNewStage(string partName)
        {
            var controller = Object.FindObjectOfType<VesselEditorController>();
            if (controller == null) return "no VesselEditorController";
            var draft = controller.Draft;
            foreach (var e in draft.Entries)
            {
                if (e.PartName != partName) continue;
                var stage = draft.AddStage();
                Periapsis.Sim.Craft.EditorStaging.DropPart(draft, e.EntryId, stage);
                return "stage " + stage + " <- " + partName;
            }
            return "no part " + partName;
        }

        /// <summary>Plan 075: close all editor part windows.</summary>
        public static string EditorClosePartWindows()
        {
            EditorPartWindow.CloseAll();
            return "closed";
        }

        private static int FindDraftEntryIndex(VesselEditorController controller, string entryId)
        {
            var entries = controller.Draft.Entries;
            for (var i = 0; i < entries.Count; i++)
                if (string.Equals(entries[i].EntryId, entryId, System.StringComparison.Ordinal))
                    return i;
            return -1;
        }
    }

    /// <summary>Coroutine behind <see cref="PeriapsisHarness.CaptureDeploySeries"/>.</summary>
    internal class HarnessDeploySeries : MonoBehaviour
    {
        public string Match, Tag;
        public float Azimuth, Elevation, Distance;

        private System.Collections.IEnumerator Start()
        {
            foreach (var (f, name) in new[] { (0.0, "0"), (0.5, "05"), (1.0, "1") })
            {
                PeriapsisHarness.SetDeployOverride(Match, f);
                yield return null;
                yield return null;
                PeriapsisHarness.CapturePart(Match, Tag + "-" + name, Azimuth, Elevation, Distance);
            }
            PeriapsisHarness.SetDeployOverride(Match, -1);
            Destroy(gameObject);
        }
    }

    /// <summary>One-shot end-of-frame screen grab for <see cref="PeriapsisHarness.CaptureScreenshot"/>.</summary>
    internal class HarnessScreenGrab : MonoBehaviour
    {
        public string Path;

        private System.Collections.IEnumerator Start()
        {
            yield return new WaitForEndOfFrame();
            var tex = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0);
            tex.Apply();
            System.IO.File.WriteAllBytes(Path, tex.EncodeToPNG());
            Destroy(tex);
            Destroy(gameObject);
        }
    }

    /// <summary>One-shot key tap through the Input System for <see cref="PeriapsisHarness.PressEscape"/>.</summary>
    internal class HarnessKeyTap : MonoBehaviour
    {
        public UnityEngine.InputSystem.Key Key;

        private System.Collections.IEnumerator Start()
        {
            var kb = UnityEngine.InputSystem.Keyboard.current;
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(kb,
                new UnityEngine.InputSystem.LowLevel.KeyboardState(Key));
            yield return null;
            yield return null;
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(kb,
                new UnityEngine.InputSystem.LowLevel.KeyboardState());
            Destroy(gameObject);
        }
    }
}
