using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace OtterLocomotion
{
    /// <summary>The ordinary dolphin wave at an absolute path station; height is parameterized by arc metres.</summary>
    internal readonly struct DolphinJumpWave
    {
        readonly double start;
        readonly float phase, middle, reach, weight;
        public readonly float Stride, Amplitude;

        public DolphinJumpWave(double start, float phase, float stride, float amplitude, float middle, float reach, float weight)
        {
            this.start = start;
            this.phase = phase;
            this.middle = middle;
            this.reach = reach;
            this.weight = weight;
            Stride = Mathf.Max(0.01f, stride);
            Amplitude = Mathf.Clamp(amplitude, -0.8f * Stride / (2f * Mathf.PI), 0.8f * Stride / (2f * Mathf.PI));
        }

        public float Phase(double travelled) => Mathf.Repeat(phase + (float)((travelled - start) / Stride), 1f);

        public PathPoint RecoveryTarget(float travelled, Vector3 heading, Vector3 origin) =>
            Sample(Phase(travelled), heading, origin + reach * heading, Amplitude, weight);

        public PathPoint Sample(float atPhase, Vector3 heading, Vector3 position, float amplitude, float pathWeight)
        {
            float theta = 2f * Mathf.PI * atPhase, k = 2f * Mathf.PI / Stride;
            float sine = Mathf.Sin(theta), cosine = Mathf.Cos(theta);
            float slope = -amplitude * k * sine, bend = -amplitude * k * k * cosine;
            float level = Mathf.Sqrt(Mathf.Max(0.01f, 1f - slope * slope));
            Vector3 axis = Vector3.Cross(heading, Vector3.up);
            position.y = middle + amplitude * cosine;
            return new PathPoint
            {
                position = position,
                frame = Quaternion.LookRotation(level * heading + slope * Vector3.up, Vector3.up),
                turn = axis * (bend / level),
                turnChange = axis * (amplitude * k * k * k * sine / level + slope * bend * bend / (level * level * level)),
                weight = pathWeight,
            };
        }
    }

    /// <summary>
    /// Drives PathRider's existing SwimPath for one jump. Propose a solver step without spending arc, then observe
    /// the rigidbody. Only a clear step locks the committed span into history; contact records measurements instead.
    /// </summary>
    internal sealed class DolphinJumpRuntime
    {
        readonly Rigidbody body;
        readonly SwimPath path;
        readonly Water water;
        readonly PhysicsScene physics;
        readonly DolphinJumpSettings settings;
        readonly DolphinJumpPlanner planner;
        readonly Vector3 chestOffset;
        readonly float length, tailReach, headReach, surface, floor, radius, sweepRadius, sweepStep, nominalPace;
        readonly List<Vector3> contactPositions = new List<Vector3>(4);
        readonly List<PathPoint> measured = new List<PathPoint>(4);
        readonly List<(Collider collider, float gap)> leaving = new List<(Collider, float)>(4);
        Collider[] overlaps = new Collider[8];
        RaycastHit[] hits = new RaycastHit[8];

        bool gravity;
        RigidbodyConstraints constraints;
        CollisionDetectionMode collisionMode;
        float drag, angularDrag;
        SphereCollider jumpCollider;
        Vector3 launchOffset, contactNormal, preSolveChest;
        Quaternion contactFrame;
        int contactId;
        float pending, remainingFrameBlend, pace, followedDistance, stepTime, stepDuration, releasedProgress;
        int blockedRetry;
        bool driving, hasContact, leavingContact;

        public DolphinJumpRuntime(Rigidbody body, SwimPath path, Water water, DolphinJumpSettings settings,
            float length, Vector3 chestOffset, float headReach, float tailReach, float pace, DolphinJumpWave wave)
        {
            this.body = body;
            this.path = path;
            this.water = water;
            this.settings = settings;
            this.length = length;
            this.chestOffset = chestOffset;
            this.headReach = headReach;
            this.tailReach = tailReach;
            this.pace = nominalPace = pace;
            Wave = wave;
            surface = water.SurfaceY;
            floor = water.FloorY;
            physics = body.gameObject.scene.GetPhysicsScene();
            radius = 0.16f * length;
            Vector3 right = body.rotation * Vector3.right;
            Vector3 absRight = new Vector3(Mathf.Abs(right.x), Mathf.Abs(right.y), Mathf.Abs(right.z));
            foreach (Collider hull in body.GetComponentsInChildren<Collider>())
            {
                if (!hull.enabled || hull.isTrigger || hull.attachedRigidbody != body) continue;
                Bounds bounds = hull.bounds;
                Vector3 centre = bounds.center - Chest;
                radius = Mathf.Max(radius, Mathf.Abs(centre.y) + bounds.extents.y,
                    Mathf.Abs(Vector3.Dot(centre, right)) + Vector3.Dot(absRight, bounds.extents));
            }
            sweepStep = Mathf.Min(0.05f, 0.1f * length);
            sweepRadius = radius + settings.clearanceBL * length
                + sweepStep * sweepStep / (8f * settings.minRadiusBL * length);
            planner = new DolphinJumpPlanner(settings, length, wave.Phase(path.ExactTravelled));
        }

        public bool Active { get; private set; }
        public DolphinJumpStage Stage { get; private set; } = DolphinJumpStage.Launch;
        public float Progress => Active ? planner.RouteProgress : releasedProgress;
        public float ApexHeight => planner.ApexHeight;
        public bool ApexVisited { get; private set; }
        public DolphinJumpWave Wave { get; }
        public float WavePhase => Wave.Phase(path.ExactTravelled);
        public float PhaseRate => pace / Wave.Stride;
        public float WaterWeight => Stage < DolphinJumpStage.Reentry ? 0f
            : Mathf.SmoothStep(0f, 1f, (Progress - planner.AirborneEnd) / (settings.forceBlendBL * length));
        public float PoseWeight => Stage == DolphinJumpStage.Launch
            ? Mathf.SmoothStep(0f, 1f, Progress / Mathf.Max(0.001f, Mathf.Min(planner.LaunchEnd, 0.5f * length)))
            : Stage < DolphinJumpStage.Recovery ? 1f
            : 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(
                Mathf.Min(planner.ReentryEnd + tailReach, planner.RecoveryEnd - 0.01f), planner.RecoveryEnd, Progress));

        Vector3 Chest => body.position + body.rotation * chestOffset;

        // With Rigidbody interpolation the render pose is behind the last committed physics pose.
        public float ShownAt(float time, float dt) => body.interpolation != RigidbodyInterpolation.Interpolate ? 0f
            : -followedDistance * Mathf.Clamp01((stepTime + dt - time) / dt);

        public bool TryBegin()
        {
            if (body.isKinematic || !planner.TryCreateBeginCandidate(path, surface, Wave.RecoveryTarget, out var candidate))
                return false;
            launchOffset = Chest - path.Present.position;
            if (!CommitIfClear(candidate)) return false;
            gravity = body.useGravity;
            constraints = body.constraints;
            drag = body.drag;
            angularDrag = body.angularDrag;
            collisionMode = body.collisionDetectionMode;
            HoldBody();
            Active = true;
            return true;
        }

        // The shipped rig has no PhysX hull. Give it a chest contact shape only while the route owns movement.
        // The larger swept envelope, including the head lead, is still the authority for previewing clearance.
        public void SetContactCollider(SphereCollider collider)
        {
            jumpCollider = collider;
            if (collider == null) return;
            collider.enabled = true;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        }

        public void SetBuoyancyState(bool on)
        {
            gravity = on;
            if (on) constraints &= ~RigidbodyConstraints.FreezePositionY;
            else constraints |= RigidbodyConstraints.FreezePositionY;
        }

        void HoldBody()
        {
            body.useGravity = false;
            body.drag = body.angularDrag = 0f;
            body.constraints = (constraints | RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ)
                & ~(RigidbodyConstraints.FreezePosition | RigidbodyConstraints.FreezeRotationY);
        }

        public void Stop()
        {
            if (!Active) return;
            releasedProgress = planner.RouteProgress;
            Active = driving = false;
            if (jumpCollider != null) jumpCollider.enabled = false;
            body.collisionDetectionMode = collisionMode;
            body.drag = drag;
            body.angularDrag = angularDrag;
            body.constraints = constraints;
            body.useGravity = gravity;
            if ((constraints & RigidbodyConstraints.FreezePositionY) != 0)
            {
                Vector3 velocity = body.velocity;
                velocity.y = 0f;
                body.velocity = velocity;
            }
        }

        public void Drive(float dt, Vector3 heading)
        {
            HoldBody();
            stepTime = Time.fixedTime;
            stepDuration = dt;
            preSolveChest = Chest;
            contactPositions.Clear();
            hasContact = false;
            pending = 0f;
            driving = true;
            float ahead = settings.collisionLookAheadBL * length;
            if (path.Future.Count == 0)
            {
                if (blockedRetry-- <= 0 && !Reroute(0f, contactNormal)) blockedRetry = 4;
            }
            else if (planner.TryCreateSteerCandidate(path, heading, dt, out var steer))
                CommitIfClear(steer);

            float clear = path.FutureLength;
            if (clear > 0f && ObstacleAhead(path.Sample, Mathf.Min(clear, Mathf.Max(nominalPace * dt, ahead) + headReach),
                planner.LaunchEnd, out float hitAt, out Vector3 normal, live: true))
            {
                if (blockedRetry-- <= 0 && Reroute(hitAt, normal)) clear = path.FutureLength;
                else
                {
                    if (blockedRetry < 0) blockedRetry = 4;
                    clear = Mathf.Max(0f, hitAt - headReach - sweepStep);
                }
            }
            else if (clear > 0f) blockedRetry = 0;

            if (clear > 0f)
            {
                float safePace = Mathf.Min(nominalPace, Mathf.Sqrt(2f * nominalPace * nominalPace / length * clear));
                // An unobstructed endpoint is not a wall: match the ordinary wave's tangent at swimming pace.
                if (clear == path.FutureLength) safePace = nominalPace;
                pace = Mathf.MoveTowards(pace, safePace, 3f * nominalPace * dt);
                float step = Mathf.Min(clear, pace * dt);
                float probe = Mathf.Min(clear, step * 5f);
                float knot = planner.ClampAdvance(path, probe);
                if (knot > 0f && (knot < probe || clear == probe))
                {
                    // Even out the last few steps to each exact knot instead of stopping for a sliver of a tick.
                    int count = Mathf.Max(1, Mathf.RoundToInt(knot / Mathf.Max(1e-7f, step)));
                    step = knot / count;
                }
                pending = Mathf.Min(knot, step);
            }
            else pace = Mathf.MoveTowards(pace, 0f, 3f * nominalPace * dt);

            if (!(pending > 0f))
            {
                body.velocity = body.angularVelocity = Vector3.zero;
                return;
            }

            PathPoint there = path.Sample(pending);
            Vector3 target = FollowPosition(there, pending, planner.LaunchEnd);
            Vector3 headingNow = Level(body.rotation * Vector3.forward);
            Vector3 headingThere = Level(there.Ahead);
            Quaternion yaw = Quaternion.LookRotation(headingThere);
            body.angularVelocity = Vector3.up * (Vector3.SignedAngle(headingNow, headingThere, Vector3.up) * Mathf.Deg2Rad / dt);
            Vector3 comOffset = Quaternion.Inverse(body.rotation) * (body.worldCenterOfMass - Chest);
            // Discrete feed-forward plus position error correction. Leave the body dynamic so that actual
            // contacts can interrupt the step; in free space PhysX integrates exactly this displacement.
            body.velocity = (target + yaw * comOffset - body.worldCenterOfMass) / dt;
        }

        public void CaptureContact(Collision collision)
        {
            if (!driving || collision.contactCount == 0) return;
            bool touching = collision.impulse.sqrMagnitude > 1e-10f;
            for (int i = 0; !touching && i < collision.contactCount; i++)
                touching = collision.GetContact(i).separation <= 0f;
            if (!touching) return; // PhysX can report a separated, impulse-free pair inside its speculative skin.
            // Unity exposes the solver's body pose, not a chest position at each surface contact point.
            // Keep every pose it does report in order; RecordContactMotion drops duplicates.
            if (!hasContact) contactPositions.Add(preSolveChest);
            contactPositions.Add(Chest);
            int id = collision.collider.GetInstanceID();
            if (hasContact && id >= contactId) return;
            Vector3 normal = collision.GetContact(0).normal;
            for (int i = 1; i < collision.contactCount; i++)
            {
                Vector3 next = collision.GetContact(i).normal;
                if (Vector3.Dot(next, path.Present.Ahead) < Vector3.Dot(normal, path.Present.Ahead)) normal = next;
            }
            contactId = id;
            contactNormal = normal;
            hasContact = true;
        }

        /// <returns>True when the final recovery knot was physically reached.</returns>
        public bool Observe()
        {
            if (!driving) return false;
            driving = false;
            followedDistance = 0f;
            if (hasContact)
            {
                contactPositions.Add(Chest);
                double before = path.ExactTravelled;
                RecordContact(contactPositions, contactNormal);
                followedDistance = (float)(path.ExactTravelled - before);
                return false;
            }
            if (!(pending > 0f)) return false;
            path.Advance(pending);
            followedDistance = pending;
            PathPoint reached = path.Present;
            // Only an actually consumed exact knot may benefit from numerical station tolerance.
            float at = Progress, knotAt = at + (reached.jumpKnot ? 5e-6f : 0f);
            if (reached.jumpKnot && !planner.ApexAbandoned && Mathf.Abs(planner.ApexS - at) < 5e-6f
                && reached.position.y == planner.ApexHeight) ApexVisited = true;
            DolphinJumpStage stage = planner.StageAt(knotAt);
            if (stage > Stage) Stage = (DolphinJumpStage)((int)Stage + 1);
            if (path.Future.Count > 0 || Stage != DolphinJumpStage.Recovery) return false;

            // Release with the final step's arc pace, but the exact ordinary-wave tangent.
            float speed = pending / stepDuration;
            Vector3 fromChest = body.worldCenterOfMass - Chest;
            body.velocity = reached.Ahead * speed + Vector3.Cross(body.angularVelocity, fromChest);
            Stop();
            return true;
        }

        public void RecordContact(IReadOnlyList<Vector3> positions, Vector3 normal)
        {
            contactNormal = normal;
            blockedRetry = 0;
            launchOffset = Vector3.zero;
            leavingContact = true;
            PathPoint from = path.Present;
            Vector3 after = positions.Count == 0 ? from.position : positions[positions.Count - 1];
            Vector3 moved = after - from.position;
            Vector3 away = Vector3.ProjectOnPlane(from.Ahead, normal);
            if (moved.sqrMagnitude > 1e-8f && Vector3.Dot(moved.normalized, from.Ahead) > 0.75f) away = moved;
            if (away.sqrMagnitude < 1e-6f || Vector3.Dot(away, from.Ahead) < 0f) away = from.Ahead;
            Vector3 escape = Vector3.RotateTowards(from.Ahead, away.normalized, 25f * Mathf.Deg2Rad, 0f);
            contactFrame = Quaternion.FromToRotation(from.Ahead, escape) * from.frame;
            remainingFrameBlend = TransportAngle(from.frame, contactFrame, out _) > 1e-4f ? planner.ContactFrameBlendDistance : 0f;
            measured.Clear();
            foreach (Vector3 position in positions)
            {
                float ds = Vector3.Distance(position, from.position);
                if (!(ds > 0f)) continue;
                float fraction = remainingFrameBlend > 0f ? Mathf.Clamp01(ds / remainingFrameBlend) : 1f;
                float angle = Mathf.Min(TransportAngle(from.frame, contactFrame, out Vector3 axis) * fraction,
                    0.98f * ds / (settings.minRadiusBL * length));
                from.position = position;
                if (angle > 0f) from.frame = Quaternion.AngleAxis(angle * Mathf.Rad2Deg, axis) * from.frame;
                from.turn = axis * (angle / ds);
                from.turnChange = Vector3.zero;
                measured.Add(from);
                remainingFrameBlend = Mathf.Max(0f, remainingFrameBlend - ds);
            }
            path.RecordContactMotion(measured);
        }

        static float TransportAngle(Quaternion from, Quaternion to, out Vector3 axis)
        {
            Quaternion q = to * Quaternion.Inverse(from);
            Vector3 v = new Vector3(q.x, q.y, q.z);
            float sine = v.magnitude;
            axis = sine > 1e-8f ? Mathf.Sign(q.w) * v / sine : Vector3.zero;
            return axis == Vector3.zero ? 0f : 2f * Mathf.Atan2(sine, Mathf.Abs(q.w));
        }

        bool Reroute(float hitAt, Vector3 normal)
        {
            float at = Progress;
            float blend = path.Future.Count == 0 ? remainingFrameBlend : 0f;
            float gap = (settings.rejoinLengthBL + settings.clearanceBL + 0.35f) * length + blend;
            float latestJoin = planner.RecoveryEnd - 0.3f * length;
            float join = Mathf.Min(at + hitAt + gap, latestJoin);
            if (join > at)
            {
                // At the exact apex a connector can keep the analytic peak without putting an artificial
                // waypoint on a clearance detour. Never aim for a milestone already behind us.
                if (!planner.ApexAbandoned && planner.ApexS > at + hitAt && planner.ApexS < join && TryJoin(planner.ApexS))
                    return true;
                if (TryJoin(join)) return true;
                if (!planner.ApexAbandoned && at < planner.ApexS && join > planner.ApexS)
                {
                    // A waypoint at the unvisited apex still needs a full connector after it.
                    join = Mathf.Min(latestJoin, Mathf.Max(join, planner.ApexS + gap - blend));
                    if (planner.TryCreateRejoinCandidate(path, join, planner.CommittedAt(planner.ApexS), blend, contactFrame, out var viaApex)
                        && CommitIfClear(viaApex)) return true;
                }
                else
                {
                    // A contact can invalidate more than one connector, especially when it occurs on
                    // a previous detour. Try later stations on that committed suffix before giving up.
                    int stations = Mathf.Clamp(Mathf.CeilToInt((latestJoin - join) / (0.35f * length)), 1, 8);
                    for (int i = 1; i <= stations; i++)
                    {
                        float later = Mathf.Lerp(join, latestJoin, i / (float)stations);
                        if (later > join && TryJoin(later)) return true;
                    }
                }
                Vector3 heading = Level(path.Present.Ahead), side = Vector3.Cross(Vector3.up, heading);
                if (Vector3.Dot(normal, side) < 0f) side = -side;
                float station = at + Mathf.Max(0.45f * length, hitAt);
                if (!planner.ApexAbandoned && at < planner.ApexS && join >= planner.ApexS) station = planner.ApexS;
                if (station < join)
                {
                    for (int sign = 1; sign >= -1; sign -= 2)
                    {
                        PathPoint waypoint = planner.CommittedAt(station);
                        waypoint.position += sign * side * (2.5f * sweepRadius);
                        if (planner.TryCreateRejoinCandidate(path, join, waypoint, blend, contactFrame, out var bypass)
                            && CommitIfClear(bypass)) return true;
                    }
                }
            }

            if (Stage >= DolphinJumpStage.Reentry) return false;
            Vector3 on = Level(path.Present.Ahead);
            Vector3 lateral = Vector3.Cross(Vector3.up, on);
            if (Vector3.Dot(normal, lateral) < 0f) lateral = -lateral;
            float angle = settings.reentryAngleDeg * Mathf.Deg2Rad;
            Quaternion down = Quaternion.LookRotation(on * Mathf.Cos(angle) - Vector3.up * Mathf.Sin(angle));
            for (int span = 0; span < 3; span++)
            for (int side = 0; side < 3; side++)
            {
                Vector3 point = path.Present.position + on * ((1.4f + span * 0.6f) * length)
                    + (side == 0 ? Vector3.zero : (side == 1 ? lateral : -lateral) * (2.5f * sweepRadius));
                point.y = surface;
                var entry = new PathPoint { position = point, frame = down, weight = 1f };
                if (planner.TryCreateSafeEntryCandidate(path, entry, blend, contactFrame, out var shorter) && CommitIfClear(shorter)) return true;
            }
            return false;

            bool TryJoin(float station) =>
                planner.TryCreateRejoinCandidate(path, station, blend, contactFrame, out var direct) && CommitIfClear(direct);
        }

        bool CommitIfClear(DolphinJumpPlanner.RouteCandidate candidate)
        {
            float end = candidate.Samples[candidate.Samples.Count - 1].s;
            foreach (float station in new[] { candidate.AirborneEnd, candidate.ReentryEnd, candidate.RecoveryEnd })
                if (station > Progress && float.IsNegativeInfinity(water.Depth(candidate.Sample(station - Progress).position)))
                    return false;
            return !ObstacleAhead(candidate.Sample, end, candidate.LaunchEnd, out _, out _)
                && planner.TryCommitCandidate(path, candidate);
        }

        Vector3 FollowPosition(PathPoint point, float ahead, float launchEnd)
        {
            float launch = Mathf.Clamp01((Progress + ahead) / launchEnd);
            return point.position + (1f - Mathf.SmoothStep(0f, 1f, launch)) * launchOffset;
        }

        // Sweep the union of spheres along the spine centreline (the rest of the body trails through the same
        // stations). The head's lead extends the live look-ahead. Inflate for the maximum chord sagitta.
        bool ObstacleAhead(System.Func<float, PathPoint> sample, float distance, float launchEnd, out float first, out Vector3 normal,
            bool live = false)
        {
            first = 0f;
            normal = Vector3.up;
            Vector3 a = FollowPosition(sample(0f), 0f, launchEnd);
            leaving.Clear();
            if (a.y - sweepRadius < floor || Overlap(a, beginning: true)) return true;
            if (live && leaving.Count == 0) leavingContact = false;
            float before = 0f;
            while (before < distance)
            {
                float after = Mathf.Min(distance, before + sweepStep);
                Vector3 b = FollowPosition(sample(after), after, launchEnd);
                Vector3 segment = b - a;
                float chord = segment.magnitude;
                if (chord > 1e-7f)
                {
                    int count;
                    do count = physics.SphereCast(a, sweepRadius, segment / chord, hits, chord, ~0, QueryTriggerInteraction.Ignore);
                    while (count == hits.Length && Grow(ref hits));
                    int best = -1;
                    for (int i = 0; i < count; i++)
                    {
                        if (Ignored(hits[i].collider) || Leaving(hits[i].collider)) continue;
                        if (best < 0 || hits[i].distance < hits[best].distance
                            || (hits[i].distance == hits[best].distance && hits[i].collider.GetInstanceID() < hits[best].collider.GetInstanceID()))
                            best = i;
                    }
                    if (best >= 0)
                    {
                        first = Mathf.Lerp(before, after, hits[best].distance / chord);
                        normal = hits[best].normal;
                        return true;
                    }
                }
                if (b.y - sweepRadius < floor || !Separating(0.5f * (a + b)) || !Separating(b) || Overlap(b))
                {
                    first = before;
                    return true;
                }
                before = after;
                a = b;
            }
            // A candidate cannot finish inside the initial obstacle's clearance shell.
            return leaving.Count != 0;
        }

        bool Overlap(Vector3 point, bool beginning = false)
        {
            int count;
            do count = physics.OverlapSphere(point, sweepRadius, overlaps, ~0, QueryTriggerInteraction.Ignore);
            while (count == overlaps.Length && Grow(ref overlaps));
            for (int i = 0; i < count; i++)
            {
                Collider collider = overlaps[i];
                if (Ignored(collider) || Leaving(collider)) continue;
                if (!beginning || !leavingContact || !SupportsClosestPoint(collider)) return true;
                float gap = Vector3.Distance(collider.ClosestPoint(point), point);
                if (gap <= 1e-4f) return true;
                leaving.Add((collider, gap));
            }
            return false;
        }

        // A solver contact can start inside the *inflated* margin. Only allow an escape that never
        // goes deeper into any initial overlap, and enforce the full envelope again once it clears.
        bool Separating(Vector3 point)
        {
            for (int i = leaving.Count - 1; i >= 0; i--)
            {
                var (collider, before) = leaving[i];
                float after = Vector3.Distance(collider.ClosestPoint(point), point);
                if (after + 1e-4f < before) return false;
                if (after > sweepRadius) leaving.RemoveAt(i);
                else leaving[i] = (collider, Mathf.Max(before, after));
            }
            return true;
        }

        bool Leaving(Collider collider)
        {
            foreach (var item in leaving)
                if (item.collider == collider) return true;
            return false;
        }

        static bool SupportsClosestPoint(Collider collider) => collider is BoxCollider || collider is SphereCollider
            || collider is CapsuleCollider || collider is MeshCollider mesh && mesh.convex;

        bool Ignored(Collider collider) => collider == null || collider.attachedRigidbody == body
            || Physics.GetIgnoreLayerCollision(body.gameObject.layer, collider.gameObject.layer);

        static bool Grow<T>(ref T[] buffers)
        {
            System.Array.Resize(ref buffers, buffers.Length * 2);
            return true;
        }

        static Vector3 Level(Vector3 v) => Vector3.ProjectOnPlane(v, Vector3.up).normalized;
    }
}
