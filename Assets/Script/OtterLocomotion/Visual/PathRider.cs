using System.Linq;
using OtterIK.Neo.Experiment;
using UnityEngine;

namespace OtterLocomotion
{
    /// <summary>
    /// In the dolphin wave (LimbStrokeAnimator.Fluke) and under water (DivePath) the body swims along a track through
    /// the water, and each part of it passes where the chest went. The track rises and falls about the surface, still
    /// in the water, a stride (LimbRhythm's dolphinStrideBL) from crest to crest, the fluke beating once each time the
    /// body swims over one, and runs along the dive's way through the depth. The chest is held on it, the body heaving
    /// to its height against the water's lift (Buoyancy). The way the chest goes is kept as a path (SwimPath): each
    /// frame it goes on by as far as the body is shown to have swum, along the way the body faces, to the track's
    /// middle height there and its wave across the way the middle goes (as far as the fluke is on and the hind feet beat
    /// it, coming on and dying away over a stretch swum, standing in the water), the whole path carried along with the
    /// chest when the body slides sideways. Behind the chest each joint lies on the path a
    /// segment's length from the one ahead of it, as far off the path as it is off the body's line at rest, so the
    /// body passes through the crests and troughs the chest swam, round the curve of a turn, over the dive's crest as the chest plunges; that pose is the spine's base
    /// (SpineComposer.SetBase), each part of it as far as the body was on the track where the chest swam the place it
    /// lies, so it lets go of a bend only as it swims past. As the track takes the spine, the other providers' turns of the spine
    /// (the aim's and SpineKickSway's) give way, as does the chain's smoothing, and both give way standing up in the
    /// water too (Periscope); the turns, and the kick's wave packets, give way to a roll's way as well. The head
    /// (NeckLook) rides the track ahead and the tail (TailRudder) the path behind the hips. The hips go over a crest at
    /// a set point of the fluke's beat. The path keeps the posture (PathPoint.roll). Rolling over between the back and
    /// the belly swimming at the surface is a maneuver (ManeuverPlanner): the way ahead is planned afresh every physics
    /// step toward the posture asked for and where the body is headed (GearMachine.BodyHeading), pitched back to the
    /// height the chest floated at, the way swinging round it in a coil under the water as the body rolls over
    /// (ManeuverPlanner), a bulge kept below where the chest floated and clear of the floor; the base way under the coil goes on at the gear's speed, at least the gears' maneuver speed, the chest
    /// round the coil as much faster as its way is longer, the body held to it every way and round its bends and facing the way it goes, coming to lie along it over lieInBL
    /// swum and letting go over the last letGoDeg of its roll and pitch (and of a big turn's heading), the other providers giving way until the hips
    /// have swum through; the way it is still to turn toward the heading then is the swim's own (the brain's turning
    /// speeding up into it no faster than handOverYawAccel), from the height the maneuver left the chest at onto the
    /// track's over settleBL swum. Sent under as it swims (onto its belly for the
    /// dive), the maneuver's way makes for the depth the dive levels off at instead, and the dive's way goes on from
    /// where it leaves the chest (DivePath.Join). Standing up or on its way through the depth it
    /// rolls over where it is instead, in the time it takes to swim half round a circle rollDiameterBL wide at cruising
    /// speed or faster and at rest the forepaws' slowest stroke, eased in and out, as much of the roll laid on the
    /// chest's way on as the body swims near cruising and the rest turning the whole body at once. Each joint rolls over where it lies
    /// (RollAt, through PostureFlipSync), so the roll goes down the body as it swims through it; rolling where it is,
    /// once the chest is over the rest of the body rolls the rest of the way where it is.
    /// </summary>
    [DefaultExecutionOrder(910)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    public partial class PathRider : MonoBehaviour
    {
        [Tooltip("Found on this object when empty.")]
        public LimbStrokeAnimator animator;
        [Tooltip("Found in the scene when empty.")]
        public SpineComposer composer;
        [Tooltip("The track's middle height above the water's surface along the spine (m): below it, so the back breaks the surface over the crests and goes under in the troughs; and how far it rises and falls about that (m).")]
        public float middle = -0.035f;
        public float rise = 0.065f;
        [Tooltip("Chest draft (BL, positive down) on the prone surface ribbon.")]
        [Min(0f)] public float proneDraftBL = 0.055f;
        [Tooltip("Peak secondary bend in the waist and hips from the prone kick (degrees). This does not change the swim route.")]
        [Range(0f, 12f)] public float surfaceKickBend = 7f;
        [Tooltip("Tail-down pitch at the pelvis during backstroke (degrees). The chest stays on the path.")]
        [Range(0f, 25f)] public float backstrokePitch = 18f;
        [Tooltip("Alternating pelvic roll into the loaded foot on the back (degrees).")]
        [Range(0f, 10f)] public float backstrokeRock = 5f;
        [Tooltip("Extra torso twist into a turn, over the bank of the swim route (degrees).")]
        [Range(0f, 15f)] public float surfaceTurnTwist = 8f;
        [Tooltip("Where in the fluke's beat the hips go over a crest (cycles), which sets when the legs push on the wave.")]
        [Range(0f, 1f)] public float hipsCrest = 0.4f;
        [Tooltip("How stiffly the body is held to the track's height: the frequency (Hz) and damping (share of critical) it settles onto it with.")]
        public float holdFrequency = 4f;
        public float holdDamping = 1f;
        [Tooltip("The composer's chain flexibility and damping half-life (s) while the wave is on: next to none, so the other providers' turns do not trail down the chain.")]
        [Range(0f, 1f)] public float waveFlexibility = 0f;
        [Range(0.01f, 1f)] public float waveDamping = 0.01f;
        [Tooltip("How far back the way the chest came is kept (body lengths): past the tail.")]
        public float pastBL = 1.5f;
        [Tooltip("The tightest ordinary swimming turn recorded into the spine's way (body lengths of radius). The rigid body may turn faster, especially at low speed, without winding the spine round an unnaturally tiny circle.")]
        [Min(0.1f)] public float turnRadiusBL = 0.75f;
        [Tooltip("How soon (s) the wave standing in the water is drawn onto the fluke's beat while the beat keeps up with the swim.")]
        public float waveCatchUp = 0.25f;
        [Tooltip("How far (strides) the chest swims while its wave comes on or dies away with the fluke, or as the hind feet start or stop beating it.")]
        public float waveRamp = 0.5f;
        [Header("Maneuvers")]
        [Tooltip("How the way is planned through a maneuver: rolling over between the back and the belly swimming at the surface.")]
        public ManeuverSettings maneuver = new ManeuverSettings { doneWithin = 1f };
        public RigTurnSettings rigTurn = new RigTurnSettings();
        [Tooltip("How far the chest swims into a maneuver (body lengths) while the body comes to lie along its way, and over how much of the roll and pitch still to come at its end (deg) it lets go.")]
        public float lieInBL = 0.3f;
        public float letGoDeg = 20f;
        [Tooltip("How steeply the way back to the height the chest floated at pitches at most (deg).")]
        public float maneuverPitch = 45f;
        [Tooltip("How far the chest swims on after a maneuver (body lengths) while its way eases from the height the maneuver left it at onto the track's.")]
        public float settleBL = 1f;
        [Tooltip("How fast the body turns at most to face its way through a maneuver (deg/s): where the way's heading comes back the other way over the top.")]
        public float maneuverYawRate = 720f;
        [Tooltip("How fast the brain's turning may speed up once a maneuver hands the heading back to it (deg/s²), until it turns the body as fast as the brain asks: what the heading ran on while the maneuver held the body comes round without a jolt. Slowing down is the brain's own.")]
        public float handOverYawAccel = 240f;
        [Header("Rolling over where it is")]
        [Tooltip("Standing up or on its way through the depth the body rolls over where it is, in the time it takes to swim half round a circle this wide (body lengths) at cruising speed or faster.")]
        public float rollDiameterBL = 1f;
        [Tooltip("How much longer or shorter each such roll takes at random, either way (share).")]
        [Range(0f, 0.3f)] public float rollVariance = 0.12f;
        [Tooltip("The rolls' and the maneuvers' chance starts from this each time the body is enabled, so a playback runs alike every time.")]
        public int seed = 1;
        [Tooltip("How far into such a roll the body has come to lie along its way, and how far before its end it starts to let go (shares of the roll).")]
        [Range(0.05f, 0.5f)] public float rollEase = 0.2f;
        [Tooltip("How much of the forepaws' slowest stroke the body takes to roll over where it stands up: over before it is up.")]
        [Range(0.1f, 1f)] public float standingRollShare = 0.27f;

        private OtterLocomotionBrain brain;
        private DivePath dive;
        private Buoyancy buoyancy;
        private Rigidbody body;
        private Water water;
        private Periscope periscope;
        private SwimPath path;
        private bool recording;
        // the wave's phase at the chest (cycles), how much of it the chest swims, and how far the hind feet beat it:
        // dying away once they stop, so the body glides on straight rather than swimming a wave nothing beats
        private float wavePhase, waveSize, waving;
        private float proneRiding;
        private float strokeBend, strokePhase, strokeTwist;
        private float backstrokePose, pelvicRock;
        private Vector3 lastPosition, lastShown, going = Vector3.forward;
        private double lastStroke;
        private float lastWaterline;
        // Keep the curvature and dive solvers in a frame translated by the
        // local channel elevation. Lift each displayed station separately.
        private float lastChannelLevel;
        private float ChannelLevel => water.Datum(body.position);
        private float ChannelRise => water.Profile == null ? 0f :
            Vector3.Dot(water.Grade(body.position), body.velocity);
        private Quaternion ChannelTilt(Vector3 p)
        {
            if (water.Profile == null || JumpActive) return Quaternion.identity;
            return Quaternion.FromToRotation(Vector3.up, Vector3.up - water.Grade(p) * (1f - Standing));
        }

        private PathPoint LiftStation(PathPoint point)
        {
            if (water.Profile == null || JumpActive) return point;
            point.position.y += water.Datum(point.position) - water.Datum(path.Present.position);
            point.frame = ChannelTilt(point.position) * point.frame;
            return point;
        }

        private float WaveSpeed => buoyancy != null && buoyancy.SupportingHeave ? buoyancy.WaveSpeed : 0f;
        // Reuse buoyancy's hull sample across all owners of this physics step.
        private float Waterline => buoyancy != null && buoyancy.SupportingHeave
            ? buoyancy.SurfaceHeight : water.HeightAt(body.position);
        private Vector3 Current => SwimControls != null ? SwimControls.WaterVelocity : Vector3.zero;
        private float ThroughSpeed => Flat(body.GetPointVelocity(body.position) - Current).magnitude;
        // the track's middle line where the chest is, which the wave rises and falls about across the way it goes
        private Vector3 centre;
        private Quaternion centreFrame = Quaternion.identity;
        // how far above the track's middle height the chest's way runs, where a maneuver left it (m)
        private float offTrack;
        private float laid;
        // the spine's shadows, hips (0) to chest; each one's segment from the joint ahead of it at rest, in the shadows'
        // root space, and that segment's frame (along it toward the chest, the back up) turned back; how far each joint
        // is off the body's line through the chest at rest, in the body's frame; the body's frame at rest in root space;
        // and how far behind the chest the hips are (m)
        private Transform[] shadows;
        private Vector3[] restSegment, restOff;
        private Quaternion[] restSegmentFrame;
        private Quaternion restBody;
        private float hipsAlong, lumbarAlong;
        private int lumbarJoint = -1;
        // where along the path each joint lies (m from the chest; behind it, so negative), and how far it is rolled over
        // there (deg about the shadows' own length, which runs the body's way or against it: rollSign)
        private float[] laidAt = new float[0], rollAt = new float[0], surfaceAt = new float[0];
        private int surfaceJoinId = -1;
        private float surfaceJoinHeight, surfaceJoinHeightRate, surfaceJoinRoll, surfaceJoinRollRate, surfaceJoinWeight;
        private int surfaceHoldId = -1;
        private float surfaceHoldHeight, surfaceHoldRate;
        private int surfaceGaitEntry = -1;
        private bool surfaceGaitDolphin;
        private float surfaceHandoffAt, surfaceHandoffDuration;
        private Vector2 surfaceHandoffOffset;
        private float ribbonReturnAt, ribbonReturnPace;
        private float maneuverEntryWeight;
        private float rollSign = 1f;
        // the posture the path has rolled over to and its roll there (deg, PathPoint.roll); whether the chest is on its
        // way over and whether it stands up as it goes, how far through the roll it is (0..1), the roll it goes from, the
        // share its circle is drawn at by chance and by the speed it began at (of cruising), how fast it goes through
        // (/s), and how fast the path's present moved the last frame (m/s)
        private Posture rolledTo;
        private float rolledOver;
        private bool rolling, rollStanding;
        private float rollThrough, rollFrom, rollSize = 1f, rollReach, rollPace;
        private Vector3 rollVelocity;
        // how far the body lies along the roll's way now, and how far it is twisted from the chest to the hips (deg)
        private float rollLying, twist;
        private bool wasSwimming, risingFromSwim;
        private Quaternion[] swimBase;
        private System.Random chance;
        // the way planned through a maneuver; whether the chest is on it, whether the other providers still give way
        // until the hips have swum through it, and whether it has swung round a coil; where along the path (Travelled)
        // it started and the last one ended, the height above the water the chest floated at then (m), and how far the
        // body lies along it (0..1); the frame it is planned toward
        private ManeuverPlanner planner;
        private bool maneuvering, trailing, coiled, cruiseFlip;
        private float maneuverFrom, maneuverEnded = float.NegativeInfinity, floatHeight, lying, maneuverPace;
        private Quaternion target = Quaternion.identity;
        private Vector3 flipReturnHeading;
        // whether the heading is still being handed back to the brain's turning, and how fast the body was left
        // turning the step before (rad/s)
        private bool handingOver;
        private float yawWas;
        private bool dolphinTurnover, trailingDolphinTurnover;
        private float turnoverEntryPace, turnoverEnd;
        internal bool WaitingForDolphinTurnover => recording && !maneuvering && !rolling && rolledTo == Posture.Prone;
        private float restFlexibility, restDamping;
        // the other providers that turn the spine, and their weights; and the kick's wave packets
        private ExpSpinePoseProviderBase[] steering = new ExpSpinePoseProviderBase[0];
        private float[] steeringWeight = new float[0];
        private ExpSpineKickWavePacketProvider packets;
        private float packetsWeight;

        /// <summary>How far the body has gone over to swimming along the track (0..1): the dolphin wave's or the dive's.</summary>
        public float Weight => shadows != null && animator != null && animator.isActiveAndEnabled
            ? Mathf.Max(Mathf.Max(animator.Fluke, Diving), JumpPose) : 0f;

        /// <summary>How far the spine's own give and bends and the head go over to the track (0..1): its weight
        /// (Weight), coming on no faster than the dive's blendTime, so a way that takes the body at once
        /// (DivePath.Join, from a maneuver's) is ridden into rather than jumped onto.</summary>
        public float Riding { get; private set; }

        /// <summary>Swimming a maneuver along the way planned for it (ManeuverPlanner).</summary>
        public bool Maneuvering => maneuvering;
        internal bool CurveTurning => !JumpActive && maneuvering && planner != null && planner.Turning;
        internal float CurveYawCurvature => path == null ? 0f : Vector3.Dot(path.Present.turn, Vector3.up);
        internal float CurveYawCurvatureLimit => Mathf.Min(1f / Mathf.Max(1e-4f, maneuver.minRadiusBL * BodyLength),
            planner != null && !planner.Coil.On ? AppliedBend.ForTurn(CurveYawCurvature) : float.PositiveInfinity);

        public RigCurvature SuggestedBend { get; private set; }
        internal RigCurvature AppliedBend => rigTurn?.mode == RigTurnMode.Apply ? SuggestedBend : default;
        private float[] segmentLengths, extraPitch, backstrokePitchWeight;
        private Vector2 hindReach;
        private float bendSpeed;

        // One snapshot per physics tick, shared by planning, actual steering and sweep previews.
        // Blend the two legs to keep alternating kicks from steering the body left and right.
        private void MeasureBend(float dt)
        {
            if (segmentLengths == null || rigTurn == null || rigTurn.mode == RigTurnMode.Off)
            {
                SuggestedBend = default;
                return;
            }
            float alpha = 1f - Mathf.Exp(-dt / 0.22f);
            var reach = new Vector2(animator.HindExtension(LimbId.HL), animator.HindExtension(LimbId.HR));
            hindReach = Vector2.Lerp(hindReach, Vector2.Lerp(reach, new Vector2(reach.y, reach.x), 0.3f), alpha);
            bendSpeed = Mathf.Lerp(bendSpeed, Flat(body.velocity - Current).magnitude / BodyLength, alpha);
            for (int i = 0; i < extraPitch.Length; i++)
            {
                float kick = SurfaceStrokePose ? SurfaceKickPitch(i + 2) - SurfaceKickPitch(i + 1) : 0f;
                float trim = BackstrokePitch(i + 2) - BackstrokePitch(i + 1);
                float pitch = Mathf.Abs(composer.AddedPitch(i + 2) + kick + trim);
                extraPitch[i] = Mathf.Lerp(extraPitch[i], pitch, alpha);
            }
            SuggestedBend = RigCurvature.Solve(rigTurn, segmentLengths, extraPitch, hindReach, bendSpeed, brain.Posture.SupineFraction);
        }

        /// <summary>How far the body lies along a maneuver's way that swings round a roll's coil (0..1): coming to lie
        /// along it as the maneuver begins and letting go as it ends.</summary>
        public float Coiling => maneuvering && coiled ? lying : 0f;

        /// <summary>How far through its roll a maneuver's coil is (0..1): all of it once the coil is through, none off
        /// one.</summary>
        public float CoilRolled
        {
            get
            {
                if (!(maneuvering && coiled)) return 0f;
                Coil coil = dolphinTurnover ? planner.CoilAt(path) : planner.Coil;
                return !coil.On ? 1f : 1f - Mathf.Abs(coil.roll.left) / Mathf.Max(1e-4f, Mathf.Abs(coil.roll.total));
            }
        }

        /// <summary>Where the way the chest swims along is a distance on from the chest along it (m).</summary>
        public Vector3 WayAhead(float distance) => LiftStation(path.SamplePose(distance + JumpShownAt)).position;

        internal bool TryRibbonFrame(float ahead, out Quaternion frame)
        {
            if (dolphinTurnover)
            {
                frame = path.SamplePose(TurnoverShownAt + ahead).frame;
                return true;
            }
            bool found = TryRibbonPose(ahead, out var pose);
            frame = found ? pose.frame : Quaternion.identity;
            return found;
        }

        // laidAt[0] is the station of the displayed hip, not an estimate from the root heading.
        // Both samples must be behind the chest so a new aim cannot rewrite the hind sweep early.
        internal bool TryHipSweep(float fromHip, out PathPoint hip, out PathPoint end)
        {
            hip = end = default;
            if (!recording || path == null || laidAt.Length == 0 || OnPostureManeuver || HasJumpWave) return false;
            bool onRibbon = FollowingCurve;
            bool atDepth = dive != null && dive.Under && !dive.DivingOrSurfacing;
            if (!onRibbon && !atDepth) return false;
            float at = laidAt[0], other = at + fromHip;
            if (path.Past.Count == 0 || at > 0f || other > 0f || Mathf.Min(at, other) < path.Past[0].s) return false;
            hip = LiftStation(path.SamplePose(at));
            end = LiftStation(path.SamplePose(other));
            return true;
        }

        internal bool TrySurfaceHipFrame(out Quaternion frame)
        {
            frame = Quaternion.identity;
            if (!RibbonSteering || !TryHipSweep(0f, out var hip, out _)) return false;
            frame = ChannelTilt(hip.position) * SurfaceFrame(SurfaceHipAxis(0f), hip.Ahead) * Quaternion.AngleAxis(hip.roll, Vector3.forward);
            return true;
        }

        private readonly PathPoint[] ribbonPreview = new PathPoint[65];
        private int ribbonPreviewFrame = -1;
        private bool ribbonPreviewValid;

        // All appendages sample one preview by actual 3D arc length. Reintegrating
        // separately at s±epsilon repartitions the Coil steps and makes the tangent jump.
        internal bool TryRibbonPose(float ahead, out PathPoint pose)
        {
            pose = default;
            var controls = SwimControls;
            if (controls == null || !recording || path == null || RecoveryRibbonBlend <= 0f || rolling || !RibbonSteering)
                return false;
            if (ribbonPreviewFrame != Time.frameCount)
            {
                ribbonPreviewFrame = Time.frameCount;
                ribbonPreviewValid = BuildRibbonPreview(controls);
            }
            if (!ribbonPreviewValid) return false;
            if (ahead <= 0f)
            {
                pose = LiftStation(path.SamplePose(ahead));
                return true;
            }
            int lo = 0, hi = ribbonPreview.Length - 1;
            if (ahead >= ribbonPreview[hi].s)
            {
                pose = LiftStation(ribbonPreview[hi].Straight(ahead - ribbonPreview[hi].s));
                return true;
            }
            while (hi - lo > 1)
            {
                int mid = (hi + lo) / 2;
                if (ahead < ribbonPreview[mid].s) hi = mid; else lo = mid;
            }
            pose = LiftStation(PathPoint.Between(ribbonPreview[lo], ribbonPreview[hi], ahead));
            return true;
        }

        private bool BuildRibbonPreview(OtterControls controls)
        {
            if (!controls.TryPreviewRibbon(out var curve, out var aim, out float room, out var steering)) return false;
            const float stepBL = 0.018f;
            float length = Mathf.Max(0.1f, controls.RibbonLength), lead = Lead;
            float amplitude = waveSize * waving;
            bool handoff = surfaceHandoffDuration > 0f && surfaceGaitEntry == controls.RibbonEntryId;
            float age = Time.time - surfaceHandoffAt;
            float retarget = handoff ? Mathf.SmoothStep(0f, 1f, age / 0.26f) : 0f;
            float pace = Mathf.Max(0.25f * BodyLength, ThroughSpeed);
            float surfaceOffset = Waterline - ChannelLevel - DraftBias;
            // The preview stations are equally spaced. Evaluate the exponential
            // just once, then advance the same factor to each next station.
            const float horizon = .115f;
            float waveLead = WaveSpeed * horizon, remaining = 1f;
            float decay = Mathf.Exp(-stepBL * length / (horizon * pace));
            float RiseAt(float metres)
            {
                float height = DiveHeight(lead + metres);
                float trim = SurfaceTrim(height, 0f).x;
                // Predict at most a fraction of a stroke; keep the preview tangent
                // continuous as stations extend beyond the prediction horizon.
                float draft = height + (surfaceOffset + waveLead * (1f - remaining)) * trim;
                float wave = amplitude * Wave(lead + metres, wavePhase) + waveSize * (DraftBias + controls.DemoThrowLift) * trim;
                if (retarget <= 0f) return draft + wave;
                // The neck and forepaws should see the same height connection as
                // the chest; fade the lookahead rather than switching its entire
                // future segment on the first frame of a new gait.
                float elapsed = Mathf.Max(0f, age + metres / pace);
                float joined = GaitHeaveSample(elapsed, new Vector3(wave, 0f, 0f)).x;
                return draft + Mathf.Lerp(wave, joined, retarget);
            }
            float rise = RiseAt(0f), bankAt = curve.BankDeg;
            PathPoint present = ribbonPreview[0] = path.Present;
            Vector3 offset = Vector3.zero;
            for (int i = 1; i < ribbonPreview.Length; i++)
            {
                offset += length * curve.Step(aim, stepBL, room, steering);
                remaining *= decay;
                float metres = i * stepBL * length;
                float join = Mathf.SmoothStep(0f, 1f, metres / (0.12f * length));
                Vector3 next = present.position + Vector3.Lerp(present.Ahead * metres,
                    offset + Vector3.up * (RiseAt(metres) - rise), join);
                var previous = ribbonPreview[i - 1];
                ribbonPreview[i] = new PathPoint
                {
                    s = previous.s + Vector3.Distance(previous.position, next),
                    position = next,
                    roll = present.roll - (curve.BankDeg - bankAt),
                    weight = present.weight
                };
            }
            Quaternion frame = present.Level;
            for (int i = 1; i < ribbonPreview.Length; i++)
            {
                Vector3 chord = ribbonPreview[Mathf.Min(i + 1, ribbonPreview.Length - 1)].position - ribbonPreview[i - 1].position;
                if (chord.sqrMagnitude > 1e-10f) frame = SurfaceFrame(chord, frame * Vector3.forward);
                ribbonPreview[i].frame = frame * Quaternion.AngleAxis(ribbonPreview[i].roll, Vector3.forward);
            }
            return true;
        }

        /// <summary>How the way round a roll's coil turns the body that rides it, on average between two whiles from now
        /// (s): the coil and any turn under it as one, its roll about its own length too, as the body's own turn (rad/s,
        /// a rotation vector in the way's frame: x toward its right, y its back, z ahead), to be laid on the body as it
        /// lies. Zero off one.</summary>
        public Vector3 TurnAhead(float from, float to)
        {
            if (Coiling <= 0f || to <= from) return Vector3.zero;
            const int steps = 8;
            float ds = Pace * (to - from) / steps;
            Vector3 turned = Vector3.zero;
            Quaternion last = path.Sample(Pace * from).frame;
            for (int k = 1; k <= steps; k++)
            {
                Quaternion next = path.Sample(Pace * from + k * ds).frame;
                (Quaternion.Inverse(last) * next).ToAngleAxis(out float angle, out Vector3 axis);
                if (angle > 180f) angle -= 360f;
                if (Mathf.Abs(angle) > 1e-4f) turned += axis * (angle * Mathf.Deg2Rad);
                last = next;
            }
            return turned / (to - from);
        }

        /// <summary>How the way round a roll's coil carries a point with the chest by a while from now (s): turned about
        /// where the way has the chest now as the way turns, and taken to where it has it then (world, a rigid move).
        /// None off one.</summary>
        public Matrix4x4 CarryAhead(float time)
        {
            if (Coiling <= 0f || time <= 0f) return Matrix4x4.identity;
            PathPoint now = path.Sample(0f), then = path.Sample(Pace * time);
            return Matrix4x4.TRS(then.position, then.frame * Quaternion.Inverse(now.frame), Vector3.one) * Matrix4x4.Translate(-now.position);
        }

        // how fast the chest goes along a maneuver's way (m/s): round the coil as much faster than its pace as the way
        // there is longer than the base way under it, so the base way goes on at its pace
        private float Pace => dolphinTurnover ? maneuverPace : maneuverPace * planner.Stretch(path);

        /// <summary>How far the body is held to the path, carried wherever it goes (0..1): all of it through a
        /// maneuver; rolling over where it is, as far as it lies along the roll; none where it stands up.</summary>
        public float Held => maneuvering || JumpActive ? 1f : rollLying;

        /// <summary>How far the hips still swim along a maneuver's way (0..1): all of it through the maneuver, and after
        /// it until they have swum on past where it ended, letting go over lieInBL further.</summary>
        public float HipsOnManeuver => maneuvering ? 1f : path == null || laidAt.Length == 0 ? 0f
            : 1f - Mathf.SmoothStep(0f, 1f, (path.Travelled + laidAt[0] - maneuverEnded) / Mathf.Max(1e-3f, lieInBL * BodyLength));

        /// <summary>The track's length from crest to crest (m).</summary>
        public float Stride => brain.rhythmSettings.dolphinStrideBL * BodyLength;

        /// <summary>The way the chest has come and is going.</summary>
        public SwimPath Path => path;

        /// <summary>The most that any of the body, the tail too, still lies along the way the chest came (0..1): the
        /// track's weight where the chest swam it, the body letting go of it only as it swims past.</summary>
        public float Laid => laid;

        /// <summary>How far a spine joint (hips 0 to chest) is rolled over as the path has it where the joint lies (deg
        /// about the joint's own length as the SpineComposer rolls it; ±180 on the back), so a roll goes down the body
        /// as it swims through it.</summary>
        public float RollAt(int index) => index >= 0 && index < rollAt.Length ? rollAt[index] : 0f;

        /// <summary>How high above the water's surface the track runs (m) where a point is along the body, now.</summary>
        public float Height(Vector3 point) => water == null || shadows == null ? 0f
            : TrackWorldY(point) - water.HeightAt(point);

        // Evaluate the head and nose against the same moving track as the
        // torso. A short wave under the nose should not change the IK slope.
        internal float TrackWorldY(Vector3 point)
        {
            if (JumpActive)
            {
                float at = JumpShownAt;
                PathPoint now = path.SamplePose(at);
                float offset = Vector3.Dot(point - shadows[shadows.Length - 1].position, now.Ahead);
                return path.SamplePose(at + offset).position.y;
            }
            float along = Vector3.Dot(point - shadows[shadows.Length - 1].position, Heading);
            if (blendingJumpHeave)
            {
                if (maneuvering) return path.SamplePose(along + JumpShownAt).position.y;
                return RecoveryPoint(along, Flat(path.Present.Ahead).normalized, point, Weight).position.y;
            }
            float grade = water.Profile == null ? 0f : water.Datum(point) - water.Datum(shadows[shadows.Length - 1].position);
            return TrackWaterline + grade + middle + Track(along + Lead, wavePhase);
        }

        /// <summary>How far the way the hips came rises above the line straight back from them along their slope (m)
        /// where a point is behind them, as far as the hips lie along it: what trails straight back from the hips lies
        /// on the way they came once lifted by this much.</summary>
        public float AboveHipsLine(Vector3 point)
        {
            if (laid <= 0f || path == null) return 0f;
            Vector3 heading = Heading;
            PathPoint hips = LiftStation(path.SamplePose(laidAt[0]));
            float w = hips.weight;
            // The hips and tail are still on older stations while the chest
            // turns. A projection onto the new heading can skip a bend.
            float arcShare = dolphinTurnover || trailing && trailingDolphinTurnover ? 1f : hips.surfacePose;
            float liftByStation = 0f;
            if (arcShare > 0f)
            {
                float distance = Vector3.Distance(point, shadows[0].position);
                liftByStation = LiftStation(path.SamplePose(laidAt[0] - distance)).position.y - hips.position.y + hips.Ahead.y * distance;
                if (arcShare >= 1f) return w * liftByStation;
            }
            float behind = Vector3.Dot(point - shadows[0].position, heading);
            if (behind >= 0f) return w * arcShare * liftByStation;
            Vector3 hipsWay = hips.Ahead;
            float slope = hipsWay.y / Mathf.Max(1e-4f, Flat(hipsWay).magnitude);
            // the point on the way back from the hips as far behind them along the body
            float near = laidAt[0], far = laidAt[0] + 3f * behind - 0.05f, y = hips.position.y;
            for (int k = 0; k < 14; k++)
            {
                float mid = 0.5f * (near + far);
                PathPoint p = LiftStation(path.SamplePose(mid));
                y = p.position.y;
                if (Vector3.Dot(p.position - hips.position, heading) > behind) near = mid;
                else far = mid;
            }
            return w * Mathf.Lerp(y - hips.position.y - slope * behind, liftByStation, arcShare);
        }

        private Vector3 Heading => Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;

        private float BodyLength => Mathf.Max(0.1f, brain.Parameters.bodyLength);

        // cruising speed (m/s), at which a roll's circle is drawn at its full size
        private float Cruise => Mathf.Max(0.01f, (brain.controls != null ? brain.controls.gears.cruiseSpeedBL : 1f) * BodyLength);

        // how far ahead the body is shown of where the physics has it (m), the dive's way and the wave being the physics'
        private float Lead => Vector3.Dot(Flat(transform.position - body.position)
            + Current * Mathf.Clamp(Time.fixedTime + Time.fixedDeltaTime - Time.time, 0, Time.fixedDeltaTime), Heading);

        private float Diving => dive != null ? dive.Weight : 0f;
        private OtterControls SwimControls => brain != null && brain.controls != null && brain.controls.isActiveAndEnabled
            ? brain.controls : null;
        private float SwimDip => SwimControls?.SwimCurveDip ?? 0f;
        private float ShownSwimDip => SwimControls?.SwimCurveShownDip ?? 0f;
        internal bool RibbonSteering => SwimControls?.RibbonSteering == true;
        internal bool FollowingCurve => SwimControls?.FollowingCurve == true;
        internal float BackstrokeWeight => SwimControls?.BackstrokeSteering == true ? SwimControls.RibbonEntryShown : 0f;
        internal float BackstrokePose => backstrokePose;
        internal float RibbonDolphinDrive => SwimControls?.RibbonDolphinDrive ?? 0f;
        internal float RibbonPaceDrive => SwimControls?.RibbonPaceDrive ?? 0f;
        // The kick and its web set follow the gait at any depth. Only the
        // surface trim and the additional surface push fade with immersion.
        internal float RibbonPronePose => proneRiding;
        internal float SurfacePronePose => proneRiding * (1f - Diving);
        internal float SweepPathWeight => RibbonSteering
            ? Mathf.Max(Riding, RecoveryRibbonBlend * SwimControls.RibbonEntryShown)
            : Mathf.Max(Riding, Mathf.Max(proneRiding, BackstrokeWeight));
        private float ProneShape => Mathf.SmoothStep(0f, 1f, proneRiding);
        internal bool SwimCurveBanked => SwimControls != null && !SwimControls.BackstrokeSteering
            && (SwimControls.SwimCurveActive || Mathf.Abs(SwimControls.SwimCurveBankDeg) > 1e-3f);
        internal bool TurnoverOwnsBank => dolphinTurnover || trailing && trailingDolphinTurnover;
        internal bool CanJoinProneRibbon => trailing && !maneuvering && !rolling;
        internal float SurfaceBankAt(int index) => index >= 0 && index < surfaceAt.Length ? surfaceAt[index] : 0f;
        internal float RibbonNeckWeight => dolphinTurnover ? path.SamplePose(TurnoverShownAt).surfacePose
            : RibbonSteering ? RecoveryRibbonBlend * SwimControls.RibbonEntryShown : 0f;
        internal float SurfaceNeckHandoff
        {
            get
            {
                // Reversing the aim can redirect the preview on either side of a gait change.
                if (surfaceHandoffDuration <= 0f || !JoiningRibbonAfterJump) return 0f;
                float age = Mathf.Max(0f, Time.time - surfaceHandoffAt);
                return Mathf.SmoothStep(0f, 1f, age / 0.05f)
                    * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.15f, 0.32f, age)));
            }
        }

        private float Standing => periscope != null && periscope.isActiveAndEnabled ? periscope.Weight : 0f;

        // the wave's share of the track: all of it on the surface, as far as the fluke is in under water; as far as the
        // hind feet beat it
        private float WaveShare
        {
            get
            {
                float w = Mathf.Max(animator.Fluke, Diving);
                return (w > 1e-4f ? animator.Fluke / w : 1f) * waving;
            }
        }

        // whether the hind feet beat the fluke (LimbStrokeAnimator.FlukePhaseAt)
        private bool Beating => brain.Rhythm.limbs[(int)LimbId.HL].active || brain.Rhythm.limbs[(int)LimbId.HR].active;

        // the track's phase at the chest (cycles): the hips, behind it, on a crest at hipsCrest
        private float Phase(float time) => animator.FlukePhaseAt(time) - hipsCrest - hipsAlong / Stride;

        // the track's middle height in the world at a place along the body (m ahead of the chest): the dive's way
        private float TrackWaterline => Mathf.Lerp(Waterline, ChannelLevel, DepthBlend);
        private float Middle(float along) => TrackWaterline
            + middle + (dive != null ? dive.Height(along) : 0f) + ShownSwimDip;

        // how far above its middle the track runs at a place along the body (m ahead of the chest), at a phase: the
        // dive's way and the wave about it
        private float Track(float along, float phase) => (dive != null ? dive.Height(along) : 0f) + ShownSwimDip + WaveShare * Wave(along, phase);

        private float Wave(float along, float phase) => rise * Mathf.Cos(2f * Mathf.PI * (phase + along / Stride));

        private void Awake()
        {
            if (animator == null) animator = GetComponent<LimbStrokeAnimator>();
            if (composer == null)
                composer = FindObjectsByType<SpineComposer>(FindObjectsSortMode.None).FirstOrDefault(c => c.isActiveAndEnabled);
            body = GetComponent<Rigidbody>();
            buoyancy = GetComponent<Buoyancy>();
            periscope = GetComponent<Periscope>();
            jumpControls = GetComponent<OtterControls>();
        }

        // after SpineDecouplerWithShadows has made the shadows in Awake
        private void Start()
        {
            brain = animator != null ? animator.brain : null;
            dive = brain != null && brain.controls != null ? brain.controls.DivePath : null;
            water = FindFirstObjectByType<Water>();
            var decoupler = composer != null ? composer.decoupler : null;
            if (brain == null || water == null || decoupler == null || decoupler.shadowNodes.Count < 2)
            {
                Debug.LogWarning($"[PathRider] Needs a LimbStrokeAnimator and its brain on '{name}', a Water, and a SpineComposer with its shadows; the body does not swim along its track.", this);
                enabled = false;
                return;
            }
            shadows = decoupler.shadowNodes.ToArray();
            swimBase = new Quaternion[shadows.Length];
            int n = shadows.Length;
            Transform root = shadows[0].parent;
            restBody = Quaternion.LookRotation(root.InverseTransformDirection(Heading), root.InverseTransformDirection(Vector3.up));
            Vector3 line = restBody * Vector3.forward, up = restBody * Vector3.up;
            restSegment = new Vector3[n];
            segmentLengths = new float[n - 1];
            backstrokePitchWeight = new float[n];
            extraPitch = new float[n - 2];
            restSegmentFrame = new Quaternion[n];
            restOff = new Vector3[n];
            laidAt = new float[n];
            rollAt = new float[n];
            surfaceAt = new float[n];
            Transform lumbar = decoupler.spineJoints.FirstOrDefault(joint => joint != null && joint.name == OtterRig.Lumbar);
            lumbarJoint = lumbar == null ? -1 : System.Array.IndexOf(shadows, lumbar.parent);
            rollSign = Vector3.Dot(root.forward, Heading) >= 0f ? 1f : -1f;
            // the composer sets each shadow off the one ahead by its segment turned with that one, which it may have done already
            Vector3 fromChest = Vector3.zero;
            for (int i = n - 2; i >= 0; i--)
            {
                restSegment[i] = Quaternion.Inverse(shadows[i + 1].rotation) * (shadows[i].position - shadows[i + 1].position);
                segmentLengths[i] = restSegment[i].magnitude;
                restSegmentFrame[i] = Quaternion.Inverse(Quaternion.LookRotation(-restSegment[i], up));
                fromChest += restSegment[i];
                backstrokePitchWeight[i] = Vector3.Dot(fromChest, line);
                if (i == lumbarJoint) lumbarAlong = Vector3.Dot(fromChest, line);
                restOff[i] = Quaternion.Inverse(restBody) * (fromChest - line * Vector3.Dot(fromChest, line));
            }
            hipsAlong = Vector3.Dot(fromChest, line);
            for (int i = 0; i < n; i++)
            {
                float along = backstrokePitchWeight[i] / Mathf.Min(-1e-4f, hipsAlong);
                backstrokePitchWeight[i] = Mathf.SmoothStep(0f, 1f, 1.5f * along);
            }
            restFlexibility = composer.flexibility;
            restDamping = composer.dampingHalfLife;
            steering = composer.providers.OfType<ExpShadowAimProvider>().Cast<ExpSpinePoseProviderBase>()
                .Append(GetComponent<SpineKickSway>()).Where(p => p != null).Distinct().ToArray();
            steeringWeight = steering.Select(p => p.globalWeight).ToArray();
            packets = composer.providers.OfType<ExpSpineKickWavePacketProvider>().FirstOrDefault(p => p != null);
            if (packets != null) packetsWeight = packets.globalWeight;
            brain.Posture.Tracked = true;
        }

        private void OnEnable()
        {
            chance = new System.Random(seed);
            planner = new ManeuverPlanner(seed);
            if (jumpControls != null) jumpControls.Control += OnControl;
            if (brain != null && shadows != null) brain.Posture.Tracked = true;
        }

        private void OnDisable()
        {
            SuggestedBend = default;
            hindReach = Vector2.zero;
            bendSpeed = 0f;
            if (extraPitch != null) System.Array.Clear(extraPitch, 0, extraPitch.Length);
            if (jumpControls != null) jumpControls.Control -= OnControl;
            if (jumpSteps != null) StopCoroutine(jumpSteps);
            jumpSteps = null;
            CancelJump();
            wasSwimming = risingFromSwim = false;
            recording = maneuvering = trailing = dolphinTurnover = trailingDolphinTurnover = false;
            proneRiding = strokeBend = strokePhase = strokeTwist = 0f;
            backstrokePose = pelvicRock = 0f;
            surfaceJoinId = surfaceHoldId = -1;
            if (shadows == null) return;
            brain.Posture.Tracked = false;
            composer.flexibility = restFlexibility;
            composer.dampingHalfLife = restDamping;
            composer.ExactRoll = false;
            composer.ClearBase();
            for (int s = 0; s < steering.Length; s++)
                if (steering[s] != null) steering[s].globalWeight = steeringWeight[s];
            if (packets != null) packets.globalWeight = packetsWeight;
        }

        // the spine along the path, before the composer lays it in its LateUpdate
        private void Update()
        {
            if (shadows == null || water == null) return;
            float w = Weight, standing = Standing;
            var controls = brain.controls;
            Riding = controls != null ? Mathf.Min(w, Riding + Time.deltaTime / Mathf.Max(1e-3f, controls.dive.blendTime)) : w;
            float ribbonBlend = RibbonSteering ? RecoveryRibbonBlend : 0f;
            bool onRibbon = ribbonBlend > 0f;
            proneRiding = onRibbon ? ribbonBlend * (1f - SwimControls.RibbonDolphinDriveShown)
                : Mathf.MoveTowards(proneRiding, 0f, 5f * Time.deltaTime);
            float ride = SweepPathWeight;
            composer.flexibility = Mathf.Lerp(restFlexibility, waveFlexibility, Mathf.Max(ride, standing));
            composer.dampingHalfLife = Mathf.Lerp(restDamping, waveDamping, Mathf.Max(ride, standing));
            // The recovery solver already appends its own stations. Consume the
            // interpolated stroke every display tick, even if Record yields to a
            // different owner. Never replay its accumulated distance on return.
            double stroke = SwimControls != null ? SwimControls.ShownStroke : 0;
            float strokeStep = (float)System.Math.Max(0, stroke - lastStroke);
            lastStroke = stroke;

            // Periscope owns vertical travel from the first frame of a stop.
            // A measured chest and an analytic wave are different coordinate
            // systems. Joining their heights across one last, tiny horizontal
            // step would create a near-vertical segment and send it down the spine.
            if (wasSwimming && !onRibbon && periscope && periscope.Up && !JumpActive && !maneuvering)
                risingFromSwim = true;
            wasSwimming = onRibbon;
            if (risingFromSwim && (!periscope.Up || standing >= 1f || onRibbon || JumpActive))
            {
                risingFromSwim = false;
                if (standing >= 1f) recording = false;
            }
            if (risingFromSwim)
            {
                Vector3 shift = transform.position - lastShown;
                path.Shift(shift);
                centre += shift;
                lastShown = transform.position;
                lastPosition = body.position;
                lastChannelLevel = ChannelLevel;
                lastWaterline = Waterline;
            }
            else Record(w, strokeStep);
            StartRequestedJump();
            UpdateSurfaceStrokePose(Time.deltaTime);
            // the kick's packets bend the spine one way only, which a roll would turn up out of the water; and through a
            // maneuver the body lies along its way, as it does after it until the hips have swum through or the track
            // takes them
            float hipsLie = maneuvering || trailing ? Mathf.Max(0f, path.Sample(laidAt[0]).weight - Riding) : 0f;
            // Either swimming curve keeps its own path weights at one. Release the old
            // maneuver by travelled hip station even when those weights never fade.
            if (!maneuvering && (hipsLie <= 1e-3f || FollowingCurve && HipsOnManeuver <= 1e-3f)) trailing = false;
            float lies = Mathf.Max(rollLying, maneuvering ? lying : 0f, hipsLie);
            // Cross-fade from the same first frame as the path's base pose. Waiting until the raw track weight passed
            // halfway left both poses driving the hips during a dive or the start of the dolphin wave.
            float giveWay = Mathf.Max(Mathf.Max(ride, JumpPose), standing, lies);
            // The curve owns yaw. Keep the alternating kick's small sway and pitch on top of it.
            float kickWeight = Mathf.Max(1f - giveWay, BackstrokeWeight * 0.55f);
            for (int s = 0; s < steering.Length; s++)
                if (steering[s] != null) steering[s].globalWeight = steeringWeight[s]
                    * (steering[s] is SpineKickSway ? kickWeight : 1f - giveWay);
            if (packets != null) packets.globalWeight = packetsWeight * (1f - giveWay);
            laid = Mathf.Max(JumpPose, path.Present.weight);
            for (int i = 0; i < path.Past.Count; i++) laid = Mathf.Max(laid, path.Past[i].weight);
            if (risingFromSwim)
            {
                for (int i = 0; i < swimBase.Length; i++)
                    composer.SetBase(i, Quaternion.Slerp(swimBase[i], Quaternion.identity, standing));
            }
            else Lay(laid > 1e-3f || water.Profile != null && standing < 1f);
            // the posture as far over as the hips are, which carry the legs: held to the path as its frames have it, over
            // the top of a loop as well, and let go as they lie in the world
            PathPoint hipsAt = path.SamplePose(laidAt[0]);
            // The ribbon's geometric bank is not progress through a posture flip.
            float hipsPosture = Mathf.LerpAngle(WorldRoll(hipsAt), hipsAt.roll, hipsAt.weight);
            if (onRibbon && !maneuvering && brain.Posture.Current == Posture.Prone)
                hipsPosture = Mathf.LerpAngle(hipsPosture, 0f, hipsAt.surfacePose);
            brain.Posture.Roll(-hipsPosture);
            // the roll goes down the body as the path has it, not trailing down the chain or after it as well
            twist = 0f;
            for (int i = 0; i < rollAt.Length; i++) twist = Mathf.Max(twist, Mathf.Abs(Mathf.DeltaAngle(rollAt[i], rollAt[rollAt.Length - 1])));
            // Backstroke already filters bank in PostureFlipSync. A second roll
            // filter between two flips would snap to the target on re-entry.
            composer.ExactRoll = rolling || maneuvering || trailing || JumpActive || SwimCurveBanked
                || controls?.BackstrokeSteering == true || twist > 0.5f;
        }

        // the chest's way on: as far as the body is shown to have swum, any way, along the way the body faces, to the
        // track's height where it is shown (after a maneuver from the height it left the chest at, easing onto it over
        // settleBL swum), the wave as far as the fluke is on and the hind feet beat it, coming on and dying away over
        // waveRamp swum; so a bend it swam lets go however it
        // goes on. The dive's way and the wave go on in the physics' steps, as far as the body swam then, and are read
        // as far ahead of that as the body is shown. Only sideways with the chest while it goes nowhere, and afresh
        // after a jump. The wave stands in the water, its phase on by a stride's cycle each stride swum, drawn onto the
        // beat's as long as the beat keeps up with the swim, by no more than a quarter of the way swum so the wave's
        // length holds; and the beat's own while the body is off the track. Through a maneuver the physics steps take
        // the chest along its way instead (Steer), until it is over, or the body stands up or goes under
        private void Record(float w, float strokeStep)
        {
            var swim = SwimControls;
            // Input, posture and physics ownership can change on different frames.
            // Don't insert a default-pose sample while waiting for the new owner.
            if (!maneuvering && swim?.Gears.HasCruiseFlip == true && swim.Gears.Posture != brain.Posture.Current) return;
            if (CanJoinProneRibbon && swim?.CanSteerProneSwim == true && !swim.SwimCurveActive) return;
            Vector3 chest = shadows[shadows.Length - 1].position, shown = transform.position;
            Vector3 actual = body.position - lastPosition;
            Vector3 moved = Flat(actual), went = Flat(shown - lastShown);
            lastPosition = body.position;
            lastShown = shown;
            float heave = Waterline - lastWaterline;
            float riseOfChannel = ChannelLevel - lastChannelLevel;
            lastChannelLevel = ChannelLevel;
            lastWaterline = Waterline;
            if (JumpActive || blendingJumpHeave) return;
            // The last maneuver tick already wrote this stroke. During its
            // interpolation Lay still reads the exit from Past. A free wave
            // here would insert a backwards chord before SteerRibbon runs.
            if (trailing && ribbonReturnPace > 0f && Time.fixedTime == ribbonReturnAt) return;
            bool curve = swim != null && swim.RibbonSteering;
            bool backstroke = swim != null && swim.BackstrokeSteering;
            bool picking = swim && swim.SwimmingToBall;
            bool following = curve || backstroke;
            rollLying = 0f;
            bool fresh = !recording || moved.magnitude > 0.5f || went.magnitude > 0.5f;
            // The unmeasured backstroke path floats with the hull. Don't write
            // a whole wave step into the pitch of a nearly stationary chord.
            if (curve || DepthBlend > 0f) heave = riseOfChannel;
            if (!fresh && !maneuvering && heave != 0f)
            {
                path.Shift(Vector3.up * heave);
                centre.y += heave;
            }
            // Advance only along the displayed tangent by the length the
            // physics solver actually swam. The residual carries the whole
            // path (flow + entry slip + interpolation), never its curvature.
            Vector3 currentVelocity = Current;
            if (!fresh && following)
            {
                went = moved = CarryStroke(went, strokeStep);
            }
            float travel = fresh ? 0f : moved.magnitude / Stride, t = Time.time, dt = Mathf.Max(1e-4f, Time.deltaTime);
            float beat = Mathf.Repeat(animator.FlukePhaseAt(t + 0.01f) - animator.FlukePhaseAt(t), 1f) / 0.01f;
            float forwardSpeed = Vector3.Dot(Flat(body.velocity - currentVelocity), Heading);
            float slip = Mathf.Abs(Mathf.Log(Mathf.Max(1e-3f, beat * Stride) / Mathf.Max(1e-3f, forwardSpeed)));
            float behind = Mathf.Repeat(Phase(t) - wavePhase - travel + 0.5f, 1f) - 0.5f;
            float pull = Mathf.Clamp(Mathf.InverseLerp(0.4f, 0.2f, slip) * behind * (1f - Mathf.Exp(-dt / waveCatchUp)), -0.25f * travel, 0.25f * travel);
            // Prone and Dolphin share the travelled station even when no Dolphin wave is visible.
            wavePhase = fresh || (!curve && w <= 1e-3f) ? Mathf.Repeat(Phase(t), 1f)
                : Mathf.Repeat(wavePhase + travel + pull * (curve ? RibbonDolphinDrive : 1f), 1f);
            waveSize = curve ? swim.RibbonDolphinDriveShown : w <= 1e-3f || fresh ? animator.Fluke
                : Mathf.MoveTowards(waveSize, animator.Fluke, travel / Mathf.Max(1e-3f, waveRamp));
            float beating = Beating ? 1f : 0f;
            waving = w <= 1e-3f || fresh ? beating : Mathf.MoveTowards(waving, beating, travel / Mathf.Max(1e-3f, waveRamp));
            // Prone uses the path frame without displaying the transported Dolphin wave.
            if (curve) w = 1f;
            else if (backstroke) w = Mathf.Max(w, BackstrokeWeight);
            bool leavingTurnover = trailing && trailingDolphinTurnover && !curve;
            if (leavingTurnover)
                w = Mathf.Max(w, 1f - Screw.Ease(Mathf.Clamp01((path.Travelled - maneuverEnded) / (0.45f * BodyLength))));
            float step = fresh ? 0f : went.magnitude, speed = Mathf.Max(0f, forwardSpeed);
            var gears = brain.controls != null ? brain.controls.Gears : null;
            bool inPlace = PostureInPlace(gears);
            if (maneuvering && (fresh || inPlace))
            {
                Resume();
                if (!fresh && gears?.DolphinBrake == true) BeginRoll(speed);
            }
            bool beginTurnover = !fresh && curve && gears?.DolphinTurnover == true
                && brain.Posture.Current == Posture.Supine && WaitingForDolphinTurnover;
            if (!fresh && !beginTurnover && brain.Posture.Current != rolledTo)
            {
                if (rolling && rollStanding && periscope && periscope.Unwinding && rolledTo == Posture.Prone)
                {
                    // Reverse the same roll once the physics posture catches up.
                    // Starting another roll here would reset its velocity and side.
                    (rollFrom, rolledOver) = (rolledOver, rollFrom);
                    rolledTo = Posture.Supine;
                }
                else if (inPlace) BeginRoll(speed);
                else BeginManeuver(chest);
            }
            if (maneuvering) return;
            float roll = rolledOver;
            if (!fresh && rolling) roll = RollOn(step, w, dt);
            // what is still on its way down the body from a maneuver's roll rolls over where it lies, as fast as a roll
            // over where it is would at the gears' maneuver speed, as much as the body swims slower than that, so the
            // body keeps no twist where it stops
            else if (!fresh && !curve && !leavingTurnover)
            {
                float slack = (brain.controls != null ? brain.controls.gears.maneuverSpeedBL * BodyLength : Cruise) - speed;
                if (slack > 0f) path.Settle(180f * slack / (0.5f * Mathf.PI * rollDiameterBL * BodyLength) * dt);
            }
            // On a scoop the chest keeps the approach heading while the swimmer
            // slides across the ball. Feeding that final lateral reach into the
            // spine would swing the muzzle into the ball just before contact.
            bool contact = following && (swim.Blocked || picking);
            if (!fresh && contact && !picking)
            {
                // At a wall, any lift unsupported by forward strokes moves the
                // whole ribbon. Do this even on zero-step frames, otherwise the
                // next millimetre of travel inherits the entire ascent.
                if (curve && step <= 1e-6f) CarryLift(chest.y, 0f);
                // A previous roll can drain through the hips in place. Never
                // fake horizontal travel or spend distance twice while sliding.
                if (trailing)
                {
                    float slack = Mathf.Max(0f, Cruise * dt - step);
                    if (slack > 0f)
                    {
                        path.Settle(180f * slack / BodyLength);
                        maneuverEnded -= slack;
                    }
                }
            }
            if (!fresh && (!following || contact || backstroke) && !leavingTurnover)
            {
                Vector3 current = Flat(contact ? path.Present.Ahead : centreFrame * Vector3.forward);
                // A stationary or wall-supported pivot carries the recorded spine with it.
                Quaternion carry = CarryHeadingTurn(current, Heading, step, turnRadiusBL * BodyLength);
                if (Quaternion.Angle(Quaternion.identity, carry) > 1e-4f)
                {
                    Vector3 pivot = path.Present.position;
                    path.RotateAround(pivot, carry);
                    centre = pivot + carry * (centre - pivot);
                    centreFrame = carry * centreFrame;
                    going = carry * going;
                    rollVelocity = carry * rollVelocity;
                }
            }
            if (!fresh && step <= 1e-6f && !(picking && curve))
            {
                if (following || leavingTurnover)
                {
                    if (beginTurnover) BeginManeuver(chest, fromDolphin: true);
                    return;
                }
                Vector3 aside = Flat(chest - path.Present.position);
                path.Shift(aside);
                centre += aside;
                rollVelocity = body.velocity;
                return;
            }
            float lead = Lead;
            offTrack = fresh ? 0f : offTrack * Mathf.Exp(-step / Mathf.Max(1e-3f, settleBL * BodyLength));
            // Record the height the servo actually reached, including when a
            // maneuver hands depth back to a non-ribbon gait. Its target height
            // may already have moved on; the hips still need the travelled slope.
            float measured = curve ? 1f : DepthBlend;
            float height = Mathf.Lerp(Middle(lead) + offTrack, chest.y, measured);
            float size = (1f - measured) * waveSize * waving * Wave(lead, wavePhase);
            float surfacePose = curve ? swim.RibbonEntryShown : 0f;
            // Supine keeps the posture provider's bank separate from its 180 degree roll.
            float bank = backstroke ? 0f : swim?.SwimCurveShownBank ?? 0f;
            if (curve && !fresh)
            {
                if (picking) bank -= swim.PickupRoll;
                PathPoint incoming = path.Present;
                roll = rolledOver + Mathf.DeltaAngle(rolledOver, 0f);
                if (surfaceJoinId != swim.RibbonEntryId)
                {
                    surfaceJoinId = swim.RibbonEntryId;
                    surfaceJoinWeight = incoming.weight;
                    float slope = incoming.Ahead.y / Mathf.Max(0.25f, Flat(incoming.Ahead).magnitude);
                    // The new chord already has horizontal travel. Preserve its incoming
                    // pitch instead of writing a flat station into the middle of the plunge.
                    bool fromDiveRoll = trailing && dive?.Under == true;
                    float advance = fromDiveRoll ? slope * step : 0f;
                    surfaceJoinHeight = incoming.position.y + advance - height - size;
                    // The dive servo already carries vertical velocity across this join.
                    surfaceJoinHeightRate = fromDiveRoll ? 0f : Mathf.Clamp(slope * speed + ChannelRise - body.velocity.y, -BodyLength, BodyLength);
                    surfaceJoinRoll = Mathf.DeltaAngle(roll - bank, incoming.roll);
                    surfaceJoinRollRate = Mathf.Clamp(incoming.Twist * speed * Mathf.Rad2Deg, -90f, 90f);
                }
                // Entry time can expire against a bank without adding a single
                // station. The pelvis reads a chord spanning both sides of this
                // seam. Spread ownership over at least that chord's length.
                surfacePose = Mathf.Min(surfacePose, incoming.surfacePose + step / (2f * HipHalfSpan));
                float u = swim.RibbonEntryProgress;
                w = Mathf.Lerp(surfaceJoinWeight, w, surfacePose);
                height += SwimTrajectoryHandoff.Carry(surfaceJoinHeight, surfaceJoinHeightRate, u);
                roll += SwimTrajectoryHandoff.Carry(surfaceJoinRoll, surfaceJoinRollRate, u);
                if (picking)
                {
                    // A sideways scoop spends little forward distance. Carry the
                    // rest of the roll in place, just like a low-speed turnover.
                    float travelShare = Mathf.Clamp01(step / (Cruise * dt));
                    CarryRoll(roll - bank, travelShare, step);
                    path.Settle((1f - travelShare) * 140f * dt);
                    // Only heave supported by forward travel should pitch
                    // the spine during a nearly stationary reach.
                    CarryLift(height, .4f * step);
                }
                else if (contact)
                {
                    // Apply the limit after the entry seam has contributed its
                    // height. The seam can outlive the last forward stroke.
                    float angle = height < centre.y ? swim.dive.descendDeg : swim.dive.riseDeg;
                    CarryLift(height, step * Mathf.Tan(Mathf.Clamp(angle, 1f, 80f) * Mathf.Deg2Rad));
                }
            }
            if (fresh)
            {
                recording = true;
                rolling = false;
                maneuverEnded = float.NegativeInfinity;
                rolledTo = brain.Posture.Current;
                rolledOver = rolledTo == Posture.Supine ? -180f * brain.Posture.RollSide : 0f;
                going = Heading;
                // the body's length is known only once the brain has run
                float past = pastBL * BodyLength;
                if (path == null || !Mathf.Approximately(path.PastLength, past)) path = new SwimPath(past);
                centre = new Vector3(chest.x, height, chest.z);
                centreFrame = PathPoint.Facing(going, false, Quaternion.identity);
                path.Reset(centre + centreFrame * Vector3.up * size, centreFrame * Quaternion.Euler(0f, 0f, rolledOver), w, rolledOver);
                return;
            }
            // Keep the travelled chord, including the heave already applied to the body.
            Vector3 onCentre = centre + (following || leavingTurnover ? went : Heading * step);
            onCentre.y = height;
            if ((onCentre - centre).sqrMagnitude > 1e-10f) centreFrame = PathPoint.Facing(onCentre - centre, false, centreFrame);
            centre = onCentre;
            PathPoint present = path.Present;
            float weight = Mathf.Max(w, rollLying);
            // Turning in place toward a ball behind us can spend the entire
            // backstroke entry before any forward travel. Spread that join
            // over distance so the hips never cross a zero-to-full knot.
            if (picking && backstroke)
                weight = Mathf.Min(weight, present.weight + step / Mathf.Max(1e-3f, lieInBL * BodyLength));
            // A flip can finish while the chest still follows most of the
            // turn. Taper that last station along the exit, so the pelvis
            // does not lose the heading in a single step as it crosses it.
            if (trailing && !fresh && !curve && brain.Posture.Current == Posture.Supine)
                weight = Mathf.Max(weight, present.weight - step / Mathf.Max(1e-3f, lieInBL * BodyLength));
            Vector3 next = centre + (curve ? Vector3.up : centreFrame * Vector3.up) * size;
            Vector3 chord = next - present.position;
            // At a bank the hull can heave without forward travel. The
            // measured tangent retains its heading at zero horizontal step.
            // Normalising the vertical residual would aim the chest at the bed.
            if (measured > 0.99f) going = SurfaceTravelTangent(next, chord);
            else if (chord.sqrMagnitude > 1e-10f) going = chord.normalized;
            roll -= bank;
            Quaternion frame = (curve ? SurfaceFrame(going, Heading) : PathPoint.Facing(going, false, present.Level))
                * Quaternion.Euler(0f, 0f, roll);
            path.MoveTo(new PathPoint { position = next, frame = frame, weight = weight, roll = roll, surfacePose = surfacePose });
            if (following || leavingTurnover)
            {
                if (beginTurnover) BeginManeuver(chest, fromDolphin: true);
                return;
            }
            // rolling over, the path holds its place across the way and the chest is held to it (FixedUpdate)
            Vector3 offset = Flat(chest - next);
            if (rolling) offset = Heading * Vector3.Dot(offset, Heading);
            path.Shift(offset);
            centre += offset;
            rollVelocity = (path.Present.position - present.position) / dt;
        }

        private bool PostureInPlace(GearMachine gears) =>
            Standing > 1e-3f || (periscope != null && periscope.isActiveAndEnabled && periscope.Up)
            // While braking, keep the posture roll but let the brake own forward speed.
            || gears?.DolphinBrake == true
            || dive?.Under == true;

        // a roll over where the body is (standing up, or on its way through the depth) between the back and the belly,
        // from the roll the path has now onto the posture asked for, or back from partway if the brain turns back: over
        // the side the body is turning toward, or either at random going straight. It takes the time it takes to swim
        // half round its circle cruising (longer or shorter at random), however much slower the body swims, sooner as
        // it swims faster; and from rest the pace of the forepaws' slowest stroke (or its share standing up)
        private void BeginRoll(float speed)
        {
            rolledTo = brain.Posture.Current;
            bool supine = rolledTo == Posture.Supine;
            rollFrom = path.Present.roll;
            float turn = brain.Demand.yawRateTarget;
            int side = turn > 1f ? 1 : turn < -1f ? -1 : chance.NextDouble() < 0.5 ? -1 : 1;
            if (periscope != null && periscope.FollowingArc && periscope.RollSide != 0) side = periscope.RollSide;
            float change = Mathf.DeltaAngle(rollFrom, supine ? -180f * side : 0f);
            // onto the back over the right side (side +1) is the negative way about the way on
            if (Mathf.Abs(change) > 179f) change = 180f * (supine ? -side : side);
            rolledOver = rollFrom + change;
            rollSize = 1f + rollVariance * (2f * (float)chance.NextDouble() - 1f);
            // Keep the pelvis on the roll during a moving stop, even when
            // there is very little travel left to transport the twist.
            rollReach = Mathf.Clamp01(speed / Cruise);
            if (periscope != null && periscope.FollowingArc) rollReach *= .4f;
            rollStanding = periscope != null && periscope.isActiveAndEnabled && (periscope.Up || periscope.FollowingArc);
            var paddle = brain.rhythmSettings.forePaddle;
            float stroke = paddle.powerFraction / Mathf.Max(0.05f, paddle.minHz) * (rollStanding ? standingRollShare : 1f);
            float circle = Mathf.Abs(change) * Mathf.Deg2Rad * 0.5f * rollDiameterBL * BodyLength * rollSize;
            rollPace = Mathf.Max(Mathf.Max(speed, Cruise) / Mathf.Max(1e-4f, circle), (1f - rollReach) / stroke);
            rollThrough = 0f;
            rolling = true;
        }

        private void CarryRoll(float roll, float travelShare, float step)
        {
            float whole = step > 1e-6f ? 1f - travelShare : 1f;
            path.Roll(whole * (roll - path.Present.roll));
        }

        // a step further through the roll, the turn eased in and out (Screw.Ease): as much of it all along the body at
        // once as the body went slower than cruising as it began (all of it going nowhere), the rest laid on the chest's
        // way on to go down the body as it swims through; and once the chest is over, what is still on its way down
        // rolls over where it lies at the roll's own pace. The body comes to lie along the way over the first share of
        // the roll and lets go over the last, or once it is over to the hips; and then lets go of the way it lay along
        // where it is, as fast as it let go at the chest, down to the track's weight (w), so it does not hold the
        // circle's bend where it goes slow. The roll at the chest
        private float RollOn(float step, float w, float dt)
        {
            if (rollStanding && periscope && periscope.Unwinding)
                rollThrough = rolledTo == Posture.Supine ? 1f - periscope.RollProgress : periscope.RollProgress;
            else if (rollStanding && periscope && periscope.FollowingArc)
                rollThrough = Mathf.Max(rollThrough, periscope.RollProgress);
            else rollThrough = Mathf.Min(1f, rollThrough + rollPace * dt);
            float roll = RollAt(rollFrom, rolledOver, rollThrough);
            CarryRoll(roll, rollReach, step);
            if (rollThrough >= 1f)
            {
                path.Settle(Mathf.Abs(rolledOver - rollFrom) * rollPace * dt);
                path.Fade(w, rollPace / rollEase * dt);
            }
            float lying = rollStanding ? 0f : 1f - Standing;
            float letGo = Mathf.Max(Mathf.SmoothStep(0f, 1f, (1f - rollThrough) / rollEase), Mathf.SmoothStep(0f, 1f, twist / (180f * rollEase)));
            rollLying = lying * Mathf.SmoothStep(0f, 1f, rollThrough / rollEase) * letGo;
            if (rollThrough >= 1f && twist < 0.5f && laid <= w + 1e-3f) rolling = false;
            return roll;
        }

        // a maneuver from where the chest is, up and down too rather than at the track's height the path keeps: the
        // way planned toward the posture asked for from the next physics step on (Steer); asked to turn back meanwhile,
        // the planner sees the target the other way up and starts afresh from where the way has brought the chest
        private void BeginManeuver(Vector3 chest, bool preserveHistory = false, bool fromDolphin = false)
        {
            rolledTo = brain.Posture.Current;
            rolling = false;
            if (maneuvering) return;
            maneuvering = true;
            dolphinTurnover = fromDolphin;
            trailingDolphinTurnover = false;
            cruiseFlip = brain.controls?.Gears.HasCruiseFlip == true;
            coiled = false;
            flipReturnHeading = Vector3.zero;
            lying = 0f;
            if (!fromDolphin && (preserveHistory || cruiseFlip))
            {
                PathPoint anchor = path.Present;
                anchor.position = chest;
                // At a bank a heading correction over a millimetre of
                // travel is not the curvature to carry into a whole roll.
                // Preserve the pose and history, bound the incoming tangent
                // derivative by the same turn radius as the new maneuver.
                float limit = 1f / Mathf.Max(.001f, maneuver.minRadiusBL * BodyLength);
                bool overBent = cruiseFlip && anchor.turn.sqrMagnitude > limit * limit;
                if (overBent) anchor.turn = Vector3.ClampMagnitude(anchor.turn, limit);
                if (overBent || !chest.Equals(path.Present.position)) path.AnchorWithPose(anchor, path.PastLength);
            }
            else if (!fromDolphin) path.Shift(chest - path.Present.position);
            maneuverEntryWeight = path.Present.weight;
            maneuverFrom = path.Travelled;
            maneuverPace = Mathf.Max(0f, Vector3.Dot(body.velocity - Current, preserveHistory ? path.Present.Ahead : Heading));
            lastChannelLevel = ChannelLevel;
            lastWaterline = Waterline;
            floatHeight = chest.y - lastWaterline;
            target = path.Present.frame;
            planner.Release(Mathf.Abs(Mathf.DeltaAngle(0f, WorldRoll(path.Present))) > 90f);
            if (fromDolphin)
            {
                // The last live ribbon sample is already our position and pose anchor.
                // Use travelled speed, even if the player's new heading is far away.
                Vector3 velocity = body.GetPointVelocity(body.position) - Current;
                maneuverPace = turnoverEntryPace = velocity.magnitude;
                yawWas = body.angularVelocity.y;
                handingOver = false;
                planner.settings = maneuver;
                turnoverEnd = planner.PlanDolphinTurnover(path, BodyLength, Flat(velocity).magnitude / Cruise,
                    brain.controls.Gears.BodyHeading, wavePhase + Lead / Stride, rise * waveSize * waving, Stride,
                    Waterline + middle, water.BedAt(body.position) + brain.controls.dive.floorClearance);
                coiled = true;
            }
        }

        // a physics step through the maneuver: the body held to where the way has the chest now, going along it and
        // round its bends at a pace from the speed it came in at onto the gear's (at least the gears' maneuver speed),
        // there within a second from rest, the chest round the coil as much faster as its way is longer than the base
        // way under it (ManeuverPlanner.Stretch); then the chest on along the
        // way as far as that takes it in the step, and the way planned afresh from there toward the posture asked for
        // and where the body is headed, pitched toward the destination draft (sent under, to the depth the
        // dive levels off at) from the base way under the coil. The body comes to lie along it over lieInBL swum, all of
        // it while its coil is under way, and lets go over the last letGoDeg of the roll and pitch still to come, and
        // through a big turn (ManeuverPlanner.Turning) of the heading too; and it faces the base way's heading as far
        // as it lies along it, turned onto it within the step (no faster than maneuverYawRate) and held as it is where
        // the way runs all but straight up or down, the brain's turning taking it back as it lets go. The maneuver is
        // over once the chest is within doneWithin of the target's roll and pitch, its coil through and a big turn come
        // round, however far the heading has turned on meanwhile otherwise
        private void Steer(float dt)
        {
            var controls = brain.controls;
            // Transport the whole surface arc with the local waterline. Asking
            // the pitch planner to chase each ripple leaves the exit behind it.
            bool atSurface = !SentUnder && (dive == null || !dive.Under && !dive.DivingOrSurfacing);
            float lift = atSurface ? Waterline - lastWaterline : ChannelLevel - lastChannelLevel;
            if (lift != 0f) path.Shift(Vector3.up * lift);
            // Record may run on the same tick as Resume. Consume this heave once.
            lastChannelLevel = ChannelLevel;
            lastWaterline = Waterline;
            if (dolphinTurnover && brain.Posture.Current != Posture.Supine)
            {
                dolphinTurnover = false;
                planner.Release(true);
            }
            float k = 2f * Mathf.PI * holdFrequency;
            float swim = controls != null ? Mathf.Max(controls.gears.maneuverSpeedBL, controls.Gears.SpeedBL) * BodyLength : Cruise;
            float travelled = path.Travelled - maneuverFrom;
            maneuverPace = dolphinTurnover
                ? Mathf.Lerp(turnoverEntryPace, swim, Screw.Ease(Mathf.Clamp01(travelled / turnoverEnd)))
                : Mathf.MoveTowards(maneuverPace, swim, swim * dt);
            float pace = Pace;
            PathPoint present = path.Present;
            Vector3 there = present.position - (shadows[shadows.Length - 1].position - transform.position);
            Vector3 accel = Vector3.Cross(present.turn, present.Ahead) * (pace * pace)
                + k * k * (there - body.position) + 2f * holdDamping * k * (present.Ahead * pace + Vector3.up * ChannelRise - (body.velocity - Current));
            // The screw can finish level while still several millimetres
            // above the next draft. Settle the last part of a surface roll
            // on the moving waterline before free backstroke buoyancy takes over.
            if (atSurface && !dolphinTurnover && brain.Posture.Current == Posture.Supine && coiled)
            {
                float settle = Screw.Ease(Mathf.InverseLerp(.78f, 1f, CoilRolled));
                var guide = new Vector3(Waterline + middle, ChannelRise + WaveSpeed, 0f);
                accel.y = Mathf.Lerp(accel.y, TrackRibbonHeave(k, guide), settle);
            }
            if (dolphinTurnover)
            {
                // The previous point is the rendered chest, slightly behind the physics root.
                // Grow the tracking force into the curve instead of correcting that gap in one tick.
                float join = Screw.Ease(Mathf.Clamp01(travelled / (0.23f * BodyLength)));
                accel = Vector3.ClampMagnitude(accel, 9f * BodyLength) * join;
            }
            if (controls)
            {
                // Let the roll finish at the wall without forcing the root through it.
                Vector3 free = Flat(body.velocity + accel * dt);
                Vector3 correction = controls.ContactCorrection(free);
                if (correction != Vector3.zero) path.Shift(correction * dt);
                accel += correction / dt;
            }
            body.AddForce(Flat(accel) * body.mass, ForceMode.Force);
            if (buoyancy != null && buoyancy.isActiveAndEnabled)
                body.AddForce(Vector3.up * (body.mass * (accel.y - Physics.gravity.y) - buoyancy.Push), ForceMode.Force);

            if (dolphinTurnover)
            {
                lying = Screw.Ease(Mathf.Clamp01(travelled / (lieInBL * BodyLength)));
                // Follow the arc's yaw rate, then correct heading error over time.
                // The ordinary roll servo spends all that error in one tick.
                Vector3 forward = Flat(present.Ahead);
                Vector3 tangentRate = Vector3.Cross(present.turn, present.Ahead) * pace;
                float yaw = Vector3.Cross(forward, tangentRate).y / Mathf.Max(0.1f, forward.sqrMagnitude);
                float error = Vector3.SignedAngle(Flat(body.rotation * Vector3.forward), forward, Vector3.up) * Mathf.Deg2Rad;
                float limit = maneuverYawRate * Mathf.Deg2Rad;
                yawWas = Mathf.MoveTowards(yawWas, Mathf.Clamp(yaw + 9f * error, -limit, limit), handOverYawAccel * Mathf.Deg2Rad * dt);
                Vector3 spin = body.angularVelocity;
                spin.y = yawWas;
                body.angularVelocity = spin;
                path.Advance(pace * dt);
                if (path.Travelled - maneuverFrom >= turnoverEnd) EndManeuver(false, pace);
                return;
            }
            // An ordinary maneuver can take over on the first recovered tick, when there is
            // no future left. Plan from the seam before spending arc so its bend is carried.
            bool newRecoveryManeuver = blendingJumpHeave && path.Future.Count == 0;
            bool planBeforeAdvance = newRecoveryManeuver || (cruiseFlip && !coiled);
            if (!planBeforeAdvance) path.Advance(pace * dt);
            present = planner.Base(path);
            Vector3 heading = controls != null ? Flat(controls.Gears.BodyHeading) : Vector3.zero;
            heading = heading.sqrMagnitude > 1e-6f ? heading.normalized : Heading;
            bool surfaceFlip = cruiseFlip && atSurface;
            if ((surfaceFlip || planner.Turning) && coiled && !planner.Coil.On)
            {
                // Finish the return arc on a stable heading. Continuously refitting
                // a big turn to fresh yaw input can keep a completed gear roll active.
                if (flipReturnHeading == Vector3.zero) flipReturnHeading = heading;
                heading = flipReturnHeading;
            }
            // The entry height belongs to the first knot. Finish the arc at
            // the water-relative draft the next gait will actually follow.
            bool supine = brain.Posture.Current == Posture.Supine;
            float destination = supine ? middle : ProneSurfaceHeight;
            float home = SentUnder ? ChannelLevel + middle - dive.LevelsAt
                : Waterline + (atSurface ? destination : floatHeight);
            float half = 0.5f * planner.Screw.Length, steepest = maneuverPitch * Mathf.Deg2Rad;
            float pitch = Mathf.Clamp(Mathf.Atan2(home - present.position.y - half * present.Ahead.y, BodyLength + half), -steepest, steepest);
            target = PathPoint.Facing(heading * Mathf.Cos(pitch) + Vector3.up * Mathf.Sin(pitch), supine, target);
            Vector3 aim = present.position + heading * (2f * BodyLength);
            aim.y = home;
            float pitchError = Mathf.Abs(Mathf.Asin(Mathf.Clamp(present.Ahead.y, -1f, 1f)) - pitch) * Mathf.Rad2Deg;
            float off = Mathf.Max(Mathf.Abs(Mathf.DeltaAngle(WorldRoll(present), supine ? 180f : 0f)), pitchError);
            if (planner.Turning) off = Mathf.Max(off, Vector3.Angle(Flat(present.Ahead), heading));
            float into = Mathf.SmoothStep(0f, 1f, (path.Travelled - maneuverFrom) / Mathf.Max(1e-3f, lieInBL * BodyLength));
            float left = planner.Coil.On ? 1f : Mathf.SmoothStep(0f, 1f, (off - maneuver.doneWithin) / Mathf.Max(1e-3f, letGoDeg));
            lying = into * left;
            bool toProneRibbon = !supine && controls != null && controls.Gears.Gear >= Gear.Cruise;
            // Continue the posture weight the previous route was already using.
            // Restarting at zero writes a notch into the path that hits the hips
            // later, while the chest is on the tightest part of the coil.
            float pose = Mathf.Lerp(maneuverEntryWeight, toProneRibbon ? 1f : left, into);
            path.Weigh(cruiseFlip ? Mathf.Max(Weight, pose) : pose);
            TurnRoot(present, dt);
            planner.settings = maneuver;
            float surface = Waterline + Mathf.Max(middle, floatHeight);
            float floor = water.BedAt(body.position) + (controls != null ? controls.dive.floorClearance : 0f);
            planner.Plan(path, target, aim, BodyLength, BodyLength, surface, floor, cruiseFlip, AppliedBend,
                diveEntry: SentUnder);
            if (planBeforeAdvance) path.Advance(pace * dt);
            coiled |= planner.Coil.On;
            // Finishing the roll's coil does not finish its pitch return. A surface flip
            // can still be climbing steeply here; let the planned arc level out before
            // resuming the free surface path, which otherwise cuts across the last bend.
            bool pitchSettled = !surfaceFlip || pitchError < maneuver.doneWithin;
            if ((!planner.Coil.On && off < maneuver.doneWithin) || (!planner.Maneuvering && pitchSettled))
                EndManeuver(toProneRibbon, pace);
        }

        private void TurnRoot(PathPoint present, float dt)
        {
            Vector3 w = body.angularVelocity;
            float onto = Mathf.Abs(present.Ahead.y) < 0.95f
                ? Mathf.Clamp(Vector3.SignedAngle(Flat(body.rotation * Vector3.forward), Flat(present.Ahead), Vector3.up) / dt, -maneuverYawRate, maneuverYawRate) * Mathf.Deg2Rad
                : 0f;
            w.y = Mathf.Lerp(w.y, onto, lying);
            body.angularVelocity = w;
            yawWas = w.y;
        }

        // sent under (diving) while not under yet: a maneuver then makes for the depth the dive levels off at
        private bool SentUnder => dive != null && !dive.Under && brain.controls != null && brain.controls.Gears != null && brain.controls.Gears.Diving;

        // the maneuver over: the roll put exactly onto the posture's (no more than doneWithin off it) and the chest
        // followed again as it swims, the other providers giving way until the hips have swum through; sent under, the
        // dive's way going on from where the maneuver has brought the chest
        private void EndManeuver(bool toProneRibbon, float pace)
        {
            // The ribbon join unwinds any residual roll on the new samples.
            // Baking the correction into Past flips the old hips/tail in place.
            float finalRoll = brain.Posture.Current == Posture.Supine ? 180f : 0f;
            bool fromDolphin = dolphinTurnover;
            if (!toProneRibbon && !fromDolphin) path.Roll(Mathf.DeltaAngle(WorldRoll(path.Present), finalRoll));
            ribbonReturnAt = Time.fixedTime;
            ribbonReturnPace = toProneRibbon || fromDolphin ? pace : 0f;
            if (fromDolphin) waveSize = 0f;
            // The maneuver has taken the chest through a different height and
            // pitch, even if we were already submerged when it started.
            if (SentUnder || dive?.Under == true) JoinDive();
            Resume();
            if (fromDolphin) rolledOver += Mathf.DeltaAngle(rolledOver, finalRoll);
            trailing = true;
            trailingDolphinTurnover = fromDolphin;
        }

        private void JoinDive()
        {
            PathPoint present = path.Present;
            dive.Join(present.position.y - ChannelLevel - middle, Mathf.Asin(Mathf.Clamp(present.Ahead.y, -1f, 1f)));
        }

        // back to following the chest from where the maneuver's way has brought it, rolled over as it lies there, the
        // heading handed back to the brain's turning (HandOver)
        private void Resume()
        {
            maneuvering = cruiseFlip = dolphinTurnover = false;
            handingOver = true;
            maneuverEnded = path.Travelled;
            lying = 0f;
            PathPoint present = path.Present;
            rolledOver = WorldRoll(present);
            going = present.Ahead;
            float lead = Lead;
            offTrack = present.position.y - Middle(lead) - waveSize * waving * Wave(lead, wavePhase);
            centre = present.position;
            centreFrame = PathPoint.Facing(Heading, false, centreFrame);
            if (blendingJumpHeave) CarryRecoverySeam(present);
        }

        static float RollAt(float from, float to, float phase) => Mathf.Lerp(from, to, Screw.Ease(phase));

        // A separate plan preserves the live ribbon, its history and its random
        // stream. Test the gravity-facing component of each transported frame.
        internal bool TipsCargo(SwimRequest request)
        {
            var controls = brain.controls;
            var gears = controls.Gears;
            if (request == SwimRequest.Go && gears.Gear == Gear.Park) return false;
            if (request == SwimRequest.Lookout)
            {
                // Standing shares RollOn's half-turn, even when the chest
                // eventually settles vertical and the end roll is ambiguous.
                float from = path != null ? path.Present.roll : 180f;
                for (int i = 0; i <= 32; ++i)
                    if (Mathf.Cos(RollAt(from, 0f, i / 32f) * Mathf.Deg2Rad) >= 0f) return true;
                return false;
            }
            Vector3 heading = Flat(gears.BodyHeading).normalized;
            if (heading == Vector3.zero) heading = Heading;
            bool diveEntry = request == SwimRequest.Dive;
            bool toBack = request == SwimRequest.Flip && gears.Posture == Posture.Prone;
            float floor = water.BedAt(body.position) + controls.dive.floorClearance;
            float home = Waterline + (toBack ? middle : ProneSurfaceHeight);
            if (diveEntry) home = Mathf.Max(floor, ChannelLevel + middle - controls.dive.depth);
            var here = path != null ? path.Present : new PathPoint {
                position = controls.ChestBone.position,
                frame = PathPoint.Facing(heading, true, Quaternion.identity), roll = 180f
            };
            var preview = new SwimPath(BodyLength);
            preview.AnchorPresent(here);
            var plan = new ManeuverPlanner(seed) { settings = maneuver };
            plan.Release((here.frame * Vector3.down).y > 0f);
            float pitch = Mathf.Clamp(Mathf.Atan2(home - here.position.y, BodyLength),
                -maneuverPitch * Mathf.Deg2Rad, maneuverPitch * Mathf.Deg2Rad);
            var goal = PathPoint.Facing(heading * Mathf.Cos(pitch) + Vector3.up * Mathf.Sin(pitch), toBack, here.frame);
            Vector3 aim = here.position + heading * (2f * BodyLength);
            aim.y = home;
            plan.Plan(preview, goal, aim, BodyLength, BodyLength, Mathf.Max(Waterline + middle, here.position.y),
                floor, request == SwimRequest.Flip, AppliedBend, diveEntry);
            foreach (var knot in preview.Future)
                if ((knot.frame * Vector3.down).y <= 0f) return true;
            return (goal * Vector3.down).y <= 0f;
        }

        // how far a point's frame is rolled over from lying on its belly in the world (deg, wound on from its own
        // roll), which over the top of a loop is not its own roll (PathPoint.Level)
        private static float WorldRoll(PathPoint p)
        {
            Vector3 level = Vector3.ProjectOnPlane(Vector3.up, p.Ahead);
            if (level.sqrMagnitude < 1e-4f) return p.roll;
            return p.roll + Mathf.DeltaAngle(p.roll, Vector3.SignedAngle(level, p.frame * Vector3.up, p.Ahead));
        }

        private float TurnoverShownAt => path.Travelled > maneuverFrom
            ? -Pace * Mathf.Clamp(Time.fixedTime + Time.fixedDeltaTime - Time.time, 0f, Time.fixedDeltaTime) : 0f;

        // from the chest back, each joint on the path a segment's length from the one ahead of it, as far off the path
        // as off the body's line at rest; found by halving, the path being as steep as a plunge. Each joint is rolled
        // over as the path is where it lies, through the providers (RollAt), so the path's frames are laid belly down,
        // all rolled about the way on as the body is at the chest; rolled as far as its frame is in the world
        // (WorldRoll), and laid turned back by what that is more than the frame's own roll, which comes to the same, so
        // letting go of the path the joint stays as it lies in the world rather than rolling over with the frame's belly,
        // which over the top of a loop is up. Each segment lies along the path as far as its weight where it lies, when
        // the body lies along it at all (based). Through a maneuver the physics steps take the chest along its way
        // (Steer) and the body is shown short of where the last of them took it, so it is laid back along the way by as
        // far: round the coil frame by frame, not only in the steps
        private void Lay(bool based)
        {
            int n = shadows.Length;
            Quaternion fromRoot = shadows[0].parent.rotation, toRoot = Quaternion.Inverse(fromRoot);
            float shownAt = dolphinTurnover ? TurnoverShownAt
                : maneuvering ? -Pace * Mathf.Clamp(Time.fixedTime + Time.fixedDeltaTime - Time.time, 0f, Time.fixedDeltaTime) : JumpShownAt;
            // A new roll starts on the last rendered chest sample. Interpolate
            // only the distance actually advanced by physics since that handoff.
            if (maneuvering && !dolphinTurnover) shownAt = Mathf.Max(shownAt, maneuverFrom - path.Travelled);
            if (!maneuvering && trailing && !RibbonSteering)
                shownAt -= ribbonReturnPace * Mathf.Clamp(ribbonReturnAt + Time.fixedDeltaTime - Time.time, 0f, Time.fixedDeltaTime);
            PathPoint present = path.SamplePose(shownAt);
            Vector3 chest = present.position, ahead = Vector3.zero;
            Vector3 up = fromRoot * (restBody * Vector3.up), bodyUp = Vector3.ProjectOnPlane(up, present.Ahead);
            // over the top of a loop the frames lie belly up (PathPoint.Level); and the body's roll about a way all but
            // straight up or down is no roll at all, as the frames' belly is not
            if (Vector3.Dot(present.Level * Vector3.up, bodyUp) < 0f) bodyUp = -bodyUp;
            float steep = Mathf.InverseLerp(0.8f, 0.95f, Mathf.Abs(Vector3.Dot(present.Ahead, up)));
            // During a curve-owned jump, present.Level carries the geometric bank directly on the ribbon
            // (roll == 0); extracting a bodyUp correction would cancel bank at the chest and invert it at the hips.
            bool recoveryBank = blendingJumpHeave && !maneuvering;
            bool joiningRibbon = recoveryBank && JoiningRibbonAfterJump;
            bool stationBank = !JumpActive && (!maneuvering || dolphinTurnover) && !rolling && (!recoveryBank || joiningRibbon);
            Quaternion roll = !JumpActive && bodyUp.sqrMagnitude > 1e-4f && steep < 1f
                ? Quaternion.Slerp(Quaternion.Inverse(present.Level) * Quaternion.LookRotation(present.Ahead, bodyUp), Quaternion.identity, steep)
                : Quaternion.identity;
            if (recoveryBank)
                roll = joiningRibbon ? Quaternion.Slerp(Quaternion.identity, roll, RecoveryRibbonBlend) : Quaternion.identity;
            float aheadAt = shownAt;
            for (int i = n - 2; i >= 0; i--)
            {
                float length = restSegment[i].magnitude, near = aheadAt, far = aheadAt - 3f * length - 0.05f;
                Vector3 at = ahead;
                for (int k = 0; k < 16; k++)
                {
                    float mid = 0.5f * (near + far);
                    PathPoint p = path.SamplePose(mid);
                    Quaternion alignment = stationBank ? Quaternion.Slerp(roll, Quaternion.identity, p.surfacePose) : roll;
                    at = toRoot * (p.position - chest + p.Level * (alignment * restOff[i]));
                    if ((at - ahead).sqrMagnitude < length * length) near = mid;
                    else far = mid;
                }
                laidAt[i] = 0.5f * (near + far);
                Vector3 joint = ahead + (at - ahead).normalized * length;
                PathPoint along = path.SamplePose(0.5f * (aheadAt + laidAt[i]));
                bool atChest = i == n - 2;
                PathPoint station = atChest ? present : along;
                float share = stationBank ? station.surfacePose : 0f;
                surfaceAt[i + 1] = share;
                float over = WorldRoll(along);
                rollAt[i + 1] = rollSign * Mathf.LerpAngle(over, station.roll, share);
                if (based)
                {
                    float weight = Mathf.Max(along.weight, JumpPose);
                    Quaternion pose = Quaternion.identity;
                    if (share < 1f)
                    {
                        Quaternion turn = Quaternion.LookRotation(ahead - joint, toRoot * (along.Level * (roll * Vector3.up)))
                            * restSegmentFrame[i] * Quaternion.Euler(0f, 0f, rollSign * (along.roll - over));
                        pose = Quaternion.Slerp(Quaternion.identity, turn, weight);
                    }
                    if (share > 0f)
                    {
                        // The front end follows its measured tangent; the rest use their solved chords.
                        // Bank the route before converting into the rig axes, not about the bone's local Z.
                        Vector3 axis = atChest ? station.Ahead : fromRoot * (ahead - joint);
                        Quaternion rest = atChest ? Quaternion.Inverse(restBody) : restSegmentFrame[i];
                        Quaternion turn = toRoot * SurfaceFrame(axis, station.Ahead) * Quaternion.AngleAxis(station.roll, Vector3.forward) * rest;
                        Quaternion surface = Quaternion.Slerp(Quaternion.identity, turn, atChest ? station.weight : weight);
                        if (atChest) joint = ahead + Vector3.Slerp(joint - ahead, surface * restSegment[i], share);
                        surface = ApplySurfaceStroke(surface, toRoot * station.frame,
                            atChest ? shownAt : 0.5f * (aheadAt + laidAt[i]), i + 1);
                        pose = Quaternion.Slerp(pose, surface, share);
                    }
                    swimBase[i + 1] = BackstrokeBase(pose, toRoot, station.Ahead, i + 1);
                    if (water.Profile != null)
                        swimBase[i + 1] = toRoot * ChannelTilt(station.position) * fromRoot * swimBase[i + 1];
                    composer.SetBase(i + 1, swimBase[i + 1]);
                }
                ahead = joint;
                aheadAt = laidAt[i];
            }
            // the hips' own bone, which carries the tail and legs, along the path there
            PathPoint hipsAt = path.SamplePose(laidAt[0]);
            float hipShare = stationBank ? hipsAt.surfacePose : 0f;
            surfaceAt[0] = hipShare;
            float hipsOver = WorldRoll(hipsAt);
            rollAt[0] = rollSign * Mathf.LerpAngle(hipsOver, hipsAt.roll, hipShare);
            if (!based)
            {
                composer.ClearBase();
                return;
            }
            float hipWeight = Mathf.Max(hipsAt.weight, JumpPose);
            Quaternion hipPose = Quaternion.identity;
            if (hipShare < 1f)
            {
                Quaternion hips = toRoot * hipsAt.Level * roll * Quaternion.Inverse(restBody) * Quaternion.Euler(0f, 0f, rollSign * (hipsAt.roll - hipsOver));
                hipPose = Quaternion.Slerp(Quaternion.identity, hips, hipWeight);
            }
            if (hipShare > 0f)
            {
                Quaternion hips = toRoot * SurfaceFrame(SurfaceHipAxis(shownAt), hipsAt.Ahead)
                    * Quaternion.AngleAxis(hipsAt.roll, Vector3.forward) * Quaternion.Inverse(restBody);
                Quaternion surface = Quaternion.Slerp(Quaternion.identity, hips, hipWeight);
                hipPose = Quaternion.Slerp(hipPose, ApplySurfaceStroke(surface, toRoot * hipsAt.frame, laidAt[0], 0), hipShare);
            }
            swimBase[0] = BackstrokeBase(hipPose, toRoot, hipsAt.Ahead, 0);
            if (water.Profile != null) swimBase[0] = toRoot * ChannelTilt(hipsAt.position) * fromRoot * swimBase[0];
            composer.SetBase(0, swimBase[0]);
        }

        // Short render chords can contain a whole heave tick. Read the hip's local
        // direction over a small stretch of travelled ribbon, not one recorded frame.
        private float HipHalfSpan => Mathf.Max(.001f, .08f * (SwimControls?.RibbonLength ?? BodyLength));

        private Vector3 SurfaceHipAxis(float shownAt)
        {
            float span = HipHalfSpan;
            return path.SamplePose(Mathf.Min(shownAt, laidAt[0] + span)).position - path.SamplePose(laidAt[0] - span).position;
        }

        private bool SurfaceStrokePose => RibbonSteering && !maneuvering && !rolling && RecoveryRibbonBlend > 0f;

        private void UpdateSurfaceStrokePose(float dt)
        {
            var rhythm = brain.Rhythm.limbs;
            var left = rhythm[(int)LimbId.HL];
            var right = rhythm[(int)LimbId.HR];
            var lead = left.active ? left : right;
            if (lead.active) strokePhase = Mathf.Repeat(lead.phase + lead.rate * (Time.time - Time.fixedTime), 1f);
            float bend = 0f, twist = 0f;
            if (SurfaceStrokePose)
            {
                // The depth guide owns travel, but only the Dolphin wave replaces the pelvic kick.
                bend = lead.active ? lead.drive * Mathf.Min(ProneShape, 1f - RibbonDolphinDrive) : 0f;
                float bank = Mathf.Clamp(SwimControls.SwimCurveShownBank / 35f, -1f, 1f);
                float catchDifference = animator.EffectiveForeStroke(LimbId.FL) - animator.EffectiveForeStroke(LimbId.FR);
                twist = RecoveryRibbonBlend * Mathf.Clamp(0.65f * bank + 0.35f * catchDifference, -1f, 1f);
            }
            float ease = 1f - Mathf.Exp(-dt / 0.075f);
            strokeBend = Mathf.Lerp(strokeBend, bend, ease);
            strokeTwist = Mathf.Lerp(strokeTwist, twist, ease);
            backstrokePose = Mathf.Lerp(backstrokePose, BackstrokeWeight, ease);
            // The left foot is on the right in world space on the back.
            float rock = left.active && right.active && !brain.Rhythm.HindTogether
                ? -backstrokeRock * Mathf.Cos(2f * Mathf.PI * (strokePhase - 0.06f)) : 0f;
            pelvicRock = Mathf.Lerp(pelvicRock, rock * BackstrokeWeight, ease);
        }

        // Pitch each station about its horizontal right axis, keeping the
        // chest on the path as the waist settles into the water.
        private float BackstrokePitch(int joint) => backstrokePitch * backstrokePose * backstrokePitchWeight[joint]
            * (CarriesScoop ? 1f - SwimControls.Pickup.SweepWeight : 1f);

        private Quaternion BackstrokeBase(Quaternion pose, Quaternion toRoot, Vector3 ahead, int joint)
        {
            if (backstrokePose < 1e-4f) return pose;
            return Quaternion.AngleAxis(-BackstrokePitch(joint), toRoot * Vector3.Cross(Vector3.up, ahead)) * pose;
        }

        internal bool CarriesScoop => SwimControls && SwimControls.BackstrokeSteering
            && SwimControls.SwimmingToBall && SwimControls.Pickup.Scooping;

        internal float BackstrokeBank(float bank, float attenuated, int index, int count)
        {
            float lumbar = Mathf.SmoothStep(1f, 0f, (float)index / Mathf.Max(1, count - 1));
            float tilt = Mathf.Lerp(attenuated, bank * (1f + 0.18f * lumbar), backstrokePose) + lumbar * pelvicRock;
            // Read the same roll at successive spine stations. Use the actual
            // laid segment lengths, including through the post-contact glide.
            if (CarriesScoop)
                tilt += SwimControls.Pickup.StationRoll(-laidAt[index]);
            return tilt;
        }

        private float SurfaceKickPitch(int joint)
        {
            // The kick bends the lumbar section into the hips. The thoracic
            // spine and chest only follow the route, not the kick clock.
            if (joint == 0) return surfaceKickBend * strokeBend * Mathf.Sin(2f * Mathf.PI * (strokePhase + 0.05f));
            if (joint != lumbarJoint || SwimControls == null) return 0f;
            float phase = strokePhase + 0.05f + 0.75f * (lumbarAlong - hipsAlong) / SwimControls.RibbonLength;
            return 0.55f * surfaceKickBend * strokeBend * Mathf.Sin(2f * Mathf.PI * phase);
        }

        private float SurfaceStrokeRoll(float station)
        {
            float body = station / Mathf.Min(-0.05f * BodyLength, hipsAlong);
            return -surfaceTurnTwist * strokeTwist * Mathf.SmoothStep(1f, 0f, 0.65f * body);
        }

        private Quaternion ApplySurfaceStroke(Quaternion pose, Quaternion frame, float station, int joint)
        {
            return Quaternion.AngleAxis(SurfaceStrokeRoll(station), frame * Vector3.forward)
                * Quaternion.AngleAxis(SurfaceKickPitch(joint), frame * Vector3.right) * pose;
        }

        // The tail inherits the kick passively from the pelvis. Only the extra
        // steering twist needs a local difference farther down the chain.
        internal float TailTurnDelta(float nearerHip, float fartherFromHip)
        {
            if ((maneuvering && !dolphinTurnover) || rolling || JumpActive || laidAt.Length == 0) return 0f;
            float near = laidAt[0] - nearerHip, far = laidAt[0] - fartherFromHip;
            return path.SamplePose(far).surfacePose * SurfaceStrokeRoll(far) - path.SamplePose(near).surfacePose * SurfaceStrokeRoll(near);
        }

        private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        private void CarryLift(float height, float allowed)
        {
            float rise = height - centre.y;
            float lift = rise - Mathf.Clamp(rise, -allowed, allowed);
            if (lift == 0f) return;
            path.Shift(Vector3.up * lift);
            centre.y += lift;
        }

        // Current, sideways slip and contacts translate the trail. Only a
        // through-water stroke can add a new forward tangent, including when
        // handing a landing back to ordinary ribbon steering.
        private Vector3 CarryStroke(Vector3 displacement, float stroke)
        {
            Vector3 forward = Heading * stroke;
            Vector3 carry = Flat(displacement) - forward;
            path.Shift(carry);
            centre += carry;
            return forward;
        }

        private Vector3 SurfaceTravelTangent(Vector3 next, Vector3 step)
        {
            // Take yaw from the travelled chord and pitch over several poses so
            // that a short interpolated step doesn't turn vertical bob into jitter.
            Vector3 chord = Flat(step);
            if (chord.sqrMagnitude <= 1e-10f) return path.Present.Ahead;
            float extra = Mathf.Max(0f, 0.10f * (SwimControls?.RibbonLength ?? BodyLength) - chord.magnitude);
            Vector3 slope = next - path.Sample(-extra).position;
            float grade = slope.y / Mathf.Max(1e-4f, Flat(slope).magnitude);
            return chord.normalized + Vector3.up * grade;
        }

        private static Quaternion SurfaceFrame(Vector3 ahead, Vector3 fallback)
        {
            Vector3 horizontal = Flat(ahead);
            if (horizontal.sqrMagnitude < 1e-10f) horizontal = Flat(fallback);
            if (horizontal.sqrMagnitude < 1e-10f) horizontal = Vector3.forward;
            if (ahead.sqrMagnitude < 1e-10f) ahead = horizontal;
            Vector3 right = Vector3.Cross(Vector3.up, horizontal.normalized);
            return Quaternion.LookRotation(ahead, Vector3.Cross(ahead, right));
        }

        /// <summary>The share of a heading change that must carry the whole recorded way rigidly. What remains between
        /// the carried way and the desired heading is no sharper than radius permits over distance.</summary>
        public static Quaternion CarryHeadingTurn(Vector3 current, Vector3 desired, float distance, float radius)
        {
            current = Flat(current);
            desired = Flat(desired);
            if (current.sqrMagnitude < 1e-8f) current = desired.sqrMagnitude > 1e-8f ? desired : Vector3.forward;
            if (desired.sqrMagnitude < 1e-8f || radius <= 0f) return Quaternion.identity;
            current.Normalize();
            desired.Normalize();
            float turn = Vector3.SignedAngle(current, desired, Vector3.up);
            float bend = Mathf.Clamp(turn, -Mathf.Max(0f, distance) / radius * Mathf.Rad2Deg, Mathf.Max(0f, distance) / radius * Mathf.Rad2Deg);
            return Quaternion.AngleAxis(turn - bend, Vector3.up);
        }

        // the body held to the track's height at the chest, in the water's place, after Buoyancy has pushed for the step;
        // rolling over where it is, to where the path has the chest, from side to side and up and down, as far as it
        // lies along it and is not standing up; through a maneuver, along the way planned for it (Steer); and after
        // one, turned by the brain as the heading is handed back to it (HandOver)
        private void FixedUpdate()
        {
            if (JumpActive)
            {
                StepJump(Time.fixedDeltaTime);
                return;
            }
            if (water == null) return;
            float dt = Time.fixedDeltaTime;
            MeasureBend(dt);
            HandOver(dt);
            bool wasFollowingJumpWave = blendingJumpHeave && followingJumpWave;
            if (blendingJumpHeave) PrepareRecoveryHandoff();
            bool settlingGait = UpdateGaitHeave(wasFollowingJumpWave);
            if (maneuvering)
            {
                Vector3 flow = Current;
                Steer(dt);
                if (flow != Vector3.zero)
                {
                    path.Shift(flow * dt);
                    if (!maneuvering) centre += flow * dt;
                }
                return;
            }
            if (trailingDolphinTurnover && buoyancy != null && buoyancy.isActiveAndEnabled)
            {
                // Blend the level endpoint into free buoyancy without changing backstroke propulsion.
                float share = 1f - Screw.Ease(Mathf.Clamp01((Time.fixedTime - ribbonReturnAt) / 0.32f));
                if (share > 0f)
                    body.AddForce(Vector3.up * (share * (-body.mass * (Physics.gravity.y + 6f * body.velocity.y) - buoyancy.Push)),
                        ForceMode.Force);
            }
            float k = 2f * Mathf.PI * holdFrequency, rolled = rollLying, rollAccel = 0f;
            var swim = SwimControls;
            bool ribbon = RibbonSteering;
            if (rolled > 1e-3f)
            {
                PathPoint present = path.Present;
                Vector3 across = Vector3.Cross(Vector3.up, Heading);
                Vector3 there = present.position - (shadows[shadows.Length - 1].position - transform.position);
                float off = Vector3.Dot(there - body.position, across), slip = Vector3.Dot(rollVelocity - body.velocity, across);
                body.AddForce(across * (rolled * body.mass * (k * k * off + 2f * holdDamping * k * slip)), ForceMode.Force);
                rollAccel = k * k * (there.y - body.position.y) + 2f * holdDamping * k * (rollVelocity.y - body.velocity.y);
            }
            float w = Weight, held = ribbon ? 1f : Mathf.Max(w, rolled);
            float ribbonJoin = JoiningRibbonAfterJump ? RecoveryRibbonBlend : 0f;
            if (blendingJumpHeave) held = Mathf.Lerp(RecoveryHeaveWeight(Mathf.Max(w, rolled)), 1f, ribbonJoin);
            if (settlingGait) held = 1f;
            // Backstroke usually floats freely. During a scoop, blend in
            // the same draft curve as the prone guide and release it again
            // before the pads close, without changing dive/camera state.
            if (buoyancy == null || !buoyancy.isActiveAndEnabled) return;
            if (swim && swim.BackstrokeSteering && swim.SwimmingToBall && !settlingGait && !blendingJumpHeave)
            {
                float weight = swim.Pickup.ScoopSupport * (1f - held);
                if (weight > 0f)
                {
                    float goal = water.HeightAt(body.position) + swim.Pickup.Draft + SwimDip;
                    float a = Mathf.Clamp(k*k*(goal-body.position.y) + 2f*holdDamping*k*(ChannelRise+swim.SwimCurveDipRate-body.velocity.y), -7f, 7f);
                    float lift = body.mass * (a - (body.useGravity ? Physics.gravity.y : 0f)) - buoyancy.Push;
                    body.AddForce(Vector3.up * (weight * lift), ForceMode.Force);
                }
            }
            if (held <= 1e-3f) return;
            float accel;
            if (settlingGait) accel = TrackRibbonHeave(k, GaitHeaveGuide(swim, dt));
            else if (blendingJumpHeave)
            {
                float rollShare = TrajectoryBridge.Fade((float)recoveryBlendDistance, jumpForceBlend).x * rolled / Mathf.Max(1e-3f, w + rolled);
                accel = Mathf.Lerp(RecoveryHold(k), rollAccel, rollShare);
                if (ribbonJoin > 0f) accel = Mathf.Lerp(accel, RibbonHold(swim, k, dt), ribbonJoin);
            }
            else if (ribbon) accel = RibbonHold(swim, k, dt);
            else
            {
                float trackAccel = 0f;
                if (w > 1e-3f)
                {
                    float t = Time.time, phase = Phase(t), share = WaveShare;
                    float beat = Mathf.Repeat(animator.FlukePhaseAt(t + 0.01f) - animator.FlukePhaseAt(t), 1f) / 0.01f;
                    float p = 2f * Mathf.PI * phase, omega = 2f * Mathf.PI * beat;
                    float way = dive != null ? dive.Height(0f) : 0f, climb = dive != null ? dive.ClimbRate : 0f;
                    float goal = TrackWaterline + middle + way + SwimDip + share * rise * Mathf.Cos(p) - (shadows[shadows.Length - 1].position.y - transform.position.y);
                    float goalSpeed = ChannelRise + climb + WaveSpeed * (1f - DepthBlend) + (SwimControls?.SwimCurveDipRate ?? 0f) - share * rise * omega * Mathf.Sin(p);
                    float goalAccel = -share * rise * omega * omega * Mathf.Cos(p);
                    trackAccel = goalAccel + k * k * (goal - body.position.y) + 2f * holdDamping * k * (goalSpeed - body.velocity.y);
                }
                accel = (w * trackAccel + rolled * rollAccel) / (w + rolled);
            }
            float gravityY = body.useGravity ? Physics.gravity.y : 0f;
            float hold = body.mass * (accel - gravityY) - buoyancy.Push;
            body.AddForce(Vector3.up * (held * hold), ForceMode.Force);
        }

        private float MeasuredChestY => body.position.y + shadows[shadows.Length - 1].position.y - transform.position.y;

        private void ResetGaitHeave()
        {
            surfaceGaitEntry = -1;
            surfaceHandoffDuration = 0f;
        }

        private bool UpdateGaitHeave(bool wasFollowingJumpWave)
        {
            if (!JoiningRibbonAfterJump || buoyancy == null || !buoyancy.isActiveAndEnabled)
            {
                ResetGaitHeave();
                return false;
            }
            var swim = SwimControls;
            bool dolphin = swim.Gears.Gait == Gait.Dolphin;
            bool sameRoute = surfaceGaitEntry == swim.RibbonEntryId;
            if (!sameRoute) surfaceHandoffDuration = 0f;
            // Holding W through a roll can enter Dolphin before the hips leave
            // the old path. Carry the chest height and pitch into the first wave
            // just as we do when the same change starts in settled cruise.
            bool rollIntoWave = !sameRoute && dolphin && trailing && dive?.Under != true;
            if (rollIntoWave || (sameRoute && dolphin != surfaceGaitDolphin) || (wasFollowingJumpWave && !dolphin))
            {
                // Sample the body, not the old wave phase. A renewed press of W
                // starts from the current height and tangent of this same route.
                Vector3 draft = RibbonDraft(swim, 0f, Flat(body.velocity - Current).magnitude, out _);
                surfaceHandoffOffset = new Vector2(MeasuredChestY - draft.x, body.velocity.y - draft.y);
                surfaceHandoffAt = Time.fixedTime;
                // A deeper trough approaches draft at a modest pace, not at a
                // fixed deadline. The incoming vertical momentum fades separately.
                surfaceHandoffDuration = dolphin ? 0.62f
                    : Mathf.Max(0.65f, 1.875f * Mathf.Abs(surfaceHandoffOffset.x) / (0.26f * BodyLength));
            }
            surfaceGaitEntry = swim.RibbonEntryId;
            surfaceGaitDolphin = dolphin;
            // Keep this owner after reaching draft: the old post-jump wave may
            // still be in the tail's history and isn't allowed to take lift back.
            return surfaceHandoffDuration > 0f;
        }

        private float DiveHeight(float along) => dive != null ? dive.Height(along) : 0f;
        private float ProneSurfaceHeight => -proneDraftBL * BodyLength;
        private float DraftBias => middle - ProneSurfaceHeight;
        private float DepthBlend => Mathf.SmoothStep(0f, 1f, Diving);

        // Settle the difference in draft along the last part of the depth arc.
        // Using the path ownership fade here would lift the chest again after it levels.
        // x = surface share, y = its time derivative at this station.
        private Vector2 SurfaceTrim(float height, float climb)
        {
            float span = 0.65f * BodyLength;
            float u = Mathf.Clamp01(1f + height / span);
            return new Vector2(u * u * (3f - 2f * u), 6f * u * (1f - u) * climb / span);
        }

        // DivePath supplies only the base elevation. The Coil dip and the transported
        // fluke wave are part of the same guide on either side of the waterline.
        private Vector3 RibbonDraft(OtterControls swim, float along, float pace, out Vector2 trim)
        {
            float height = DiveHeight(along);
            float climb = dive != null && dive.Under ? dive.Slope(along) * pace : 0f;
            trim = SurfaceTrim(height, climb);
            // Waves shift the surface draft but fade away on the existing dive profile.
            float offset = Waterline - ChannelLevel - DraftBias;
            return new Vector3(ChannelLevel + SwimDip + middle + height + offset * trim.x,
                ChannelRise + swim.SwimCurveDipRate + climb + offset * trim.y + WaveSpeed * trim.x, 0f);
        }

        private Vector3 GaitHeaveGuide(OtterControls swim, float dt)
        {
            float elapsed = Time.fixedTime - surfaceHandoffAt;
            float pace = ThroughSpeed;
            Vector3 draft = RibbonDraft(swim, pace * dt, pace, out var trim);
            return draft + GaitHeaveSample(elapsed, surfaceGaitDolphin ? RibbonWave(swim, pace, dt, trim) : Vector3.zero);
        }

        private Vector3 GaitHeaveSample(float elapsed, Vector3 wave)
        {
            // Quintic carry of the entering tangent. Dissipate this separately
            // from the depth offset so a long climb doesn't prolong the old swing.
            const float coast = 0.50f;
            Vector3 carry = TrajectoryBridge.Carry(elapsed, surfaceHandoffDuration, new Vector3(surfaceHandoffOffset.x, 0f, 0f))
                + TrajectoryBridge.Carry(elapsed, coast, new Vector3(0f, surfaceHandoffOffset.y, 0f));
            return surfaceGaitDolphin
                ? carry + TrajectoryBridge.Scale(wave, TrajectoryBridge.Fade(elapsed, surfaceHandoffDuration)) : carry;
        }

        private Vector3 RibbonWave(OtterControls swim, float pace, float dt, Vector2 trim)
        {
            float omega = 2f * Mathf.PI * pace / Stride;
            float angle = 2f * Mathf.PI * (wavePhase + Flat(body.position - lastPosition).magnitude / Stride) + omega * dt;
            float wave = waving * rise * Mathf.Cos(angle);
            float waveSpeed = -waving * rise * omega * Mathf.Sin(angle);
            float bias = DraftBias + swim.DemoThrowLift;
            float waveOffset = bias * trim.x + wave;
            float drive = swim.RibbonDolphinDrive;
            return new Vector3(drive * waveOffset,
                drive * (waveSpeed + bias * trim.y) + waveOffset * swim.RibbonDolphinRate, -drive * wave * omega * omega);
        }

        // Joining the ribbon itself also preserves the incoming height
        // and tangent. This entry carry is separate from switching gaits on it.
        private float RibbonHold(OtterControls swim, float k, float dt)
        {
            float pace = ThroughSpeed;
            Vector3 guide = RibbonDraft(swim, pace * dt, pace, out var trim) + RibbonWave(swim, pace, dt, trim);
            if (surfaceHoldId != swim.RibbonEntryId)
            {
                surfaceHoldId = swim.RibbonEntryId;
                surfaceHoldHeight = MeasuredChestY - guide.x;
                if (trailing && dive?.Under == true)
                {
                    // Start measuring from the roll's final physics station. The rendered
                    // root can still be one tick behind it when the roll lets go.
                    lastPosition = lastShown = body.position;
                    surfaceHoldHeight += body.velocity.y * dt;
                }
                surfaceHoldRate = body.velocity.y - guide.y;
            }
            float u = swim.RibbonEntryProgress;
            guide.x += SwimTrajectoryHandoff.Carry(surfaceHoldHeight, surfaceHoldRate, u);
            guide.y += SwimTrajectoryHandoff.CarryRate(surfaceHoldHeight, surfaceHoldRate, u);
            return TrackRibbonHeave(k, guide);
        }

        internal const float HeaveAccelBL = 8.5f;

        private float TrackRibbonHeave(float k, Vector3 guide)
        {
            // Budget the servo, not the body's velocity. Keep the same limit
            // when the mix settles so a residual height error cannot be spent
            // in one tick just because the handoff weight reached its endpoint.
            float accel = guide.z + k * k * (guide.x - MeasuredChestY) + 2f * holdDamping * k * (guide.y - body.velocity.y);
            float limit = HeaveAccelBL * BodyLength;
            return Mathf.Clamp(accel, -limit, limit);
        }

        // the brain's turning speeding the body up no faster than handOverYawAccel, from how fast it was left turning
        // (from rest, turning the other way round), until it speeds up no faster by itself the way the brain asks;
        // slowing down as the brain has it, even toward turning the other way
        private void HandOver(float dt)
        {
            Vector3 w = body.angularVelocity;
            if (SwimControls?.SwimCurveActive == true) handingOver = false;
            if (handingOver)
            {
                float most = handOverYawAccel * Mathf.Deg2Rad * dt, from = yawWas * w.y > 0f ? yawWas : 0f;
                if (Mathf.Abs(w.y) > Mathf.Abs(from) + most)
                {
                    w.y = from + Mathf.Sign(w.y) * most;
                    body.angularVelocity = w;
                }
                else if (brain.Demand.yawRateTarget * w.y >= 0f) handingOver = false;
            }
            yawWas = w.y;
        }
    }
}
