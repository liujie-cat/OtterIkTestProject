using System.Collections.Generic;
using UnityEngine;

namespace OtterLocomotion
{
    /// <summary>The ordinary dolphin wave at an absolute path station; height is parameterized by arc metres.</summary>
    internal readonly struct DolphinJumpWave
    {
        readonly double start;
        readonly float phase, middle, reach, weight;
        public readonly float Stride, Amplitude;
        public float Reach => reach;
        public float Baseline => middle;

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
            Sample(Phase(travelled), heading, origin + reach * heading, weight);

        public PathPoint Sample(float atPhase, Vector3 heading, Vector3 position, float pathWeight, Vector3 seam = default)
        {
            float theta = 2f * Mathf.PI * atPhase, k = 2f * Mathf.PI / Stride;
            float sine = Mathf.Sin(theta), cosine = Mathf.Cos(theta);
            float slope = Mathf.Clamp(-Amplitude * k * sine + seam.y, -0.98f, 0.98f);
            float bend = -Amplitude * k * k * cosine + seam.z;
            float level = Mathf.Sqrt(Mathf.Max(0.01f, 1f - slope * slope));
            Vector3 axis = Vector3.Cross(heading, Vector3.up);
            position.y = middle + Amplitude * cosine + seam.x;
            return new PathPoint
            {
                position = position,
                frame = Quaternion.LookRotation(level * heading + slope * Vector3.up, Vector3.up),
                turn = axis * (bend / level),
                turnChange = axis * (Amplitude * k * k * k * sine / level + slope * bend * bend / (level * level * level)),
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
        const float TrackingTolerance = 0.001f;
        const float TrackingToleranceSquared = TrackingTolerance * TrackingTolerance;
        const float WetPaceBoost = 0.12f;
        const float TakeoffPaceMultiplier = 1.8f;
        const float TakeoffPushBL = 0.36f;
        const int AlignmentRetryLimit = 4;
        readonly Rigidbody body;
        readonly SwimPath path;
        readonly Water water;
        readonly DolphinJumpClearance clearance;
        readonly DolphinJumpSettings settings;
        readonly DiveSettings diveSettings;
        readonly DolphinJumpPlanner planner;
        readonly Vector3 chestOffset;
        readonly float length, tailReach, surface, nominalPace, poseSpan, reachScale, exitLookAhead;
        readonly Vector3 launchHeading, launchInputHeading;
        readonly List<Vector3> contactPositions = new List<Vector3>(4);
        readonly List<PathPoint> measured = new List<PathPoint>(4);

        bool gravity, buoyancySupportedAtLaunch;
        RigidbodyConstraints constraints;
        CollisionDetectionMode collisionMode;
        float drag, angularDrag;
        SphereCollider jumpCollider;
        Vector3 contactNormal, preSolveChest, target;
        Quaternion contactFrame;
        int contactId;
        float pending, remainingFrameBlend, basePace, forwardRate, followedDistance, stepTime, stepDuration, releasedProgress;
        float exitPose, exitFrom, wetPushEnd, carriedBurst = 1f;
        int blockedRetry, alignmentRetries;
        bool driving, hasContact, leavingContact, releaseInPlace, aligning, repairAlignment, offWaveRecovery, diveRecovery;

        public DolphinJumpRuntime(Rigidbody body, SwimPath path, Water water, DolphinJumpSettings settings,
            DiveSettings diveSettings, float length, Vector3 chestOffset, float headReach, float tailReach, float pace, float reachScale,
            Vector3 inputHeading, DolphinJumpWave wave, IReadOnlyList<(float station, Vector3 position)> pose)
        {
            this.body = body;
            this.path = path;
            this.water = water;
            this.settings = settings;
            this.diveSettings = diveSettings ?? new DiveSettings();
            this.length = length;
            this.chestOffset = chestOffset;
            this.tailReach = tailReach;
            this.reachScale = reachScale;
            basePace = forwardRate = nominalPace = pace;
            launchHeading = Level(path.Present.Ahead);
            launchInputHeading = Level(inputHeading);
            if (launchInputHeading == Vector3.zero) launchInputHeading = launchHeading;
            // Reserve the same corridor for every candidate and handoff. Stopping at a
            // wet recovery pose doesn't turn the obstacle prediction horizon into a wider shoreline requirement.
            exitLookAhead = Mathf.Max(0.25f * length, 1.5f * pace * Time.fixedDeltaTime);
            Wave = wave;
            surface = water.Datum(Chest);
            poseSpan = tailReach + headReach + 0.1f * length;
            clearance = new DolphinJumpClearance(body, path, water, length,
                settings.minRadiusBL * length, settings.clearanceBL * length, headReach, tailReach, poseSpan, Chest, pose);
            planner = new DolphinJumpPlanner(settings, length, wave.Phase(path.ExactTravelled));
        }

        public bool Active { get; private set; }
        public bool WaterAvailable => water != null;
        public bool NeedsRecoverySeam { get; private set; }
        public bool DiveRecovery => diveRecovery;
        public DolphinJumpStage Stage { get; private set; } = DolphinJumpStage.Launch;
        public bool Airborne => planner.IsWaterExit || path.Future.Count == 0
            ? WaterAvailable && water.Depth(Chest) < 0f : Stage == DolphinJumpStage.Airborne;
        public float Progress => Active ? planner.RouteProgress : releasedProgress;
        public float ApexHeight => planner.ApexHeight;
        public bool ApexVisited { get; private set; }
        public float ConfiguredApexBL => settings.apexHeightBL;
        public float SteeringLimit => settings.steerAngleDeg;
        public float SteeringRateLimit => settings.steerRateDeg;
        public Vector3 SteeringHeading => planner.SteeringHeading;
        public int ContactCount { get; private set; }
        public int RerouteCount { get; private set; }
        public DolphinJumpWave Wave { get; }
        public float WavePhase => Wave.Phase(path.ExactTravelled);
        public float PhaseRate => forwardRate / Wave.Stride;
        public float WaterWeight => planner.IsWaterExit
            ? (WaterAvailable ? Mathf.SmoothStep(0f, 1f, water.Depth(Chest) / (0.12f * length)) : 0f)
            : Stage < DolphinJumpStage.Reentry ? 0f
                : Mathf.SmoothStep(0f, 1f, (Progress - planner.AirborneEnd) / (settings.forceBlendBL * length));
        public float PoseWeight => planner.IsWaterExit
            ? exitPose * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(exitFrom, planner.RecoveryEnd, Progress)))
            : Stage == DolphinJumpStage.Launch
            ? Mathf.SmoothStep(0f, 1f, Progress / Mathf.Max(0.001f, Mathf.Min(planner.LaunchEnd, 0.5f * length)))
            : Stage < DolphinJumpStage.Recovery ? 1f
            : 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(
                Mathf.Min(planner.ReentryEnd + tailReach, planner.RecoveryEnd - 0.01f), planner.RecoveryEnd, Progress));

        public Vector3 Chest => body.position + body.rotation * chestOffset;

        public float TuckAt(Vector3 position)
        {
            // Keep immersed paws available for the takeoff stroke; tuck them as they clear the water.
            float wet = Stage <= DolphinJumpStage.Airborne && WaterAvailable && !planner.IsWaterExit
                ? Mathf.SmoothStep(0f, 1f, water.Depth(position) / (0.12f * length)) : WetShare(position);
            return PoseWeight * (1f - wet);
        }

        float WetShare(Vector3 position) => WaterAvailable
            ? WaterWeight * Mathf.SmoothStep(0f, 1f, water.Depth(position) / (0.12f * length)) : 0f;

        bool BuoyancySupportsHeave => body.TryGetComponent(out Buoyancy producer) && producer.SupportingHeave;

        // With Rigidbody interpolation the render pose is behind the last committed physics pose.
        public float ShownAt(float time, float dt) => body.interpolation != RigidbodyInterpolation.Interpolate ? 0f
            : -followedDistance * Mathf.Clamp01((stepTime + dt - time) / dt);

        public bool TryBegin(out bool waitForWave)
        {
            waitForWave = false;
            if (body.isKinematic || !WaterAvailable) return false;
            PathPoint start = path.Present;
            start.position = Chest;
            start.curve = null;
            bool foundRoute = false;
            if (!(reachScale > 1f && TryReach(reachScale)) && !TryReach(1f))
            {
                // A candidate that hits a real obstacle is not a wave-phase miss.
                waitForWave = !foundRoute;
                return false;
            }
            // The launch stage can extend beyond the surface. Find the real ascending
            // crossing of the committed chest path instead of treating LaunchEnd as water.
            if (water.Depth(Chest) > 0f && planner.LaunchEnd > 0f)
            {
                float lo = 0f, hi = planner.LaunchEnd;
                for (int i = 0; i < 16; i++)
                {
                    float mid = 0.5f * (lo + hi);
                    if (water.PlanningDepth(path.Sample(mid).position) > 0f) lo = mid;
                    else hi = mid;
                }
                wetPushEnd = Mathf.Min(TakeoffPushBL * length, 0.75f * lo);
            }
            gravity = body.useGravity;
            buoyancySupportedAtLaunch = BuoyancySupportsHeave;
            constraints = body.constraints;
            drag = body.drag;
            angularDrag = body.angularDrag;
            collisionMode = body.collisionDetectionMode;
            HoldBody();
            Active = true;
            return true;

            bool TryReach(float scale)
            {
                if (!planner.TryCreateRibbonBeginCandidate(path, start, surface, DiveDepthMeters(), diveRecovery, scale, out var candidate))
                    return false;
                foundRoute = true;
                offWaveRecovery = true;
                return CommitIfClear(candidate);
            }
        }

        float DiveDepthMeters()
        {
            float clearance = Mathf.Max(0f, diveSettings.floorClearance);
            float deepest = water.BedAt(Chest) + clearance;
            float depth = Mathf.Max(settings.reentryDepthBL * length, Mathf.Max(0.25f * length, diveSettings.depth));
            float targetY = Mathf.Max(deepest, surface - depth);
            return Mathf.Max(0.05f * length, surface - targetY);
        }

        /// <summary>At or after water entry, replaces only the untravelled suffix with a diving recovery.</summary>
        public bool TryBeginDiveRecovery()
        {
            if (diveRecovery) return true;
            diveRecovery = true;
            if (planner.TryCreateRecoveryBranchCandidate(path, out var candidate, forceDive: true) && CommitIfClear(candidate))
                return true;
            diveRecovery = false;
            return false;
        }

        PathPoint RecoveryTarget(float travelled, Vector3 heading, Vector3 origin)
        {
            PathPoint point = Wave.RecoveryTarget(travelled, heading, origin);
            if (!diveRecovery)
            {
                // Without a held dive, the curve itself owns the rapid rise and hands off level at the surface.
                // Do not bury the endpoint and defer surfacing to the post-jump buoyancy blend.
                Vector3 surfaceHeading = Level(heading);
                point.position.y = water.Datum(point.position) - TrackingTolerance;
                point.frame = Quaternion.LookRotation(surfaceHeading == Vector3.zero ? launchHeading : surfaceHeading, Vector3.up);
                point.turn = point.turnChange = Vector3.zero;
                return point;
            }
            float clearance = Mathf.Max(0f, diveSettings.floorClearance);
            float deepest = water.BedAt(point.position) + clearance;
            float depth = Mathf.Max(settings.reentryDepthBL * length, Mathf.Max(0.25f * length, diveSettings.depth));
            point.position.y = Mathf.Max(deepest, water.Datum(point.position) - depth);
            float pitch = -Mathf.Clamp(diveSettings.descendDeg, 1f, 80f) * Mathf.Deg2Rad;
            Vector3 level = Level(heading);
            point.frame = Quaternion.LookRotation(level * Mathf.Cos(pitch) + Vector3.up * Mathf.Sin(pitch), Vector3.up);
            point.turn = point.turnChange = Vector3.zero;
            return point;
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

        void HoldBody()
        {
            body.useGravity = false;
            body.drag = body.angularDrag = 0f;
            body.constraints = (constraints | RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ)
                & ~(RigidbodyConstraints.FreezePosition | RigidbodyConstraints.FreezeRotationY);
        }

        public void Stop(bool interrupted = false)
        {
            if (!Active) return;
            releasedProgress = planner.RouteProgress;
            Active = driving = false;
            if (jumpCollider != null) jumpCollider.enabled = false;
            if (body == null) return;
            if (interrupted)
            {
                // Never release the chord command (possibly aiming high above water) as ballistic velocity.
                body.velocity = Level(path.Present.Ahead) * (pending > 0f ? pending / stepDuration : basePace);
                body.angularVelocity = Vector3.zero;
            }
            body.collisionDetectionMode = collisionMode;
            body.drag = drag;
            body.angularDrag = angularDrag;
            var restored = constraints;
            bool floatNow = BuoyancySupportsHeave, useGravity = gravity;
            if (floatNow != buoyancySupportedAtLaunch)
            {
                // A change of buoyancy mode transfers heave to the new owner; other saved
                // Rigidbody settings still come back exactly as they were at takeoff.
                restored = floatNow ? restored & ~RigidbodyConstraints.FreezePositionY : restored | RigidbodyConstraints.FreezePositionY;
                useGravity = floatNow;
            }
            body.constraints = restored;
            body.useGravity = useGravity;
            Vector3 v = body.velocity;
            if ((restored & RigidbodyConstraints.FreezePositionX) != 0) v.x = 0f;
            if ((restored & RigidbodyConstraints.FreezePositionY) != 0) v.y = 0f;
            if ((restored & RigidbodyConstraints.FreezePositionZ) != 0) v.z = 0f;
            body.velocity = v;
        }

        public void Drive(float dt, Vector3 heading, float hindDrive)
        {
            HoldBody();
            stepTime = Time.fixedTime;
            stepDuration = dt;
            preSolveChest = Chest;
            contactPositions.Clear();
            hasContact = false;
            releaseInPlace = aligning = repairAlignment = false;
            pending = 0f;
            driving = true;
            if (!WaterAvailable)
            {
                body.velocity = body.angularVelocity = Vector3.zero;
                return; // The post-solver owner safely cancels and restores the snapshot.
            }

            Vector3 offset = preSolveChest - path.Present.position;
            if (offset.sqrMagnitude > TrackingToleranceSquared)
            {
                // Reacquire the approved station at bounded speed before spending more arc.
                Vector3 move = Vector3.ClampMagnitude(-offset, nominalPace * dt);
                body.angularVelocity = Vector3.zero;
                if (alignmentRetries < AlignmentRetryLimit && clearance.CanAlign(offset, move, Progress))
                {
                    aligning = true;
                    body.velocity = move / dt;
                    return;
                }

                body.velocity = Vector3.zero;
                repairAlignment = ++alignmentRetries >= AlignmentRetryLimit;
                return;
            }
            alignmentRetries = 0;

            // Wet stroke intent can only change the fixed-step arc budget. Render-sampled
            // web forces are never submitted to the body while the curve owns it.
            float wetDrive = WaterWeight > 0f ? Mathf.Clamp01(hindDrive) * WetShare(path.SamplePose(-0.45f * length).position) : 0f;
            float drivenBasePace = nominalPace * (1f + WetPaceBoost * wetDrive);
            float ahead = settings.collisionLookAheadBL * length;
            if (path.Future.Count == 0)
            {
                if (blockedRetry-- <= 0 && !Reroute(path.Present, 0f, contactNormal))
                {
                    blockedRetry = 4;
                    releaseInPlace = (Stage == DolphinJumpStage.Recovery || planner.IsWaterExit)
                        && CanRelease(path.Present);
                }
            }
            else if (planner.TryCreateSteerCandidate(path, RequestedHeading(heading), dt, out var steer))
                CommitIfClear(steer);

            float burst = TakeoffPaceScale();
            float clear = path.FutureLength;
            bool initialOverlap = false;
            // Rounding the step count to an exact knot can use up to 1.5 nominal steps.
            float prediction = Mathf.Max(ahead, 1.5f * Mathf.Max(basePace, drivenBasePace) * burst * dt);
            if (clear > 0f && clearance.Sweep(path.Sample, clear, Mathf.Min(clear, prediction),
                Progress, leavingContact, false, out float hitAt, out Vector3 normal, out initialOverlap))
            {
                if (blockedRetry-- <= 0 && Reroute(path.Present, hitAt, normal))
                {
                    clear = path.FutureLength;
                    burst = TakeoffPaceScale();
                }
                else
                {
                    if (blockedRetry < 0) blockedRetry = 4;
                    clear = Mathf.Max(0f, hitAt - clearance.Step);
                }
            }
            else if (clear > 0f)
            {
                if (!initialOverlap) leavingContact = false;
                blockedRetry = 0;
            }

            if (clear > 0f)
            {
                float safeBasePace = drivenBasePace * Mathf.Min(1f, Mathf.Sqrt(2f * clear / length));
                // An unobstructed endpoint is not a wall: match the ordinary wave's tangent at swimming pace.
                if (clear == path.FutureLength) safeBasePace = drivenBasePace;
                basePace = Mathf.MoveTowards(basePace, safeBasePace, 3f * nominalPace * dt);
                float step = Mathf.Min(clear, basePace * burst * dt);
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
            else basePace = Mathf.MoveTowards(basePace, 0f, 3f * nominalPace * dt);

            if (!(pending > 0f))
            {
                body.velocity = body.angularVelocity = Vector3.zero;
                return;
            }

            PathPoint there = path.Sample(pending);
            target = there.position;
            Vector3 headingNow = Level(body.rotation * Vector3.forward);
            Vector3 headingThere = Level(there.Ahead);
            Quaternion yaw = Quaternion.LookRotation(headingThere);
            body.angularVelocity = Vector3.up * (Vector3.SignedAngle(headingNow, headingThere, Vector3.up) * Mathf.Deg2Rad / dt);
            Vector3 comOffset = Quaternion.Inverse(body.rotation) * (body.worldCenterOfMass - Chest);
            // Discrete feed-forward plus position error correction. Leave the body dynamic so that actual
            // contacts can interrupt the step; in free space PhysX integrates exactly this displacement.
            body.velocity = (target + yaw * comOffset - body.worldCenterOfMass) / dt;
        }

        float TakeoffPaceScale()
        {
            if (planner.IsWaterExit || Stage == DolphinJumpStage.Recovery || wetPushEnd <= 1e-4f) return 1f;
            // Carry the speed reached under water over the dry arc; dissipate it after the splash.
            if (Stage == DolphinJumpStage.Launch && water.Depth(Chest) > 0f)
                carriedBurst = Mathf.SmoothStep(1f, TakeoffPaceMultiplier, Progress / wetPushEnd);
            if (Stage <= DolphinJumpStage.Airborne) return carriedBurst;
            return Mathf.SmoothStep(carriedBurst, 1f,
                (Progress - planner.AirborneEnd) / Mathf.Max(1e-4f,
                    Mathf.Min(settings.forceBlendBL * length, planner.ReentryEnd - planner.AirborneEnd)));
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

        /// <returns>True when recovery reached the wave or can safely release without a connector.</returns>
        public bool Observe()
        {
            if (!driving) return false;
            driving = false;
            followedDistance = forwardRate = 0f;
            if (hasContact)
            {
                // If the previous tick drifted, the measured step starts at its actual
                // presolve chest. Don't charge that old tracking error as contact arc.
                PathPoint anchor = path.Present;
                if (!preSolveChest.Equals(anchor.position))
                {
                    anchor.position = preSolveChest;
                    path.AnchorWithPose(anchor, poseSpan);
                }
                contactPositions.Add(Chest);
                double before = path.ExactTravelled;
                RecordContact(contactPositions, contactNormal);
                followedDistance = (float)(path.ExactTravelled - before);
                return false;
            }
            if (repairAlignment)
            {
                PathPoint anchor = path.Present;
                anchor.position = Chest;
                anchor.curve = null;
                alignmentRetries = 0;
                // A barrier may separate the chest from its old target. Only after the solver
                // rules out contact, preview from the actual pose without spending a stage knot.
                if (Reroute(anchor, 0f, Vector3.zero)) return false;

                // Discard the unreachable future but keep the curve's authority. Retrying from the
                // measured anchor must not advance the old route or hand an airborne body to gravity.
                path.AnchorWithPose(anchor, poseSpan);
                path.ReplaceFuture(System.Array.Empty<PathPoint>());
                body.velocity = body.angularVelocity = Vector3.zero;
                blockedRetry = 4;
                return false;
            }
            if (aligning)
            {
                float before = Vector3.Distance(preSolveChest, path.Present.position);
                float after = Vector3.Distance(Chest, path.Present.position);
                alignmentRetries = before - after >= Mathf.Min(0.25f * nominalPace * stepDuration, 0.001f)
                    ? 0 : alignmentRetries + 1;
                return false;
            }
            bool advancing = pending > 0f;
            Vector3 expected = advancing ? target : preSolveChest;
            // A miss without a qualifying collision is not factual contact.
            if ((Chest - expected).sqrMagnitude > (advancing ? TrackingToleranceSquared : 1e-8f))
                return false;
            if (releaseInPlace && CanRelease(path.Present))
            {
                NeedsRecoverySeam = true;
                Stop();
                return true;
            }
            if (!advancing) return false;
            path.Advance(pending);
            followedDistance = pending;
            forwardRate = pending / stepDuration;
            PathPoint reached = path.Present;
            // Only an actually consumed exact knot may benefit from numerical station tolerance.
            float at = Progress, knotAt = at + (reached.jumpKnot ? 5e-6f : 0f);
            bool waterExit = planner.IsWaterExit;
            if (!waterExit)
            {
                if (reached.jumpKnot && !planner.ApexAbandoned && Mathf.Abs(planner.ApexS - at) < 5e-6f
                    && reached.position.y == planner.ApexHeight)
                {
                    ApexVisited = true;
                    SetTangentVelocity(reached);
                }
                DolphinJumpStage stage = planner.StageAt(knotAt);
                if (stage > Stage) Stage = (DolphinJumpStage)((int)Stage + 1);
            }
            if (path.Future.Count > 0 || (!waterExit && Stage != DolphinJumpStage.Recovery)) return false;
            if (!CanRelease(reached))
            {
                body.velocity = body.angularVelocity = Vector3.zero;
                return false;
            }

            // The following fixed tick starts from the actually reached tangent, never a chord or a stale target.
            NeedsRecoverySeam = waterExit || offWaveRecovery;
            SetTangentVelocity(reached);
            Stop();
            return true;
        }

        bool InWater(Vector3 point, float minDepth = 0f) =>
            WaterAvailable && water.Depth(point) >= minDepth && point.y >= water.BedAt(point) + clearance.Radius;

        bool CanRelease(PathPoint start)
        {
            Vector3 actual = Chest;
            if (!InWater(actual)) return false;
            start.position = actual;
            return !clearance.Sweep(start.Straight, exitLookAhead, exitLookAhead, Progress, false, true,
                out _, out _, out bool overlap, actual - path.Present.position, footprintFrom: 0f) && !overlap;
        }

        void SetTangentVelocity(PathPoint point) => body.velocity = point.Ahead * (pending / stepDuration)
            + Vector3.Cross(body.angularVelocity, body.worldCenterOfMass - Chest);

        void RecordContact(IReadOnlyList<Vector3> positions, Vector3 normal)
        {
            ContactCount++;
            contactNormal = normal;
            blockedRetry = alignmentRetries = 0;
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

        bool Reroute(PathPoint start, float hitAt, Vector3 normal)
        {
            if (!TryReroute(start, hitAt, normal)) return false;
            RerouteCount++;
            return true;
        }

        bool TryReroute(PathPoint start, float hitAt, Vector3 normal)
        {
            float at = Progress;
            float blend = path.Future.Count == 0 ? remainingFrameBlend : 0f;
            bool AlreadyAtExit() => path.Future.Count == 0 && CanRelease(start);
            if (planner.IsWaterExit) return !AlreadyAtExit() && TryWaterExit(start, blend, normal);
            // A trough can still be here on arrival. With no planned distance
            // left, solve a live wet exit instead of repeatedly rejoining the
            // same dry mean-level seam. This exit is swept and checked again.
            if (Stage == DolphinJumpStage.Recovery && path.Future.Count == 0 && !InWater(Chest))
                return TryWaterExit(start, blend, normal);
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
                    if (planner.TryCreateRejoinCandidate(path, start, join, planner.CommittedAt(planner.ApexS), blend, contactFrame, out var viaApex)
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
                Vector3 heading = Level(start.Ahead), side = Vector3.Cross(Vector3.up, heading);
                if (Vector3.Dot(normal, side) < 0f) side = -side;
                float station = at + Mathf.Max(0.45f * length, hitAt);
                if (!planner.ApexAbandoned && at < planner.ApexS && join >= planner.ApexS) station = planner.ApexS;
                if (station < join)
                {
                    for (int sign = 1; sign >= -1; sign -= 2)
                    {
                        PathPoint waypoint = planner.CommittedAt(station);
                        waypoint.position += sign * side * (2.5f * clearance.Radius);
                        if (planner.TryCreateRejoinCandidate(path, start, join, waypoint, blend, contactFrame, out var bypass)
                            && CommitIfClear(bypass)) return true;
                    }
                }
            }

            if (Stage == DolphinJumpStage.Recovery)
            {
                // The last fraction of recovery has no old suffix to rejoin. Solve the wave seam again
                // from the measured pose, trying a short exit first and lengthening only for curvature.
                for (int i = 0; i < 7; i++)
                {
                    float reach = (0.24f + 0.32f * i) * length;
                    if (planner.TryCreateRecoveryCandidate(path, start, blend, contactFrame, reach, Wave.Reach, out var recovery)
                        && CommitIfClear(recovery)) return true;
                }
            }
            else if (Stage < DolphinJumpStage.Reentry)
            {
                Vector3 on = Level(start.Ahead);
                Vector3 lateral = Vector3.Cross(Vector3.up, on);
                if (Vector3.Dot(normal, lateral) < 0f) lateral = -lateral;
                float angle = settings.reentryAngleDeg * Mathf.Deg2Rad;
                Quaternion down = Quaternion.LookRotation(on * Mathf.Cos(angle) - Vector3.up * Mathf.Sin(angle));
                for (int span = 0; span < 3; span++)
                for (int side = 0; side < 3; side++)
                {
                    Vector3 point = start.position + on * ((1.4f + span * 0.6f) * length)
                        + (side == 0 ? Vector3.zero : (side == 1 ? lateral : -lateral) * (2.5f * clearance.Radius));
                    point.y = surface;
                    var entry = new PathPoint { position = point, frame = down, weight = 1f };
                    if (planner.TryCreateSafeEntryCandidate(path, start, entry, blend, contactFrame, out var shorter)
                        && CommitIfClear(shorter)) return true;
                }
            }
            if (Stage == DolphinJumpStage.Recovery && AlreadyAtExit()) return false;
            return TryWaterExit(start, blend, normal);

            bool TryJoin(float station) =>
                planner.TryCreateRejoinCandidate(path, start, station, null, blend, contactFrame, out var direct) && CommitIfClear(direct);
        }

        bool TryWaterExit(PathPoint start, float blend, Vector3 normal)
        {
            Vector3 heading = Level(start.Ahead);
            if (heading == Vector3.zero) heading = planner.SteeringHeading;
            Vector3 lateral = Vector3.Cross(Vector3.up, heading);
            if (Vector3.Dot(normal, lateral) < 0f) lateral = -lateral;
            float shallow = water.Datum(start.position) - 0.12f * length;
            float lowest = water.BedAt(start.position) + clearance.Radius + 0.01f * length;
            float y = Mathf.Max(lowest, Mathf.Min(shallow, start.position.y));
            if (y >= water.Datum(start.position)) return false;
            float drop = Mathf.Max(0f, start.position.y - y);
            float pose = PoseWeight;
            for (int span = 0; span < 7; span++)
            for (int side = 0; side < 3; side++)
            {
                Vector3 point = start.position + ((0.55f + 0.5f * span) * length + 0.6f * drop + blend) * heading
                    + (side == 0 ? 0f : (side == 1 ? 1f : -1f) * 2.5f * clearance.Radius) * lateral;
                point.y = y;
                if (InWater(point) && planner.TryCreateWaterExitCandidate(path, start, point, blend, contactFrame, out var candidate)
                    && CommitWithClearance(candidate))
                {
                    exitPose = pose;
                    exitFrom = Progress;
                    return true;
                }
            }
            return false;
        }

        bool CommitIfClear(DolphinJumpPlanner.RouteCandidate candidate)
        {
            float entry = candidate.AirborneEnd - Progress;
            if (!WaterAvailable || (entry > 0f && float.IsNegativeInfinity(water.PlanningDepth(candidate.Sample(entry).position)))) return false;
            // Landing at a wet chest point is insufficient. Reserve the footprint for the
            // posed hull through recovery and for the same forward handoff used by Observe.
            return CommitWithClearance(candidate, Mathf.Max(0f, candidate.ReentryEnd - Progress));
        }

        bool CommitWithClearance(DolphinJumpPlanner.RouteCandidate candidate, float? footprintFrom = null)
        {
            float end = candidate.Samples[candidate.Samples.Count - 1].s;
            // This is the far end of the recovery, often several seconds away.
            // A trough here now says nothing about the instant of arrival. Keep
            // the full swept hull and floor tests. CanRelease requires live water.
            Vector3 exit = candidate.Sample(end).position;
            if (!WaterAvailable || !(water.PlanningDepth(exit) >= TrackingTolerance)
                || !(exit.y >= water.BedAt(exit) + clearance.Radius)) return false;
            Vector3 anchorOffset = candidate.Start.position - path.Present.position;
            return !clearance.Sweep(candidate.Sample, end, end + exitLookAhead, Progress, leavingContact, true,
                out _, out _, out _, anchorOffset, footprintFrom ?? end)
                && planner.TryCommitCandidate(path, candidate, poseSpan);
        }

        static Vector3 Level(Vector3 v) => Vector3.ProjectOnPlane(v, Vector3.up).normalized;

        Vector3 RequestedHeading(Vector3 input)
        {
            Vector3 live = Level(input);
            if (live == Vector3.zero) live = launchInputHeading;
            float changed = Vector3.SignedAngle(launchInputHeading, live, Vector3.up);
            return Quaternion.AngleAxis(changed, Vector3.up) * launchHeading;
        }
    }
}
