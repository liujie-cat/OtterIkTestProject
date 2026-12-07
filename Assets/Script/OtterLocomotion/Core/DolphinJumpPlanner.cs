using System;
using System.Collections.Generic;
using UnityEngine;

namespace OtterLocomotion
{
    /// <summary>
    /// Pure, deterministic planning for the chest path of a dolphin jump. The planner owns only SwimPath.Future:
    /// callers advance ordinary travel and record factual contact motion before asking for a replacement future.
    /// </summary>
    public sealed class DolphinJumpPlanner
    {
        const int ApexIntegrationSteps = 512;
        const int ConnectorArcSteps = 2048;

        readonly DolphinJumpSettings sourceSettings;
        readonly float bodyLength;
        readonly float dolphinPhase;

        DolphinJumpSettings settings;
        Vector3 baseHeading;
        float beginTravelled;
        float apexPitch;
        float steeringAngle;
        bool begun;

        public DolphinJumpPlanner(DolphinJumpSettings settings, float bodyLength, float dolphinPhase)
        {
            sourceSettings = settings ?? throw new ArgumentNullException(nameof(settings));
            this.bodyLength = bodyLength;
            this.dolphinPhase = dolphinPhase;
        }

        /// <summary>Distance from jump start at which the chest reaches its one normal apex.</summary>
        public float ApexS { get; private set; }
        /// <summary>World-space chest height at the normal apex.</summary>
        public float ApexHeight { get; private set; }
        public float LaunchEnd { get; private set; }
        public float AirborneEnd { get; private set; }
        public float ReentryEnd { get; private set; }
        public float RecoveryEnd { get; private set; }
        /// <summary>Distance from jump start at which a collision connector reaches its safe entry.</summary>
        public float CollisionConnectorEnd { get; private set; }
        public Vector3 SteeringHeading { get; private set; }
        public bool ApexAbandoned { get; private set; }
        /// <summary>The dolphin-wave phase captured for the jump.</summary>
        public float DolphinPhase => dolphinPhase;

        /// <summary>Begins a jump from the path's current position and frame. False means the requested apex is infeasible.</summary>
        public bool Begin(SwimPath path)
        {
            if (path == null) throw new ArgumentNullException(nameof(path));
            if (bodyLength <= 1e-4f || float.IsNaN(bodyLength) || float.IsInfinity(bodyLength)) return false;

            settings = sourceSettings.Sanitized();
            float launch = settings.launchLengthBL * bodyLength;
            float airborne = settings.airborneLengthBL * bodyLength;
            float entryAngle = settings.reentryAngleDeg * Mathf.Deg2Rad;

            LaunchEnd = launch;
            ApexS = launch + 0.5f * airborne;
            AirborneEnd = launch + airborne;
            float reentryLength = settings.reentryDepthBL * bodyLength / Mathf.Max(0.1f, Mathf.Sin(entryAngle));
            ReentryEnd = AirborneEnd + reentryLength;
            RecoveryEnd = ReentryEnd + settings.recoveryLengthBL * bodyLength;

            if (!SolveApexPitch(out apexPitch)) return false;
            if (!NormalCurvatureFits(apexPitch)) return false;

            beginTravelled = path.Travelled;
            ApexHeight = path.Present.position.y + settings.apexHeightBL * bodyLength;
            baseHeading = Horizontal(path.Present.Ahead, path.Present.frame * Vector3.up);
            SteeringHeading = baseHeading;
            steeringAngle = 0f;
            CollisionConnectorEnd = 0f;
            ApexAbandoned = false;
            begun = true;
            BuildNormalFuture(path);
            return path.Future.Count > 0;
        }

        /// <summary>Accepts a rate- and angle-limited horizontal heading and replaces only the untravelled future.</summary>
        public void Steer(SwimPath path, Vector3 requestedHeading, float fixedDeltaTime)
        {
            RequireBegun(path);
            Vector3 requested = Horizontal(requestedHeading, SteeringHeading);
            float requestedAngle = Mathf.Clamp(
                Vector3.SignedAngle(baseHeading, requested, Vector3.up),
                -settings.steerAngleDeg,
                settings.steerAngleDeg);
            float by = settings.steerRateDeg * Mathf.Max(0f, fixedDeltaTime);
            steeringAngle = Mathf.MoveTowardsAngle(steeringAngle, requestedAngle, by);
            steeringAngle = Mathf.Clamp(steeringAngle, -settings.steerAngleDeg, settings.steerAngleDeg);
            SteeringHeading = Quaternion.AngleAxis(steeringAngle, Vector3.up) * baseHeading;
            if (!ApexAbandoned) BuildNormalFuture(path);
        }

        /// <summary>
        /// Replaces stale collision future from the caller-recorded actual Present with a curvature-limited connector
        /// to a supplied safe entry, followed by reentry and recovery.
        /// </summary>
        public void RejoinAfterCollision(SwimPath path, PathPoint safeEntry)
        {
            RequireBegun(path);
            BuildSafeEntryFuture(path, safeEntry, true);
        }

        /// <summary>Abandons an unvisited apex and replaces the remaining future with an earlier safe entry.</summary>
        public void ShortenForSafeEntry(SwimPath path, PathPoint safeEntry)
        {
            RequireBegun(path);
            BuildSafeEntryFuture(path, safeEntry, false);
        }

        /// <summary>The path-owned stage at a cumulative distance from Begin.</summary>
        public DolphinJumpStage StageAt(float travelled)
        {
            if (travelled < LaunchEnd) return DolphinJumpStage.Launch;
            if (travelled < AirborneEnd) return DolphinJumpStage.Airborne;
            if (travelled < ReentryEnd) return DolphinJumpStage.Reentry;
            return DolphinJumpStage.Recovery;
        }

        void BuildNormalFuture(SwimPath path)
        {
            float at = path.Travelled - beginTravelled;
            float left = RecoveryEnd - at;
            if (left <= 1e-6f)
            {
                path.ReplaceFuture(Array.Empty<PathPoint>());
                return;
            }

            float yawFrom = Vector3.SignedAngle(baseHeading, Horizontal(path.Present.Ahead, baseHeading), Vector3.up);
            float lookAhead = settings.steerLookAheadBL * bodyLength;
            float yawChange = Mathf.DeltaAngle(yawFrom, steeringAngle) * Mathf.Deg2Rad;
            float yawLength = Mathf.Max(
                0.5f * bodyLength,
                3.75f * Mathf.Abs(yawChange) * settings.minRadiusBL * bodyLength);
            var targets = Targets(path, left,
                LaunchEnd - at, ApexS - at, AirborneEnd - at, ReentryEnd - at, RecoveryEnd - at);
            var points = new List<PathPoint>(targets.Count);
            Vector3 position = path.Present.position;
            Quaternion previousFrame = path.Present.frame;
            float previous = 0f;

            for (int i = 0; i < targets.Count; i++)
            {
                float s = targets[i];
                position += IntegrateNormal(
                    at + previous, at + s, previous, s,
                    yawFrom, yawChange, lookAhead, yawLength);
                float absolute = at + s;
                NormalWay(absolute, s, yawFrom, yawChange, lookAhead, yawLength,
                    out Vector3 tangent, out Vector3 bend);
                Quaternion frame = PathPoint.Facing(tangent, false, previousFrame);
                if (Mathf.Abs(absolute - ApexS) < 1e-5f) position.y = ApexHeight;
                points.Add(new PathPoint
                {
                    s = s,
                    position = position,
                    frame = frame,
                    turn = Vector3.Cross(tangent, bend),
                    turnChange = NormalTurnChange(absolute, s, yawFrom, yawChange, lookAhead, yawLength),
                    weight = path.Present.weight,
                    roll = path.Present.roll,
                });
                previous = s;
                previousFrame = frame;
            }
            path.ReplaceFuture(points);
        }

        void BuildSafeEntryFuture(SwimPath path, PathPoint safeEntry, bool collision)
        {
            float at = path.Travelled - beginTravelled;
            float curvatureLimit = 1f / (settings.minRadiusBL * bodyLength);
            float minimum = collision ? settings.rejoinLengthBL * bodyLength : 0f;
            PathPoint connectorStart = path.Present;
            if (collision && path.Past.Count > 0)
                connectorStart.turn = SeamTurn(path.Past[path.Past.Count - 1], connectorStart);
            ConnectorCurve connector = ConnectorCurve.Create(connectorStart, safeEntry, curvatureLimit, minimum);
            float connectorLength = connector.Length;
            float entryPitch = Mathf.Asin(Mathf.Clamp(safeEntry.Ahead.y, -1f, 1f));
            float reentryLength = settings.reentryDepthBL * bodyLength
                / Mathf.Max(0.1f, Mathf.Abs(Mathf.Sin(entryPitch)));
            float recoveryLength = settings.recoveryLengthBL * bodyLength;
            float total = connectorLength + reentryLength + recoveryLength;

            AirborneEnd = at + connectorLength;
            if (LaunchEnd >= AirborneEnd)
                LaunchEnd = Mathf.Max(1e-4f, 0.5f * AirborneEnd);
            ReentryEnd = AirborneEnd + reentryLength;
            RecoveryEnd = ReentryEnd + recoveryLength;
            CollisionConnectorEnd = collision ? AirborneEnd : 0f;
            ApexAbandoned = at < ApexS;

            var targets = Targets(path, total, connectorLength, connectorLength + reentryLength, total);
            var points = new List<PathPoint>(targets.Count);
            Vector3 position = path.Present.position;
            Quaternion previousFrame = path.Present.frame;
            float previous = 0f;
            Vector3 entryHeading = Horizontal(safeEntry.Ahead, baseHeading);

            for (int i = 0; i < targets.Count; i++)
            {
                float s = targets[i];
                Vector3 tangent, bend;
                Quaternion frame;
                float weight;
                if (s <= connectorLength + 1e-6f)
                {
                    connector.AtDistance(Mathf.Min(s, connectorLength), out position, out tangent, out bend);
                    frame = PathPoint.Facing(tangent, false, previousFrame);
                    weight = Mathf.Lerp(path.Present.weight, safeEntry.weight, Screw.Ease(s / connectorLength));
                    if (Mathf.Abs(s - connectorLength) < 1e-5f)
                    {
                        position = safeEntry.position;
                        tangent = safeEntry.Ahead;
                        frame = safeEntry.frame;
                        bend = Vector3.Cross(safeEntry.turn, tangent);
                        weight = safeEntry.weight;
                    }
                }
                else
                {
                    float from = Mathf.Max(previous, connectorLength) - connectorLength;
                    float to = s - connectorLength;
                    position += IntegrateRecovery(from, to, entryHeading, entryPitch, reentryLength, recoveryLength);
                    RecoveryWay(to, entryHeading, entryPitch, reentryLength, recoveryLength, out tangent, out bend);
                    frame = PathPoint.Facing(tangent, false, previousFrame);
                    weight = safeEntry.weight;
                }
                points.Add(new PathPoint
                {
                    s = s,
                    position = position,
                    frame = frame,
                    turn = Vector3.Cross(tangent, bend),
                    turnChange = Vector3.zero,
                    weight = weight,
                    roll = path.Present.roll,
                });
                previous = s;
                previousFrame = frame;
            }
            path.ReplaceFuture(points);
        }

        Vector3 IntegrateNormal(float absoluteFrom, float absoluteTo, float futureFrom, float futureTo,
            float yawFrom, float yawChange, float lookAhead, float yawLength)
        {
            float absoluteMiddle = 0.5f * (absoluteFrom + absoluteTo);
            float futureMiddle = 0.5f * (futureFrom + futureTo);
            NormalWay(absoluteFrom, futureFrom, yawFrom, yawChange, lookAhead, yawLength, out Vector3 a, out _);
            NormalWay(absoluteMiddle, futureMiddle, yawFrom, yawChange, lookAhead, yawLength, out Vector3 m, out _);
            NormalWay(absoluteTo, futureTo, yawFrom, yawChange, lookAhead, yawLength, out Vector3 b, out _);
            return (absoluteTo - absoluteFrom) / 6f * (a + 4f * m + b);
        }

        void NormalWay(float absolute, float fromPresent, float yawFrom, float yawChange, float lookAhead, float yawLength,
            out Vector3 tangent, out Vector3 bend)
        {
            PitchAt(absolute, out float pitch, out float pitchRate);
            float u = Mathf.Clamp01((fromPresent - lookAhead) / yawLength);
            float yaw = (yawFrom * Mathf.Deg2Rad) + yawChange * Screw.Ease(u);
            float yawRate = fromPresent > lookAhead && fromPresent < lookAhead + yawLength
                ? yawChange / yawLength * EaseSlope(u)
                : 0f;
            Vector3 heading = Quaternion.AngleAxis(yaw * Mathf.Rad2Deg, Vector3.up) * baseHeading;
            Vector3 right = Vector3.Cross(Vector3.up, heading);
            float sin = Mathf.Sin(pitch), cos = Mathf.Cos(pitch);
            tangent = cos * heading + sin * Vector3.up;
            bend = pitchRate * (-sin * heading + cos * Vector3.up) + cos * yawRate * right;
        }

        Vector3 NormalTurnChange(float absolute, float fromPresent, float yawFrom, float yawChange, float lookAhead, float yawLength)
        {
            float h = Mathf.Min(1e-3f, 0.001f * bodyLength);
            NormalWay(Mathf.Max(0f, absolute - h), Mathf.Max(0f, fromPresent - h),
                yawFrom, yawChange, lookAhead, yawLength, out Vector3 ta, out Vector3 ba);
            NormalWay(absolute + h, fromPresent + h,
                yawFrom, yawChange, lookAhead, yawLength, out Vector3 tb, out Vector3 bb);
            return (Vector3.Cross(tb, bb) - Vector3.Cross(ta, ba)) / (2f * h);
        }

        Vector3 IntegrateRecovery(float from, float to, Vector3 heading, float entryPitch, float reentryLength, float recoveryLength)
        {
            float middle = 0.5f * (from + to);
            RecoveryWay(from, heading, entryPitch, reentryLength, recoveryLength, out Vector3 a, out _);
            RecoveryWay(middle, heading, entryPitch, reentryLength, recoveryLength, out Vector3 m, out _);
            RecoveryWay(to, heading, entryPitch, reentryLength, recoveryLength, out Vector3 b, out _);
            return (to - from) / 6f * (a + 4f * m + b);
        }

        static void RecoveryWay(float s, Vector3 heading, float entryPitch, float reentryLength, float recoveryLength,
            out Vector3 tangent, out Vector3 bend)
        {
            float pitch = entryPitch, rate = 0f;
            if (s > reentryLength)
            {
                float u = Mathf.Clamp01((s - reentryLength) / recoveryLength);
                pitch = entryPitch * (1f - Screw.Ease(u));
                if (u < 1f) rate = -entryPitch / recoveryLength * EaseSlope(u);
            }
            float sin = Mathf.Sin(pitch), cos = Mathf.Cos(pitch);
            tangent = cos * heading + sin * Vector3.up;
            bend = rate * (-sin * heading + cos * Vector3.up);
        }

        void PitchAt(float s, out float pitch, out float rate)
        {
            float entry = settings.reentryAngleDeg * Mathf.Deg2Rad;
            if (s <= ApexS)
            {
                float u = Mathf.Clamp01(s / ApexS);
                float one = 1f - u;
                pitch = apexPitch * (16f * u * u * one * one);
                rate = apexPitch * (32f * u * one * (1f - 2f * u)) / ApexS;
                return;
            }
            if (s <= AirborneEnd)
            {
                float length = AirborneEnd - ApexS;
                float u = Mathf.Clamp01((s - ApexS) / length);
                pitch = -entry * Screw.Ease(u);
                rate = u < 1f ? -entry / length * EaseSlope(u) : 0f;
                return;
            }
            if (s <= ReentryEnd)
            {
                pitch = -entry;
                rate = 0f;
                return;
            }
            float recovery = RecoveryEnd - ReentryEnd;
            float v = Mathf.Clamp01((s - ReentryEnd) / recovery);
            pitch = -entry * (1f - Screw.Ease(v));
            rate = v < 1f ? entry / recovery * EaseSlope(v) : 0f;
        }

        bool SolveApexPitch(out float result)
        {
            float apexBL = ApexS / bodyLength;
            float target = settings.apexHeightBL;
            const float BumpSlope = 3.0793f;
            float curvatureMaximum = apexBL / (BumpSlope * settings.minRadiusBL);
            float high = Mathf.Min(85f * Mathf.Deg2Rad, curvatureMaximum);
            if (ApexRiseBL(high, apexBL) < target)
            {
                result = 0f;
                return false;
            }
            float low = 0f;
            for (int i = 0; i < 40; i++)
            {
                float middle = 0.5f * (low + high);
                if (ApexRiseBL(middle, apexBL) < target) low = middle;
                else high = middle;
            }
            result = 0.5f * (low + high);
            return true;
        }

        bool NormalCurvatureFits(float pitch)
        {
            float limitBL = 1f / settings.minRadiusBL;
            float apexBL = ApexS / bodyLength;
            float airborneAfterApexBL = (AirborneEnd - ApexS) / bodyLength;
            float recoveryBL = (RecoveryEnd - ReentryEnd) / bodyLength;
            float entry = settings.reentryAngleDeg * Mathf.Deg2Rad;
            return 3.0793f * pitch / apexBL <= limitBL + 1e-4f
                && 1.875f * entry / airborneAfterApexBL <= limitBL + 1e-4f
                && 1.875f * entry / recoveryBL <= limitBL + 1e-4f;
        }

        static float ApexRiseBL(float amplitude, float apexBL)
        {
            float sum = 0f;
            float h = 1f / ApexIntegrationSteps;
            for (int i = 0; i <= ApexIntegrationSteps; i++)
            {
                float u = i * h, one = 1f - u;
                float bump = 16f * u * u * one * one;
                float value = Mathf.Sin(amplitude * bump);
                sum += (i == 0 || i == ApexIntegrationSteps) ? value : (i & 1) == 0 ? 2f * value : 4f * value;
            }
            return apexBL * h / 3f * sum;
        }

        static float EaseSlope(float u) => 30f * u * u * (1f - u) * (1f - u);

        static List<float> Targets(SwimPath path, float length, params float[] specials)
        {
            var targets = new List<float>(Mathf.CeilToInt(length / SwimPath.Spacing) + specials.Length + 1);
            for (float s = path.NextSampleDistance; s < length - 1e-6f; s += SwimPath.Spacing)
                targets.Add(s);
            for (int i = 0; i < specials.Length; i++)
                if (specials[i] > 1e-6f && specials[i] <= length + 1e-5f) targets.Add(Mathf.Min(length, specials[i]));
            targets.Add(length);
            targets.Sort();
            for (int i = targets.Count - 1; i > 0; i--)
                if (Mathf.Abs(targets[i] - targets[i - 1]) < 1e-6f) targets.RemoveAt(i);
            return targets;
        }

        static Vector3 Horizontal(Vector3 value, Vector3 fallback)
        {
            Vector3 horizontal = Vector3.ProjectOnPlane(value, Vector3.up);
            if (horizontal.sqrMagnitude < 1e-8f)
                horizontal = Vector3.ProjectOnPlane(fallback, Vector3.up);
            return horizontal.sqrMagnitude > 1e-8f ? horizontal.normalized : Vector3.forward;
        }

        static Vector3 SeamTurn(PathPoint before, PathPoint present)
        {
            float distance = Vector3.Distance(before.position, present.position);
            if (distance < 1e-7f) return present.turn;
            Vector3 axis = Vector3.Cross(before.Ahead, present.Ahead);
            float angle = Mathf.Atan2(axis.magnitude, Vector3.Dot(before.Ahead, present.Ahead));
            return axis.sqrMagnitude > 1e-12f ? axis.normalized * (angle / distance) : Vector3.zero;
        }

        void RequireBegun(SwimPath path)
        {
            if (!begun) throw new InvalidOperationException("Begin must succeed before replanning a dolphin jump.");
            if (path == null) throw new ArgumentNullException(nameof(path));
        }

        sealed class ConnectorCurve
        {
            readonly Vector3[] control;
            readonly float[] arc;

            ConnectorCurve(Vector3[] control)
            {
                this.control = control;
                arc = new float[ConnectorArcSteps + 1];
                Vector3 previous = Evaluate(0f);
                for (int i = 1; i <= ConnectorArcSteps; i++)
                {
                    Vector3 position = Evaluate(i / (float)ConnectorArcSteps);
                    arc[i] = arc[i - 1] + Vector3.Distance(previous, position);
                    previous = position;
                }
            }

            public float Length => arc[arc.Length - 1];

            public static ConnectorCurve Create(PathPoint from, PathPoint to, float curvatureLimit, float minimumLength)
            {
                float chord = Vector3.Distance(from.position, to.position);
                if (chord < 1e-4f) throw new ArgumentException("Safe entry must be ahead of Present.", nameof(to));
                ConnectorCurve best = null;
                float bestCurvature = float.PositiveInfinity;
                for (int i = 0; i < 18; i++)
                {
                    float handle = chord * (0.16f + 0.035f * i);
                    ConnectorCurve candidate = new ConnectorCurve(Controls(from, to, handle));
                    float curvature = candidate.MaxCurvature();
                    if (candidate.Monotonic(to.position - from.position)
                        && candidate.Length + 1e-5f >= minimumLength
                        && curvature < bestCurvature)
                    {
                        best = candidate;
                        bestCurvature = curvature;
                    }
                    if (best != null && bestCurvature <= curvatureLimit * 0.98f) break;
                }
                if (best == null)
                    best = new ConnectorCurve(Controls(from, to, chord * 0.2f));
                return best;
            }

            public void AtDistance(float distance, out Vector3 position, out Vector3 tangent, out Vector3 bend)
            {
                if (distance <= 0f)
                {
                    Way(0f, out position, out tangent, out bend);
                    return;
                }
                if (distance >= Length)
                {
                    Way(1f, out position, out tangent, out bend);
                    return;
                }
                int lo = 0, hi = arc.Length - 1;
                while (lo + 1 < hi)
                {
                    int middle = (lo + hi) >> 1;
                    if (arc[middle] < distance) lo = middle;
                    else hi = middle;
                }
                float share = (distance - arc[lo]) / Mathf.Max(1e-9f, arc[hi] - arc[lo]);
                Way((lo + share) / ConnectorArcSteps, out position, out tangent, out bend);
            }

            static Vector3[] Controls(PathPoint from, PathPoint to, float handle)
            {
                Vector3 startTangent = from.Ahead.normalized;
                Vector3 endTangent = to.Ahead.normalized;
                Vector3 startBend = Vector3.Cross(from.turn, startTangent);
                Vector3 endBend = Vector3.Cross(to.turn, endTangent);
                float speed = 5f * handle;
                float curvatureControl = speed * speed / 20f;
                var c = new Vector3[6];
                c[0] = from.position;
                c[1] = c[0] + handle * startTangent;
                c[2] = 2f * c[1] - c[0] + curvatureControl * startBend;
                c[5] = to.position;
                c[4] = c[5] - handle * endTangent;
                c[3] = 2f * c[4] - c[5] + curvatureControl * endBend;
                return c;
            }

            bool Monotonic(Vector3 displacement)
            {
                Vector3 along = displacement.normalized;
                for (int i = 0; i <= 64; i++)
                    if (Vector3.Dot(First(i / 64f), along) < -1e-5f) return false;
                return true;
            }

            float MaxCurvature()
            {
                float result = 0f;
                for (int i = 0; i <= 256; i++)
                {
                    float t = i / 256f;
                    Vector3 first = First(t);
                    float speed = first.magnitude;
                    if (speed < 1e-6f) return float.PositiveInfinity;
                    result = Mathf.Max(result, Vector3.Cross(first, Second(t)).magnitude / (speed * speed * speed));
                }
                return result;
            }

            void Way(float t, out Vector3 position, out Vector3 tangent, out Vector3 bend)
            {
                position = Evaluate(t);
                Vector3 first = First(t);
                float speed = Mathf.Max(1e-7f, first.magnitude);
                tangent = first / speed;
                Vector3 acceleration = Second(t);
                bend = (acceleration - tangent * Vector3.Dot(tangent, acceleration)) / (speed * speed);
            }

            Vector3 Evaluate(float t)
            {
                float u = 1f - t;
                return u * u * u * u * u * control[0]
                    + 5f * u * u * u * u * t * control[1]
                    + 10f * u * u * u * t * t * control[2]
                    + 10f * u * u * t * t * t * control[3]
                    + 5f * u * t * t * t * t * control[4]
                    + t * t * t * t * t * control[5];
            }

            Vector3 First(float t)
            {
                float u = 1f - t;
                return 5f * (u * u * u * u * (control[1] - control[0])
                    + 4f * u * u * u * t * (control[2] - control[1])
                    + 6f * u * u * t * t * (control[3] - control[2])
                    + 4f * u * t * t * t * (control[4] - control[3])
                    + t * t * t * t * (control[5] - control[4]));
            }

            Vector3 Second(float t)
            {
                float u = 1f - t;
                return 20f * (u * u * u * (control[2] - 2f * control[1] + control[0])
                    + 3f * u * u * t * (control[3] - 2f * control[2] + control[1])
                    + 3f * u * t * t * (control[4] - 2f * control[3] + control[2])
                    + t * t * t * (control[5] - 2f * control[4] + control[3]));
            }
        }
    }
}
