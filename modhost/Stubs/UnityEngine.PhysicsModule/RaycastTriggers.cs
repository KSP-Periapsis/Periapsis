// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors

// Plan 1642 (ADR-020): the ray casts with a trigger setting the autopilot mod and the flight engineer call (modsigs); the setting is ignored (the
// host's ground has no triggers) [H].
namespace UnityEngine
{
    public enum QueryTriggerInteraction
    {
        UseGlobal = 0,
        Ignore = 1,
        Collide = 2,
    }

    public static partial class Physics
    {
        public static bool Raycast(Ray ray, out RaycastHit hitInfo) => Raycast(ray.origin, ray.direction, out hitInfo, float.PositiveInfinity, -1);

        public static bool Raycast(Ray ray, out RaycastHit hitInfo, float maxDistance, int layerMask, QueryTriggerInteraction queryTriggerInteraction) =>
            Raycast(ray.origin, ray.direction, out hitInfo, maxDistance, layerMask);

        public static bool Raycast(Vector3 origin, Vector3 direction, out RaycastHit hitInfo, float maxDistance, int layerMask, QueryTriggerInteraction queryTriggerInteraction) =>
            Raycast(origin, direction, out hitInfo, maxDistance, layerMask);

        /// <summary>Plan 2119: the trigger setting is ignored (the stand-in's part colliders are solid, its triggers are skipped) [H].</summary>
        public static RaycastHit[] RaycastAll(Ray ray, float maxDistance, int layerMask, QueryTriggerInteraction queryTriggerInteraction) =>
            RaycastAll(ray, maxDistance, layerMask);

        /// <summary>
        /// Plan 2123 (Kerbal Attachment System checks what lies along a link): the colliders a sphere swept along a line meets, nearest first: the ground along the line's
        /// centre and every part collider on the mask whose bounding box, grown by the radius, the line crosses. The boxes are the colliders' axis-aligned bounds, so a
        /// turned part blocks a little more than its shape does [H]; a trigger setting is ignored.
        /// </summary>
        public static RaycastHit[] SphereCastAll(Vector3 origin, float radius, Vector3 direction, float maxDistance, int layerMask, QueryTriggerInteraction queryTriggerInteraction)
        {
            var hits = new System.Collections.Generic.List<RaycastHit>();
            var dir = direction.normalized;
            if (PeriapsisGround?.Invoke(origin, dir, maxDistance, layerMask) is { } ground)
                hits.Add(new RaycastHit { point = origin + dir * ground.Distance, distance = ground.Distance, collider = ground.Collider, normal = ground.Normal });
            if (PeriapsisColliders?.Invoke() is { } colliders)
            {
                var ray = new Ray(origin, dir);
                foreach (var collider in colliders)
                {
                    if (!OnMask(collider, layerMask) || collider.isTrigger || !collider.enabled)
                        continue;
                    var box = new Bounds(collider.bounds.center, collider.bounds.size + new Vector3(radius * 2f, radius * 2f, radius * 2f));
                    if (box.IntersectRay(ray, out var distance) && distance <= maxDistance)
                        hits.Add(new RaycastHit { point = origin + dir * distance, distance = distance, collider = collider, normal = -dir });
                }
            }
            hits.Sort((a, b) => a.distance.CompareTo(b.distance));
            return hits.ToArray();
        }

        public static RaycastHit[] SphereCastAll(Vector3 origin, float radius, Vector3 direction, float maxDistance, int layerMask) =>
            SphereCastAll(origin, radius, direction, maxDistance, layerMask, QueryTriggerInteraction.UseGlobal);

        public static RaycastHit[] SphereCastAll(Vector3 origin, float radius, Vector3 direction, float maxDistance) =>
            SphereCastAll(origin, radius, direction, maxDistance, -1, QueryTriggerInteraction.UseGlobal);

        public static RaycastHit[] SphereCastAll(Ray ray, float radius, float maxDistance, int layerMask) =>
            SphereCastAll(ray.origin, radius, ray.direction, maxDistance, layerMask, QueryTriggerInteraction.UseGlobal);
    }
}
