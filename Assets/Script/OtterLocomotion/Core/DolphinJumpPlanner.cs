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
        const int ConnectorArcSteps = 512;
        const float KnotMergeDistance = 1e-4f;
        const float PlannerSpacing = 0.5f * SwimPath.Spacing;

        readonly DolphinJumpSettings sourceSettings;
        readonly float bodyLength;
        readonly float dolphinPhase;
        readonly List<StageInterval> stageHistory = new List<StageInterval>();

        DolphinJumpSettings settings;
        Vector3 baseHeading;
        Vector3 beginPosition;
        float beginTravelled;
        float apexPitch, initialPitch, initialPitchRate;
        float recoveryLift;
        float recoveryTargetHeight;
        float steeringAngle;
        float activeRouteFrom;
        DolphinJumpStage activeRouteFloor;
        ConnectorCurve customRecovery;
        PathPoint unsteeredRecoveryTarget;
        bool begun, alternateRoute, usesCustomRecovery;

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
        /// <summary>The surface-track point and frame the recovery curve ends on.</summary>
        public PathPoint RecoveryTarget { get; private set; }
        /// <summary>Collision geometry is planned here; world-clearance validation remains the coordinator's job.</summary>
        public bool RequiresCollisionClearanceCheck => true;
        /// <summary>The dolphin-wave phase captured for the jump.</summary>
        public float DolphinPhase => dolphinPhase;

        /// <summary>Begins a jump with recovery returning to a level point on the launch-height track.</summary>
        public bool Begin(SwimPath path) => Begin(path, default, false);

        /// <summary>Begins a jump ending exactly on a caller-supplied dolphin-phase recovery point.</summary>
        public bool Begin(SwimPath path, PathPoint recoveryTarget) => Begin(path, recoveryTarget, true);

        bool Begin(SwimPath path, PathPoint suppliedRecoveryTarget, bool hasRecoveryTarget)
        {
            if (path == null) throw new ArgumentNullException(nameof(path));
            if (bodyLength <= 1e-4f || float.IsNaN(bodyLength) || float.IsInfinity(bodyLength)) return false;
            PathPoint start = path.Present;

            settings = sourceSettings.Sanitized();
            float curvatureLimit = 1f / (settings.minRadiusBL * bodyLength);
            if (start.Curvature > curvatureLimit * 0.98f) return false;
            beginPosition = start.position;
            baseHeading = Horizontal(start.Ahead, start.frame * Vector3.up);
            initialPitch = Mathf.Asin(Mathf.Clamp(start.Ahead.y, -1f, 1f));
            Vector3 pitchNormal = -Mathf.Sin(initialPitch) * baseHeading + Mathf.Cos(initialPitch) * Vector3.up;
            initialPitchRate = Vector3.Dot(Vector3.Cross(start.turn, start.Ahead), pitchNormal);
            float launch = settings.launchLengthBL * bodyLength;
            float airborne = settings.airborneLengthBL * bodyLength;
            float entryAngle = settings.reentryAngleDeg * Mathf.Deg2Rad;

            LaunchEnd = launch;
            ApexS = launch + 0.5f * airborne;
            AirborneEnd = launch + airborne;
            float reentryLength = settings.reentryDepthBL * bodyLength / Mathf.Sin(entryAngle);
            ReentryEnd = AirborneEnd + reentryLength;

            if (!SolveApexPitch(out apexPitch)) return false;
            recoveryTargetHeight = start.position.y;
            float heightAtRecovery = recoveryTargetHeight + settings.apexHeightBL * bodyLength
                + AirborneDescent(entryAngle, AirborneEnd - ApexS)
                + Mathf.Sin(-entryAngle) * reentryLength;
            float recoveryLength = settings.recoveryLengthBL * bodyLength;
            bool recoverySolved = false;
            for (int attempt = 0; attempt < 12 && !recoverySolved; attempt++)
            {
                RecoveryEnd = ReentryEnd + recoveryLength;
                recoverySolved = TrySolveRecovery(
                    -entryAngle, recoveryLength, recoveryTargetHeight - heightAtRecovery, out recoveryLift);
                if (!recoverySolved) recoveryLength *= 1.25f;
            }
            if (!recoverySolved) return false;
            if (!NormalCurvatureFits()) return false;

            beginTravelled = path.Travelled;
            ApexHeight = start.position.y + settings.apexHeightBL * bodyLength;
            SteeringHeading = baseHeading;
            steeringAngle = 0f;
            CollisionConnectorEnd = 0f;
            ApexAbandoned = false;
            alternateRoute = false;
            customRecovery = null;
            usesCustomRecovery = hasRecoveryTarget;
            stageHistory.Clear();
            activeRouteFrom = 0f;
            activeRouteFloor = DolphinJumpStage.Launch;
            if (hasRecoveryTarget)
            {
                PathPoint recoveryStart = RecoveryStart(start);
                if (!ConnectorCurve.TryCreate(recoveryStart, suppliedRecoveryTarget, curvatureLimit,
                    settings.recoveryLengthBL * bodyLength, out customRecovery))
                    return false;
                RecoveryEnd = ReentryEnd + customRecovery.Length;
                unsteeredRecoveryTarget = suppliedRecoveryTarget;
                RecoveryTarget = suppliedRecoveryTarget;
            }
            begun = true;
            if (!BuildNormalFuture(path))
            {
                begun = false;
                return false;
            }
            if (!hasRecoveryTarget) RecoveryTarget = path.Sample(RecoveryEnd);
            return path.Future.Count > 0;
        }

        /// <summary>Accepts a rate- and angle-limited horizontal heading and replaces only the untravelled future.</summary>
        public bool Steer(SwimPath path, Vector3 requestedHeading, float fixedDeltaTime)
        {
            RequireBegun(path);
            if (alternateRoute) return false;
            Vector3 requested = Horizontal(requestedHeading, SteeringHeading);
            float requestedAngle = Mathf.Clamp(
                Vector3.SignedAngle(baseHeading, requested, Vector3.up),
                -settings.steerAngleDeg,
                settings.steerAngleDeg);
            float by = settings.steerRateDeg * Mathf.Max(0f, fixedDeltaTime);
            float accepted = Mathf.MoveTowardsAngle(steeringAngle, requestedAngle, by);
            accepted = Mathf.Clamp(accepted, -settings.steerAngleDeg, settings.steerAngleDeg);
            if (Mathf.Abs(Mathf.DeltaAngle(steeringAngle, accepted)) < 1e-6f) return true;

            float at = path.Travelled - beginTravelled;
            float left = RecoveryEnd - at;
            if (!TryYawPlan(path, at, left, accepted, out _, out _, out _, out float lookAhead, out float yawLength)
                || left + 1e-6f < lookAhead + yawLength)
                return false;

            float oldAngle = steeringAngle;
            Vector3 oldHeading = SteeringHeading;
            ConnectorCurve oldRecovery = customRecovery;
            PathPoint oldTarget = RecoveryTarget;
            float oldRecoveryEnd = RecoveryEnd;
            steeringAngle = accepted;
            SteeringHeading = Quaternion.AngleAxis(steeringAngle, Vector3.up) * baseHeading;
            if (usesCustomRecovery && !TryRetargetCustomRecovery(path, accepted))
            {
                steeringAngle = oldAngle;
                SteeringHeading = oldHeading;
                customRecovery = oldRecovery;
                RecoveryTarget = oldTarget;
                RecoveryEnd = oldRecoveryEnd;
                return false;
            }
            if (!ApexAbandoned && BuildNormalFuture(path)) return true;

            steeringAngle = oldAngle;
            SteeringHeading = oldHeading;
            customRecovery = oldRecovery;
            RecoveryTarget = oldTarget;
            RecoveryEnd = oldRecoveryEnd;
            return false;
        }

        /// <summary>
        /// Limits one requested path advance to the next exact apex or stage knot. The caller advances the returned
        /// distance and may call again in the same fixed step with any remainder.
        /// </summary>
        public float ClampAdvance(SwimPath path, float requestedDistance)
        {
            float[] steps = SplitAdvance(path, requestedDistance);
            return steps.Length > 0 ? steps[0] : 0f;
        }

        /// <summary>
        /// Splits one fixed-step distance budget at every exact apex/stage knot. Advancing every returned positive
        /// substep, in order, consumes the original budget without dropping its remainder.
        /// </summary>
        public float[] SplitAdvance(SwimPath path, float distanceBudget)
        {
            RequireBegun(path);
            if (distanceBudget <= 0f) return Array.Empty<float>();
            float at = path.Travelled - beginTravelled;
            float remaining = distanceBudget;
            var result = new List<float>(6);
            float[] knots = ApexAbandoned
                ? new[] { LaunchEnd, AirborneEnd, ReentryEnd, RecoveryEnd }
                : new[] { LaunchEnd, ApexS, AirborneEnd, ReentryEnd, RecoveryEnd };
            for (int i = 0; i < knots.Length; i++)
            {
                float toKnot = knots[i] - at;
                if (toKnot <= 1e-8f || toKnot >= remaining - 1e-8f) continue;
                result.Add(toKnot);
                at += toKnot;
                remaining -= toKnot;
            }
            if (remaining > 0f) result.Add(distanceBudget - Sum(result));
            return result.ToArray();
        }

        /// <summary>
        /// Replaces stale collision future from the caller-recorded actual Present with a curvature-limited connector
        /// to a supplied safe entry, followed by reentry and recovery. False leaves path and planner state unchanged.
        /// </summary>
        public bool TryRejoinAfterCollision(SwimPath path, PathPoint safeEntry)
        {
            RequireBegun(path);
            return TryBuildSafeEntryFuture(path, safeEntry, true);
        }

        /// <summary>
        /// Tries to abandon an unvisited apex and replace the remaining future with an earlier safe entry. False
        /// leaves path and planner state unchanged.
        /// </summary>
        public bool TryShortenForSafeEntry(SwimPath path, PathPoint safeEntry)
        {
            RequireBegun(path);
            return TryBuildSafeEntryFuture(path, safeEntry, false);
        }

        /// <summary>The path-owned stage at a cumulative distance from Begin.</summary>
        public DolphinJumpStage StageAt(float travelled)
        {
            for (int i = 0; i < stageHistory.Count; i++)
            {
                StageInterval interval = stageHistory[i];
                if (travelled >= interval.from && travelled < interval.to)
                    return StageAt(travelled, interval.launchEnd, interval.airborneEnd,
                        interval.reentryEnd, interval.floor);
            }
            return StageAt(travelled, LaunchEnd, AirborneEnd, ReentryEnd, activeRouteFloor);
        }

        static DolphinJumpStage StageAt(float travelled, float launchEnd, float airborneEnd, float reentryEnd,
            DolphinJumpStage floor = DolphinJumpStage.Launch)
        {
            DolphinJumpStage stage;
            if (travelled < launchEnd) stage = DolphinJumpStage.Launch;
            else if (travelled < airborneEnd) stage = DolphinJumpStage.Airborne;
            else if (travelled < reentryEnd) stage = DolphinJumpStage.Reentry;
            else stage = DolphinJumpStage.Recovery;
            return stage < floor ? floor : stage;
        }

        bool BuildNormalFuture(SwimPath path)
        {
            float at = path.Travelled - beginTravelled;
            float left = RecoveryEnd - at;
            if (left <= 1e-6f)
            {
                path.ReplaceFuture(Array.Empty<PathPoint>());
                return true;
            }

            float curvatureLimit = 1f / (settings.minRadiusBL * bodyLength);
            if (!TryYawPlan(path, at, left, steeringAngle,
                out float yawFrom, out float yawRateFrom, out float yawChange, out float lookAhead, out float yawLength))
                return false;
            var targets = Targets(path, left,
                LaunchEnd - at, ApexS - at, AirborneEnd - at, ReentryEnd - at, RecoveryEnd - at);
            var points = new List<PathPoint>(targets.Count);
            Vector3 position = path.Present.position;
            Quaternion previousFrame = path.Present.frame;
            float previous = 0f;

            for (int i = 0; i < targets.Count; i++)
            {
                float s = targets[i];
                float absolute = at + s;
                Vector3 tangent, bend;
                Quaternion frame;
                Vector3 turn;
                if (usesCustomRecovery && absolute > ReentryEnd + 1e-6f)
                {
                    customRecovery.AtDistance(absolute - ReentryEnd, out position, out tangent, out bend);
                    frame = PathPoint.Facing(tangent, false, previousFrame);
                    turn = Vector3.Cross(tangent, bend);
                    if (Mathf.Abs(absolute - RecoveryEnd) < 1e-5f)
                    {
                        position = RecoveryTarget.position;
                        frame = RecoveryTarget.frame;
                        tangent = RecoveryTarget.Ahead;
                        turn = RecoveryTarget.turn;
                    }
                }
                else
                {
                    position += IntegrateNormal(
                        at + previous, at + s, previous, s,
                        yawFrom, yawRateFrom, yawChange, lookAhead, yawLength);
                    NormalWay(absolute, s, yawFrom, yawRateFrom, yawChange, lookAhead, yawLength,
                        out tangent, out bend);
                    frame = PathPoint.Facing(tangent, false, previousFrame);
                    turn = Vector3.Cross(tangent, bend);
                }
                points.Add(new PathPoint
                {
                    s = s,
                    position = position,
                    frame = frame,
                    turn = turn,
                    turnChange = usesCustomRecovery && absolute > ReentryEnd
                        ? Vector3.zero
                        : NormalTurnChange(absolute, s, yawFrom, yawRateFrom, yawChange, lookAhead, yawLength),
                    weight = path.Present.weight,
                    roll = path.Present.roll,
                });
                previous = s;
                previousFrame = frame;
            }
            if (!GeneratedGeometryFits(path.Present, points, left, curvatureLimit)) return false;
            path.ReplaceFuture(points);
            return true;
        }

        bool TryYawPlan(SwimPath path, float at, float left, float candidateAngle,
            out float yawFrom, out float yawRateFrom, out float yawChange, out float lookAhead, out float yawLength)
        {
            yawFrom = Vector3.SignedAngle(
                baseHeading, Horizontal(path.Present.Ahead, baseHeading), Vector3.up);
            PathPoint steeringStart = path.Present;
            if (path.Past.Count > 0)
                steeringStart.turn = SeamTurn(path.Past[path.Past.Count - 1], steeringStart);
            yawRateFrom = YawRate(steeringStart);
            lookAhead = settings.steerLookAheadBL * bodyLength;
            yawChange = Mathf.DeltaAngle(yawFrom, candidateAngle) * Mathf.Deg2Rad;
            yawLength = Mathf.Max(
                0.5f * bodyLength,
                3.75f * Mathf.Abs(yawChange) * settings.minRadiusBL * bodyLength);
            float curvatureLimit = 1f / (settings.minRadiusBL * bodyLength);
            for (int attempt = 0; attempt < 16; attempt++)
            {
                if (CombinedCurvatureFits(
                    at, left, yawFrom, yawRateFrom, yawChange, lookAhead, yawLength, curvatureLimit))
                    return true;
                yawLength *= 1.5f;
            }
            return false;
        }

        bool TryRetargetCustomRecovery(SwimPath path, float acceptedAngle)
        {
            float at = path.Travelled - beginTravelled;
            if (at >= ReentryEnd - 1e-6f) return false;
            float left = RecoveryEnd - at;
            if (!TryYawPlan(path, at, left, acceptedAngle,
                out float yawFrom, out float yawRateFrom, out float yawChange,
                out float lookAhead, out float yawLength))
                return false;

            float toReentry = ReentryEnd - at;
            var targets = Targets(path, toReentry, toReentry);
            Vector3 position = path.Present.position;
            float previous = 0f;
            for (int i = 0; i < targets.Count; i++)
            {
                float next = targets[i];
                position += IntegrateNormal(
                    at + previous, at + next, previous, next,
                    yawFrom, yawRateFrom, yawChange, lookAhead, yawLength);
                previous = next;
            }
            NormalWay(ReentryEnd, toReentry, yawFrom, yawRateFrom, yawChange, lookAhead, yawLength,
                out Vector3 tangent, out Vector3 bend);
            PathPoint recoveryStart = new PathPoint
            {
                position = position,
                frame = PathPoint.Facing(tangent, false, path.Present.frame),
                turn = Vector3.Cross(tangent, bend),
                weight = path.Present.weight,
                roll = path.Present.roll,
            };
            Quaternion rotation = Quaternion.AngleAxis(acceptedAngle, Vector3.up);
            PathPoint target = unsteeredRecoveryTarget;
            target.position = beginPosition + rotation * (target.position - beginPosition);
            target.frame = rotation * target.frame;
            target.turn = rotation * target.turn;
            target.turnChange = rotation * target.turnChange;
            float curvatureLimit = 1f / (settings.minRadiusBL * bodyLength);
            if (!ConnectorCurve.TryCreate(recoveryStart, target, curvatureLimit,
                settings.recoveryLengthBL * bodyLength, out ConnectorCurve connector))
                return false;
            customRecovery = connector;
            RecoveryTarget = target;
            RecoveryEnd = ReentryEnd + connector.Length;
            return true;
        }

        bool TryBuildSafeEntryFuture(SwimPath path, PathPoint safeEntry, bool collision)
        {
            float at = path.Travelled - beginTravelled;
            DolphinJumpStage stageFloor = StageAt(at);
            float curvatureLimit = 1f / (settings.minRadiusBL * bodyLength);
            float minimum = collision ? settings.rejoinLengthBL * bodyLength : 0f;
            PathPoint connectorStart = path.Present;
            if (collision && path.Past.Count > 0)
                connectorStart.turn = SeamTurn(path.Past[path.Past.Count - 1], connectorStart);
            if (!ConnectorCurve.TryCreate(connectorStart, safeEntry, curvatureLimit, minimum, out ConnectorCurve connector))
                return false;
            float connectorLength = connector.Length;
            float entryPitch = Mathf.Asin(Mathf.Clamp(safeEntry.Ahead.y, -1f, 1f));
            float recoveryLength = settings.recoveryLengthBL * bodyLength;
            Vector3 entryHeading = Horizontal(safeEntry.Ahead, baseHeading);
            Vector3 entryRight = Vector3.Cross(Vector3.up, entryHeading);
            Vector3 entryBend = Vector3.Cross(safeEntry.turn, safeEntry.Ahead);
            Vector3 entryPitchNormal = -Mathf.Sin(entryPitch) * entryHeading
                + Mathf.Cos(entryPitch) * Vector3.up;
            float entryPitchRate = Vector3.Dot(entryBend, entryPitchNormal);
            float entryYawRate = Vector3.Dot(entryBend, entryRight)
                / Mathf.Max(0.1f, Mathf.Cos(entryPitch));
            if (!TrySolveReentryLength(entryPitch, entryPitchRate, settings.contactFrameBlendBL * bodyLength,
                settings.reentryDepthBL * bodyLength, out float reentryLength, out float entryTurnBlend))
                return false;
            float heightAtRecovery = safeEntry.position.y
                + ReentryRise(entryPitch, entryPitchRate, entryTurnBlend, reentryLength);
            float safeRecoveryLift = 0f;
            bool recoverySolved = false;
            for (int attempt = 0; attempt < 12 && !recoverySolved; attempt++)
            {
                recoverySolved = TrySolveRecovery(
                    entryPitch, recoveryLength, recoveryTargetHeight - heightAtRecovery, out safeRecoveryLift);
                if (!recoverySolved) recoveryLength *= 1.25f;
            }
            if (!recoverySolved) return false;
            float total = connectorLength + reentryLength + recoveryLength;

            float newAirborneEnd = at + connectorLength;
            float newLaunchEnd = LaunchEnd >= newAirborneEnd ? Mathf.Max(1e-4f, 0.5f * newAirborneEnd) : LaunchEnd;
            float newReentryEnd = newAirborneEnd + reentryLength;
            float newRecoveryEnd = newReentryEnd + recoveryLength;

            var targets = Targets(path, total, connectorLength, connectorLength + reentryLength, total);
            var points = new List<PathPoint>(targets.Count);
            Vector3 position = path.Present.position;
            Quaternion previousFrame = path.Present.frame;
            float previous = 0f;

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
                    position += IntegrateRecovery(
                        from, to, entryHeading, entryPitch, safeRecoveryLift, reentryLength, recoveryLength,
                        entryPitchRate, entryYawRate, entryTurnBlend);
                    RecoveryWay(
                        to, entryHeading, entryPitch, safeRecoveryLift, reentryLength, recoveryLength,
                        entryPitchRate, entryYawRate, entryTurnBlend, out tangent, out bend);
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

            if (!GeneratedGeometryFits(path.Present, points, total, curvatureLimit)) return false;
            PathPoint entry = SampleGenerated(path.Present, points, connectorLength);
            if (Vector3.Distance(entry.position, safeEntry.position) > 1e-4f
                || Quaternion.Angle(entry.frame, safeEntry.frame) > 0.1f
                || Vector3.Distance(entry.turn, safeEntry.turn) > 1e-3f)
                return false;

            if (at > activeRouteFrom + 1e-7f)
                stageHistory.Add(new StageInterval
                {
                    from = activeRouteFrom,
                    to = at,
                    launchEnd = LaunchEnd,
                    airborneEnd = AirborneEnd,
                    reentryEnd = ReentryEnd,
                    floor = activeRouteFloor,
                });
            LaunchEnd = newLaunchEnd;
            AirborneEnd = newAirborneEnd;
            ReentryEnd = newReentryEnd;
            RecoveryEnd = newRecoveryEnd;
            CollisionConnectorEnd = collision ? newAirborneEnd : 0f;
            ApexAbandoned |= at < ApexS;
            activeRouteFrom = at;
            activeRouteFloor = stageFloor;
            alternateRoute = true;
            path.ReplaceFuture(points);
            return true;
        }

        Vector3 IntegrateNormal(float absoluteFrom, float absoluteTo, float futureFrom, float futureTo,
            float yawFrom, float yawRateFrom, float yawChange, float lookAhead, float yawLength)
        {
            float absoluteMiddle = 0.5f * (absoluteFrom + absoluteTo);
            float futureMiddle = 0.5f * (futureFrom + futureTo);
            NormalWay(absoluteFrom, futureFrom, yawFrom, yawRateFrom, yawChange, lookAhead, yawLength, out Vector3 a, out _);
            NormalWay(absoluteMiddle, futureMiddle, yawFrom, yawRateFrom, yawChange, lookAhead, yawLength, out Vector3 m, out _);
            NormalWay(absoluteTo, futureTo, yawFrom, yawRateFrom, yawChange, lookAhead, yawLength, out Vector3 b, out _);
            return (absoluteTo - absoluteFrom) / 6f * (a + 4f * m + b);
        }

        void NormalWay(float absolute, float fromPresent, float yawFrom, float yawRateFrom, float yawChange,
            float lookAhead, float yawLength, out Vector3 tangent, out Vector3 bend)
        {
            PitchAt(absolute, out float pitch, out float pitchRate);
            float yawStart = yawFrom * Mathf.Deg2Rad;
            float yaw, yawRate;
            float yawLimit = settings.steerAngleDeg * Mathf.Deg2Rad;
            if (fromPresent <= lookAhead)
            {
                yaw = yawStart + yawRateFrom * fromPresent;
                yawRate = yawRateFrom;
            }
            else
            {
                float atTurn = yawStart + yawRateFrom * lookAhead;
                float u = Mathf.Clamp01((fromPresent - lookAhead) / yawLength);
                float delta = Mathf.DeltaAngle(atTurn * Mathf.Rad2Deg,
                    (yawStart + yawChange) * Mathf.Rad2Deg) * Mathf.Deg2Rad;
                yaw = atTurn + yawRateFrom * yawLength * Carry(u) + delta * Screw.Ease(u);
                yawRate = u < 1f
                    ? yawRateFrom * CarrySlope(u) + delta / yawLength * EaseSlope(u)
                    : 0f;
            }
            if (yaw < -yawLimit || yaw > yawLimit)
            {
                yaw = Mathf.Clamp(yaw, -yawLimit, yawLimit);
                yawRate = 0f;
            }
            Vector3 heading = Quaternion.AngleAxis(yaw * Mathf.Rad2Deg, Vector3.up) * baseHeading;
            Vector3 right = Vector3.Cross(Vector3.up, heading);
            float sin = Mathf.Sin(pitch), cos = Mathf.Cos(pitch);
            tangent = cos * heading + sin * Vector3.up;
            bend = pitchRate * (-sin * heading + cos * Vector3.up) + cos * yawRate * right;
        }

        Vector3 NormalTurnChange(float absolute, float fromPresent, float yawFrom, float yawRateFrom,
            float yawChange, float lookAhead, float yawLength)
        {
            float h = Mathf.Min(1e-3f, 0.001f * bodyLength);
            NormalWay(Mathf.Max(0f, absolute - h), Mathf.Max(0f, fromPresent - h),
                yawFrom, yawRateFrom, yawChange, lookAhead, yawLength, out Vector3 ta, out Vector3 ba);
            NormalWay(absolute + h, fromPresent + h,
                yawFrom, yawRateFrom, yawChange, lookAhead, yawLength, out Vector3 tb, out Vector3 bb);
            return (Vector3.Cross(tb, bb) - Vector3.Cross(ta, ba)) / (2f * h);
        }

        Vector3 IntegrateRecovery(float from, float to, Vector3 heading, float entryPitch, float lift,
            float reentryLength, float recoveryLength, float entryPitchRate = 0f, float entryYawRate = 0f,
            float entryTurnBlend = 0f)
        {
            float middle = 0.5f * (from + to);
            RecoveryWay(from, heading, entryPitch, lift, reentryLength, recoveryLength,
                entryPitchRate, entryYawRate, entryTurnBlend, out Vector3 a, out _);
            RecoveryWay(middle, heading, entryPitch, lift, reentryLength, recoveryLength,
                entryPitchRate, entryYawRate, entryTurnBlend, out Vector3 m, out _);
            RecoveryWay(to, heading, entryPitch, lift, reentryLength, recoveryLength,
                entryPitchRate, entryYawRate, entryTurnBlend, out Vector3 b, out _);
            return (to - from) / 6f * (a + 4f * m + b);
        }

        static void RecoveryWay(float s, Vector3 heading, float entryPitch, float lift,
            float reentryLength, float recoveryLength, float entryPitchRate, float entryYawRate,
            float entryTurnBlend, out Vector3 tangent, out Vector3 bend)
        {
            float pitch = entryPitch, rate = 0f;
            if (s > reentryLength)
            {
                float u = Mathf.Clamp01((s - reentryLength) / recoveryLength);
                float one = 1f - u;
                float bump = 16f * u * u * one * one;
                pitch = entryPitch * (1f - Screw.Ease(u)) + lift * bump;
                if (u < 1f)
                    rate = (-entryPitch * EaseSlope(u) + lift * 32f * u * one * (1f - 2f * u))
                        / recoveryLength;
            }
            float yaw = 0f, yawRate = 0f;
            if (entryTurnBlend > 1e-6f && s < entryTurnBlend)
            {
                float turnU = Mathf.Clamp01(s / entryTurnBlend);
                pitch += entryPitchRate * entryTurnBlend * Carry(turnU);
                rate += entryPitchRate * CarrySlope(turnU);
                yaw = entryYawRate * entryTurnBlend * Carry(turnU);
                yawRate = entryYawRate * CarrySlope(turnU);
            }
            Vector3 carriedHeading = Quaternion.AngleAxis(yaw * Mathf.Rad2Deg, Vector3.up) * heading;
            Vector3 right = Vector3.Cross(Vector3.up, carriedHeading);
            float sin = Mathf.Sin(pitch), cos = Mathf.Cos(pitch);
            tangent = cos * carriedHeading + sin * Vector3.up;
            bend = rate * (-sin * carriedHeading + cos * Vector3.up) + cos * yawRate * right;
        }

        void PitchAt(float s, out float pitch, out float rate)
        {
            float entry = settings.reentryAngleDeg * Mathf.Deg2Rad;
            if (s <= ApexS)
            {
                float u = Mathf.Clamp01(s / ApexS);
                PreApexPitch(u, apexPitch, out pitch, out float slope);
                rate = slope / ApexS;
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
            float recoveryOne = 1f - v;
            pitch = -entry * (1f - Screw.Ease(v)) + recoveryLift * (16f * v * v * recoveryOne * recoveryOne);
            rate = v < 1f
                ? (entry * EaseSlope(v) + recoveryLift * 32f * v * recoveryOne * (1f - 2f * v)) / recovery
                : 0f;
        }

        bool SolveApexPitch(out float result)
        {
            float target = settings.apexHeightBL * bodyLength;
            if (ApexRise(0f) > target + 1e-5f)
            {
                result = 0f;
                return false;
            }
            float high = 85f * Mathf.Deg2Rad;
            if (ApexRise(high) < target)
            {
                result = 0f;
                return false;
            }
            float low = 0f;
            for (int i = 0; i < 40; i++)
            {
                float middle = 0.5f * (low + high);
                if (ApexRise(middle) < target) low = middle;
                else high = middle;
            }
            result = 0.5f * (low + high);
            return true;
        }

        bool NormalCurvatureFits()
        {
            float limit = 1f / (settings.minRadiusBL * bodyLength);
            for (int i = 0; i <= 2048; i++)
            {
                PitchAt(RecoveryEnd * i / 2048f, out _, out float rate);
                if (Mathf.Abs(rate) > limit * 0.98f) return false;
            }
            return true;
        }

        bool CombinedCurvatureFits(float at, float left, float yawFrom, float yawRateFrom, float yawChange,
            float lookAhead, float yawLength, float curvatureLimit)
        {
            for (int i = 0; i <= 1024; i++)
            {
                float future = left * i / 1024f;
                NormalWay(at + future, future, yawFrom, yawRateFrom, yawChange, lookAhead, yawLength, out _, out Vector3 bend);
                if (bend.magnitude > curvatureLimit * 0.99f) return false;
            }
            return true;
        }

        bool TrySolveRecovery(float entryPitch, float length, float targetRise, out float lift)
        {
            const float PitchLimit = 85f * Mathf.Deg2Rad;
            float low = float.NegativeInfinity, high = float.PositiveInfinity;
            for (int i = 1; i < ApexIntegrationSteps; i++)
            {
                float u = i / (float)ApexIntegrationSteps, one = 1f - u;
                float bump = 16f * u * u * one * one;
                if (bump < 1e-7f) continue;
                float baseline = entryPitch * (1f - Screw.Ease(u));
                low = Mathf.Max(low, (-PitchLimit - baseline) / bump);
                high = Mathf.Min(high, (PitchLimit - baseline) / bump);
            }
            float lowRise = RecoveryRise(entryPitch, low, length);
            float highRise = RecoveryRise(entryPitch, high, length);
            if (targetRise < lowRise - 1e-5f || targetRise > highRise + 1e-5f)
            {
                lift = 0f;
                return false;
            }
            for (int i = 0; i < 40; i++)
            {
                float middle = 0.5f * (low + high);
                if (RecoveryRise(entryPitch, middle, length) < targetRise) low = middle;
                else high = middle;
            }
            lift = 0.5f * (low + high);
            float curvatureLimit = 1f / (settings.minRadiusBL * bodyLength);
            for (int i = 0; i <= 1024; i++)
            {
                float u = i / 1024f, one = 1f - u;
                float rate = (-entryPitch * EaseSlope(u)
                    + lift * 32f * u * one * (1f - 2f * u)) / length;
                if (Mathf.Abs(rate) > curvatureLimit * 0.75f) return false;
            }
            return true;
        }

        static float AirborneDescent(float entryAngle, float length)
        {
            float sum = 0f;
            float h = 1f / ApexIntegrationSteps;
            for (int i = 0; i <= ApexIntegrationSteps; i++)
            {
                float value = Mathf.Sin(-entryAngle * Screw.Ease(i * h));
                sum += (i == 0 || i == ApexIntegrationSteps) ? value : (i & 1) == 0 ? 2f * value : 4f * value;
            }
            return length * h / 3f * sum;
        }

        static float RecoveryRise(float entryPitch, float lift, float length)
        {
            float sum = 0f;
            float h = 1f / ApexIntegrationSteps;
            for (int i = 0; i <= ApexIntegrationSteps; i++)
            {
                float u = i * h, one = 1f - u;
                float pitch = entryPitch * (1f - Screw.Ease(u)) + lift * (16f * u * u * one * one);
                float value = Mathf.Sin(pitch);
                sum += (i == 0 || i == ApexIntegrationSteps) ? value : (i & 1) == 0 ? 2f * value : 4f * value;
            }
            return length * h / 3f * sum;
        }

        static float ReentryRise(float entryPitch, float entryPitchRate, float turnBlend, float length)
        {
            float sum = 0f;
            float h = 1f / ApexIntegrationSteps;
            for (int i = 0; i <= ApexIntegrationSteps; i++)
            {
                float s = length * i * h;
                float pitch = entryPitch;
                if (turnBlend > 1e-6f && s < turnBlend)
                    pitch += entryPitchRate * turnBlend * Carry(s / turnBlend);
                float value = Mathf.Sin(pitch);
                sum += (i == 0 || i == ApexIntegrationSteps) ? value : (i & 1) == 0 ? 2f * value : 4f * value;
            }
            return length * h / 3f * sum;
        }

        static bool TrySolveReentryLength(float entryPitch, float entryPitchRate, float maximumTurnBlend,
            float depth, out float length, out float turnBlend)
        {
            if (Mathf.Sin(entryPitch) >= -1e-4f)
            {
                length = 0f;
                turnBlend = 0f;
                return false;
            }
            float low = 0f;
            float high = depth / Mathf.Abs(Mathf.Sin(entryPitch));
            for (int i = 0; i < 16
                && -ReentryRise(entryPitch, entryPitchRate, Mathf.Min(maximumTurnBlend, high), high) < depth;
                i++)
                high *= 1.5f;
            if (-ReentryRise(entryPitch, entryPitchRate, Mathf.Min(maximumTurnBlend, high), high) < depth)
            {
                length = 0f;
                turnBlend = 0f;
                return false;
            }
            for (int i = 0; i < 40; i++)
            {
                float middle = 0.5f * (low + high);
                float middleBlend = Mathf.Min(maximumTurnBlend, middle);
                if (-ReentryRise(entryPitch, entryPitchRate, middleBlend, middle) < depth) low = middle;
                else high = middle;
            }
            length = 0.5f * (low + high);
            turnBlend = Mathf.Min(maximumTurnBlend, length);
            return true;
        }

        PathPoint RecoveryStart(PathPoint start)
        {
            Vector3 position = start.position;
            float yawFrom = Vector3.SignedAngle(baseHeading, Horizontal(start.Ahead, baseHeading), Vector3.up);
            float yawRate = YawRate(start);
            const float Step = 0.005f;
            float at = 0f;
            while (at < ReentryEnd - 1e-7f)
            {
                float next = Mathf.Min(at + Step, ReentryEnd);
                position += IntegrateNormal(
                    at, next, at, next, yawFrom, yawRate, 0f, settings.steerLookAheadBL * bodyLength, bodyLength);
                at = next;
            }
            NormalWay(ReentryEnd, ReentryEnd, yawFrom, yawRate, 0f,
                settings.steerLookAheadBL * bodyLength, bodyLength, out Vector3 tangent, out Vector3 bend);
            return new PathPoint
            {
                position = position,
                frame = PathPoint.Facing(tangent, false, start.frame),
                turn = Vector3.Cross(tangent, bend),
                weight = start.weight,
                roll = start.roll,
            };
        }

        float ApexRise(float amplitude)
        {
            float sum = 0f;
            float h = 1f / ApexIntegrationSteps;
            for (int i = 0; i <= ApexIntegrationSteps; i++)
            {
                float u = i * h;
                PreApexPitch(u, amplitude, out float pitch, out _);
                float value = Mathf.Sin(pitch);
                sum += (i == 0 || i == ApexIntegrationSteps) ? value : (i & 1) == 0 ? 2f * value : 4f * value;
            }
            return ApexS * h / 3f * sum;
        }

        void PreApexPitch(float u, float amplitude, out float pitch, out float slope)
        {
            float one = 1f - u;
            float bump = 16f * u * u * one * one;
            float bumpSlope = 32f * u * one * (1f - 2f * u);
            pitch = initialPitch * (1f - Screw.Ease(u))
                + initialPitchRate * ApexS * Carry(u)
                + amplitude * bump;
            slope = -initialPitch * EaseSlope(u)
                + initialPitchRate * ApexS * CarrySlope(u)
                + amplitude * bumpSlope;
        }

        static float EaseSlope(float u) => 30f * u * u * (1f - u) * (1f - u);
        static float Carry(float u) => u * (1f + u * u * (-6f + u * (8f - 3f * u)));
        static float CarrySlope(float u) => 1f + u * u * (-18f + u * (32f - 15f * u));

        float YawRate(PathPoint point)
        {
            float pitch = Mathf.Asin(Mathf.Clamp(point.Ahead.y, -1f, 1f));
            Vector3 heading = Horizontal(point.Ahead, baseHeading);
            Vector3 right = Vector3.Cross(Vector3.up, heading);
            Vector3 bend = Vector3.Cross(point.turn, point.Ahead);
            return Vector3.Dot(bend, right) / Mathf.Max(0.1f, Mathf.Cos(pitch));
        }

        static float Sum(List<float> values)
        {
            float result = 0f;
            for (int i = 0; i < values.Count; i++) result += values[i];
            return result;
        }

        static List<float> Targets(SwimPath path, float length, params float[] specials)
        {
            var targets = new List<float>(Mathf.CeilToInt(length / PlannerSpacing) + specials.Length + 1);
            var knots = new List<float>(specials.Length + 1);
            for (int i = 0; i < specials.Length; i++)
                AddKnot(knots, specials[i], length);
            AddKnot(knots, length, length);
            float first = Mathf.Min(path.NextSampleDistance, PlannerSpacing);
            if (first < KnotMergeDistance) first = PlannerSpacing;
            for (float s = first; s < length - 1e-6f; s += PlannerSpacing)
            {
                bool nearKnot = false;
                for (int i = 0; i < knots.Count; i++)
                    if (Mathf.Abs(s - knots[i]) < KnotMergeDistance)
                    {
                        nearKnot = true;
                        break;
                    }
                if (!nearKnot) targets.Add(s);
            }
            targets.AddRange(knots);
            targets.Sort();
            for (int i = targets.Count - 1; i > 0; i--)
                if (Mathf.Abs(targets[i] - targets[i - 1]) < KnotMergeDistance) targets.RemoveAt(i - 1);
            return targets;
        }

        static void AddKnot(List<float> knots, float value, float length)
        {
            if (value <= 1e-6f || value > length + 1e-5f) return;
            value = Mathf.Min(length, value);
            for (int i = 0; i < knots.Count; i++)
            {
                if (Mathf.Abs(knots[i] - value) >= KnotMergeDistance) continue;
                knots[i] = value;
                return;
            }
            knots.Add(value);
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

        static bool GeneratedGeometryFits(PathPoint present, List<PathPoint> points, float length, float limit)
        {
            const float Spacing = 0.002f;
            int count = Mathf.Max(2, Mathf.CeilToInt(length / Spacing));
            float step = length / count;
            PathPoint previous = present;
            PathPoint current = SampleGenerated(present, points, step);
            if (SeamTurn(previous, current).magnitude > limit * 1.02f) return false;
            for (int i = 2; i <= count; i++)
            {
                PathPoint next = SampleGenerated(present, points, i * step);
                if (SeamTurn(current, next).magnitude > limit * 1.02f
                    || ThreePointCurvature(previous.position, current.position, next.position) > limit * 1.02f)
                    return false;
                previous = current;
                current = next;
            }
            return true;
        }

        static PathPoint SampleGenerated(PathPoint present, List<PathPoint> points, float s)
        {
            if (s <= 0f || points.Count == 0) return present;
            if (s >= points[points.Count - 1].s) return points[points.Count - 1];
            int lo = 0, hi = points.Count;
            while (lo < hi)
            {
                int middle = (lo + hi) >> 1;
                if (points[middle].s < s) lo = middle + 1;
                else hi = middle;
            }
            PathPoint a = lo == 0 ? present : points[lo - 1];
            PathPoint b = points[lo];
            return PathPoint.Lerp(a, b, (s - a.s) / Mathf.Max(1e-9f, b.s - a.s));
        }

        static float ThreePointCurvature(Vector3 a, Vector3 b, Vector3 c)
        {
            float ab = Vector3.Distance(a, b), bc = Vector3.Distance(b, c), ac = Vector3.Distance(a, c);
            float denominator = ab * bc * ac;
            return denominator > 1e-12f
                ? 2f * Vector3.Cross(b - a, c - a).magnitude / denominator
                : 0f;
        }

        void RequireBegun(SwimPath path)
        {
            if (!begun) throw new InvalidOperationException("Begin must succeed before replanning a dolphin jump.");
            if (path == null) throw new ArgumentNullException(nameof(path));
        }

        struct StageInterval
        {
            public float from;
            public float to;
            public float launchEnd;
            public float airborneEnd;
            public float reentryEnd;
            public DolphinJumpStage floor;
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

            public static bool TryCreate(PathPoint from, PathPoint to, float curvatureLimit, float minimumLength,
                out ConnectorCurve result)
            {
                float chord = Vector3.Distance(from.position, to.position);
                if (chord < 1e-4f)
                {
                    result = null;
                    return false;
                }
                ConnectorCurve best = null;
                float bestCurvature = float.PositiveInfinity;
                for (int i = 0; i < 12; i++)
                {
                    float handle = chord * (0.16f + 0.05f * i);
                    ConnectorCurve candidate = new ConnectorCurve(Controls(from, to, handle));
                    float curvature = candidate.MaxCurvature();
                    if (candidate.Monotonic(to.position - from.position)
                        && candidate.Length + 1e-5f >= minimumLength
                        && curvature <= curvatureLimit * 0.98f
                        && curvature < bestCurvature)
                    {
                        best = candidate;
                        bestCurvature = curvature;
                    }
                }
                result = best;
                return result != null;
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
                for (int i = 0; i <= 128; i++)
                {
                    float t = i / 128f;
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
