using System;
using System.Collections.Generic;
using UnityEngine;

namespace OtterLocomotion
{
    /// <summary>Pure chest-path planning. Only committing a cleared candidate replaces SwimPath.Future.</summary>
    public sealed class DolphinJumpPlanner
    {
        const float Spacing = 0.5f * SwimPath.Spacing;
        const float PostEntryHeadingTolerance = 2f;
        const double PitchLimit = 85.0 * Math.PI / 180.0;
        const double Rad = Math.PI / 180.0;

        readonly DolphinJumpSettings sourceSettings;
        readonly float bodyLength;
        readonly float dolphinPhase;
        Jump jump;
        Route live;
        float flightSteeringAngle;
        float postEntryAngle;

        public DolphinJumpPlanner(DolphinJumpSettings settings, float bodyLength, float dolphinPhase)
        {
            sourceSettings = settings ?? throw new ArgumentNullException(nameof(settings));
            this.bodyLength = bodyLength;
            this.dolphinPhase = dolphinPhase;
        }

        public float ApexS => live?.apex ?? 0f;
        public float ApexHeight => jump?.pitch.ApexHeight ?? 0f;
        public float LaunchEnd => live?.launch ?? 0f;
        public float AirborneEnd => live?.airborne ?? 0f;
        public float ReentryEnd => live?.reentry ?? 0f;
        public float RecoveryEnd => live?.end ?? 0f;
        public float CollisionConnectorEnd => live?.connectorEnd ?? 0f;
        public Vector3 SteeringHeading => jump == null ? Vector3.forward : jump.Heading(flightSteeringAngle);
        public bool ApexAbandoned => live?.apexAbandoned ?? false;
        public PathPoint RecoveryTarget => live?.target ?? default;
        internal Vector3 RecoverySide => live?.recovery.keepSide ?? Vector3.zero;
        public float DolphinPhase => dolphinPhase;
        /// <summary>Metres advanced along committed routes since launch, excluding recorded contact motion.</summary>
        public float RouteProgress => jump == null ? 0f : (float)jump.Distance(jump.path);
        /// <summary>Snapshotted transport budget in metres; subtract any contact motion already spent blending.</summary>
        public float ContactFrameBlendDistance => jump == null ? 0f : jump.settings.contactFrameBlendBL * bodyLength;

        internal PathPoint CommittedAt(float routeS) => live.At(routeS);
        internal bool IsWaterExit => live != null && live.waterExit;
        internal static Vector3 BasePosition(PathPoint point) => point.curve is RibbonCurve ribbon
            ? ribbon.StateAtLocal(point.curveS).basePos : point.position;

        /// <summary>
        /// Proposes a launch whose post-entry recovery uses the two-layer Base + Coil ribbon model
        /// (rapid surface rise by default, 3D plunge/turn bulge coil on large whips, 35 deg inside-shoulder
        /// bank, and instant Space-tap/hold dive branching).
        /// </summary>
        internal bool TryCreateRibbonBeginCandidate(SwimPath path, PathPoint start, float waterSurfaceY,
            float diveDepthMeters, bool diveMode, float reachScale, out RouteCandidate candidate)
        {
            if (path == null) throw new ArgumentNullException(nameof(path));
            candidate = null;
            if (!Finite(bodyLength) || bodyLength <= 1e-4f || !Finite(waterSurfaceY) || !Finite(dolphinPhase)
                || !Finite(diveDepthMeters) || !Finite(reachScale) || reachScale < 1f)
                return false;
            int revision = path.Revision;
            Route basis = live;
            DolphinJumpSettings settings = sourceSettings.Sanitized();
            Vector3 heading = Horizontal(start.Ahead, Vector3.forward);
            float limit = 1f / (settings.minRadiusBL * bodyLength);
            if (!PointFits(start, limit) || !PitchProfile.TryCreate(start, heading, waterSurfaceY, settings,
                bodyLength, limit, out PitchProfile pitch))
                return false;

            if (reachScale > 1f)
            {
                PitchProfile longer = pitch.Extend(start, heading, waterSurfaceY, settings, bodyLength, limit, reachScale);
                if (longer == pitch) return false;
                pitch = longer;
            }
            var proposed = new Jump(path, settings, bodyLength, waterSurfaceY, heading, pitch, null,
                useRibbon: true, diveDepthMeters: diveDepthMeters, initialDiveMode: diveMode);
            return TryNormal(proposed, path, start, null, 0f, 0f, false, out Route route)
                && Preview(proposed, basis, revision, 0f, 0f, route, out candidate);
        }

        /// <summary>
        /// Proposes a launch without changing the current path or planner state. Snapshots the water plane and
        /// settings. The pure track callback receives total SwimPath metres
        /// (not metres since takeoff), accepted horizontal heading, and the world position where Recovery
        /// starts. Use the travelled metres with the frozen wave phase/stride to evaluate ordinary-track
        /// position, frame and turn. The recovery origin is available to position a track that is local in XZ.
        /// The callback may be evaluated several times while solving the endpoint's arc length.
        /// Sweep the candidate before committing it. A missing/infeasible intersection returns false.
        /// </summary>
        public bool TryCreateBeginCandidate(SwimPath path, float waterSurfaceY,
            Func<float, Vector3, Vector3, PathPoint> ordinaryTrack, out RouteCandidate candidate)
            => TryCreateBeginCandidate(path, waterSurfaceY, ordinaryTrack, 1f, out candidate);

        /// <summary>Proposes a longer launch at the same apex and curvature limit. Use 1 for the base reach.
        /// A stretched preview can be rejected independently; request the base if it is infeasible or blocked.</summary>
        public bool TryCreateBeginCandidate(SwimPath path, float waterSurfaceY,
            Func<float, Vector3, Vector3, PathPoint> ordinaryTrack, float reachScale, out RouteCandidate candidate)
            => TryCreateBeginCandidate(path, path == null ? default : path.Present, waterSurfaceY, ordinaryTrack, reachScale, out candidate);

        internal bool TryCreateBeginCandidate(SwimPath path, PathPoint start, float waterSurfaceY,
            Func<float, Vector3, Vector3, PathPoint> ordinaryTrack, float reachScale, out RouteCandidate candidate)
        {
            if (path == null) throw new ArgumentNullException(nameof(path));
            if (ordinaryTrack == null) throw new ArgumentNullException(nameof(ordinaryTrack));
            candidate = null;
            if (!Finite(bodyLength) || bodyLength <= 1e-4f || !Finite(waterSurfaceY) || !Finite(dolphinPhase)
                || !Finite(reachScale) || reachScale < 1f)
                return false;
            int revision = path.Revision;
            Route basis = live;
            DolphinJumpSettings settings = sourceSettings.Sanitized();
            Vector3 heading = Horizontal(start.Ahead, Vector3.forward);
            float limit = 1f / (settings.minRadiusBL * bodyLength);
            if (!PointFits(start, limit) || !PitchProfile.TryCreate(start, heading, waterSurfaceY, settings,
                bodyLength, limit, out PitchProfile pitch))
                return false;

            if (reachScale > 1f)
            {
                PitchProfile longer = pitch.Extend(start, heading, waterSurfaceY, settings, bodyLength, limit, reachScale);
                if (longer == pitch) return false;
                pitch = longer;
            }
            var proposed = new Jump(path, settings, bodyLength, waterSurfaceY, heading, pitch, ordinaryTrack);
            return TryNormal(proposed, path, start, null, 0f, 0f, false, out Route route)
                && Preview(proposed, basis, revision, 0f, 0f, route, out candidate);
        }

        /// <summary>
        /// Proposes rate-limited steering from the live route, retaining its look-ahead prefix. Returns false
        /// without changing state if steering is unchanged, invalid or infeasible. Sweep before committing.
        /// </summary>
        public bool TryCreateSteerCandidate(SwimPath path, Vector3 requestedHeading, float fixedDeltaTime,
            out RouteCandidate candidate)
        {
            RequirePath(path);
            candidate = null;
            Jump active = jump;
            Route basis = live;
            int revision = path.Revision;
            if (basis.waterExit || !Finite(fixedDeltaTime) || !Finite(requestedHeading)) return false;
            float requested = Vector3.SignedAngle(active.heading, Horizontal(requestedHeading, SteeringHeading), Vector3.up);
            float limit = active.settings.steerAngleDeg;
            bool flightClosed = active.Distance(path) >= basis.airborne - 1e-6;
            float accepted = flightClosed ? flightSteeringAngle
                : Mathf.MoveTowards(flightSteeringAngle, Mathf.Clamp(requested, -limit, limit),
                    active.settings.steerRateDeg * Mathf.Max(0f, fixedDeltaTime));
            float recoveryDelta = Mathf.DeltaAngle(postEntryAngle, requested);
            float postEntry = Mathf.Abs(recoveryDelta) <= PostEntryHeadingTolerance
                ? postEntryAngle
                : active.useRibbon
                    ? requested
                    : Mathf.MoveTowardsAngle(postEntryAngle, requested,
                        active.settings.steerRateDeg * Mathf.Max(0f, fixedDeltaTime));
            if ((accepted == flightSteeringAngle && postEntry == postEntryAngle) || path.Future.Count == 0) return false;
            HeadingCone? cone = basis.collision ? new HeadingCone(active.heading, limit) : (HeadingCone?)null;
            bool planned = cone.HasValue
                ? TrySteerCollision(active, path, basis, accepted, postEntry, cone.Value, out Route route)
                : TryNormal(active, path, path.Present, basis, accepted, postEntry, true, out route);
            // Live mouse retargets must not keep moving the wet handoff farther away.
            // Keep the already cleared suffix if the new aim needs more room than remains.
            if (planned && active.useRibbon && flightClosed
                && route.end > Mathf.Max(basis.end, basis.airborne + 8f * active.body))
                return false;
            return planned && Preview(active, basis, revision, accepted, postEntry, route, out candidate, cone);
        }

        /// <summary>Rebuilds only the untravelled recovery suffix after its track target changes.</summary>
        internal bool TryCreateRecoveryBranchCandidate(SwimPath path, out RouteCandidate candidate, bool forceDive = false)
        {
            RequirePath(path);
            candidate = null;
            Jump active = jump;
            Route basis = live;
            int revision = path.Revision;
            double minAt = active.useRibbon ? basis.airborne - 1e-6 : basis.reentry - 1e-6;
            if (basis.waterExit || active.Distance(path) < minAt || path.Future.Count == 0)
                return false;
            return TryNormal(active, path, path.Present, basis, flightSteeringAngle, postEntryAngle, true,
                    out Route route, forceDive: forceDive)
                && Preview(active, basis, revision, flightSteeringAngle, postEntryAngle, route, out candidate);
        }

        public DolphinJumpStage StageAt(float travelled)
        {
            if (travelled < LaunchEnd) return DolphinJumpStage.Launch;
            if (travelled < AirborneEnd) return DolphinJumpStage.Airborne;
            if (travelled < ReentryEnd) return DolphinJumpStage.Reentry;
            return DolphinJumpStage.Recovery;
        }

        public float ClampAdvance(SwimPath path, float requestedDistance)
        {
            float[] steps = SplitAdvance(path, requestedDistance);
            return steps.Length == 0 ? 0f : steps[0];
        }

        /// <summary>Splits a budget at exact travelled knots; the caller advances each returned substep.</summary>
        public float[] SplitAdvance(SwimPath path, float distanceBudget)
        {
            RequirePath(path);
            if (!(distanceBudget > 0f) || !Finite(distanceBudget)) return Array.Empty<float>();
            float consumed = 0f;
            var steps = new List<float>(6);
            // Distances here are the actual live knot offsets, including a representable sub-micrometre remainder.
            foreach (PathPoint point in path.Future)
            {
                if (point.s >= distanceBudget) break;
                if (!point.jumpKnot || point.s <= consumed) continue;
                steps.Add(point.s - consumed);
                consumed = point.s;
            }
            steps.Add(distanceBudget - consumed);
            return steps.ToArray();
        }

        /// <summary>An immutable route to sweep from Start. Discarding it has no effect on live state.</summary>
        public sealed class RouteCandidate
        {
            readonly DolphinJumpPlanner owner;
            readonly Jump jump;
            readonly int revision;
            readonly Route basis, proposed;
            readonly float flightSteeringAngle, postEntryAngle;

            internal RouteCandidate(DolphinJumpPlanner owner, Jump jump, Route basis, int revision,
                float flightSteeringAngle, float postEntryAngle, Route proposed)
            {
                this.owner = owner;
                this.jump = jump;
                this.revision = revision;
                this.basis = basis;
                this.proposed = proposed;
                this.flightSteeringAngle = flightSteeringAngle;
                this.postEntryAngle = postEntryAngle;
                Samples = proposed.points.AsReadOnly();
            }

            public PathPoint Start => proposed.start;
            public IReadOnlyList<PathPoint> Samples { get; }
            public Vector3 SteeringHeading => jump.Heading(flightSteeringAngle);
            public float ApexS => proposed.apex;
            public float ApexHeight => jump.pitch.ApexHeight;
            public bool ApexAbandoned => proposed.apexAbandoned;
            public float LaunchEnd => proposed.launch;
            public float AirborneEnd => proposed.airborne;
            public float ReentryEnd => proposed.reentry;
            public float RecoveryEnd => proposed.end;
            public float CollisionConnectorEnd => proposed.connectorEnd;
            public float ContactBlendEnd => proposed.blendEnd;
            public PathPoint RecoveryTarget => proposed.target;
            /// <summary>Sample at metres ahead of Start, clamped to the candidate extent.</summary>
            public PathPoint Sample(float distance) => SamplePoints(Start, Samples, distance);

            internal bool TryCommitTo(DolphinJumpPlanner planner, SwimPath path, float poseSpan)
            {
                if (owner != planner || jump.path != path || basis != planner.live || revision != path.Revision)
                    return false;
                path.ReplaceFuture(Samples);
                if (!path.Present.position.Equals(Start.position))
                {
                    if (poseSpan > 0f) path.AnchorWithPose(Start, poseSpan);
                    else path.AnchorPresent(Start);
                }
                planner.jump = jump;
                planner.live = proposed;
                planner.flightSteeringAngle = flightSteeringAngle;
                planner.postEntryAngle = postEntryAngle;
                return true;
            }
        }

        /// <summary>
        /// Previews a return to the last committed route, even if recording contact cleared its live Future.
        /// rejoinAt is measured from launch on that route; choose it past the obstacle. remainingFrameBlend is
        /// the unspent contact transport distance in metres (zero without outstanding correction).
        /// </summary>
        public bool TryCreateRejoinCandidate(SwimPath path, float rejoinAt, float remainingFrameBlend,
            Quaternion contactFrame, out RouteCandidate candidate) =>
            TryCreateRejoinCandidate(path, rejoinAt, null, remainingFrameBlend, contactFrame, out candidate);

        /// <summary>Adds a caller-chosen clearance waypoint before rejoining (for example before actual contact).</summary>
        public bool TryCreateRejoinCandidate(SwimPath path, float rejoinAt, PathPoint? clearanceWaypoint,
            float remainingFrameBlend, Quaternion contactFrame, out RouteCandidate candidate) =>
            TryCreateRejoinCandidate(path, path?.Present ?? default, rejoinAt, clearanceWaypoint, remainingFrameBlend, contactFrame, out candidate);

        // Recovery from tracking error can preview from the actual chest without first replacing Present.
        internal bool TryCreateRejoinCandidate(SwimPath path, PathPoint start, float rejoinAt, PathPoint? clearanceWaypoint,
            float remainingFrameBlend, Quaternion contactFrame, out RouteCandidate candidate)
        {
            RequirePath(path);
            candidate = null;
            Jump jump = this.jump;
            Route live = this.live;
            int revision = path.Revision;
            float angle = flightSteeringAngle;
            float recoveryAngle = postEntryAngle;
            Vector3 heading = jump.Heading(recoveryAngle);
            float apexHeight = jump.pitch.ApexHeight;
            double at = jump.Distance(path);
            float stageAt = (float)at;
            bool viaApex = !live.apexAbandoned && stageAt < live.apex && rejoinAt > live.apex;
            if (!(rejoinAt > at) || !(rejoinAt < live.end) || rejoinAt <= live.from
                || (viaApex && (!clearanceWaypoint.HasValue || clearanceWaypoint.Value.position.y != apexHeight
                    || Mathf.Abs(clearanceWaypoint.Value.Ahead.y) > 1e-6f)))
                return false;

            var builder = new RouteBuilder(start, at);
            if (!AppendContactBlend(builder, jump.limit, remainingFrameBlend, contactFrame, out float blendEnd)) return false;
            float? ceiling = live.apexAbandoned ? (float?)null : apexHeight;
            bool fromApex = !live.apexAbandoned && stageAt == live.apex && remainingFrameBlend == 0f;
            float waypointAt = 0f;
            if (clearanceWaypoint is PathPoint waypoint)
            {
                if (!PointFits(waypoint, jump.limit)
                    || !TryConnector(builder.End, waypoint, jump.limit, 0, out Connector bypass, ceiling, fromApex, viaApex))
                    return false;
                builder.Append(bypass, viaApex);
                waypointAt = (float)builder.At;
            }
            PathPoint join = live.At(rejoinAt);
            double minimum = jump.settings.rejoinLengthBL * bodyLength;
            if (!TryConnector(builder.End, join, jump.limit, minimum, out Connector connector, ceiling,
                viaApex || (fromApex && !clearanceWaypoint.HasValue), rejoinAt == live.apex))
                return false;
            builder.Append(connector, rejoinAt == live.apex || rejoinAt == live.airborne || rejoinAt == live.reentry);
            float connectorEnd = (float)builder.At;

            double shift = builder.At - rejoinAt;
            float MoveKnot(float knot) => knot <= stageAt ? knot : knot >= rejoinAt ? (float)(knot + shift)
                : (float)(at + (knot - at) * (connectorEnd - at) / (rejoinAt - at));
            float launch = MoveKnot(live.launch), airborne = MoveKnot(live.airborne);
            float reentry = MoveKnot(live.reentry), apex = live.apexAbandoned ? live.apex : MoveKnot(live.apex);
            if (viaApex) apex = waypointAt;
            if (stageAt < live.airborne && rejoinAt > live.airborne)
            {
                if (!builder.TryDescendingCrossing(jump.water, stageAt, out airborne)) return false;
                builder.InsertKnot(airborne);
            }
            if (stageAt < live.launch && live.launch <= rejoinAt)
            {
                if (launch >= airborne) launch = (float)(0.5 * (at + airborne));
                if (!LaunchThroughWater(builder, ref launch, airborne, jump.water)) return false;
                builder.InsertKnot(launch);
            }

            // Keep the old tail verbatim when its endpoint is still phase-correct. Otherwise retain
            // the original geometric route through reentry and solve only the final handoff again.
            if (stageAt < live.reentry && rejoinAt > live.reentry)
            {
                if (!builder.TryDescendingCrossing(jump.DepthY, Math.Max(stageAt, airborne), out reentry)) return false;
                builder.InsertKnot(reentry);
            }
            Route.RecoveryFit recovery = live.recovery.Shifted(shift).Advanced(at);
            RibbonCurve ribbon = null;
            PathPoint target;
            if (jump.useRibbon)
            {
                builder.CopySuffix(live, rejoinAt, live.end);
                target = builder.End;
                ribbon = live.ribbon != null ? live.ribbon.Shifted(shift) : null;
            }
            else
            {
                target = jump.TrackAt(recovery.endAt, heading, recovery.origin);
                if (SameTrackTarget(target, live.target))
                    builder.CopySuffix(live, rejoinAt, live.end);
                else
                {
                    if (rejoinAt < live.reentry) builder.CopySuffix(live, rejoinAt, live.reentry);
                    if (!AppendPostEntryRecovery(jump, builder, heading, !live.apexAbandoned,
                        recovery, at, out target, out recovery))
                        return false;
                }
            }
            Route route = builder.Build(launch, apex, airborne, reentry, target, recovery.origin,
                heading, recovery, true, live.apexAbandoned, connectorEnd, blendEnd);
            route.ribbon = ribbon;
            return Preview(jump, live, revision, angle, recoveryAngle, route, out candidate);
        }

        /// <summary>Previews an earlier descending water entry and phase-correct recovery, giving up an unvisited apex.</summary>
        public bool TryCreateSafeEntryCandidate(SwimPath path, PathPoint safeEntry, float remainingFrameBlend,
            Quaternion contactFrame, out RouteCandidate candidate) =>
            TryCreateSafeEntryCandidate(path, path?.Present ?? default, safeEntry, remainingFrameBlend, contactFrame, out candidate);

        internal bool TryCreateSafeEntryCandidate(SwimPath path, PathPoint start, PathPoint safeEntry, float remainingFrameBlend,
            Quaternion contactFrame, out RouteCandidate candidate)
        {
            RequirePath(path);
            candidate = null;
            Jump jump = this.jump;
            Route live = this.live;
            int revision = path.Revision;
            float angle = flightSteeringAngle;
            float recoveryAngle = postEntryAngle;
            double at = jump.Distance(path);
            float stageAt = (float)at;
            if (stageAt >= live.airborne || Mathf.Abs(safeEntry.position.y - jump.water) > 1e-5f
                || safeEntry.Ahead.y >= -1e-3f || !PointFits(safeEntry, jump.limit))
                return false;

            var builder = new RouteBuilder(start, at);
            if (!AppendContactBlend(builder, jump.limit, remainingFrameBlend, contactFrame, out float blendEnd)
                || !TryConnector(builder.End, safeEntry, jump.limit, 0.0, out Connector connector))
                return false;
            builder.Append(connector, true);
            float airborne = (float)builder.At;
            if (airborne >= live.airborne) return false;
            float launch = live.launch;
            if (launch > stageAt)
            {
                launch = (float)Math.Min(launch, at + (airborne - at) * 0.5);
                if (!LaunchThroughWater(builder, ref launch, airborne, jump.water)) return false;
                builder.InsertKnot(launch);
            }
            bool abandon = live.apexAbandoned || stageAt < live.apex;
            Vector3 heading = jump.Heading(recoveryAngle);
            Route.RecoveryFit recovery = live.recovery;
            if (jump.useRibbon)
            {
                bool diveMode = live.ribbon != null ? live.ribbon.DiveMode : jump.initialDiveMode;
                if (!AppendRibbonRecovery(jump, builder, heading, null, diveMode, needReentry: true,
                    out float ribbonReentry, out PathPoint ribbonTarget, out RibbonCurve ribbon))
                    return false;
                Route ribbonRoute = builder.Build(launch, live.apex, airborne, ribbonReentry, ribbonTarget,
                    ribbonTarget.position, heading, recovery, true, abandon, airborne, blendEnd);
                ribbonRoute.ribbon = ribbon;
                return Preview(jump, live, revision, angle, recoveryAngle, ribbonRoute, out candidate);
            }
            if (!TryEntry(jump, safeEntry, out IntegratedCurve entry)) return false;
            builder.Append(entry, true);
            float reentry = (float)builder.At;
            if (!AppendPostEntryRecovery(jump, builder, heading, !abandon,
                recovery, at, out PathPoint target, out recovery))
                return false;
            Route route = builder.Build(launch, live.apex, airborne, reentry, target, recovery.origin,
                heading, recovery, true, abandon, airborne, blendEnd);
            return Preview(jump, live, revision, angle, recoveryAngle, route, out candidate);
        }

        /// <summary>A new, phase-matched endpoint after wet entry, even when the old route has no suffix left.</summary>
        internal bool TryCreateRecoveryCandidate(SwimPath path, PathPoint start, float remainingFrameBlend, Quaternion contactFrame,
            float targetReach, float ordinaryReach, out RouteCandidate candidate)
        {
            RequirePath(path);
            candidate = null;
            double at = jump.Distance(path);
            if ((float)at + 5e-6f < live.reentry) return false;
            var builder = new RouteBuilder(start, at);
            if (!AppendContactBlend(builder, jump.limit, remainingFrameBlend, contactFrame, out float blendEnd))
                return false;
            Vector3 heading = jump.Heading(postEntryAngle);
            Route.RecoveryFit recovery = live.recovery.Advanced(at);
            if (jump.useRibbon)
            {
                bool diveMode = live.ribbon != null ? live.ribbon.DiveMode : jump.initialDiveMode;
                if (!AppendRibbonRecovery(jump, builder, heading, null, diveMode, needReentry: false,
                    out _, out PathPoint ribbonTarget, out RibbonCurve ribbon, minLengthMeters: targetReach))
                    return false;
                var ribbonRoute = builder.Build(live.launch, live.apex, live.airborne, live.reentry, ribbonTarget,
                    ribbonTarget.position, heading, recovery, true, live.apexAbandoned, blendEnd, blendEnd);
                ribbonRoute.ribbon = ribbon;
                return Preview(jump, live, path.Revision, flightSteeringAngle, postEntryAngle, ribbonRoute, out candidate);
            }
            recovery.origin += (targetReach - ordinaryReach) * heading;
            if (!AppendPostEntryRecovery(jump, builder, heading, !live.apexAbandoned,
                recovery, at, out PathPoint target, out recovery))
                return false;
            var route = builder.Build(live.launch, live.apex, live.airborne, live.reentry, target, recovery.origin,
                heading, recovery, true, live.apexAbandoned, blendEnd, blendEnd);
            return Preview(jump, live, path.Revision, flightSteeringAngle, postEntryAngle, route, out candidate);
        }

        /// <summary>Connects to a caller-supplied wet exit when neither the flight nor its wave can be resumed.
        /// This terminal route carries the incoming frame and curvature but does not claim any old flight knots.</summary>
        internal bool TryCreateWaterExitCandidate(SwimPath path, PathPoint start, Vector3 wetPosition,
            float remainingFrameBlend, Quaternion contactFrame, out RouteCandidate candidate)
        {
            RequirePath(path);
            candidate = null;
            double at = jump.Distance(path);
            var builder = new RouteBuilder(start, at);
            if (!AppendContactBlend(builder, jump.limit, remainingFrameBlend, contactFrame, out float blendEnd)) return false;
            Vector3 heading = Horizontal(builder.End.Ahead, SteeringHeading);
            var exit = new PathPoint { position = wetPosition, frame = Quaternion.LookRotation(heading), weight = start.weight };
            float apex = jump.pitch.ApexHeight;
            float? ceiling = !live.apexAbandoned && at >= live.apex && start.position.y < apex ? apex : (float?)null;
            if (!TryConnector(builder.End, exit, jump.limit, 0.0, out Connector connector, ceiling)) return false;
            builder.Append(connector, true);
            Route.RecoveryFit recovery = live.recovery.Advanced(at);
            Route route = builder.Build(live.launch, live.apex, live.airborne, live.reentry, exit, wetPosition,
                heading, recovery, true, live.apexAbandoned || at < live.apex, (float)builder.At, blendEnd);
            route.waterExit = true;
            return Preview(jump, live, path.Revision, flightSteeringAngle, postEntryAngle, route, out candidate);
        }

        /// <summary>
        /// Call only after clearance passes. Publishes the exact candidate samples; advance, other path edits,
        /// or another commit expire a candidate without altering the current route.
        /// </summary>
        public bool TryCommitCandidate(SwimPath path, RouteCandidate candidate) =>
            TryCommitCandidate(path, candidate, 0f);

        internal bool TryCommitCandidate(SwimPath path, RouteCandidate candidate, float poseSpan) =>
            candidate != null && candidate.TryCommitTo(this, path, poseSpan);

        bool Preview(Jump jump, Route basis, int revision, float flightSteeringAngle, float postEntryAngle,
            Route route, out RouteCandidate candidate,
            HeadingCone? cone = null)
        {
            candidate = null;
            if (!RouteFits(jump, route, cone)) return false;
            candidate = new RouteCandidate(this, jump, basis, revision, flightSteeringAngle, postEntryAngle, route);
            return true;
        }

        static bool AppendContactBlend(RouteBuilder builder, float limit, float remaining, Quaternion target, out float blendEnd)
        {
            blendEnd = (float)builder.At;
            if (!Finite(remaining) || remaining < 0f) return false;
            if (remaining == 0f) return true;
            PathPoint start = builder.End;
            if (!Unit(target) || !PointFits(start, limit)) return false;
            Quaternion delta = target * Quaternion.Inverse(start.frame);
            delta.ToAngleAxis(out float angle, out Vector3 axis);
            if (angle > 180f) angle -= 360f;
            Vector3 carry = start.turn;
            double length = Math.Max(remaining, 1.875 * Math.Abs(angle * Rad) / (0.85 * limit));
            if (!SpanLengthFits(length)) return false;
            var blend = new IntegratedCurve(start, length, (double s, out Vector3 ahead, out Vector3 bend) =>
            {
                double u = s / length;
                Quaternion correction = Quaternion.AngleAxis((float)(angle * Ease(u)), axis);
                Quaternion carried = Twist(carry, length * Carry(u));
                ahead = correction * (carried * start.Ahead);
                Vector3 turn = axis * (float)(angle * Rad * EaseRate(u) / length)
                    + correction * (carry * (float)CarryRate(u));
                bend = Vector3.Cross(turn, ahead);
            }, EndFrame(target, Vector3.zero, start));
            builder.Append(blend, false);
            blendEnd = (float)builder.At;
            return true;
        }

        static bool LaunchThroughWater(RouteBuilder builder, ref float launch, float airborne, float water)
        {
            // A collision connector may shorten Launch, but still has to give Airborne a dry interval.
            if (builder.AtDistance(launch).position.y >= water) return true;
            double low = launch;
            foreach (PathPoint point in builder.Points)
            {
                double at = builder.From + point.s;
                if (at <= low || at >= airborne) continue;
                if (point.position.y <= water)
                {
                    low = at;
                    continue;
                }
                double high = at;
                for (int i = 0; i < 28; i++)
                {
                    double mid = 0.5 * (low + high);
                    if (builder.AtDistance(mid).position.y < water) low = mid;
                    else high = mid;
                }
                launch = (float)high;
                return launch < airborne;
            }
            return false;
        }

        static bool TryNormal(Jump jump, SwimPath path, PathPoint present, Route basis,
            float accepted, float postEntry, bool steer, out Route route, bool forceDive = false)
        {
            route = null;
            PitchProfile pitch = jump.pitch;
            var builder = new RouteBuilder(present, jump.Distance(path));
            if (jump.useRibbon)
            {
                bool wetNow = basis != null && builder.From >= basis.airborne - 1e-6;
                if (steer && !wetNow)
                    CopySteeringPrefix(path, builder, jump.settings.steerLookAheadBL * jump.body);
                bool wetAfterPrefix = basis != null && builder.At >= basis.airborne - 1e-6;
                if (!wetAfterPrefix)
                {
                    if (!AppendApproach(jump, builder, accepted, pitch.Airborne, pitch.Angles, pitch.Height,
                        pitch.Launch, pitch.Apex, pitch.Airborne))
                        return false;
                }
                Vector3 ribbonHeading = jump.Heading(postEntry);
                bool diveMode = forceDive || (basis?.ribbon != null ? basis.ribbon.DiveMode : jump.initialDiveMode);
                bool needReentry = !wetAfterPrefix || builder.At < basis.reentry - 1e-6;
                RibbonState? priorState = wetAfterPrefix && basis?.ribbon != null
                    ? basis.ribbon.StateAt(builder.At)
                    : (RibbonState?)null;
                if (!AppendRibbonRecovery(jump, builder, ribbonHeading, priorState, diveMode, needReentry,
                    out float ribbonReentry, out PathPoint ribbonTarget, out RibbonCurve ribbon))
                    return false;
                float finalReentry = needReentry ? ribbonReentry : basis.reentry;
                route = builder.Build(pitch.Launch, pitch.Apex, pitch.Airborne, finalReentry, ribbonTarget,
                    ribbonTarget.position, ribbonHeading, default, abandoned: basis?.apexAbandoned ?? false);
                route.ribbon = ribbon;
                return true;
            }

            // The approved prefix is the seam authority, even if the apex is just ahead of Present.
            if (steer) CopySteeringPrefix(path, builder, jump.settings.steerLookAheadBL * jump.body);
            float reentry;
            if (basis != null && builder.At >= basis.airborne)
            {
                // Once wet, only factual Past is fixed. Refit the whole untravelled underwater
                // ribbon so its lowest point can move with a new requested direction.
                reentry = jump.Distance(path) < basis.reentry ? 0f : basis.reentry;
            }
            else
            {
                if (!AppendApproach(jump, builder, accepted, pitch.Airborne, pitch.Angles, pitch.Height,
                    pitch.Launch, pitch.Apex, pitch.Airborne)
                    || !TryEntry(jump, builder.End, out IntegratedCurve entry))
                    return false;
                builder.Append(entry, true);
                reentry = (float)builder.At;
            }

            Vector3 heading = jump.Heading(postEntry);
            Route.RecoveryFit recovery = basis != null ? basis.recovery : default;
            if (!AppendPostEntryRecovery(jump, builder, heading, !(basis?.apexAbandoned ?? false),
                recovery, jump.Distance(path), out PathPoint target, out recovery))
                return false;
            if (reentry == 0f) reentry = (float)recovery.along;
            route = builder.Build(pitch.Launch, pitch.Apex, pitch.Airborne, reentry, target, recovery.origin,
                heading, recovery, abandoned: basis?.apexAbandoned ?? false);
            return true;
        }

        static bool TrySteerCollision(Jump jump, SwimPath path, Route basis, float accepted, float postEntry,
            HeadingCone cone, out Route route)
        {
            route = null;
            var builder = new RouteBuilder(path.Present, jump.Distance(path));
            double protect = Math.Max(basis.connectorEnd, basis.blendEnd) - builder.From;
            double keepPrefix = jump.useRibbon && builder.From >= basis.airborne - 1e-6
                ? Math.Max(0.0, protect)
                : Math.Max(jump.settings.steerLookAheadBL * jump.body, protect);
            if (keepPrefix > 0.0) CopySteeringPrefix(path, builder, keepPrefix);
            if (builder.At >= basis.end - 1e-5) return false;

            // Keep the elevation profile of the accepted collision route (including shortened
            // entry), not the original flight. Share that reference between steering updates.
            Route elevation = basis.steeringElevation ?? basis;
            double[] knots = basis.apexAbandoned ? new double[] { basis.launch, basis.airborne }
                : new double[] { basis.launch, basis.apex, basis.airborne };
            if (jump.useRibbon)
            {
                bool wetNow = builder.At >= basis.airborne - 1e-6;
                if (!wetNow && !AppendApproach(jump, builder, accepted, basis.airborne, Angles,
                    s => elevation.At(s).position.y, knots))
                    builder.CopySuffix(basis, builder.At, basis.airborne);
                Vector3 ribbonHeading = jump.Heading(postEntry);
                bool diveMode = basis.ribbon != null ? basis.ribbon.DiveMode : jump.initialDiveMode;
                bool needReentry = !wetNow || builder.At < basis.reentry - 1e-6;
                RibbonState? priorState = wetNow && basis.ribbon != null
                    ? basis.ribbon.StateAt(builder.At)
                    : (RibbonState?)null;
                if (!AppendRibbonRecovery(jump, builder, ribbonHeading, priorState, diveMode, needReentry,
                    out float ribbonReentry, out PathPoint ribbonTarget, out RibbonCurve ribbon))
                    return false;
                float finalReentry = needReentry ? ribbonReentry : basis.reentry;
                route = builder.Build(basis.launch, basis.apex, basis.airborne, finalReentry, ribbonTarget,
                    ribbonTarget.position, ribbonHeading, default, true, basis.apexAbandoned, basis.connectorEnd, basis.blendEnd);
                route.steeringElevation = elevation;
                route.ribbon = ribbon;
                return true;
            }
            bool underwater = builder.At >= basis.airborne;
            if (!underwater && builder.At < basis.reentry && AppendApproach(jump, builder, accepted, basis.reentry, Angles,
                s => elevation.At(s).position.y, knots))
            {
            }
            else
            {
                // If the remaining approach cannot fit the turn, keep it through wet depth.
                if (!underwater && builder.At < basis.reentry)
                    builder.CopySuffix(basis, builder.At, basis.reentry);
            }
            Vector3 heading = jump.Heading(postEntry);
            Route.RecoveryFit recovery = basis.recovery;
            if (!AppendPostEntryRecovery(jump, builder, heading, !basis.apexAbandoned,
                recovery, jump.Distance(path), out PathPoint target, out recovery))
                return false;
            float reentry = underwater && jump.Distance(path) < basis.reentry
                ? (float)recovery.along : basis.reentry;
            route = builder.Build(basis.launch, basis.apex, basis.airborne, reentry, target, recovery.origin,
                heading, recovery, true, basis.apexAbandoned, basis.connectorEnd, basis.blendEnd);
            route.steeringElevation = elevation;
            return true;

            void Angles(double s, out double pitch, out double rate)
            {
                PathPoint p = elevation.At(s);
                pitch = PitchOf(p);
                rate = PitchRate(p, Horizontal(p.Ahead, jump.heading), pitch);
            }
        }

        static void CopySteeringPrefix(SwimPath path, RouteBuilder builder, double distance)
        {
            foreach (PathPoint point in path.Future)
            {
                builder.Copy(point);
                if (point.s >= distance) break;
            }
        }

        delegate void PitchAngles(double s, out double pitch, out double rate);

        static bool AppendApproach(Jump jump, RouteBuilder builder, float accepted, float reentry,
            PitchAngles angles, Func<double, double> height, params double[] knots)
        {
            double from = builder.At;
            double length = reentry - from;
            if (!SpanLengthFits(length) || !PointFits(builder.End, jump.limit)) return false;
            PathPoint start = builder.End;
            if (!Yaw.TryCreate(start, jump, accepted, length, out Yaw yaw)) return false;
            while (!YawFits(yaw))
            {
                if (!yaw.TryLengthen(length, out Yaw eased)) return false;
                yaw = eased;
            }
            Direction way = (double s, out Vector3 ahead, out Vector3 bend) =>
            {
                angles(from + s, out double p, out double dp);
                yaw.At(s, out double y, out double dy);
                Polar(jump.heading, p, dp, y, dy, out ahead, out bend);
            };
            way(length, out Vector3 entering, out Vector3 entryBend);
            var swim = new IntegratedCurve(start, length, way,
                EndFrame(Quaternion.LookRotation(entering, Vector3.up), Vector3.Cross(entering, entryBend), start, 0f),
                s => s == 0.0 ? start.position.y : height(from + s));
            builder.Append(swim, true, knots);
            return true;

            bool YawFits(Yaw proposed)
            {
                int count = Math.Max(16, (int)Math.Ceiling(length / Spacing));
                for (int i = 0; i <= count; i++)
                {
                    double s = length * i / count;
                    angles(from + s, out double p, out double dp);
                    proposed.At(s, out _, out double dy);
                    double lateral = Math.Cos(p) * dy;
                    if (dp * dp + lateral * lateral > jump.limit * jump.limit) return false;
                }
                return true;
            }
        }

        static bool TryEntry(Jump jump, PathPoint start, out IntegratedCurve curve)
        {
            curve = null;
            Vector3 heading = Horizontal(start.Ahead, jump.heading);
            double pitch = PitchOf(start);
            double dp = PitchRate(start, heading, pitch), dy = YawRate(start);
            double depth = jump.settings.reentryDepthBL * jump.body;
            double targetHeight = jump.water - depth;
            double descent = start.position.y - targetHeight;
            if (!(descent > 0.0) || Math.Abs(pitch) >= PitchLimit) return false;
            double length = Math.Max(0.35 * jump.body, descent / Math.Max(0.08, -Math.Sin(pitch)));
            double high = double.NaN;
            bool Fits(double candidate, out double drop)
            {
                drop = -candidate * Integrate(u => Math.Sin(Angle(u, candidate)), 0, 1, 64);
                for (int i = 0; i <= 128; i++)
                {
                    double u = i / 128.0;
                    double p = Angle(u, candidate);
                    double pr = (-pitch * EaseRate(u) + dp * candidate * CarryRate(u)) / candidate;
                    double yr = dy * CarryRate(u);
                    if (p > 1e-6 || p < -PitchLimit || pr * pr + Math.Cos(p) * Math.Cos(p) * yr * yr
                        > jump.limit * jump.limit * 1.000001)
                        return false;
                }
                return true;
            }
            for (int i = 0; i < 18 && SpanLengthFits(length); i++)
            {
                bool fits = Fits(length, out double drop);
                if (fits && drop >= descent) { high = length; break; }
                length *= 1.35;
            }
            if (double.IsNaN(high)) return false;
            length = high;
            Fits(length, out double actualDrop);
            targetHeight = start.position.y - actualDrop;
            double Angle(double u, double span) => pitch * (1.0 - Ease(u)) + dp * span * Carry(u);
            curve = new IntegratedCurve(start, length, (double s, out Vector3 t, out Vector3 b) =>
            {
                double u = s / length;
                double p = Angle(u, length);
                double pr = (-pitch * EaseRate(u) + dp * length * CarryRate(u)) / length;
                Polar(heading, p, pr, dy * length * Carry(u), dy * CarryRate(u), out t, out b);
            }, EndFrame(Quaternion.LookRotation(heading, Vector3.up), Vector3.zero, start, 0f),
                s => s >= length ? targetHeight
                    : start.position.y + length * Integrate(u => Math.Sin(Angle(u, length)), 0, s / length, 32));
            return true;
        }

        static bool AppendPostEntryRecovery(Jump jump, RouteBuilder builder, Vector3 heading, bool keepApex,
            Route.RecoveryFit previous, double progress, out PathPoint target, out Route.RecoveryFit recovery)
        {
            Route.RecoveryFit state = previous.Advanced(progress);
            PathPoint accepted = default;
            bool fresh = !state.Initialized;
            // The lowest point is a result of the live underwater fit, not an immutable seam.
            // Rebuild every untravelled wet segment from its factual start; Past remains untouched.
            if (fresh || state.Initialized)
                return AppendRecoveryPreview(jump, builder, heading, keepApex, progress,
                    state.keepSide, fresh || progress < state.along - 1e-6,
                    fresh ? Handles.Length * 28 : 32, state.Initialized, state.limitAt,
                    out target, out recovery);
            var work = new RecoveryWorkBudget(32);
            if (fresh)
            {
                state.along = progress;
                state.origin = builder.End.position;
            }

            Quaternion turnTo = Quaternion.LookRotation(heading, Vector3.up);
            if (!fresh)
            {
                PathPoint fixedTarget = jump.TrackAt(state.endAt, heading, state.origin);
                float available = state.endAt - (float)builder.At;
                if (TryFitFixedScrewRecovery(builder.End, fixedTarget, turnTo, available, jump,
                    state.keepSide, out ScrewCurve fixedScrew, out Connector fixedJoin))
                {
                    builder.Append(fixedScrew, false);
                    builder.Append(fixedJoin, true);
                    state.fittedTo = fixedTarget.frame;
                    state.keepSide = fixedScrew.SignedAxis;
                    target = fixedTarget;
                    recovery = state;
                    return true;
                }
            }

            float entry = Mathf.Max(0.12f * jump.body, 0.25f / jump.limit);
            double startAt = builder.At;
            Quaternion finalTurn = turnTo;
            foreach (float turnShare in RecoveryTurnShares)
            {
                if (work.Exhausted) break;
                turnTo = Quaternion.Slerp(builder.End.frame, finalTurn, turnShare);
                Screw probe = Screw.Solve(builder.End, turnTo, entry, entry, state.keepSide, 1);
                float firstLength = Mathf.Max(entry, 1.2f * Screw.ShortestLength(
                    probe.Angle, probe.Axis, builder.End.Ahead, 1f / jump.limit));
                for (int lengthAttempt = 0; lengthAttempt < 8; lengthAttempt++)
                {
                    if (work.Exhausted) break;
                    float length = firstLength * Mathf.Pow(1.22f, lengthAttempt);
                    if (!SpanLengthFits(length)) break;
                    Screw solved = Screw.Solve(builder.End, turnTo, length, entry, state.keepSide, 1);
                    var screw = new ScrewCurve(builder.End, solved, jump.limit, 0.8f * jump.body);
                    if (!screw.Fits(jump.limit)) continue;
                    float screwEndAt = (float)(startAt + length);
                    float lower = fresh ? screwEndAt + jump.settings.recoveryLengthBL * jump.body
                        : Mathf.Max(state.endAt, screwEndAt + 1e-4f);
                    float ceiling = fresh
                        ? lower + Mathf.Max(8f * jump.body, 2f * Mathf.PI * jump.settings.minRadiusBL * jump.body)
                        : state.limitAt;
                    if (!fresh && lower > ceiling) continue;
                    PathPoint desired = jump.TrackAt(state.endAt, heading, state.origin);
                    bool material = fresh || Quaternion.Angle(state.fittedTo, desired.frame) > PostEntryHeadingTolerance;
                    float upper = material ? ceiling : lower;
                    foreach (double handle in RecoveryHandles)
                    {
                        if (work.Exhausted) break;
                        if (!Evaluate(lower, handle, screw, screwEndAt, out double lowError,
                            out Connector lowConnector, out PathPoint lowTarget))
                            continue;
                        if (Math.Abs(lowError) < 1e-5 && Accept(lower, screw, lowConnector, lowTarget, ceiling))
                        { target = accepted; recovery = state; return true; }
                        if (!(lowError > 0.0) || upper <= lower) continue;
                        const int Steps = 12;
                        float before = lower;
                        double beforeError = lowError;
                        for (int i = 1; i <= Steps; i++)
                        {
                            float after = Mathf.Lerp(lower, upper, i / (float)Steps);
                            if (!Evaluate(after, handle, screw, screwEndAt, out double afterError,
                                out Connector afterConnector, out PathPoint afterTarget))
                                continue;
                            if (Math.Abs(afterError) < 1e-5 && Accept(after, screw, afterConnector, afterTarget, ceiling))
                            { target = accepted; recovery = state; return true; }
                            if (beforeError > 0.0 && afterError < 0.0)
                            {
                                float a = before, b = after;
                                Connector join = afterConnector;
                                PathPoint endpoint = afterTarget;
                                for (int root = 0; root < 16; root++)
                                {
                                    float mid = 0.5f * (a + b);
                                    if (!Evaluate(mid, handle, screw, screwEndAt, out double error,
                                        out join, out endpoint)) break;
                                    if (error > 0.0) a = mid;
                                    else b = mid;
                                }
                                float endAt = 0.5f * (a + b);
                                if (Evaluate(endAt, handle, screw, screwEndAt, out _, out join, out endpoint)
                                    && Accept(endAt, screw, join, endpoint, ceiling))
                                { target = accepted; recovery = state; return true; }
                            }
                            before = after;
                            beforeError = afterError;
                        }
                    }
                }
            }
            target = default;
            recovery = state;
            return false;

            bool Evaluate(float endAt, double handle, ScrewCurve screw, float screwEndAt,
                out double error, out Connector join, out PathPoint endpoint)
            {
                if (!work.TryTake())
                {
                    error = double.NaN;
                    join = null;
                    endpoint = default;
                    return false;
                }
                endpoint = jump.TrackAt(endAt, heading, state.origin);
                join = null;
                if (!PointFits(endpoint, jump.limit)
                    || !Connector.TryBuild(screw.Sample(screw.Length), endpoint, handle, out join))
                {
                    error = double.NaN;
                    return false;
                }
                error = join.Length - (endAt - screwEndAt);
                return true;
            }

            bool Accept(float endAt, ScrewCurve screw, Connector join, PathPoint endpoint, float ceiling)
            {
                if (!join.Fits(jump.limit, false) || (keepApex && !join.Below(jump.pitch.ApexHeight))) return false;
                join.SetDistance(endAt - (float)(startAt + screw.Length));
                builder.Append(screw, false);
                builder.Append(join, true);
                accepted = endpoint;
                state.endAt = endAt;
                if (fresh) state.limitAt = ceiling;
                state.fittedTo = endpoint.frame;
                state.keepSide = screw.SignedAxis;
                return true;
            }
        }

        static bool AppendRecoveryPreview(Jump jump, RouteBuilder builder, Vector3 heading, bool keepApex,
            double progress, Vector3 keepSide, bool requireDepth, int connectorBudget,
            bool preserveHorizon, float preservedLimit,
            out PathPoint target, out Route.RecoveryFit recovery)
        {
            double recoveryBegins = builder.At;
            PathPoint start = builder.End;
            if (requireDepth && start.position.y > jump.DepthY + 1e-5f && PitchOf(start) >= -1e-4)
            {
                if (!TryEntry(jump, start, out IntegratedCurve plunge))
                {
                    target = default;
                    recovery = default;
                    return false;
                }
                builder.Append(plunge, true);
                start = builder.End;
            }
            PathPoint solveStart = start;
            solveStart.frame = PathPoint.Facing(start.Ahead, false, start.frame);
            Quaternion turnTo = Quaternion.LookRotation(heading, Vector3.up);
            float entry = Mathf.Max(0.12f * jump.body, 0.25f / jump.limit);
            Screw probe = Screw.Solve(solveStart, turnTo, entry, entry, keepSide, 1);
            float length = Mathf.Max(entry, 1.2f * Screw.ShortestLength(
                probe.Angle, probe.Axis, start.Ahead, 1f / jump.limit));
            ScrewCurve turn = null;
            Connector join = null;
            Screw choice = default;
            Vector3 origin = default;
            target = default;
            var connectorWork = new RecoveryWorkBudget(connectorBudget);
            for (int i = 0; i < 12 && !connectorWork.Exhausted && SpanLengthFits(length); i++, length *= 1.3f)
            {
                choice = Screw.Solve(solveStart, turnTo, length, Mathf.Min(length, entry), keepSide, 1);
                var candidate = new ScrewCurve(start, choice, jump.limit, 0.8f * jump.body);
                if (!candidate.Fits(jump.limit) || (requireDepth && candidate.MinimumY > jump.DepthY + 1e-5f))
                    continue;
                PathPoint screwEnd = candidate.Sample(candidate.Length);
                Vector3 candidateOrigin = screwEnd.position;
                if (!TryPhaseConnector(jump, screwEnd, recoveryBegins + candidate.Length,
                    heading, candidateOrigin, keepApex, connectorWork, out target, out join))
                    continue;
                turn = candidate;
                origin = candidateOrigin;
                break;
            }
            if (turn == null) { target = default; recovery = default; return false; }
            builder.Append(turn, false);
            builder.Append(join, true);
            float endAt = (float)builder.At;
            // A new heading may reshape and move every untravelled point, including the deepest one, but it
            // cannot buy an endless new horizon. Once no refit fits before the launch-time limit, the last
            // accepted route remains and reaches its surface handoff.
            if (preserveHorizon && endAt > preservedLimit + 1e-5f)
            {
                target = default;
                recovery = default;
                return false;
            }
            double deepest = builder.DeepestAt(recoveryBegins);
            builder.InsertKnot((float)deepest);
            float limitAt = preserveHorizon ? preservedLimit : endAt + Mathf.Max(10f * jump.body,
                2f * Mathf.PI * jump.settings.minRadiusBL * jump.body);
            recovery = new Route.RecoveryFit(Math.Max(progress, deepest), endAt, limitAt,
                target.frame, choice.SignedAxis, origin);
            return true;
        }

        static bool TryPhaseConnector(Jump jump, PathPoint from, double start, Vector3 heading, Vector3 origin,
            bool keepApex, RecoveryWorkBudget work, out PathPoint target, out Connector result)
        {
            double nominal = jump.settings.recoveryLengthBL * jump.body;
            target = default;
            result = null;
            foreach (double handle in Handles)
            {
                double guess = nominal, low = double.NaN, high = double.NaN;
                for (int i = 0; i < 28 && SpanLengthFits(guess); i++)
                {
                    if (!work.TryTake()) return false;
                    target = jump.TrackAt(start + guess, heading, origin);
                    if (!PointFits(target, jump.limit) || !Connector.TryBuild(from, target, handle, out Connector connector))
                        break;
                    double error = connector.Length - guess;
                    if (Math.Abs(error) < 1e-6)
                    {
                        if (connector.Fits(jump.limit) && (!keepApex || connector.Below(jump.pitch.ApexHeight)))
                        {
                            connector.SetDistance(guess);
                            result = connector;
                            return true;
                        }
                        break;
                    }
                    if (error > 0.0) low = guess;
                    else high = guess;
                    guess = !double.IsNaN(low) && !double.IsNaN(high)
                        ? (low + high) * 0.5 : connector.Length;
                }
            }
            return false;
        }

        static bool TryFitFixedScrewRecovery(PathPoint from, PathPoint target, Quaternion turnTo, float available,
            Jump jump, Vector3 keepSide, out ScrewCurve screwCurve, out Connector connector)
        {
            screwCurve = null;
            connector = null;
            if (!(available > 2e-4f)) return false;
            float entry = Mathf.Min(available * 0.45f, Mathf.Max(0.12f * jump.body, 0.25f / jump.limit));
            Screw probe = Screw.Solve(from, turnTo, entry, entry, keepSide, 1);
            float least = Mathf.Max(entry, 1.2f * Screw.ShortestLength(
                probe.Angle, probe.Axis, from.Ahead, 1f / jump.limit));
            float most = available - 1e-4f;
            if (!(least < most)) return false;

            foreach (double handle in RecoveryHandles)
            {
                float before = least;
                if (!Evaluate(before, handle, out double beforeError, out _, out _)) continue;
                const int Probes = 8;
                for (int i = 1; i <= Probes; i++)
                {
                    float after = Mathf.Lerp(least, most, i / (float)Probes);
                    if (!Evaluate(after, handle, out double afterError, out _, out _))
                    {
                        before = after;
                        beforeError = double.NaN;
                        continue;
                    }
                    if (!double.IsNaN(beforeError) && Math.Sign(beforeError) != Math.Sign(afterError))
                    {
                        float low = before, high = after;
                        double lowError = beforeError;
                        for (int root = 0; root < 16; root++)
                        {
                            float mid = 0.5f * (low + high);
                            if (!Evaluate(mid, handle, out double error, out _, out _)) break;
                            if (Math.Sign(error) == Math.Sign(lowError)) { low = mid; lowError = error; }
                            else high = mid;
                        }
                        if (Accept(0.5f * (low + high), handle, out screwCurve, out connector)) return true;
                    }
                    before = after;
                    beforeError = afterError;
                }
            }
            return false;

            bool Evaluate(float length, double handle, out double error, out Screw screw, out Connector join)
            {
                screw = Screw.Solve(from, turnTo, length, entry, keepSide, 1);
                int steps = Mathf.Max(1, Mathf.CeilToInt(length / 0.005f));
                PathPoint end = from;
                end.position = screw.End(steps);
                end.frame = screw.FrameAt(length);
                end.turn = end.turnChange = Vector3.zero;
                join = null;
                if (!Connector.TryBuild(end, target, handle, out join))
                {
                    error = double.NaN;
                    return false;
                }
                error = length + join.Length - available;
                return true;
            }

            bool Accept(float length, double handle, out ScrewCurve curve, out Connector join)
            {
                if (!Evaluate(length, handle, out _, out Screw screw, out join))
                {
                    curve = null;
                    return false;
                }
                curve = new ScrewCurve(from, screw, jump.limit, 0.8f * jump.body);
                if (!curve.Fits(jump.limit) || !join.Fits(jump.limit, false)) return false;
                join.SetDistance(available - length);
                return true;
            }
        }

        static bool SameTrackTarget(PathPoint a, PathPoint b) =>
            a.position.Equals(b.position) && a.frame.Equals(b.frame) && a.turn.Equals(b.turn)
            && a.turnChange.Equals(b.turnChange) && a.weight == b.weight && a.roll == b.roll;

        static readonly double[] Handles = { 0.24, 0.30, 0.18, 0.36, 0.42, 0.50, 0.58 };
        static readonly double[] RecoveryHandles =
            { 0.24, 0.30, 0.18, 0.36, 0.42, 0.50, 0.58, 0.68, 0.78, 0.88, 1.0, 1.2, 1.5 };
        static readonly float[] RecoveryTurnShares = { 1f, 0.98f, 0.95f, 0.9f, 0.85f, 0.7f, 0.55f, 0.4f };

        sealed class RecoveryWorkBudget
        {
            int remaining;
            public bool Exhausted => remaining <= 0;

            public RecoveryWorkBudget(int evaluations) => remaining = evaluations;

            public bool TryTake()
            {
                if (remaining <= 0) return false;
                remaining--;
                return true;
            }
        }

        static bool TryConnector(PathPoint from, PathPoint to, float limit, double minimum, out Connector result,
            float? ceiling = null, bool ceilingAtStart = false, bool ceilingAtEnd = false)
        {
            foreach (double handle in Handles)
                if (Connector.TryBuild(from, to, handle, out result) && result.Length >= minimum && result.Fits(limit)
                    && (!ceiling.HasValue || result.Below(ceiling.Value, ceilingAtStart, ceilingAtEnd)))
                    return true;
            result = null;
            return false;
        }

        static bool RouteFits(Jump jump, Route route, HeadingCone? cone)
        {
            if (!route.waterExit && (!(route.launch < route.airborne && route.airborne < route.reentry && route.reentry < route.end)
                || (!route.apexAbandoned && !(route.launch < route.apex && route.apex < route.airborne))))
                return false;
            if (!route.waterExit && route.airborne > (float)route.from)
            {
                PathPoint entry = route.At(route.airborne);
                if (Mathf.Abs(entry.position.y - jump.water) > 1e-5f || entry.Ahead.y >= -1e-3f) return false;
            }
            if (!route.waterExit && route.reentry > (float)route.from
                && route.At(route.reentry).position.y > jump.DepthY + 1e-5f)
                return false;

            PathPoint a = route.start;
            PathPoint before = a;
            if (!FitsSample(a, route.from)) return false;
            foreach (PathPoint b in route.points)
            {
                if (!(b.s > a.s) || !FitsSample(b, route.from + b.s)) return false;
                int count = Math.Max(1, Mathf.CeilToInt((b.s - a.s) / Spacing));
                PathPoint previous = a;
                for (int i = 1; i <= count; i++)
                {
                    float s = i == count ? b.s : Mathf.Lerp(a.s, b.s, i / (float)count);
                    if (s <= previous.s) continue; // Rounding within a retained microscopic prefix.
                    PathPoint point = PathPoint.Between(a, b, s);
                    if (!FitsSample(point, route.from + s)) return false;
                    double at = route.from + s;
                    float y = point.position.y;
                    if (!route.waterExit && ((!route.apexAbandoned && y > jump.pitch.ApexHeight)
                        || (at > route.launch + 1e-6 && at < route.airborne - 1e-6 && y < jump.water - 1e-5f)
                        || (at > route.airborne + 1e-6 && at < route.reentry - 1e-6
                            && (y > jump.water + 1e-5f || point.Ahead.y >= 0f))))
                        return false;
                    float ds = point.s - previous.s;
                    if (ds >= 1e-4f)
                    {
                        Vector3 chord = (point.position - previous.position) / ds;
                        float precision = 3e-7f * Mathf.Max(1f, point.position.magnitude) / ds;
                        float frameDelta = Vector3.Cross(previous.Ahead, point.Ahead).magnitude;
                        if (Vector3.Distance(chord, 0.5f * (previous.Ahead + point.Ahead)) > 0.01f + precision
                            || frameDelta > jump.limit * ds * 1.015f + 2e-6f)
                            return false;
                        // In addition to the exact differential curvature, measure the published positions
                        // across knots. Account for world-space float roundoff when differencing twice.
                        float priorDs = previous.s - before.s;
                        if (priorDs >= 5e-4f && ds >= 5e-4f)
                        {
                            Vector3 incoming = (previous.position - before.position) / priorDs;
                            float step = 0.5f * (priorDs + ds);
                            float uncertainty = precision * (1 + ds / priorDs);
                            if (Vector3.Distance(chord, incoming) > jump.limit * step * 1.02f + uncertainty)
                                return false;
                        }
                    }
                    before = previous;
                    previous = point;
                }
                a = b;
            }
            return route.points.Count > 0;

            bool FitsSample(PathPoint p, double at)
            {
                double coneEnd = jump.useRibbon ? route.airborne : route.reentry;
                return PointFits(p, jump.limit)
                    && (!cone.HasValue || at > coneEnd + 1e-6 || cone.Value.Contains(p.Ahead));
            }
        }

        void RequirePath(SwimPath path)
        {
            if (jump == null || path != jump.path)
                throw new InvalidOperationException("Commit a launch candidate for this path before replanning the jump.");
        }

        internal sealed class Jump
        {
            public readonly SwimPath path;
            public readonly DolphinJumpSettings settings;
            public readonly float body, water, limit;
            public readonly bool useRibbon, initialDiveMode;
            public readonly float diveDepthMeters;
            readonly double beganForwardAt;
            public readonly Vector3 heading;
            public readonly PitchProfile pitch;
            public readonly Func<float, Vector3, Vector3, PathPoint> track;

            public Jump(SwimPath path, DolphinJumpSettings settings, float body, float water,
                Vector3 heading, PitchProfile pitch, Func<float, Vector3, Vector3, PathPoint> track,
                bool useRibbon = false, float diveDepthMeters = 0f, bool initialDiveMode = false)
            {
                this.path = path;
                this.settings = settings;
                this.body = body;
                this.water = water;
                this.heading = heading;
                this.pitch = pitch;
                this.track = track;
                this.useRibbon = useRibbon;
                this.diveDepthMeters = diveDepthMeters;
                this.initialDiveMode = initialDiveMode;
                beganForwardAt = path.ExactForwardTravelled;
                limit = 1f / (settings.minRadiusBL * body);
            }

            public double Distance(SwimPath path) => path.ExactForwardTravelled - beganForwardAt;
            public float DepthY => water - settings.reentryDepthBL * body;
            public Vector3 Heading(float angle) => Quaternion.AngleAxis(angle, Vector3.up) * heading;
            // Waves phase off factual arc length, even when a contact excursion spent none of the committed route.
            public PathPoint TrackAt(double relative, Vector3 direction, Vector3 origin) =>
                track((float)(path.ExactTravelled + (relative - Distance(path))), direction, origin);
        }

        internal sealed class Route
        {
            public struct RecoveryFit
            {
                public double along;
                public float endAt, limitAt;
                public Quaternion fittedTo;
                public Vector3 keepSide, origin;

                public bool Initialized => endAt > 0f && Unit(fittedTo);
                public bool Valid => Initialized && along < endAt - 1e-5;

                public RecoveryFit Advanced(double progress)
                {
                    RecoveryFit result = this;
                    result.along = Math.Max(along, progress);
                    return result;
                }

                public RecoveryFit Shifted(double distance)
                {
                    RecoveryFit result = this;
                    result.along += distance;
                    result.endAt += (float)distance;
                    result.limitAt += (float)distance;
                    return result;
                }

                public RecoveryFit(double along, float endAt, float limitAt, Quaternion fittedTo,
                    Vector3 keepSide, Vector3 origin)
                {
                    this.along = along;
                    this.endAt = endAt;
                    this.limitAt = limitAt;
                    this.fittedTo = fittedTo;
                    this.keepSide = keepSide;
                    this.origin = origin;
                }
            }

            public PathPoint start, target;
            public double from;
            public float launch, apex, airborne, reentry, end, connectorEnd, blendEnd;
            public bool collision, apexAbandoned, waterExit;
            public RecoveryFit recovery;
            public Route steeringElevation;
            public RibbonCurve ribbon;
            public List<PathPoint> points;
            public PathPoint At(double distance) => SamplePoints(start, points, (float)(distance - from));
        }

        sealed class RouteBuilder
        {
            public readonly double From;
            public readonly List<PathPoint> Points = new List<PathPoint>();
            readonly PathPoint start;
            double at;
            public double At => at;
            public PathPoint End => Points.Count == 0 ? start : Points[Points.Count - 1];

            public RouteBuilder(PathPoint start, double from)
            {
                this.start = start;
                From = at = from;
            }

            public PathPoint AtDistance(double s) => SamplePoints(start, Points, (float)(s - From));

            public double DeepestAt(double from)
            {
                double deepestAt = Math.Max(From, from);
                float deepestY = AtDistance(deepestAt).position.y;
                foreach (PathPoint point in Points)
                {
                    double station = From + point.s;
                    if (station < from || point.position.y >= deepestY) continue;
                    deepestY = point.position.y;
                    deepestAt = station;
                }
                return deepestAt;
            }

            public void Copy(PathPoint point)
            {
                Points.Add(point);
                at = From + point.s;
            }

            public void CopySuffix(Route old, double from, double to)
            {
                double offset = at - from;
                foreach (PathPoint original in old.points)
                {
                    double distance = old.from + original.s;
                    if (distance <= from) continue;
                    if (distance >= to) break;
                    PathPoint point = original;
                    point.s = (float)(distance + offset - From);
                    if (point.s > End.s) Points.Add(point);
                }
                PathPoint end = old.At(to);
                end.s = (float)(to + offset - From);
                end.jumpKnot = true;
                if (end.s > End.s) Points.Add(end);
                at = to + offset;
            }

            public void Append(Curve curve, bool endKnot, params double[] knots)
            {
                AppendSpan(curve, curve.Length, endKnot, knots);
            }

            public void Append(RibbonCurve curve, bool endKnot, params double[] knots)
            {
                AppendSpan(curve, curve.Length, endKnot, knots);
            }

            void AppendSpan(ISwimPathCurve curve, double length, bool endKnot, params double[] knots)
            {
                double from = at;
                int i = 0;
                for (double s = Spacing; s < length - 1e-4; s += Spacing)
                {
                    while (i < knots.Length && knots[i] - from <= s + 1e-4)
                    {
                        double knot = knots[i++] - from;
                        if (knot > 0 && knot < length) Add(knot, true);
                    }
                    if (s - (at - from) > 1e-4) Add(s, false);
                }
                for (; i < knots.Length; i++)
                    if (knots[i] > from && knots[i] < from + length)
                        Add(knots[i] - from, true);
                Add(length, endKnot);

                void Add(double s, bool exact)
                {
                    PathPoint point = curve.Sample(s);
                    point.s = (float)(from + s - From);
                    point.jumpKnot = exact;
                    if (point.s > End.s) Points.Add(point);
                    at = from + s;
                }
            }

            public void InsertKnot(float distance)
            {
                float s = (float)(distance - From);
                if (s <= 0f || Points.Count == 0) return;
                int index = Points.FindIndex(p => p.s >= s);
                if (index < 0) index = Points.Count - 1;
                PathPoint knot = SamplePoints(start, Points, s);
                knot.jumpKnot = true;
                if (Points[index].s == knot.s) Points[index] = knot;
                else Points.Insert(index, knot);
            }

            public bool TryDescendingCrossing(float height, float from, out float crossing)
            {
                crossing = 0;
                double before = Math.Max(from, From);
                float beforeY = AtDistance(before).position.y;
                foreach (PathPoint point in Points)
                {
                    double after = From + point.s;
                    if (after <= before) continue;
                    if (beforeY > height && point.position.y <= height)
                    {
                        double lo = before, hi = after;
                        for (int i = 0; i < 32; i++)
                        {
                            double mid = (lo + hi) * 0.5;
                            if (AtDistance(mid).position.y > height) lo = mid;
                            else hi = mid;
                        }
                        crossing = (float)(0.5 * (lo + hi));
                        return AtDistance(crossing).Ahead.y < -1e-3f;
                    }
                    before = after;
                    beforeY = point.position.y;
                }
                return false;
            }

            public Route Build(float launch, float apex, float airborne, float reentry, PathPoint target, Vector3 origin, Vector3 heading,
                Route.RecoveryFit recovery, bool collision = false, bool abandoned = false,
                float connectorEnd = 0f, float blendEnd = 0f)
            {
                return new Route { start = start, from = From, points = Points, launch = launch, apex = apex,
                    airborne = airborne, reentry = reentry, end = (float)at, target = target,
                    collision = collision, apexAbandoned = abandoned,
                    connectorEnd = connectorEnd, blendEnd = blendEnd,
                    recovery = recovery };
            }
        }

        // Exact Otter.html two-layer recovery state: base screw (heading + pitch + depth) plus
        // outer 3D Bulge Coil and inside-shoulder-down bank. Distances are in body lengths (BL).
        internal struct RibbonState
        {
            public Vector3 basePos;
            public float baseYaw, basePitch;
            public float pitchRate, guidePitchRate, guideTravel;
            public float turn;      // rad / BL (+ = right)
            public int side;        // hysteresis turn side (-1, 0, +1)
            public float bank;      // rad (+ = right / inside shoulder down)
            public bool diveMode;
            public bool reachedDepth;
            public bool coilActive;
            public int coilSign;
            public float coilS, coilLength, coilAmp;
        }

        static bool AppendRibbonRecovery(Jump jump, RouteBuilder builder, Vector3 aimHeading,
            RibbonState? priorState, bool diveMode, bool needReentry,
            out float reentryAt, out PathPoint target, out RibbonCurve ribbon, float minLengthMeters = 0f)
        {
            reentryAt = (float)builder.At;
            target = builder.End;
            ribbon = null;
            PathPoint start = builder.End;
            if (!PointFits(start, jump.limit)) return false;

            float aimYaw = Mathf.Atan2(aimHeading.x, aimHeading.z);
            RibbonState initial = priorState.HasValue
                ? priorState.Value
                : RibbonCurve.StateFromPoint(start, jump.body, jump.water, jump.settings.reentryDepthBL, diveMode);
            if (initial.diveMode != diveMode) RibbonCurve.BeginDepthGuide(ref initial, start, jump.body);
            initial.diveMode = diveMode;
            if (initial.diveMode) initial.reachedDepth = true;

            // Prefer full Otter.html 0.24 BL bulge amplitude; fall back gracefully only if a tight
            // minRadiusBL curvature cap needs a gentler bulge.
            float[] amps = { 0.24f, 0.20f, 0.16f, 0.12f, 0.08f, 0f };
            for (int a = 0; a < amps.Length; a++)
            {
                if (!RibbonCurve.TryBuild(jump, start, builder.At, initial, aimYaw, amps[a], needReentry,
                    minLengthMeters, out ribbon))
                    continue;
                if (needReentry && ribbon.ReentryLocalS > 1e-5 && ribbon.ReentryLocalS < ribbon.Length - 1e-5)
                {
                    reentryAt = (float)(builder.At + ribbon.ReentryLocalS);
                    builder.Append(ribbon, true, builder.At + ribbon.ReentryLocalS);
                }
                else
                {
                    reentryAt = (float)builder.At;
                    builder.Append(ribbon, true);
                }
                target = builder.End;
                return true;
            }
            return false;
        }

        internal sealed class RibbonCurve : ISwimPathCurve
        {
            const float BaseStepBL = 0.02f;
            const float SurfaceMarginM = 0.004f;
            const float TurnRadiusBaseBL = 0.68f;
            const float TurnDamp = 5.4f;
            const float PitchDamp = 5.0f;
            const float BankDamp = 5.0f;
            const float MaxBankDeg = 35f;
            const float PlungePitchRate = 0.51f;
            const float RisePitchRate = 1.75f;
            const float DepthGuideBridgeBL = 0.12f;
            const float BulgeLengthBL = 2.55f;
            const float BulgeTriggerDeg = 76f;
            const int MaxSteps = 400;

            readonly double startRouteS;
            readonly PathPoint start;
            readonly double[] arcS;
            readonly Vector3[] pos, ahead, turn, turnChange;
            readonly float[] worldRoll;
            readonly TrajectoryBridge[] centreline, bank;
            readonly RibbonState[] states;
            readonly float weight, semanticRoll;

            public readonly double Length;
            public readonly double ReentryLocalS;
            public readonly bool DiveMode;

            RibbonCurve(double startRouteS, PathPoint start, double[] arcS, Vector3[] pos, Vector3[] ahead,
                float[] worldRoll, Vector3[] turn, Vector3[] turnChange, RibbonState[] states,
                TrajectoryBridge[] centreline, TrajectoryBridge[] bank, double reentryLocalS, bool diveMode)
            {
                this.startRouteS = startRouteS;
                this.start = start;
                this.arcS = arcS;
                this.pos = pos;
                this.ahead = ahead;
                this.worldRoll = worldRoll;
                this.turn = turn;
                this.turnChange = turnChange;
                this.states = states;
                this.centreline = centreline;
                this.bank = bank;
                weight = start.weight;
                semanticRoll = start.roll;
                Length = arcS[arcS.Length - 1];
                ReentryLocalS = reentryLocalS;
                DiveMode = diveMode;
            }

            public RibbonCurve Shifted(double shift) => new RibbonCurve(
                startRouteS + shift, start, arcS, pos, ahead, worldRoll, turn, turnChange, states,
                centreline, bank, ReentryLocalS, DiveMode);

            public static RibbonState StateFromPoint(PathPoint p, float body, float waterY, float reentryDepthBL, bool diveMode)
            {
                Vector3 fwd = p.Ahead;
                float pitch = Mathf.Asin(Mathf.Clamp(fwd.y, -0.999f, 0.999f));
                float yaw = Mathf.Atan2(fwd.x, fwd.z);
                float roll = (float)WorldRollRad(p);
                float depthBL = (waterY - p.position.y) / body;
                return new RibbonState
                {
                    basePos = p.position,
                    baseYaw = yaw,
                    basePitch = pitch,
                    guideTravel = DepthGuideBridgeBL,
                    turn = Mathf.Clamp((float)YawRate(p) * body, -1f / TurnRadiusBaseBL, 1f / TurnRadiusBaseBL),
                    side = 0,
                    bank = Mathf.Clamp(-roll, -45f * Mathf.Deg2Rad, 45f * Mathf.Deg2Rad),
                    diveMode = diveMode,
                    reachedDepth = diveMode || depthBL >= reentryDepthBL - 1e-4f,
                    coilActive = false,
                    coilSign = 0,
                    coilS = 0f,
                    coilLength = BulgeLengthBL,
                    coilAmp = 0.24f
                };
            }

            public RibbonState StateAt(double routeS) => StateAtLocal(routeS - startRouteS);

            public static void BeginDepthGuide(ref RibbonState state, PathPoint start, float body)
            {
                state.guidePitchRate = state.coilActive ? state.pitchRate
                    : body * (float)PitchRate(start, Horizontal(start.Ahead, Vector3.forward), PitchOf(start));
                state.guideTravel = 0f;
            }

            internal RibbonState StateAtLocal(double s)
            {
                if (s <= 0.0 || states.Length == 1) return states[0];
                int last = states.Length - 1;
                if (s >= Length) return states[last];
                int i = Bracket(s);
                double ds = arcS[i + 1] - arcS[i];
                float t = ds > 1e-9 ? (float)((s - arcS[i]) / ds) : 0f;
                RibbonState a = states[i], b = states[i + 1];
                RibbonState st = a;
                st.basePos = Vector3.Lerp(a.basePos, b.basePos, t);
                st.baseYaw = WrapAngleRad(a.baseYaw + WrapAngleRad(b.baseYaw - a.baseYaw) * t);
                st.basePitch = Mathf.Lerp(a.basePitch, b.basePitch, t);
                st.pitchRate = Mathf.Lerp(a.pitchRate, b.pitchRate, t);
                st.guideTravel = Mathf.Lerp(a.guideTravel, b.guideTravel, t);
                st.turn = Mathf.Lerp(a.turn, b.turn, t);
                st.bank = Mathf.Lerp(a.bank, b.bank, t);
                st.side = t >= 0.5f ? b.side : a.side;
                st.reachedDepth = a.reachedDepth || (t >= 0.5f && b.reachedDepth);
                if (a.coilActive && b.coilActive)
                {
                    st.coilS = Mathf.Lerp(a.coilS, b.coilS, t);
                }
                else if (b.coilActive && !a.coilActive && t >= 0.5f)
                {
                    st.coilActive = true;
                    st.coilSign = b.coilSign;
                    st.coilLength = b.coilLength;
                    st.coilAmp = b.coilAmp;
                    st.coilS = b.coilS * t;
                }
                else if (a.coilActive && !b.coilActive && t >= 0.5f)
                {
                    st.coilActive = false;
                    st.coilS = 0f;
                }
                return st;
            }

            public static bool TryBuild(Jump jump, PathPoint start, double startRouteS, RibbonState initial,
                float aimYaw, float bulgeAmp, bool needReentry, float minLengthMeters, out RibbonCurve curve)
            {
                curve = null;
                float body = jump.body;
                float waterY = jump.water;
                float limit = jump.limit;
                float limitBL = limit * body;
                float turnRadiusBL = Mathf.Max(TurnRadiusBaseBL, jump.settings.minRadiusBL);
                float maxTurn = 1f / turnRadiusBL;
                float surfaceDepthBL = SurfaceMarginM / body;
                float diveDepthBL = Mathf.Max(jump.settings.reentryDepthBL + 0.05f, jump.diveDepthMeters / body);

                // Integrate and fit local displacements, so world position rounding
                // does not get divided by a small arc step twice when solving bend.
                RibbonState st = initial;
                st.bank = -(float)WorldRollRad(start);
                Vector3 coilOffset = RibbonOffset(st, body);
                Vector3 baseOffset = st.basePos - start.position;
                if ((baseOffset + coilOffset).sqrMagnitude < 1e-4f) baseOffset = -coilOffset;
                st.basePos = start.position + baseOffset;
                float surfaceOffset = waterY - start.position.y;
                float depthOffset = jump.DepthY - start.position.y;

                var stateList = new List<RibbonState>(220);
                var posList = new List<Vector3>(220);
                var arcList = new List<double>(220);
                stateList.Add(st);
                posList.Add(Vector3.zero);
                arcList.Add(0.0);

                float turnAlpha = 1f - Mathf.Exp(-TurnDamp * BaseStepBL);
                float pitchAlpha = 1f - Mathf.Exp(-PitchDamp * BaseStepBL);
                float bankAlpha = 1f - Mathf.Exp(-BankDamp * BaseStepBL);
                float maxBankRadTarget = MaxBankDeg * Mathf.Deg2Rad;
                bool passedReentry = !needReentry || start.Ahead.y >= 0f;
                Vector3 prevPos = Vector3.zero;
                double totalArc = 0.0;

                for (int k = 1; k <= MaxSteps; k++)
                {
                    float error = WrapAngleRad(aimYaw - st.baseYaw);
                    if (st.side == 0 && Mathf.Abs(error) > 95f * Mathf.Deg2Rad)
                    {
                        st.side = Mathf.Abs(error) > 175f * Mathf.Deg2Rad
                            ? (Mathf.Abs(st.turn) > 1e-4f ? (st.turn > 0f ? 1 : -1) : (error >= 0f ? 1 : -1))
                            : (error >= 0f ? 1 : -1);
                    }
                    if (st.side != 0 && Mathf.Abs(error) > 135f * Mathf.Deg2Rad && error * st.side < 0f)
                        error += st.side * (2f * Mathf.PI);
                    if (Mathf.Abs(error) < 50f * Mathf.Deg2Rad)
                        st.side = 0;

                    if (!st.coilActive && bulgeAmp > 1e-4f && Mathf.Abs(error) > BulgeTriggerDeg * Mathf.Deg2Rad)
                    {
                        st.coilActive = true;
                        st.coilSign = st.side != 0 ? st.side : (error >= 0f ? 1 : -1);
                        st.coilS = 0f;
                        st.coilLength = BulgeLengthBL;
                        st.coilAmp = bulgeAmp;
                    }

                    if (st.coilActive)
                    {
                        st.coilS += BaseStepBL;
                        if (st.coilS >= st.coilLength)
                        {
                            st.coilActive = false;
                            st.coilS = 0f;
                        }
                    }

                    float desiredTurn = Mathf.Clamp(error * 3f, -maxTurn, maxTurn);
                    st.turn += (desiredTurn - st.turn) * turnAlpha;
                    float prevYaw = st.baseYaw;
                    st.baseYaw = WrapAngleRad(st.baseYaw + st.turn * BaseStepBL);

                    float baseDepthBL = (surfaceOffset - baseOffset.y) / body;
                    if (baseDepthBL >= jump.settings.reentryDepthBL - 1e-4f)
                        st.reachedDepth = true;
                    float plungeStopBL = (1f - Mathf.Cos(Mathf.Min(0f, st.basePitch))) / PlungePitchRate;
                    bool mustDip = !st.diveMode && !st.reachedDepth
                        && (baseDepthBL + plungeStopBL < jump.settings.reentryDepthBL + 0.005f);
                    float targetDepthBL = st.diveMode
                        ? diveDepthBL
                        : (mustDip ? jump.settings.reentryDepthBL + 0.03f : surfaceDepthBL);
                    float targetY = surfaceOffset - targetDepthBL * body;
                    float dyBL = (targetY - baseOffset.y) / body;
                    float wantPitch = Mathf.Atan(Mathf.Clamp(dyBL * 2.8f, -0.75f, 0.65f));
                    float riseBlend = Mathf.SmoothStep(0f, 1f, (st.basePitch + 0.04f) / 0.08f);
                    float maxPitchRate = !st.diveMode ? Mathf.Lerp(PlungePitchRate, RisePitchRate, riseBlend) : RisePitchRate;
                    float horizCurv = Mathf.Abs(Mathf.Cos(st.basePitch) * st.turn);
                    float baseCurvCap = (st.coilActive ? 0.62f : 0.88f) * limitBL;
                    float pitchCap = horizCurv < baseCurvCap
                        ? Mathf.Sqrt(baseCurvCap * baseCurvCap - horizCurv * horizCurv)
                        : 0.25f * limitBL;
                    maxPitchRate = Mathf.Min(maxPitchRate, pitchCap);
                    float maxPitchDelta = maxPitchRate * BaseStepBL;
                    float prevPitch = st.basePitch;
                    float pitchDelta;
                    if (!st.diveMode)
                    {
                        // Smooth continuous surface-flare envelope: rides constant curvature brakeRate
                        // into pitch = 0 at waterY - SurfaceMarginM without overshooting or chattering.
                        float roomBL = Mathf.Max(0f, (targetY - baseOffset.y) / body);
                        float brakeRate = Mathf.Max(0.5f, 0.80f * maxPitchRate);
                        float maxSafePitch = Mathf.Acos(Mathf.Clamp(1f - brakeRate * roomBL, -1f, 1f));
                        if (wantPitch > maxSafePitch) wantPitch = maxSafePitch;
                        if (st.basePitch > maxSafePitch)
                            pitchDelta = -Mathf.Min(st.basePitch - maxSafePitch, maxPitchDelta);
                        else
                            pitchDelta = Mathf.Clamp((wantPitch - st.basePitch) * pitchAlpha, -maxPitchDelta, maxPitchDelta);
                    }
                    else
                    {
                        pitchDelta = Mathf.Clamp((wantPitch - st.basePitch) * pitchAlpha, -maxPitchDelta, maxPitchDelta);
                    }
                    if (st.guideTravel < DepthGuideBridgeBL)
                    {
                        // A new depth guide may call for the opposite curvature.
                        // Integrate the inherited rate before building the positions;
                        // an interpolator alone cannot repair that turn inside one knot.
                        float share = TrajectoryBridge.Fade(st.guideTravel + 0.5f * BaseStepBL, DepthGuideBridgeBL).x;
                        pitchDelta = Mathf.Lerp(st.guidePitchRate * BaseStepBL, pitchDelta, share);
                        st.guideTravel += BaseStepBL;
                    }
                    st.pitchRate = pitchDelta / BaseStepBL;
                    st.basePitch += pitchDelta;

                    float midYaw = prevYaw + 0.5f * st.turn * BaseStepBL;
                    float midPitch = 0.5f * (prevPitch + st.basePitch);
                    float planar = BaseStepBL * Mathf.Cos(midPitch);
                    baseOffset += new Vector3(
                        Mathf.Sin(midYaw) * planar,
                        Mathf.Sin(midPitch) * BaseStepBL,
                        Mathf.Cos(midYaw) * planar) * body;
                    st.basePos = start.position + baseOffset;

                    float targetBank = maxBankRadTarget * Mathf.Clamp(st.turn * turnRadiusBL, -1f, 1f);
                    st.bank += (targetBank - st.bank) * bankAlpha;

                    Vector3 nextPos = baseOffset + RibbonOffset(st, body);
                    double ds = Vector3.Distance(prevPos, nextPos);
                    if (ds < 1e-6) continue;
                    totalArc += ds;
                    stateList.Add(st);
                    posList.Add(nextPos);
                    arcList.Add(totalArc);

                    if (!passedReentry)
                    {
                        if (st.diveMode ? nextPos.y <= depthOffset : nextPos.y >= prevPos.y && prevPos.y <= depthOffset)
                            passedReentry = true;
                    }
                    prevPos = nextPos;

                    if (k >= 12 && passedReentry && !st.coilActive && totalArc >= minLengthMeters)
                    {
                        float depthErrBL = Mathf.Abs(targetY - baseOffset.y) / body;
                        float yawErr = Mathf.Abs(WrapAngleRad(aimYaw - st.baseYaw));
                        float pitchRateNow = Mathf.Abs(pitchDelta) / BaseStepBL;
                        if (depthErrBL < 0.004f
                            && Mathf.Abs(st.basePitch) < 0.5f * Mathf.Deg2Rad
                            && pitchRateNow < 0.15f
                            && yawErr < 1.5f * Mathf.Deg2Rad
                            && Mathf.Abs(st.bank) < 1.5f * Mathf.Deg2Rad)
                            break;
                    }
                }

                int count = posList.Count;
                if (count < 3) return false;

                double[] arcArr = arcList.ToArray();
                Vector3[] posArr = posList.ToArray();
                RibbonState[] stateArr = stateList.ToArray();
                var aheadArr = new Vector3[count];
                var bendArr = new Vector3[count];
                var rollArr = new float[count];
                var turnArr = new Vector3[count];
                var turnChangeArr = new Vector3[count];

                aheadArr[0] = start.Ahead;
                for (int i = 1; i < count - 1; i++)
                {
                    if (!stateArr[i - 1].coilActive && !stateArr[i].coilActive && !stateArr[i + 1].coilActive)
                    {
                        aheadArr[i] = BaseDirection(stateArr[i]);
                        continue;
                    }
                    float ds0 = (float)(arcArr[i] - arcArr[i - 1]);
                    float ds1 = (float)(arcArr[i + 1] - arcArr[i]);
                    Vector3 d0 = (posArr[i] - posArr[i - 1]) / ds0;
                    Vector3 d1 = (posArr[i + 1] - posArr[i]) / ds1;
                    Vector3 t = (ds1 * d0 + ds0 * d1) / (ds0 + ds1);
                    aheadArr[i] = t.sqrMagnitude > 1e-10f ? t.normalized : aheadArr[i - 1];
                }
                int last = count - 1;
                aheadArr[last] = stateArr[last].coilActive || stateArr[last - 1].coilActive
                    ? (posArr[last] - posArr[last - 1]).normalized : BaseDirection(stateArr[last]);

                Vector3 BaseDirection(RibbonState pose)
                {
                    float planar = Mathf.Cos(pose.basePitch);
                    return new Vector3(planar * Mathf.Sin(pose.baseYaw), Mathf.Sin(pose.basePitch), planar * Mathf.Cos(pose.baseYaw));
                }

                float maxCurv = 0f;
                for (int i = 0; i < count; i++)
                {
                    Vector3 b;
                    if (i == 0)
                    {
                        b = Vector3.Cross(start.turn, start.Ahead);
                    }
                    else if (i == count - 1)
                    {
                        float ds = (float)(arcArr[i] - arcArr[i - 1]);
                        b = (aheadArr[i] - aheadArr[i - 1]) / ds;
                    }
                    else
                    {
                        float ds0 = (float)(arcArr[i] - arcArr[i - 1]);
                        float ds1 = (float)(arcArr[i + 1] - arcArr[i]);
                        Vector3 b0 = (aheadArr[i] - aheadArr[i - 1]) / ds0;
                        Vector3 b1 = (aheadArr[i + 1] - aheadArr[i]) / ds1;
                        b = (ds1 * b0 + ds0 * b1) / (ds0 + ds1);
                    }
                    b -= Vector3.Dot(b, aheadArr[i]) * aheadArr[i];
                    bendArr[i] = b;
                    float curv = b.magnitude;
                    if (curv > maxCurv) maxCurv = curv;
                    if (i > 0)
                    {
                        float segDs = (float)(arcArr[i] - arcArr[i - 1]);
                        if (segDs > 1e-5f && Vector3.Cross(aheadArr[i - 1], aheadArr[i]).magnitude > limit * segDs * 0.95f)
                            return false;
                    }
                }
                if (maxCurv > limit * 0.92f)
                    return false;

                for (int i = 0; i < count; i++)
                    rollArr[i] = -stateArr[i].bank;

                for (int i = 0; i < count; i++)
                {
                    if (i == 0)
                    {
                        turnArr[0] = start.turn;
                        continue;
                    }
                    float rollRate;
                    if (i == count - 1)
                        rollRate = (rollArr[i] - rollArr[i - 1]) / (float)(arcArr[i] - arcArr[i - 1]);
                    else
                        rollRate = (rollArr[i + 1] - rollArr[i - 1]) / (float)(arcArr[i + 1] - arcArr[i - 1]);
                    double twist = rollRate + YawRate(aheadArr[i], bendArr[i]) * aheadArr[i].y;
                    turnArr[i] = Vector3.Cross(aheadArr[i], bendArr[i]) + (float)twist * aheadArr[i];
                }

                for (int i = 0; i < count; i++)
                {
                    if (i == 0)
                        turnChangeArr[i] = start.turnChange;
                    else if (i == count - 1)
                        turnChangeArr[i] = (turnArr[i] - turnArr[i - 1]) / (float)(arcArr[i] - arcArr[i - 1]);
                    else
                        turnChangeArr[i] = (turnArr[i + 1] - turnArr[i - 1]) / (float)(arcArr[i + 1] - arcArr[i - 1]);
                }

                // The rendered pose must be the derivative of the same curve that moves
                // the chest. A tangent-only cubic matched the waterline frame at s=0
                // but discarded its incoming curvature and bank rate immediately after.
                var centreline = new TrajectoryBridge[count - 1];
                var bank = new TrajectoryBridge[count - 1];
                for (int i = 0; i < centreline.Length; i++)
                {
                    float ds = (float)(arcArr[i + 1] - arcArr[i]);
                    centreline[i] = new TrajectoryBridge(ds, Vector3.zero, aheadArr[i], bendArr[i],
                        posArr[i + 1] - posArr[i], aheadArr[i + 1], bendArr[i + 1]);
                    // Check inside this actual curve, before accepting the bulge.
                    // If it cannot fit the curvature budget the caller tries a
                    // smaller Coil, not a discontinuous frame or a clipped turn.
                    for (int probe = 1; probe < 4; probe++)
                    {
                        centreline[i].Sample(ds * (0.25f * probe), out _, out Vector3 d, out Vector3 dd);
                        float speed2 = d.sqrMagnitude;
                        if (speed2 < 0.95f || Vector3.Cross(d, dd).sqrMagnitude > limit * limit * speed2 * speed2 * speed2)
                            return false;
                    }
                    float startRate = RollRate(i), endRate = RollRate(i + 1);
                    bank[i] = new TrajectoryBridge(ds,
                        Vector3.zero, Vector3.right * startRate, Vector3.zero,
                        Vector3.right * (rollArr[i + 1] - rollArr[i]), Vector3.right * endRate, Vector3.zero);
                }

                float RollRate(int i) => Vector3.Dot(turnArr[i], aheadArr[i])
                    - (float)YawRate(aheadArr[i], bendArr[i]) * aheadArr[i].y;

                double reentryLocalS = 0.0;
                var candidateCurve = new RibbonCurve(startRouteS, start, arcArr, posArr, aheadArr, rollArr, turnArr,
                    turnChangeArr, stateArr, centreline, bank, 0.0, initial.diveMode);
                if (needReentry && aheadArr[0].y < 0f && start.position.y > jump.DepthY)
                {
                    bool found = false;
                    if (initial.diveMode)
                    {
                        for (int i = 1; i < count - 1; i++)
                        {
                            if (posArr[i].y <= depthOffset)
                            {
                                double lo = arcArr[i - 1], hi = arcArr[i];
                                for (int iter = 0; iter < 30; iter++)
                                {
                                    double mid = 0.5 * (lo + hi);
                                    if (candidateCurve.Sample(mid).position.y > jump.DepthY) lo = mid;
                                    else hi = mid;
                                }
                                reentryLocalS = hi;
                                found = true;
                                break;
                            }
                        }
                    }
                    else
                    {
                        for (int i = 1; i < count - 1; i++)
                        {
                            if (aheadArr[i].y >= 0f)
                            {
                                double lo = arcArr[i - 1], hi = arcArr[i];
                                for (int iter = 0; iter < 30; iter++)
                                {
                                    double mid = 0.5 * (lo + hi);
                                    if (candidateCurve.Sample(mid).Ahead.y < 0f) lo = mid;
                                    else hi = mid;
                                }
                                reentryLocalS = lo;
                                found = true;
                                break;
                            }
                        }
                    }
                    if (!found || reentryLocalS <= 1e-4 || reentryLocalS >= arcArr[count - 1] - 1e-4)
                        return false;
                    if (candidateCurve.Sample(reentryLocalS).position.y > jump.DepthY + 1e-5f)
                        return false;
                }

                curve = new RibbonCurve(startRouteS, start, arcArr, posArr, aheadArr, rollArr, turnArr,
                    turnChangeArr, stateArr, centreline, bank, reentryLocalS, initial.diveMode);
                return true;
            }

            public PathPoint Sample(double s)
            {
                int last = arcS.Length - 1;
                if (s <= 0.0)
                {
                    PathPoint p0 = start;
                    p0.curve = this;
                    p0.curveS = 0.0;
                    p0.contactSpan = false;
                    return p0;
                }
                if (s >= Length)
                {
                    return new PathPoint
                    {
                        position = start.position + pos[last],
                        frame = Quaternion.LookRotation(ahead[last], Vector3.up)
                            * Quaternion.AngleAxis(worldRoll[last] * Mathf.Rad2Deg, Vector3.forward),
                        turn = turn[last],
                        turnChange = turnChange[last],
                        weight = weight,
                        roll = semanticRoll,
                        curve = this,
                        curveS = Length,
                        contactSpan = false
                    };
                }

                int i = Bracket(s);
                float ds = (float)(arcS[i + 1] - arcS[i]);
                float at = (float)(s - arcS[i]), u = at / ds;
                centreline[i].Sample(at, out Vector3 offset, out Vector3 velocity, out Vector3 accel);
                bank[i].Sample(at, out Vector3 rollOffset, out Vector3 rollRate, out _);
                float pace = Mathf.Max(1e-5f, velocity.magnitude);
                Vector3 tangent = velocity / pace;
                Vector3 bend = Vector3.ProjectOnPlane(accel, tangent) / (pace * pace);
                float twist = rollRate.x / pace + (float)YawRate(tangent, bend) * tangent.y;
                return new PathPoint
                {
                    position = start.position + (pos[i] + offset),
                    frame = Quaternion.LookRotation(tangent, Vector3.up)
                        * Quaternion.AngleAxis((worldRoll[i] + rollOffset.x) * Mathf.Rad2Deg, Vector3.forward),
                    turn = Vector3.Cross(tangent, bend) + twist * tangent,
                    turnChange = Vector3.Lerp(turnChange[i], turnChange[i + 1], u),
                    weight = weight,
                    roll = semanticRoll,
                    curve = this,
                    curveS = s,
                    contactSpan = false
                };
            }

            int Bracket(double s)
            {
                int lo = 0, hi = arcS.Length - 2;
                while (lo < hi)
                {
                    int mid = (lo + hi + 1) / 2;
                    if (arcS[mid] <= s) lo = mid;
                    else hi = mid - 1;
                }
                return lo;
            }

            static Vector3 RibbonOffset(in RibbonState st, float body)
            {
                float sinY = Mathf.Sin(st.baseYaw), cosY = Mathf.Cos(st.baseYaw);
                Vector3 fwd = new Vector3(sinY, 0f, cosY);
                Vector3 right = new Vector3(cosY, 0f, -sinY);
                Vector3 up = -fwd * Mathf.Sin(st.basePitch) + Vector3.up * Mathf.Cos(st.basePitch);
                float offRight = 0f, offUp = 0f;
                if (st.coilActive && st.coilLength > 1e-4f)
                {
                    float u = Mathf.Clamp01(st.coilS / st.coilLength);
                    float p = u * u * u * u * (35f - 84f * u + 70f * u * u - 20f * u * u * u);
                    float sinPiU = Mathf.Sin(Mathf.PI * u);
                    float env = sinPiU * sinPiU * sinPiU * sinPiU;
                    float sweep = (12f + 66f * p) * Mathf.Deg2Rad;
                    offRight = st.coilSign * st.coilAmp * env * Mathf.Cos(sweep);
                    offUp = -st.coilAmp * env * Mathf.Sin(sweep);
                }
                return (right * offRight + up * offUp) * body;
            }

            static float WrapAngleRad(float angle)
            {
                float wrapped = (angle + Mathf.PI) % (2f * Mathf.PI);
                if (wrapped < 0f) wrapped += 2f * Mathf.PI;
                return wrapped - Mathf.PI;
            }

            static double WorldRollRad(PathPoint point) => Vector3.SignedAngle(
                Vector3.ProjectOnPlane(Vector3.up, point.Ahead), point.frame * Vector3.up, point.Ahead) * Rad;
        }

        // Stage stations are solved in arc metres. Height depends only on pitch, never on yaw or resampling.
        internal sealed class PitchProfile
        {
            public readonly float ApexHeight, Launch, Apex, Airborne, Reentry;
            readonly double startPitch, pitchRate, riseShape, fallShape, entry, water, fromY;
            readonly double fallLength;
            readonly Integral ascent, descent;

            PitchProfile(PathPoint start, Vector3 heading, float water, DolphinJumpSettings settings, float body,
                float apex, float airborne, double lift, double dive)
            {
                Apex = apex;
                Airborne = airborne;
                fallLength = (double)airborne - apex;
                entry = settings.reentryAngleDeg * Rad;
                Reentry = (float)(airborne + settings.reentryDepthBL * body / Math.Sin(entry));
                ApexHeight = (float)((double)start.position.y + settings.apexHeightBL * body);
                this.water = water;
                fromY = start.position.y;
                startPitch = PitchOf(start);
                pitchRate = PitchRate(start, heading, startPitch);
                riseShape = lift;
                fallShape = dive;
                ascent = new Integral(u => apex * Math.Sin(UpPitch(u)), 1.0);
                descent = new Integral(u => -fallLength * Math.Sin(DownPitch(u)), 1.0);
                Launch = apex * settings.launchLengthBL / (settings.launchLengthBL + 0.5f * settings.airborneLengthBL);
                if (Height(Launch) < water)
                {
                    double low = Launch, high = apex;
                    for (int i = 0; i < 34; i++)
                    {
                        double mid = 0.5 * (low + high);
                        if (Height(mid) < water) low = mid;
                        else high = mid;
                    }
                    Launch = (float)high;
                }
            }

            public static bool TryCreate(PathPoint start, Vector3 heading, float water, DolphinJumpSettings settings,
                float body, float limit, out PitchProfile result)
            {
                result = null;
                float apex = (settings.launchLengthBL + 0.5f * settings.airborneLengthBL) * body;
                float y = (float)((double)start.position.y + settings.apexHeightBL * body);
                double rise = (double)y - start.position.y, fall = (double)y - water;
                double entry = settings.reentryAngleDeg * Rad;
                double startPitch = PitchOf(start), rate = PitchRate(start, heading, startPitch);
                if (!SpanLengthFits(apex) || !(rise > 0 && fall > 0) || Math.Abs(startPitch) >= PitchLimit
                    || !(Math.Abs(rate) <= limit) || !Finite(limit))
                    return false;
                double Baseline(double u) => startPitch * (1.0 - Ease(u)) + rate * apex * Carry(u);
                double lift = 0.0;
                bool found = false;
                for (int i = 0; i < 18 && SpanLengthFits(apex); i++)
                {
                    if (TryAmplitude(Baseline, apex, rise, out lift, out bool tooHigh))
                    {
                        if (!SingleCrest(startPitch, rate * apex, lift)) return false;
                        found = true;
                        for (int k = 0; k <= 256; k++)
                        {
                            double u = k / 256.0;
                            double d = (-startPitch * EaseRate(u) + rate * apex * CarryRate(u) + lift * BumpRate(u)) / apex;
                            if (Math.Abs(d) > limit) { found = false; break; }
                        }
                        if (found) break;
                    }
                    else if (!tooHigh) return false; // Lengthening cannot rescue an already unavoidable rise.

                    // A bounded pitch has a maximum rise per metre, and pitch change requires radius * angle.
                    // Retry at longer spans; never lower the requested point or replace the incoming frame.
                    apex = (float)Math.Max(apex * 1.22, Math.Max(rise / 0.74, Math.Sqrt(4.0 * rise / limit)));
                }
                if (!found) return false;

                double FallBaseline(double u) => entry * Ease(u);
                double baseFall = Integrate(u => Math.Sin(FallBaseline(u)), 0, 1, 64);
                double natural = fall / baseFall;
                double length = Math.Min(natural, settings.airborneLengthBL * 0.5 * body);
                for (int attempt = 0; attempt < 12 && SpanLengthFits(length); attempt++)
                {
                    // Float-valued public station, double integrals on exactly that published station.
                    float crossing = (float)(apex + length);
                    double span = (double)crossing - apex;
                    if (TryAmplitude(FallBaseline, span, fall, out double dive, out _))
                    {
                        var profile = new PitchProfile(start, heading, water, settings, body, apex, crossing, lift, dive);
                        if (profile.Launch < apex && SpanLengthFits(profile.Reentry)
                            && profile.Fits(limit))
                        {
                            result = profile;
                            return true;
                        }
                    }
                    if (length == natural) break;
                    length = Math.Min(natural, length * 1.35);
                }
                return false;
            }

            public PitchProfile Extend(PathPoint start, Vector3 heading, float water, DolphinJumpSettings settings,
                float body, float limit, float reachScale)
            {
                if (!(reachScale > 1f)) return this;
                double rise = (double)ApexHeight - start.position.y, fall = (double)ApexHeight - water;
                double FallBaseline(double u) => entry * Ease(u);
                double natural = fall / Integrate(u => Math.Sin(FallBaseline(u)), 0, 1, 64);
                // Stretch a feasible profile, not the solver's initial guesses: crossing a geometry
                // retry threshold must not make a faster takeoff shorter. Re-solve both height integrals.
                double scale = reachScale;
                for (int i = 0; i < 4; i++, scale = 0.5 * (scale + 1.0))
                {
                    float apex = (float)(Apex * scale);
                    float crossing = (float)(apex + Math.Max(fallLength, Math.Min(natural, fallLength * scale)));
                    double RiseBaseline(double u) => startPitch * (1.0 - Ease(u)) + pitchRate * apex * Carry(u);
                    if (!TryAmplitude(RiseBaseline, apex, rise, out double lift, out _)
                        || !SingleCrest(startPitch, pitchRate * apex, lift)
                        || !TryAmplitude(FallBaseline, (double)crossing - apex, fall, out double dive, out _))
                        continue;
                    var profile = new PitchProfile(start, heading, water, settings, body, apex, crossing, lift, dive);
                    if (profile.Launch < apex && SpanLengthFits(profile.Reentry) && profile.Fits(limit)) return profile;
                }
                return this;
            }

            static bool TryAmplitude(Func<double, double> baseline, double length, double height, out double shape, out bool tooHigh)
            {
                shape = 0;
                tooHigh = false;
                if (!SpanLengthFits(length)) return false;
                double high = double.PositiveInfinity;
                for (int i = 0; i <= 256; i++)
                {
                    double u = i / 256.0, p = baseline(u);
                    if (Math.Abs(p) >= PitchLimit) return false;
                    if (i != 0 && i != 256) high = Math.Min(high, (PitchLimit - p) / Bump(u));
                }
                double Rise(double amplitude) => length * Integrate(u => Math.Sin(baseline(u) + amplitude * Bump(u)), 0, 1, 64);
                double minimum = Rise(0.0);
                if (height < minimum - 2e-7) return false;
                if (height > Rise(high)) { tooHigh = true; return false; }
                double low = 0;
                for (int i = 0; i < 34; i++)
                {
                    double mid = 0.5 * (low + high);
                    if (Rise(mid) < height) low = mid;
                    else high = mid;
                }
                shape = 0.5 * (low + high);
                return true;
            }

            // UpPitch = (1-u)^2 q(u). Check q on all of its monotonic intervals, not just
            // the integrated height. A diving seam may turn upward once; a rising seam may not turn down.
            static bool SingleCrest(double p, double v, double lift)
            {
                double b = 2 * p + v, c = 3 * p + 2 * v + 16 * lift, d = -6 * p - 3 * v;
                double Q(double u) => p + u * (b + u * (c + u * d));
                var cuts = new List<double>(4) { 0, 1 };
                double discriminant = 4 * c * c - 12 * b * d;
                if (Math.Abs(d) < 1e-12)
                {
                    if (Math.Abs(c) > 1e-12) cuts.Add(-b / (2 * c));
                }
                else if (discriminant >= 0)
                {
                    double root = Math.Sqrt(discriminant);
                    cuts.Add((-2 * c - root) / (6 * d));
                    cuts.Add((-2 * c + root) / (6 * d));
                }
                cuts.Sort();
                bool rising = false;
                foreach (double u in cuts)
                {
                    if (u < 0 || u > 1) continue;
                    double q = Q(u);
                    if (q > 1e-10) rising = true;
                    else if (q < -1e-10 && rising) return false;
                }
                return rising;
            }

            double UpPitch(double u) => startPitch * (1 - Ease(u)) + pitchRate * Apex * Carry(u) + riseShape * Bump(u);
            double DownPitch(double u) => entry * Ease(u) + fallShape * Bump(u);

            public void Angles(double s, out double pitch, out double rate)
            {
                if (s <= Apex)
                {
                    double u = Math.Max(0, s / Apex);
                    pitch = UpPitch(u);
                    rate = (-startPitch * EaseRate(u) + pitchRate * Apex * CarryRate(u) + riseShape * BumpRate(u)) / Apex;
                }
                else if (s < Airborne)
                {
                    double u = (s - Apex) / fallLength;
                    pitch = -DownPitch(u);
                    rate = -(entry * EaseRate(u) + fallShape * BumpRate(u)) / fallLength;
                }
                else
                {
                    pitch = -entry;
                    rate = 0;
                }
            }

            public double Height(double s)
            {
                if (s <= 0) return fromY;
                if (s < Apex) return ApexHeight + ascent.At(s / Apex) - ascent.Total;
                if (s == Apex) return ApexHeight;
                if (s < Airborne) return ApexHeight + descent.At((s - Apex) / fallLength);
                return water - (s - Airborne) * Math.Sin(entry);
            }

            bool Fits(float limit)
            {
                for (int i = 0; i <= 256; i++)
                {
                    Angles(Apex * (i / 256.0), out double a, out double da);
                    Angles(Apex + fallLength * (i / 256.0), out double b, out double db);
                    if (Math.Abs(a) > PitchLimit || Math.Abs(b) > PitchLimit
                        || Math.Max(Math.Abs(da), Math.Abs(db)) > limit)
                        return false;
                }
                return true;
            }
        }

        readonly struct HeadingCone
        {
            public readonly Vector3 left, right;

            public HeadingCone(Vector3 heading, float limit)
            {
                float angle = (limit + 0.0001f) * Mathf.Deg2Rad; // Quaternion/float roundoff at the boundary.
                Vector3 along = heading * Mathf.Sin(angle);
                Vector3 across = Vector3.Cross(Vector3.up, heading) * Mathf.Cos(angle);
                left = along + across;
                right = along - across;
            }

            public bool Contains(Vector3 direction) => Vector3.Dot(direction, left) >= 0f && Vector3.Dot(direction, right) >= 0f;
        }

        readonly struct Yaw
        {
            readonly double start, rate, stop, stopped, delta, length;

            Yaw(double start, double rate, double stop, double target, double length)
            {
                this.start = start;
                this.rate = rate;
                this.stop = stop;
                this.length = length;
                stopped = start + 0.5 * rate * stop;
                delta = target - stopped;
            }

            public static bool TryCreate(PathPoint from, Jump jump, float target, double available, out Yaw yaw)
            {
                yaw = default;
                double limit = jump.settings.steerAngleDeg * Rad;
                double start = Vector3.SignedAngle(jump.heading, Horizontal(from.Ahead, jump.heading), Vector3.up) * Rad;
                double rate = YawRate(from);
                if (Math.Abs(start) > limit + 2e-6) return false;
                double headroom = Math.Max(0.0, limit - (rate >= 0 ? start : -start));
                double stop = Math.Abs(rate) < 1e-7 ? 0.0 : Math.Min(jump.body * 0.6, 2 * headroom / Math.Abs(rate));
                if (stop == 0.0 && Math.Abs(rate) >= 1e-7) return false;
                double change = target * Rad - (start + 0.5 * rate * stop);
                double length = Math.Abs(change) < 1e-7 ? 0.0 : Math.Max(0.5 * jump.body, 3.75 * Math.Abs(change) / jump.limit);
                if (stop + length > available) return false;
                yaw = new Yaw(start, rate, stop, target * Rad, length);
                return true;
            }

            public void At(double s, out double yaw, out double slope)
            {
                // Consume the available angular headroom by integrating an eased-to-zero rate.
                // Neither yaw nor its derivative is clipped at the envelope.
                if (s < stop)
                {
                    double u = s / stop;
                    yaw = start + rate * stop * u * (1 - u * u * u * (2.5 - u * (3 - u)));
                    slope = rate * (1 - Ease(u));
                }
                else
                {
                    double u = length == 0 ? 1 : Math.Min(1, (s - stop) / length);
                    yaw = stopped + Ease(u) * delta;
                    slope = length == 0 ? 0 : EaseRate(u) * delta / length;
                }
            }

            public bool TryLengthen(double available, out Yaw result)
            {
                double eased = Math.Min(length * 1.4, available - stop);
                result = new Yaw(start, rate, stop, stopped + delta, eased);
                return eased > length + 1e-6;
            }
        }

        delegate void Direction(double s, out Vector3 ahead, out Vector3 bend);

        abstract class Curve : ISwimPathCurve
        {
            readonly PathPoint start, endFrame;
            readonly double rollFrom, rollDelta, rateFrom, rateTo;
            readonly Func<double, double> bank;
            public double Length { get; protected set; }

            protected Curve(PathPoint start, PathPoint endFrame, double length, Func<double, double> bank = null)
            {
                this.start = start;
                this.endFrame = endFrame;
                Length = length;
                rollFrom = WorldRoll(start);
                rollDelta = Mathf.DeltaAngle((float)(rollFrom / Rad), (float)(WorldRoll(endFrame) / Rad)) * Rad;
                rateFrom = RollRate(start);
                rateTo = RollRate(endFrame);
                this.bank = bank;
            }

            protected abstract Vector3 Geometry(double s, out Vector3 ahead, out Vector3 bend, bool withPosition = true);

            public virtual PathPoint Sample(double s)
            {
                s = Math.Max(0, Math.Min(Length, s));
                Vector3 position = Geometry(s, out Vector3 ahead, out Vector3 bend);
                double u = s / Length;
                PathPoint point = start;
                if (s > 0 && s < Length)
                {
                    double bankAngle = bank?.Invoke(s) ?? 0.0;
                    double roll = rollFrom + rollDelta * Ease(u) + Length * (rateFrom * Carry(u) - rateTo * Carry(1 - u))
                        + bankAngle;
                    double rollRate = rollDelta * EaseRate(u) / Length + rateFrom * CarryRate(u) + rateTo * CarryRate(1 - u)
                        + BankRate(s);
                    point.frame = Quaternion.LookRotation(ahead, Vector3.up) * Quaternion.AngleAxis((float)(roll / Rad), Vector3.forward);
                    point.turn = Turn(ahead, bend, rollRate);
                    // Centered frame-turn derivative for downstream consumers, using the same curve.
                    double h = Math.Min(0.0005, 0.25 * Length);
                    double a = Math.Max(0, s - h), b = Math.Min(Length, s + h);
                    point.turnChange = (TurnAt(b) - TurnAt(a)) / (float)(b - a);
                    point.weight = Mathf.Lerp(start.weight, endFrame.weight, (float)Ease(u));
                    // roll describes prone/supine posture. Geometric bank belongs to the transported
                    // frame and its derivatives only; consumers already ride that frame once.
                    point.roll = Mathf.LerpAngle(start.roll, endFrame.roll, (float)Ease(u));
                }
                else if (s >= Length)
                    point = endFrame;
                point.position = position;
                point.curve = this;
                point.curveS = s;
                point.contactSpan = false;
                return point;
            }

            Vector3 TurnAt(double s)
            {
                Geometry(s, out Vector3 ahead, out Vector3 bend, false);
                double u = s / Length;
                double rate = rollDelta * EaseRate(u) / Length + rateFrom * CarryRate(u) + rateTo * CarryRate(1 - u)
                    + BankRate(s);
                return Turn(ahead, bend, rate);
            }

            double BankRate(double s)
            {
                if (bank == null) return 0.0;
                double h = Math.Min(0.0005, 0.25 * Length);
                double a = Math.Max(0, s - h), b = Math.Min(Length, s + h);
                return (bank(b) - bank(a)) / (b - a);
            }

            static Vector3 Turn(Vector3 ahead, Vector3 bend, double rollRate)
            {
                double twist = rollRate + YawRate(ahead, bend) * ahead.y;
                return Vector3.Cross(ahead, bend) + (float)twist * ahead;
            }

            static double WorldRoll(PathPoint point) => Vector3.SignedAngle(
                Vector3.ProjectOnPlane(Vector3.up, point.Ahead), point.frame * Vector3.up, point.Ahead) * Rad;
            static double RollRate(PathPoint point) => point.Twist - YawRate(point) * point.Ahead.y;
        }

        sealed class IntegratedCurve : Curve
        {
            readonly DVector[] stations;
            readonly double step;
            readonly Direction way;
            readonly Func<double, double> height;

            public IntegratedCurve(PathPoint start, double length, Direction way, PathPoint endFrame,
                Func<double, double> height = null, Func<double, double> bank = null) : base(start, endFrame, length, bank)
            {
                this.way = way;
                this.height = height;
                int count = (int)Math.Ceiling(length / 0.01);
                step = length / count;
                stations = new DVector[count + 1];
                stations[0] = new DVector(start.position);
                for (int i = 0; i < count; i++)
                    stations[i + 1] = stations[i] + Displacement(i * step, (i + 1) * step);
            }

            protected override Vector3 Geometry(double s, out Vector3 ahead, out Vector3 bend, bool withPosition)
            {
                way(s, out ahead, out bend);
                if (!withPosition) return default;
                int i = Math.Min(stations.Length - 1, (int)(s / step));
                DVector position = stations[i] + Displacement(i * step, s);
                return height == null ? position.Float : new Vector3((float)position.x, (float)height(s), (float)position.z);
            }

            DVector Displacement(double a, double b)
            {
                if (b == a) return default;
                double m = (a + b) * 0.5;
                double h = (b - a) * 0.5, offset = h * 0.7745966692414834;
                way(m - offset, out Vector3 atA, out _);
                way(m, out Vector3 atM, out _);
                way(m + offset, out Vector3 atB, out _);
                return h / 9 * (5 * (new DVector(atA) + new DVector(atB)) + 8 * new DVector(atM));
            }
        }

        /// <summary>The deterministic Screw as a sampled route curve. Bank is derived from the Screw's
        /// signed yaw curvature and lives in frame/turn/turnChange; semantic roll is never changed.</summary>
        sealed class ScrewCurve : Curve
        {
            const float BankLimit = 35f * Mathf.Deg2Rad;
            readonly PathPoint start;
            readonly Screw screw;
            readonly float limit, bankEntry, startBank, targetBank, step;
            readonly Vector3[] stations;

            public ScrewCurve(PathPoint start, Screw screw, float limit, float bankEntry)
                : base(start, EndFrame(screw.FrameAt(screw.Length), Vector3.zero, start), screw.Length)
            {
                this.start = start;
                this.screw = screw;
                this.limit = limit;
                this.bankEntry = Mathf.Min(0.5f * screw.Length, Mathf.Max(1e-4f, bankEntry));
                Vector3 ahead = screw.FrameAt(0f) * Vector3.forward;
                startBank = Vector3.SignedAngle(screw.FrameAt(0f) * Vector3.up,
                    start.frame * Vector3.up, ahead) * Mathf.Deg2Rad;
                float yaw = Vector3.Dot(screw.TurnAt(0.5f * screw.Length), Vector3.up);
                targetBank = -BankLimit * Mathf.Clamp(yaw / limit, -1f, 1f);
                int count = Mathf.Max(1, Mathf.CeilToInt(screw.Length / 0.005f));
                step = screw.Length / count;
                stations = new Vector3[count + 1];
                stations[0] = start.position;
                for (int i = 0; i < count; i++)
                    stations[i + 1] = stations[i] + Displacement(i * step, (i + 1) * step);
            }

            public Vector3 SignedAxis => screw.SignedAxis;
            public float MinimumY
            {
                get
                {
                    float y = float.PositiveInfinity;
                    foreach (Vector3 point in stations) y = Mathf.Min(y, point.y);
                    return y;
                }
            }

            public bool Fits(float curvature)
            {
                for (int i = 0; i <= 256; i++)
                {
                    PathPoint point = Sample(Length * i / 256.0);
                    if (!PointFits(point, curvature) || Math.Abs(PitchOf(point)) >= PitchLimit) return false;
                }
                return true;
            }

            public bool Below(float height)
            {
                foreach (Vector3 point in stations)
                    if (!(point.y < height)) return false;
                return true;
            }

            public override PathPoint Sample(double distance)
            {
                float s = Mathf.Clamp((float)distance, 0f, screw.Length);
                if (s == 0f)
                {
                    PathPoint first = start;
                    first.curve = this;
                    first.curveS = 0;
                    first.contactSpan = false;
                    return first;
                }
                Quaternion baseFrame = screw.FrameAt(s);
                Vector3 ahead = baseFrame * Vector3.forward;
                PathPoint point = start;
                point.position = Position(s);
                point.frame = Quaternion.AngleAxis(Bank(s) * Mathf.Rad2Deg, ahead) * baseFrame;
                point.turn = BankedTurn(s);
                float h = Mathf.Min(0.0005f, 0.25f * screw.Length);
                float a = Mathf.Max(0f, s - h), b = Mathf.Min(screw.Length, s + h);
                point.turnChange = b > a ? (BankedTurn(b) - BankedTurn(a)) / (b - a) : Vector3.zero;
                point.weight = start.weight;
                point.roll = start.roll;
                point.curve = this;
                point.curveS = s;
                point.contactSpan = false;
                return point;
            }

            protected override Vector3 Geometry(double distance, out Vector3 ahead, out Vector3 bend, bool withPosition)
            {
                float s = Mathf.Clamp((float)distance, 0f, screw.Length);
                ahead = screw.FrameAt(s) * Vector3.forward;
                bend = Vector3.Cross(screw.TurnAt(s), ahead);
                return withPosition ? Position(s) : default;
            }

            Vector3 BankedTurn(float s)
            {
                Vector3 turn = screw.TurnAt(s);
                float h = Mathf.Min(0.0005f, 0.25f * screw.Length);
                float a = Mathf.Max(0f, s - h), b = Mathf.Min(screw.Length, s + h);
                float rate = b > a ? (Bank(b) - Bank(a)) / (b - a) : 0f;
                return turn + rate * (screw.FrameAt(s) * Vector3.forward);
            }

            float Bank(float s)
            {
                float comeOn = Screw.Ease(Mathf.Clamp01(s / bankEntry));
                return Mathf.Lerp(startBank, targetBank, comeOn);
            }

            Vector3 Position(float s)
            {
                int i = Mathf.Min(stations.Length - 1, Mathf.FloorToInt(s / step));
                return stations[i] + Displacement(i * step, s);
            }

            Vector3 Displacement(float a, float b)
            {
                if (b <= a) return Vector3.zero;
                float h = b - a;
                return h / 6f * (Ahead(a) + 4f * Ahead(0.5f * (a + b)) + Ahead(b));
            }

            Vector3 Ahead(float s) => screw.FrameAt(s) * Vector3.forward;
        }

        sealed class Connector : Curve
        {
            readonly DVector[] controls, first, second;
            readonly Integral arc;
            readonly Vector3 origin, endPosition;

            Connector(PathPoint from, PathPoint to, DVector[] points) : base(from, to, 0)
            {
                origin = from.position;
                endPosition = to.position;
                controls = points;
                first = Differences(points);
                second = Differences(first);
                arc = new Integral(t => Evaluate(first, t).Length, 1.0);
                Length = arc.Total;
            }

            public static bool TryBuild(PathPoint from, PathPoint to, double handleRatio, out Connector curve)
            {
                DVector displacement = new DVector(to.position) - new DVector(from.position);
                double chord = displacement.Length;
                curve = null;
                if (!SpanLengthFits(chord)) return false;
                double h = handleRatio * chord, bendScale = 1.25 * h * h;
                DVector a = h * new DVector(from.Ahead), b = displacement - h * new DVector(to.Ahead);
                curve = new Connector(from, to, new[] { default, a,
                    2 * a + bendScale * new DVector(Vector3.Cross(from.turn, from.Ahead)),
                    2 * b - displacement + bendScale * new DVector(Vector3.Cross(to.turn, to.Ahead)),
                    b, displacement });
                return SpanLengthFits(curve.Length);
            }

            public void SetDistance(double length) => Length = length;

            public bool Fits(float limit, bool monotonic = true)
            {
                DVector along = controls[5];
                for (int i = 0; i <= 256; i++)
                {
                    double t = i / 256.0;
                    DVector d = Evaluate(first, t), dd = Evaluate(second, t);
                    double speed = d.Length;
                    if (!(speed > 1e-6) || (monotonic && d.Dot(along) <= 0) || Math.Abs(d.y) >= speed * Math.Sin(PitchLimit)
                        || d.Cross(dd).Length > limit * speed * speed * speed)
                        return false;
                }
                return true;
            }

            public bool Within(HeadingCone cone)
            {
                // The quintic's derivative is a quartic. Certify both inward planes on the
                // entire Bernstein hull, including between published arc samples.
                return Plane(cone.left) && Plane(cone.right);

                bool Plane(Vector3 normal)
                {
                    var axis = new DVector(normal);
                    return Nonnegative(Array.ConvertAll(first, d => d.Dot(axis)), 0);
                }

                bool Nonnegative(double[] p, int depth)
                {
                    if (p[0] < 0.0 || p[p.Length - 1] < 0.0) return false;
                    if (Array.TrueForAll(p, x => x >= 0.0)) return true;
                    if (depth == 12) return false;
                    Bisect(p, out double[] left, out double[] right);
                    return Nonnegative(left, depth + 1) && Nonnegative(right, depth + 1);
                }
            }

            public bool Below(float height, bool allowStart = false, bool allowEnd = false)
            {
                // The Bernstein hull bounds the whole recovery, not just its published samples.
                double cap = (double)height - origin.y;
                bool entireHull = true;
                foreach (DVector control in controls) entireHull &= control.y < cap;
                if (entireHull) return true;
                var vertical = Array.ConvertAll(controls, point => point.y);
                return Subdivide(vertical, 0, allowStart, allowEnd);

                bool Subdivide(double[] p, int depth, bool start, bool end)
                {
                    if (p[0] > cap || p[5] > cap || (!start && p[0] == cap) || (!end && p[5] == cap)) return false;
                    if (Array.TrueForAll(p, y => y <= cap) && Array.Exists(p, y => y < cap)) return true;
                    if (depth == 12) return false;
                    Bisect(p, out double[] left, out double[] right);
                    return Subdivide(left, depth + 1, start, false) && Subdivide(right, depth + 1, false, end);
                }
            }

            protected override Vector3 Geometry(double s, out Vector3 ahead, out Vector3 bend, bool withPosition)
            {
                double t = arc.Parameter(s / Length * arc.Total);
                DVector d = Evaluate(first, t), dd = Evaluate(second, t);
                double speed = d.Length;
                DVector tangent = 1.0 / speed * d;
                ahead = tangent.Float;
                bend = (1.0 / (speed * speed) * (dd - dd.Dot(tangent) * tangent)).Float;
                if (!withPosition) return default;
                if (t <= 0) return origin;
                if (t >= 1) return endPosition;
                return (new DVector(origin) + Evaluate(controls, t)).Float;
            }

            static void Bisect(double[] p, out double[] left, out double[] right)
            {
                int n = p.Length - 1;
                left = new double[p.Length];
                right = new double[p.Length];
                left[0] = p[0];
                right[n] = p[n];
                for (int row = 1; row <= n; row++)
                {
                    for (int i = 0; i <= n - row; i++) p[i] = 0.5 * (p[i] + p[i + 1]);
                    left[row] = p[0];
                    right[n - row] = p[n - row];
                }
            }

            static DVector[] Differences(DVector[] values)
            {
                var result = new DVector[values.Length - 1];
                for (int i = 0; i < result.Length; i++) result[i] = result.Length * (values[i + 1] - values[i]);
                return result;
            }

            static DVector Evaluate(DVector[] values, double t)
            {
                // Bernstein form for the quintic and its two derivatives (no per-sample allocations).
                double u = 1 - t, u2 = u * u, t2 = t * t;
                if (values.Length == 4)
                    return u2 * u * values[0] + 3 * u2 * t * values[1] + 3 * u * t2 * values[2] + t2 * t * values[3];
                if (values.Length == 5)
                    return u2 * u2 * values[0] + 4 * u2 * u * t * values[1] + 6 * u2 * t2 * values[2]
                        + 4 * u * t2 * t * values[3] + t2 * t2 * values[4];
                return u2 * u2 * u * values[0] + 5 * u2 * u2 * t * values[1] + 10 * u2 * u * t2 * values[2]
                    + 10 * u2 * t2 * t * values[3] + 5 * u * t2 * t2 * values[4] + t2 * t2 * t * values[5];
            }
        }

        sealed class Integral
        {
            const int Steps = 64;
            readonly Func<double, double> derivative;
            readonly double[] values = new double[Steps + 1];
            readonly double length, h;
            public double Total => values[Steps];

            public Integral(Func<double, double> derivative, double length)
            {
                this.derivative = derivative;
                this.length = length;
                h = length / Steps;
                for (int i = 0; i < Steps; i++)
                    values[i + 1] = values[i] + Integrate(derivative, i * h, (i + 1) * h);
            }

            public double At(double x)
            {
                if (x >= length) return Total;
                if (x <= 0) return 0;
                int i = Math.Min(Steps - 1, (int)(x / h));
                return values[i] + Integrate(derivative, i * h, x);
            }

            // Used only for the strictly increasing arc table.
            public double Parameter(double distance)
            {
                if (distance <= 0) return 0;
                if (distance >= Total) return length;
                int index = Array.BinarySearch(values, distance);
                if (index >= 0) return index * h;
                int i = ~index - 1;
                double lo = i * h, hi = lo + h;
                double x = lo + h * (distance - values[i]) / (values[i + 1] - values[i]);
                for (int k = 0; k < 4; k++)
                {
                    double residual = At(x) - distance;
                    if (Math.Abs(residual) < 1e-10) break;
                    if (residual < 0) lo = x;
                    else hi = x;
                    double next = x - residual / derivative(x);
                    x = next > lo && next < hi ? next : 0.5 * (lo + hi);
                }
                return x;
            }
        }

        readonly struct DVector
        {
            public readonly double x, y, z;
            public DVector(Vector3 v) : this(v.x, v.y, v.z) { }
            DVector(double x, double y, double z) { this.x = x; this.y = y; this.z = z; }
            public double Length => Math.Sqrt(Dot(this));
            public Vector3 Float => new Vector3((float)x, (float)y, (float)z);
            public double Dot(DVector v) => x * v.x + y * v.y + z * v.z;
            public DVector Cross(DVector v) => new DVector(y * v.z - z * v.y, z * v.x - x * v.z, x * v.y - y * v.x);
            public static DVector operator +(DVector a, DVector b) => new DVector(a.x + b.x, a.y + b.y, a.z + b.z);
            public static DVector operator -(DVector a, DVector b) => new DVector(a.x - b.x, a.y - b.y, a.z - b.z);
            public static DVector operator *(double a, DVector b) => new DVector(a * b.x, a * b.y, a * b.z);
        }

        static PathPoint SamplePoints(PathPoint start, IReadOnlyList<PathPoint> points, float s)
        {
            if (s <= 0f || points.Count == 0) return start;
            int lo = 0, hi = points.Count - 1;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (points[mid].s < s) lo = mid + 1;
                else hi = mid;
            }
            PathPoint b = points[lo];
            return s >= b.s ? b : PathPoint.Between(lo == 0 ? start : points[lo - 1], b, s);
        }

        static bool PointFits(PathPoint point, float limit) =>
            Finite(point.position) && Unit(point.frame) && Finite(point.turn) && Finite(point.turnChange)
            && Finite(point.roll) && Finite(point.weight) && point.Curvature <= limit * 1.00001f;

        static bool SpanLengthFits(double length) => length > 1e-5 && length < 1000;
        static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        static bool Finite(Vector3 v) => Finite(v.x) && Finite(v.y) && Finite(v.z);
        static bool Unit(Quaternion q) => Mathf.Abs(Quaternion.Dot(q, q) - 1f) < 1e-4f;
        static Vector3 Horizontal(Vector3 v, Vector3 fallback)
        {
            Vector3 flat = new Vector3(v.x, 0f, v.z);
            return flat.sqrMagnitude > 1e-8f ? flat.normalized : fallback;
        }

        static double PitchOf(PathPoint p) => Math.Asin(Math.Max(-1, Math.Min(1, p.Ahead.y)));
        static double PitchRate(PathPoint p, Vector3 heading, double pitch) =>
            Vector3.Dot(Vector3.Cross(p.turn, p.Ahead), (float)Math.Cos(pitch) * Vector3.up - (float)Math.Sin(pitch) * heading);
        static double YawRate(PathPoint p) => YawRate(p.Ahead, Vector3.Cross(p.turn, p.Ahead));
        static double YawRate(Vector3 ahead, Vector3 bend)
        {
            Vector3 right = Vector3.Cross(Vector3.up, ahead);
            return Vector3.Dot(right, bend) / Math.Max(1e-6, right.sqrMagnitude);
        }

        static void Polar(Vector3 baseline, double pitch, double pitchRate, double yaw, double yawRate,
            out Vector3 ahead, out Vector3 bend)
        {
            Vector3 heading = Quaternion.AngleAxis((float)(yaw / Rad), Vector3.up) * baseline;
            float c = (float)Math.Cos(pitch), s = (float)Math.Sin(pitch);
            ahead = c * heading + s * Vector3.up;
            bend = (float)pitchRate * (c * Vector3.up - s * heading) + (float)yawRate * c * Vector3.Cross(Vector3.up, heading);
        }

        static Quaternion Twist(Vector3 rate, double s) => rate.sqrMagnitude == 0f
            ? Quaternion.identity : Quaternion.AngleAxis((float)(rate.magnitude * s / Rad), rate.normalized);
        static PathPoint EndFrame(Quaternion frame, Vector3 turn, PathPoint start, float? roll = null) =>
            new PathPoint { frame = frame, turn = turn, weight = start.weight, roll = roll ?? start.roll };

        static double Ease(double u) => u * u * u * (10 + u * (-15 + 6 * u));
        static double EaseRate(double u) => 30 * u * u * (1 - u) * (1 - u);
        static double Carry(double u) => u * (1 - u) * (1 - u) * (1 - u) * (1 + 3 * u);
        static double CarryRate(double u) => 1 + u * u * (-18 + u * (32 - 15 * u));
        static double Bump(double u) => 16 * u * u * (1 - u) * (1 - u);
        static double BumpRate(double u) => 32 * u * (1 - u) * (1 - 2 * u);

        static double Integrate(Func<double, double> f, double from, double to, int pieces = 1)
        {
            double h = (to - from) / (2 * pieces), sum = 0;
            for (int i = 0; i < pieces; i++)
            {
                double m = from + (2 * i + 1) * h, offset = h * 0.7745966692414834;
                sum += 5 * (f(m - offset) + f(m + offset)) + 8 * f(m);
            }
            return h / 9 * sum;
        }
    }
}
