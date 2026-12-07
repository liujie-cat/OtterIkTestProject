using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace OtterLocomotion
{
    /// <summary>Sweeps the posed chain, not just the chest. Every probe advances in chest-route metres.</summary>
    internal sealed class DolphinJumpClearance
    {
        enum Escape { Convex, Mesh, Shell, RearBounds }

        readonly Rigidbody body;
        readonly SwimPath path;
        readonly Water water;
        readonly PhysicsScene physics;
        readonly float step, poseBlend, poseSpan, hullRadius;
        readonly List<(float station, Vector3 offset)> probes = new List<(float, Vector3)>();
        readonly List<(Collider collider, Escape how, Triangle[] mesh)> escapes = new List<(Collider, Escape, Triangle[])>();
        readonly Dictionary<MeshCollider, Triangle[]> meshes = new Dictionary<MeshCollider, Triangle[]>();
        readonly List<Triangle> planes = new List<Triangle>();
        Collider[] overlaps = new Collider[8];
        Collider[] shellHits = new Collider[8];
        RaycastHit[] hits = new RaycastHit[8];

        public float Radius { get; }
        public float Step => step;

        public DolphinJumpClearance(Rigidbody body, SwimPath path, Water water, float length,
            float minRadius, float margin, float headReach, float tailReach, float poseSpan, Vector3 chest,
            IReadOnlyList<(float station, Vector3 position)> pose)
        {
            this.body = body;
            this.path = path;
            this.water = water;
            this.poseSpan = poseSpan;
            physics = body.gameObject.scene.GetPhysicsScene();
            step = Mathf.Min(0.045f, 0.09f * length);
            poseBlend = 0.45f * length;
            float radius = 0.16f * length;
            Vector3 right = body.rotation * Vector3.right;
            Vector3 extentAxis = new Vector3(Mathf.Abs(right.x), Mathf.Abs(right.y), Mathf.Abs(right.z));
            foreach (Collider hull in body.GetComponentsInChildren<Collider>())
            {
                if (!hull.enabled || hull.isTrigger || hull.attachedRigidbody != body) continue;
                var bounds = hull.bounds;
                Vector3 centre = bounds.center - chest;
                radius = Mathf.Max(radius, Mathf.Abs(centre.y) + bounds.extents.y,
                    Mathf.Abs(Vector3.Dot(centre, right)) + Vector3.Dot(extentAxis, bounds.extents));
            }
            float spacing = 0.20f * length;
            // Cover the skin between longitudinal probes as well as the time-chord sagitta.
            hullRadius = Mathf.Sqrt(radius * radius + spacing * spacing * 0.25f) + step * step / (8f * minRadius);
            Radius = hullRadius + margin;

            var stations = new List<(float station, Vector3 offset)> { (-tailReach, Vector3.zero), (0f, Vector3.zero), (headReach, Vector3.zero) };
            Vector3 anchorOffset = chest - path.Present.position;
            foreach (var (station, position) in pose)
            {
                PathPoint point = station < 0f ? path.SamplePose(station, anchorOffset, poseSpan) : path.Sample(station);
                if (station >= 0f) point.position += anchorOffset;
                Vector3 offset = Quaternion.Inverse(point.Level) * (position - point.position);
                int existing = stations.FindIndex(p => Mathf.Abs(p.station - station) < 1e-5f);
                if (existing < 0) stations.Add((station, offset));
                else stations[existing] = (station, offset);
            }
            stations.Sort((a, b) => a.station.CompareTo(b.station));
            for (int i = 0; i + 1 < stations.Count; i++)
            {
                var a = stations[i];
                var b = stations[i + 1];
                int segments = Mathf.Max(1, Mathf.CeilToInt((b.station - a.station) / spacing));
                for (int j = 0; j < segments; j++)
                {
                    float u = j / (float)segments;
                    probes.Add((Mathf.Lerp(a.station, b.station, u), Vector3.Lerp(a.offset, b.offset, u)));
                }
            }
            probes.Add(stations[stations.Count - 1]);
        }

        public bool Sweep(Func<float, PathPoint> sample, float end, float distance, float travelled,
            bool maySeparate, bool requireExit, out float first, out Vector3 normal, out bool initialOverlap,
            Vector3 anchorOffset = default, float footprintFrom = float.PositiveInfinity)
            => Sweep(distance, maySeparate, requireExit, (probe, ahead) => Pose(probe, sample, end, travelled, ahead, anchorOffset),
                out first, out normal, out initialOverlap, footprintFrom, end);

        // Correct a solver offset without spending route distance: sweep the current pose back
        // towards the approved station, including its historical probes.
        public bool CanAlign(Vector3 offset, Vector3 move, float travelled)
        {
            float distance = move.magnitude, end = path.FutureLength;
            return distance <= 1e-7f || !Sweep(distance, true, false,
                (probe, s) => Pose(probe, path.Sample, end, travelled, 0f) + offset + move * (s / distance),
                out _, out _, out _);
        }

        Vector3 Pose((float station, Vector3 offset) probe, Func<float, PathPoint> sample, float end, float travelled, float ahead,
            Vector3 anchorOffset = default)
        {
            float station = ahead + probe.station;
            PathPoint point = station < 0f ? path.SamplePose(station, anchorOffset, anchorOffset.Equals(Vector3.zero) ? 0f : poseSpan)
                : station <= end ? sample(station) : sample(end).Straight(station - end);
            return point.position + point.Level * probe.offset * (1f - Mathf.SmoothStep(0f, 1f, (travelled + ahead) / poseBlend));
        }

        bool Sweep(float distance, bool maySeparate, bool requireExit,
            Func<(float station, Vector3 offset), float, Vector3> pose,
            out float first, out Vector3 normal, out bool initialOverlap,
            float footprintFrom = float.PositiveInfinity, float routeEnd = float.PositiveInfinity)
        {
            meshes.Clear();
            first = distance;
            normal = Vector3.up;
            initialOverlap = false;
            bool blocked = false;
            int winner = int.MaxValue;
            float floor = water.FloorY;
            var footprint = footprintFrom <= distance ? new Footprint(water.transform.worldToLocalMatrix, Radius) : default;
            foreach (var probe in probes)
            {
                Vector3 a = pose(probe, 0f);
                escapes.Clear();
                if (!InsideWaterBounds(a, 0f)) return AtStart(out first);
                int count = Overlaps(a);
                for (int i = 0; i < count; i++)
                {
                    Collider collider = overlaps[i];
                    if (Ignored(collider)) continue;
                    initialOverlap = true;
                    // The visible tail can overlap the swept envelope without ever touching
                    // the chest's PhysX collider. Still certify continuous separation per probe.
                    bool rear = probe.station < 0f;
                    if ((!maySeparate && !rear) || !TryEscape(collider, a, rear)) return AtStart(out first);
                }

                float before = 0f;
                while (before < first)
                {
                    float after = Mathf.Min(first, before + step);
                    if (before < footprintFrom) after = Mathf.Min(after, footprintFrom);
                    if (before < routeEnd) after = Mathf.Min(after, routeEnd);
                    Vector3 b = pose(probe, after);
                    if (!InsideWaterBounds(b, after) || !Separates(a, b))
                    {
                        first = before;
                        normal = Vector3.up;
                        blocked = true;
                        break;
                    }
                    Vector3 motion = b - a;
                    float chord = motion.magnitude;
                    if (chord > 1e-7f)
                    {
                        do count = physics.SphereCast(a, Radius, motion / chord, hits, chord, ~0, QueryTriggerInteraction.Ignore);
                        while (count == hits.Length && Grow(ref hits));
                        for (int i = 0; i < count; i++)
                        {
                            RaycastHit hit = hits[i];
                            if (Ignored(hit.collider) || Escaping(hit.collider)) continue;
                            float at = Mathf.Lerp(before, after, hit.distance / chord);
                            int id = hit.collider.GetInstanceID();
                            if (at > first || (blocked && at == first && id >= winner)) continue;
                            first = at;
                            normal = hit.normal;
                            winner = id;
                            blocked = true;
                        }
                        if (blocked && first <= after) break;
                    }
                    RemoveClearedEscapes(b);
                    // The reserved handoff corridor cannot be used to finish separating
                    // from an initial overlap: the ordinary swimmer must be clear at release.
                    if (!blocked && requireExit && after >= routeEnd && escapes.Count > 0) return AtStart(out first);
                    before = after;
                    a = b;
                }
                if (!blocked && requireExit && escapes.Count > 0) return AtStart(out first);
            }
            return blocked;

            bool InsideWaterBounds(Vector3 point, float at) =>
                point.y - Radius >= floor && (at < footprintFrom || footprint.Contains(point));
        }

        // Erode the transformed box by the swept sphere in world metres. The inside of
        // the result is convex, so a chord between two certified probes stays inside.
        readonly struct Footprint
        {
            readonly Matrix4x4 toLocal;
            readonly float xLimit, zLimit;

            public Footprint(Matrix4x4 toLocal, float radius)
            {
                this.toLocal = toLocal;
                xLimit = 0.5f - radius * ((Vector3)toLocal.GetRow(0)).magnitude;
                zLimit = 0.5f - radius * ((Vector3)toLocal.GetRow(2)).magnitude;
            }

            public bool Contains(Vector3 point)
            {
                Vector3 local = toLocal.MultiplyPoint3x4(point);
                return Mathf.Abs(local.x) <= xLimit && Mathf.Abs(local.z) <= zLimit;
            }
        }

        static bool AtStart(out float first) { first = 0f; return true; }
        static bool IsConvex(Collider collider) =>
            collider is BoxCollider || collider is SphereCollider || collider is CapsuleCollider || collider is MeshCollider { convex: true };

        int Overlaps(Vector3 point)
        {
            int count;
            do count = physics.OverlapSphere(point, Radius, overlaps, ~0, QueryTriggerInteraction.Ignore);
            while (count == overlaps.Length && Grow(ref overlaps));
            return count;
        }

        bool TryEscape(Collider collider, Vector3 from, bool rear)
        {
            if (collider is MeshCollider mesh && !mesh.convex)
            {
                if (mesh.sharedMesh == null || !mesh.sharedMesh.isReadable) return TryOpaqueEscape(collider, from, rear);
                if (!meshes.TryGetValue(mesh, out Triangle[] triangles))
                {
                    Vector3[] vertices = mesh.sharedMesh.vertices;
                    int[] indices = mesh.sharedMesh.triangles;
                    var matrix = mesh.transform.localToWorldMatrix;
                    for (int i = 0; i < vertices.Length; i++) vertices[i] = matrix.MultiplyPoint3x4(vertices[i]);
                    triangles = new Triangle[indices.Length / 3];
                    for (int i = 0; i < triangles.Length; i++)
                        triangles[i] = new Triangle(vertices[indices[3 * i]], vertices[indices[3 * i + 1]], vertices[indices[3 * i + 2]]);
                    meshes.Add(mesh, triangles);
                }
                escapes.Add((collider, Escape.Mesh, triangles));
                return true;
            }
            if (!IsConvex(collider)) return TryOpaqueEscape(collider, from, rear);
            if ((collider.ClosestPoint(from) - from).sqrMagnitude < 1e-10f) return false;
            escapes.Add((collider, Escape.Convex, null));
            return true;
        }

        bool TryOpaqueEscape(Collider collider, Vector3 from, bool rear)
        {
            if (rear && collider.bounds.SqrDistance(from) > 1e-10f)
            {
                escapes.Add((collider, Escape.RearBounds, null));
                return true;
            }
            // Otherwise relax only the extra margin. Keep a continuous, non-overlapping
            // sphere cast of the actual hull against this very collider.
            if (Touches(collider, from, hullRadius)) return false;
            escapes.Add((collider, Escape.Shell, null));
            return true;
        }

        bool Separates(Vector3 a, Vector3 b)
        {
            Vector3 motion = b - a;
            foreach (var (collider, how, mesh) in escapes)
            {
                if (how == Escape.RearBounds)
                {
                    // Minimise (a - p)·motion over the enclosing box. If even this lower
                    // bound is nonnegative, distance to every possible face grows along the chord.
                    Bounds bounds = collider.bounds;
                    var absolute = new Vector3(Mathf.Abs(motion.x), Mathf.Abs(motion.y), Mathf.Abs(motion.z));
                    if (Vector3.Dot(a - bounds.center, motion) < Vector3.Dot(bounds.extents, absolute) - 1e-8f)
                        return false;
                    continue;
                }
                if (how == Escape.Shell)
                {
                    float distance = motion.magnitude;
                    if (Touches(collider, b, hullRadius) || Gap(collider, b) + 1e-4f < Gap(collider, a)) return false;
                    if (distance > 1e-7f)
                    {
                        int count;
                        do count = physics.SphereCast(a, hullRadius, motion / distance, hits, distance, ~0, QueryTriggerInteraction.Ignore);
                        while (count == hits.Length && Grow(ref hits));
                        for (int i = 0; i < count; i++)
                            if (hits[i].collider == collider) return false;
                    }
                    continue;
                }
                if (how == Escape.Convex)
                {
                    // Distance squared to a convex set is convex along a chord. An outward derivative
                    // at its start certifies the entire chord, not just its sampled endpoints.
                    if (Vector3.Dot(a - collider.ClosestPoint(a), motion) < -1e-8f) return false;
                    continue;
                }
                planes.Clear();
                foreach (Triangle face in mesh)
                    if (face.Near(a, b, Radius) && face.SupportsSeparation(a, motion, Radius)) planes.Add(face);
                foreach (Triangle face in mesh)
                {
                    if (!face.Near(a, b, Radius)) continue;
                    // Distance to a supporting plane never decreases on this chord. Bypass the
                    // tessellation seams of that plane, not other faces of the MeshCollider.
                    if (OnSupportingPlane(face)) continue;
                    Vector3 from = a - face.Closest(a);
                    if (from.sqrMagnitude <= Radius * Radius)
                    {
                        if (from.sqrMagnitude < 1e-10f || Vector3.Dot(from, motion) < -1e-8f) return false;
                    }
                    else if (!face.ClearChord(a, b, Radius, 0)) return false;
                }
            }
            return true;
        }

        bool OnSupportingPlane(Triangle face)
        {
            foreach (Triangle plane in planes)
                if (plane.Coplanar(face)) return true;
            return false;
        }

        void RemoveClearedEscapes(Vector3 point)
        {
            for (int i = escapes.Count - 1; i >= 0; i--)
            {
                var (collider, how, mesh) = escapes[i];
                bool inside = false;
                if (how == Escape.Shell) inside = Touches(collider, point, Radius);
                else if (how == Escape.RearBounds) inside = collider.bounds.SqrDistance(point) <= Radius * Radius;
                else if (how == Escape.Convex) inside = (point - collider.ClosestPoint(point)).sqrMagnitude <= Radius * Radius;
                else foreach (Triangle face in mesh)
                {
                    if (face.Near(point, point, Radius) && (point - face.Closest(point)).sqrMagnitude <= Radius * Radius)
                    { inside = true; break; }
                }
                if (!inside) escapes.RemoveAt(i);
            }
        }

        bool Touches(Collider collider, Vector3 point, float radius)
        {
            int count;
            do count = physics.OverlapSphere(point, radius, shellHits, ~0, QueryTriggerInteraction.Ignore);
            while (count == shellHits.Length && Grow(ref shellHits));
            for (int i = 0; i < count; i++)
                if (shellHits[i] == collider) return true;
            return false;
        }

        float Gap(Collider collider, Vector3 point)
        {
            float near = hullRadius, far = Radius;
            for (int i = 0; i < 10; i++)
            {
                float mid = 0.5f * (near + far);
                if (Touches(collider, point, mid)) far = mid;
                else near = mid;
            }
            return far;
        }

        bool Escaping(Collider collider)
        {
            foreach (var escape in escapes)
                if (escape.collider == collider) return true;
            return false;
        }

        bool Ignored(Collider collider) => collider == null || collider.attachedRigidbody == body
            || Physics.GetIgnoreLayerCollision(body.gameObject.layer, collider.gameObject.layer);

        static bool Grow<T>(ref T[] buffer) { Array.Resize(ref buffer, buffer.Length * 2); return true; }

        readonly struct Triangle
        {
            readonly Vector3 a, b, c, normal, low, high;

            public Triangle(Vector3 a, Vector3 b, Vector3 c)
            {
                this.a = a; this.b = b; this.c = c;
                normal = Vector3.Cross(b - a, c - a).normalized;
                low = Vector3.Min(a, Vector3.Min(b, c));
                high = Vector3.Max(a, Vector3.Max(b, c));
            }

            public bool Near(Vector3 p, Vector3 q, float r) =>
                Mathf.Max(p.x, q.x) + r >= low.x && Mathf.Min(p.x, q.x) - r <= high.x
                && Mathf.Max(p.y, q.y) + r >= low.y && Mathf.Min(p.y, q.y) - r <= high.y
                && Mathf.Max(p.z, q.z) + r >= low.z && Mathf.Min(p.z, q.z) - r <= high.z;

            public Vector3 Closest(Vector3 p)
            {
                Vector3 point = p - Vector3.Dot(p - a, normal) * normal;
                if (normal != Vector3.zero && OnLeft(a, b, point) && OnLeft(b, c, point) && OnLeft(c, a, point)) return point;
                Vector3 x = OnEdge(a, b, p), y = OnEdge(b, c, p), z = OnEdge(c, a, p);
                if ((x - p).sqrMagnitude > (y - p).sqrMagnitude) x = y;
                return (x - p).sqrMagnitude <= (z - p).sqrMagnitude ? x : z;
            }

            public bool SupportsSeparation(Vector3 p, Vector3 motion, float radius)
            {
                float height = Vector3.Dot(p - a, normal);
                return Mathf.Abs(height) >= 1e-5f && Mathf.Abs(height) <= radius
                    && (Closest(p) - (p - height * normal)).sqrMagnitude < 1e-10f
                    && height * Vector3.Dot(motion, normal) >= -1e-8f;
            }

            public bool Coplanar(Triangle other) =>
                Mathf.Abs(Vector3.Dot(normal, other.normal)) > 0.999999f
                && Mathf.Abs(Vector3.Dot(other.a - a, normal)) < 1e-5f
                && Mathf.Abs(Vector3.Dot(other.b - a, normal)) < 1e-5f
                && Mathf.Abs(Vector3.Dot(other.c - a, normal)) < 1e-5f;

            bool OnLeft(Vector3 x, Vector3 y, Vector3 point) =>
                Vector3.Dot(Vector3.Cross(y - x, point - x), normal) >= 0f;

            static Vector3 OnEdge(Vector3 a, Vector3 b, Vector3 p)
            {
                Vector3 edge = b - a;
                return edge.sqrMagnitude > 1e-12f ? a + edge * Mathf.Clamp01(Vector3.Dot(p - a, edge) / edge.sqrMagnitude) : a;
            }

            // Distance is 1-Lipschitz. Certify the chord or conservatively reject an ambiguous grazing
            // interval. A later triangle in the SAME mesh cannot be skipped by the initial-overlap exception.
            public bool ClearChord(Vector3 p, Vector3 q, float r, int depth)
            {
                Vector3 mid = 0.5f * (p + q);
                float gap = Vector3.Distance(mid, Closest(mid));
                if (gap > r + 0.5f * Vector3.Distance(p, q)) return true;
                if (gap <= r || depth == 10) return false;
                return ClearChord(p, mid, r, depth + 1) && ClearChord(mid, q, r, depth + 1);
            }
        }
    }
}
