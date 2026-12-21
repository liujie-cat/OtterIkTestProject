using System.Linq;
using UnityEngine;

namespace OtterLocomotion
{
    /// <summary>
    /// The hind webs push the body through the water, so its speed comes from the kicks. Each web is a flat plate
    /// (its face and size from the skinned mesh, OtterRig.TryFootPlane, spread or folded by LimbStrokeAnimator):
    /// moving through still water it takes a push back along its face. Face-on that goes by the square of its speed;
    /// slicing through at a slant a short, broad plate like a web is pushed across its path much harder than its
    /// face-on share alone, as a hydrofoil is, so the fluke's pitched beat drives as the paddling does. A web
    /// sweeping back faster than the body moves forward drives the body on; one dragged forward, a recovery not
    /// feathered edge-on or a foot left trailing, holds it back. Only the part of a web under the water's surface
    /// pushes; out in the air it takes nothing. The push along the body's heading is kept, and the push up and down,
    /// scaled by heave, so the body heaves on the strokes as Buoyancy floats it; in the dolphin wave the push along is
    /// more, and there, rolling over, through a maneuver and under water the one up and down goes, the body held to
    /// the track or the way it swims along (PathRider); nor is the body carrying the legs round with the hips, about
    /// its length as it rolls over and every way round and wherever the hips go as it swims a maneuver's way, or round
    /// the bends of its way through the depth, a stroke of theirs. Through a maneuver the way it swims carries the body at its pace, and the webs push it no further.
    /// Standing up in the water the treading's push is Periscope's, holding the chest up, and the webs' own give way
    /// to it. OtterControls turns the body, and the physics body does not pitch or roll.
    /// </summary>
    [DefaultExecutionOrder(380)]
    [DisallowMultipleComponent]
    public class WebThrust : MonoBehaviour
    {
        [Tooltip("Found on this object when empty.")]
        public LimbStrokeAnimator animator;
        [Tooltip("Water's push on a web per square metre at 1 m/s face-on (N): half the water's density times a flat plate's drag coefficient is about 600.")]
        public float waterPush = 600f;
        [Tooltip("The push across its path on a web slicing through at a slant, per square metre, per radian of slant, at 1 m/s (N): half the water's density times about pi/2 for a plate about as long as it is wide.")]
        public float slicePush = 800f;
        [Tooltip("Web area as a multiple of the one measured from the mesh.")]
        public float areaScale = 1.75f;
        [Tooltip("Scale only the forward push produced by the hind webs during ordinary prone surface cruise. 1 uses the unmodified web force.")]
        [Min(1f)] public float surfacePronePush = 2.1f;
        [Tooltip("Forward impulse of a wet backstroke catch. Recovery and hull drag are unchanged.")]
        [Min(1f)] public float backstrokePush = 1.08f;
        [Tooltip("Fastest a web is taken to move (m/s), against jumps in its pose.")]
        public float maxWebSpeed = 4f;
        [Tooltip("Longest stretch of a frame a web's push is taken over at once (s). A frame's push is taken once the next one shows where the web went on to: through the frame its speed runs a curve through its mean speeds over that frame and the one either side, and its face turns a curve through its faces at the frames' ends, so a stroke that squares the web or whips it back within a frame or two pushes as hard at any frame rate and wherever it falls among the frames. The push goes by the square of the speed; taken at the frame's mean speed alone a quick stroke would push the less the fewer frames it spans, and its speed run on from the frames before it misses it turning.")]
        public float sampleTime = 0.0025f;
        [Tooltip("Shortest stretch of time the webs' motion is read over (s): shorter frames are taken together with the ones after them, so a pose that jumps within a frame (a foot flicked over, the body laid along a new way) moves the web through the water no faster than at about 80 frames a second, however fast the display draws.")]
        public float shortestFrame = 0.012f;
        [Tooltip("Count the body's swing about its centre in a turn as web motion through the water. OtterControls " +
                 "turns the body rigidly, sweeping the hind feet sideways far faster than a real otter's, whose hindquarters " +
                 "follow its path through the bend; a web slanted to that sweep is pushed back and the otter stalls in every " +
                 "turn. Off, the webs move through the water with the body's travel and their own strokes.")]
        public bool sweptByTurn = false;
        [Tooltip("How hard the webs' push up and down heaves the body (0 = not at all, 1 = as they push); none in the dolphin wave, rolling over, through a maneuver or under water, where the body rides the track or the way it swims along (PathRider).")]
        public float heave = 1f;
        [Tooltip("How hard the dolphin wave drives the body on top of the webs at full drive (N): the whole body's undulation pushing on the water, which the webs alone do not model and without which the wave's slow beat would not hold the sprint. It surges with each beat, by this share of its mean either way, most as the fluke sweeps down (cycles into the beat), so the body gathers way with every stroke.")]
        public float wavePush = 0.8f;
        [Range(0f, 1f)] public float waveSurge = 0.6f;
        [Range(0f, 1f)] public float wavePushAt = 0f;

        private class Web
        {
            public LimbId limb;
            public Transform bone, hip, ankle;
            public Vector3 normalLocal, centerLocal, previous, previousAnkle;
            /// <summary>The web over the last frames, the latest last: its mean velocity through each of the last two
            /// (m/s) and how long each ran (s), its normal at the end of each of the last three, and its spread and share
            /// in the water at the end of the last two; and how many frames' ends it has been seen at, up to three.</summary>
            public Vector3 velocityBefore, velocityLast;
            public float dtBefore, dtLast;
            public Vector3 normalEarlier, normalBefore, normalLast;
            public float spreadBefore, spreadLast, wetBefore, wetLast;
            public int frames;
            /// <summary>The web's skin, in the bone's space.</summary>
            public Vector3[] points;
            public float area;
            public float push, lift, wet;
        }

        private readonly Web[] webs = new Web[2];
        private Water water;
        private Rigidbody body;
        private PathRider track;
        private Periscope periscope;
        private OtterControls controls;
        private Transform chest, hips;
        private Vector3 impulse;
        private Vector2 ribbonImpulse; // Along the ribbon and vertical; no second steering impulse.
        private bool started;
        private Vector3 previousPivot, previousHeading, previousHipsOff, previousWayOff, previousHipsWay;
        private float previousRaised, lead, unread;
        private float cruisePushBlend;
        private Quaternion previousHips;

        // Preserve the wet-flow calibration when the new pose turns fully square.
        private float PhaseSet => animator != null && animator.isActiveAndEnabled && animator.flipper.enabled
            && track != null && track.RibbonSteering
            ? 0.9f * track.ProneRibbonPose * animator.flipper.surfaceSet : 0f;

        /// <summary>A hind web's push on the body along its heading (N, + = forward) through the last frame taken, the one before this; 0 without one.</summary>
        public float Push(LimbId limb)
        {
            foreach (var w in webs)
                if (w != null && w.limb == limb) return w.push;
            return 0f;
        }

        /// <summary>A hind web's push on the body upward (N) through the last frame taken, the one before this, before heave scales it; 0 without one.</summary>
        public float Lift(LimbId limb)
        {
            foreach (var w in webs)
                if (w != null && w.limb == limb) return w.lift;
            return 0f;
        }

        /// <summary>A hind web's area as measured, before areaScale and its spread (m²); 0 without one.</summary>
        public float Area(LimbId limb)
        {
            foreach (var w in webs)
                if (w != null && w.limb == limb) return w.area;
            return 0f;
        }

        /// <summary>The share of a hind web under the water's surface last frame: 1 all in, 0 all out, and 1 with no Water in the scene.</summary>
        public float Immersion(LimbId limb)
        {
            foreach (var w in webs)
                if (w != null && w.limb == limb) return w.wet;
            return 0f;
        }

        public bool HasWebs => webs[0] != null || webs[1] != null;

        private void Awake()
        {
            if (animator == null) animator = GetComponent<LimbStrokeAnimator>();
        }

        // on Start: when added while the scene loads, the IK chains are not enabled yet
        private void Start()
        {
            started = true;
            Setup();
        }

        private void OnEnable()
        {
            if (started) Setup();
        }

        private void OnDisable()
        {
            impulse = Vector3.zero;
            ribbonImpulse = Vector2.zero;
        }

        private void Setup()
        {
            body = GetComponent<Rigidbody>();
            water = FindObjectOfType<Water>();
            track = GetComponent<PathRider>();
            periscope = GetComponent<Periscope>();
            controls = GetComponent<OtterControls>();
            chest = OtterRig.FindActiveBone(transform, OtterRig.Chest);
            hips = OtterRig.FindActiveBone(transform, OtterRig.Hip);
            if (hips != null) previousHips = hips.rotation;
            var chains = OtterRig.FindLimbChains(transform);
            int k = 0;
            foreach (var limb in new[] { LimbId.HL, LimbId.HR })
            {
                webs[k] = null;
                var ik = chains[(int)limb];
                if (ik != null && ik.end.bone != null)
                {
                    var bone = OtterRig.Flipper(ik.end.bone);
                    if (OtterRig.TryFootPlane(bone, out var normal, out _, out var center, out var extents))
                    {
                        var skin = OtterRig.FollowingVertices(bone);
                        // a flat spread of points: its width is about sqrt(12) standard deviations each way
                        webs[k] = new Web
                        {
                            limb = limb, bone = bone, hip = ik.root.bone, ankle = ik.end.bone,
                            normalLocal = normal, centerLocal = center, area = 12f * extents.y * extents.z,
                            points = skin != null ? skin.Select(bone.InverseTransformPoint).ToArray() : new[] { center },
                        };
                    }
                }
                k++;
            }
            if (!HasWebs) Debug.LogWarning($"[WebThrust] No hind webs found under '{name}'.");
        }

        // after the limb IK and the flippers' turn (AfterLimbIK, 370)
        private void LateUpdate()
        {
            bool routeOwned = track != null && track.JumpActive;
            float wetResume = routeOwned ? track.JumpWaterWeight : 1f;
            if (wetResume <= 0f)
            {
                DiscardMotion();
                return;
            }
            float dt = Time.deltaTime + unread;
            if (body == null || dt <= 0f) return;
            if (dt < shortestFrame)
            {
                unread = dt;
                return;
            }
            unread = 0f;
            Vector3 heading = Vector3.ProjectOnPlane(body.rotation * Vector3.forward, Vector3.up).normalized;
            var root = body.transform;
            Vector3 pivot = root.position, facing = Vector3.ProjectOnPlane(root.forward, Vector3.up).normalized;
            // where each web would be had the body only travelled since last frame, not swung round
            Quaternion swing = sweptByTurn || previousHeading == Vector3.zero ? Quaternion.identity : Quaternion.FromToRotation(previousHeading, facing);
            // diving, the body glides up and down its way through the depth, the webs trailing along it behind: that is
            // no stroke of theirs through the water; nor, held to the path (PathRider.Held), the way it is carried up and
            // down and across its heading, as far as it is held
            float diving = controls != null && controls.isActiveAndEnabled ? controls.DivePath.Weight : 0f;
            float lying = track != null && track.isActiveAndEnabled ? track.Held : 0f;
            float trailing = track != null && track.isActiveAndEnabled ? track.HipsOnManeuver : 0f;
            PathPoint hip = default;
            bool onRibbon = track != null && track.FollowingCurve;
            bool hasHipStation = onRibbon && track.TryHipSweep(0f, out hip, out _);
            float legacyDiveShare = hasHipStation ? 0f : diving;
            float ribbon = onRibbon ? Mathf.Max(Mathf.Max(track.ProneRibbonPose, hasHipStation ? diving : 0f), track.BackstrokeWeight) : 0f;
            float hipsLying = Mathf.Max(Mathf.Max(lying, trailing), ribbon);
            Vector3 moved = pivot - previousPivot, across = Vector3.ProjectOnPlane(moved, Vector3.up) - heading * Vector3.Dot(moved, heading);
            Vector3 glide = Vector3.up * (Mathf.Max(diving, lying) * moved.y) + lying * across;
            // standing up in the water and lying back down (Periscope), the hips swing down under the chest and back
            // up, carrying the legs round with them: no stroke of theirs either, as far as the hips' own turn and travel
            // below, held to the path as they roll over, do not carry them round already
            float raised = periscope != null && periscope.isActiveAndEnabled ? periscope.Raised : 0f;
            Quaternion stand = Quaternion.AngleAxis((previousRaised - raised) * (1f - hipsLying), root.right);
            Vector3 hang = chest != null ? chest.position : pivot;
            // rolling over, the hips turn round the body's length, carrying the legs round with them, and as far as the
            // body is held to the path or the hips still swim a maneuver's way after it (PathRider.HipsOnManeuver),
            // every way it turns them and wherever it takes them off the body's middle: none of it a stroke; nor, as far
            // as the body is on its way through the depth and the hips are past any maneuver's way, the way's bends
            // taking the hips round after the chest, over the crest, down the plunge and up the rise, pitching them with
            // its slope where they are and drawing them in, up and down off the chest, which would whip the webs through
            // the water the faster the faster the body swims on: the strokes, the wave and the turns are still their own
            // Only the legacy depth track needs a separate projection. With a
            // ribbon station, the actual hip transform is the carry instead.
            var dive = legacyDiveShare > 1e-3f ? controls.DivePath : null;
            lead = Vector3.Dot(pivot - body.position, heading);
            float alongHips = dive != null && hips != null && chest != null ? Vector3.Dot(hips.position - chest.position, heading) : 0f;
            Vector3 wayOff = dive != null ? alongHips * heading + Vector3.up * (dive.Height(alongHips + lead) - dive.Height(lead)) : Vector3.zero;
            Vector3 hipsWay = dive != null ? (heading + Vector3.up * dive.Slope(alongHips + lead)).normalized : Vector3.zero;
            Vector3 hipsOff = hips != null ? hips.position - pivot : Vector3.zero;
            bool carryDepth = dive != null && previousHipsWay != Vector3.zero;
            Vector3 depthCarry = carryDepth ? legacyDiveShare * (wayOff - swing * previousWayOff) : Vector3.zero;
            Vector3 carried = Vector3.Lerp(depthCarry, hipsOff - swing * previousHipsOff, hipsLying);
            Quaternion bent = carryDepth ? Quaternion.Slerp(Quaternion.identity,
                Quaternion.FromToRotation(swing * previousHipsWay, hipsWay), legacyDiveShare * (1f - trailing)) : Quaternion.identity;
            Quaternion turned = hips != null ? hips.rotation * Quaternion.Inverse(previousHips) : Quaternion.identity;
            // The ribbon hips carry the foot in world space. Root yaw was applied above, so only
            // the residual hip turn belongs here; otherwise a sharp turn is counted as a kick.
            Quaternion hipTurn = Quaternion.Slerp(turned, turned * Quaternion.Inverse(swing), ribbon);
            Quaternion roll = bent * Quaternion.Slerp(Twist(turned, heading), hipTurn, hipsLying);
            Vector3 rollAbout = hips != null ? hips.position : pivot;
            float wave = animator != null && animator.isActiveAndEnabled ? animator.Fluke : 0f;
            float lifting = heave * (1f - (track != null && track.isActiveAndEnabled ? Mathf.Max(track.Weight, track.Held) : wave)) * (1f - ribbon);
            float standing = periscope != null && periscope.isActiveAndEnabled ? periscope.Weight : 0f;
            float cruiseShare = routeOwned || controls == null ? 0f : onRibbon
                ? track.ProneRibbonPose : controls.SurfaceProneCruise ? 1f : 0f;
            cruisePushBlend = Mathf.MoveTowards(cruisePushBlend, cruiseShare, dt / 0.15f);
            // The short phase-set kick sheds flow around its edges at high sweep
            // speeds. Keep the higher speed limit and boost for the legacy hinge.
            float set = PhaseSet;
            float setFlowLimit = (controls != null ? controls.BodyLength : 0.4f) * 3.4f;
            float flowLimit = Mathf.Lerp(maxWebSpeed, Mathf.Min(maxWebSpeed, setFlowLimit), set);
            float kickGain = Mathf.Lerp(1f, Mathf.Max(1f, surfacePronePush), cruisePushBlend * (1f - set));
            float back = onRibbon ? track.BackstrokeWeight : 0f;
            kickGain = Mathf.Lerp(kickGain, Mathf.Max(1f, backstrokePush), back);
            Quaternion carryTurn = roll * stand * swing;
            Vector3 total = Vector3.zero;
            foreach (var w in webs)
            {
                if (w == null || w.bone == null) continue;
                w.wet = Wet(w);
                Vector3 p = w.bone.TransformPoint(w.centerLocal);
                Vector3 n = w.bone.TransformDirection(w.normalLocal).normalized;
                Vector3 from = previousPivot + swing * (w.previous - previousPivot) + glide + carried;
                from = hang + stand * (from - hang);
                from = rollAbout + roll * (from - rollAbout);
                Vector3 ankle = w.ankle != null ? w.ankle.position : p;
                // In the authored kick, setting or feathering the sole redirects
                // the flow; rotating the toe fan alone is not a backward stroke.
                Vector3 sweep = p - from + set * ((ankle - p) - carryTurn * (w.previousAnkle - w.previous));
                Vector3 v = w.frames > 0 ? Vector3.ClampMagnitude(sweep / dt, maxWebSpeed) : Vector3.zero;
                float spread = animator != null && animator.isActiveAndEnabled ? Mathf.Max(0f, animator.FlipperState(w.limb).z) : 1f;
                if (spread <= 0f) spread = 1f;
                float span = w.dtLast;
                Vector3 f = w.frames > 1 ? Push(w, v, n, dt, flowLimit) : Vector3.zero;
                if (w.frames == 0)
                {
                    w.normalBefore = w.normalLast = n;
                    w.spreadLast = spread;
                    w.wetLast = w.wet;
                }
                else
                {
                    if (w.frames == 1) w.velocityLast = v;
                    w.velocityBefore = w.velocityLast;
                    w.dtBefore = w.frames == 1 ? dt : w.dtLast;
                    w.velocityLast = v;
                    w.dtLast = dt;
                }
                w.normalEarlier = w.normalBefore;
                w.normalBefore = w.normalLast;
                w.normalLast = n;
                w.spreadBefore = w.spreadLast;
                w.spreadLast = spread;
                w.wetBefore = w.wetLast;
                w.wetLast = w.wet;
                w.previous = p;
                w.previousAnkle = ankle;
                w.frames = Mathf.Min(w.frames + 1, 3);
                Vector3 way = hasHipStation ? Vector3.Slerp(heading, hip.Ahead, Mathf.Max(diving, back)) : Way(w, heading);
                w.push = wetResume * Vector3.Dot(f, way);
                if (w.push > 0f) w.push *= kickGain;
                // A feathering web lets the flow slip during its recovery. Keep
                // hull resistance in WaterDrag rather than braking a second time
                // with the whole sole as it rolls into the next catch.
                else w.push *= 1f - 0.93f * set;
                w.lift = wetResume * f.y;
                total += span * (1f - standing) * (heading * w.push + Vector3.up * (lifting * w.lift));
            }
            if (wave > 0f)
                total += dt * heading * (wetResume * wavePush * wave * animator.FlukeDrive
                    * (1f + waveSurge * Mathf.Cos(2f * Mathf.PI * (animator.FlukePhase - wavePushAt))));
            previousPivot = pivot;
            previousHeading = facing;
            previousRaised = raised;
            previousHipsOff = hipsOff;
            previousWayOff = wayOff;
            previousHipsWay = hipsWay;
            if (hips != null) previousHips = hips.rotation;
            // During a jump this is telemetry only. PathRider reads fixed-step stroke intent
            // for curve pace; no render-sampled impulse is applied or carried across release.
            if (!routeOwned && (track == null || !track.isActiveAndEnabled || !track.Maneuvering)) impulse += total;
        }

        // A web's push through the frame before this one (N), now this one shows where it went on to. The water pushes
        // back against the face's motion: |v|^2 (slicePush sin cos + waterPush sin^2) of its slant, on the share of the
        // web under the surface, all the way through the frame (sampleTime): its velocity a parabola through the frame
        // that keeps its mean there and the mean through the frame either side (v, this frame's), its face turning a
        // curve through its faces at the ends of the frames about it (n, this frame's).
        private Vector3 Push(Web w, Vector3 v, Vector3 n, float dt, float flowLimit)
        {
            float run = 0.5f * w.dtBefore + w.dtLast + 0.5f * dt;
            Vector3 slope = (v - w.velocityBefore) * (w.dtLast / run);
            Vector3 bend = ((v - w.velocityLast) / (0.5f * (dt + w.dtLast)) - (w.velocityLast - w.velocityBefore) / (0.5f * (w.dtLast + w.dtBefore))) * (w.dtLast * w.dtLast / run);
            int samples = Mathf.Clamp(Mathf.CeilToInt(w.dtLast / Mathf.Max(1e-4f, sampleTime)), 1, 16);
            Vector3 f = Vector3.zero;
            for (int k = 0; k < samples; k++)
            {
                float u = (k + 0.5f) / samples, s = u - 0.5f;
                Vector3 at = CatmullRom(w.normalEarlier, w.normalBefore, w.normalLast, n, u).normalized;
                Vector3 moving = Vector3.ClampMagnitude(w.velocityLast + slope * s + bend * (s * s - 1f / 12f), flowLimit);
                float face = Vector3.Dot(moving, at), along = (moving - face * at).magnitude;
                float share = Mathf.Lerp(w.spreadBefore, w.spreadLast, u) * Mathf.Lerp(w.wetBefore, w.wetLast, u);
                f -= (waterPush * Mathf.Abs(face) + slicePush * along) * share * face * at;
            }
            return f * (w.area * areaScale / samples);
        }

        private static Vector3 CatmullRom(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float u) =>
            0.5f * (2f * b + (c - a) * u + (2f * a - 5f * b + 4f * c - d) * (u * u) + (3f * (b - c) + d - a) * (u * u * u));

        // the part of a turn about an axis (a unit vector)
        private static Quaternion Twist(Quaternion q, Vector3 axis)
        {
            Vector3 along = Vector3.Project(new Vector3(q.x, q.y, q.z), axis);
            var twist = new Quaternion(along.x, along.y, along.z, q.w);
            float size = Mathf.Sqrt(twist.x * twist.x + twist.y * twist.y + twist.z * twist.z + twist.w * twist.w);
            if (size < 1e-6f) return Quaternion.identity;
            return new Quaternion(twist.x / size, twist.y / size, twist.z / size, twist.w / size);
        }

        // which way a web drives the body on: along the heading; diving, along the body's way down or up at its hip,
        // which the legs pitch with, the body keeping its pace seen from above as the way takes it through the depth
        private Vector3 Way(Web w, Vector3 heading)
        {
            if (controls == null || !controls.isActiveAndEnabled || chest == null || w.hip == null) return heading;
            if (controls.DivePath.Weight <= 0f) return heading;
            return controls.DivePath.Tangent(heading, Vector3.Dot(w.hip.position - chest.position, heading) + lead);
        }

        // the share of the web's skin below the surface
        private float Wet(Web w)
        {
            if (water == null) return 1f;
            int under = 0;
            foreach (var p in w.points)
                if (water.Depth(w.bone.TransformPoint(p)) > 0f) under++;
            return under / (float)w.points.Length;
        }

        private void FixedUpdate()
        {
            if (body == null) return;
            if (track != null && track.JumpActive)
            {
                impulse = Vector3.zero;
                ribbonImpulse = Vector2.zero;
                return;
            }
            // the frames' pushes since the last physics step, each counted once: averaged over the frames and held for
            // the step, one frame's push between steps would count 1.2 times and two frames' 0.6 times at 60 frames a
            // second, and a kick in step with that would push harder or softer every time
            Vector3 force = impulse;
            if (track != null && track.FollowingCurve && controls != null)
            {
                // The last pose measured how hard the webs pushed, not a competing horizontal heading.
                Vector3 heading = Vector3.ProjectOnPlane(body.rotation * Vector3.forward, Vector3.up).normalized;
                Vector3 tangent = controls.RibbonTangent != Vector3.zero ? controls.RibbonTangent : heading;
                // Deliver a short carry of the sampled kick over physics ticks. Otherwise
                // two render samples can dump a whole burst into one tick and none into the next.
                ribbonImpulse += new Vector2(Vector3.Dot(impulse, heading), impulse.y);
                Vector2 deliveredImpulse = ribbonImpulse * (1f - Mathf.Exp(-Time.fixedDeltaTime / 0.065f));
                ribbonImpulse -= deliveredImpulse;
                float paid = LimitPush(deliveredImpulse.x, Mathf.Max(PhaseSet / .9f, controls.DivePath.Weight));
                force = Vector3.up * deliveredImpulse.y + tangent * ((1f - track.RibbonPaceDrive) * paid);
            }
            else
            {
                ribbonImpulse = Vector2.zero;
                if (controls != null && controls.isActiveAndEnabled && controls.DivePath.Weight > 0f)
                {
                    Vector3 heading = Vector3.ProjectOnPlane(body.rotation * Vector3.forward, Vector3.up).normalized;
                    float push = Vector3.Dot(force, heading);
                    force += heading * (LimitPush(push, controls.DivePath.Weight) - push);
                }
            }
            body.AddForce(force, ForceMode.Impulse);
            impulse = Vector3.zero;
        }

        // The surface kick fades out underwater, but its thrust budget still
        // applies. Otherwise steep dives can feed travel back into web thrust.
        private float LimitPush(float push, float weight)
        {
            if (push <= 0f || weight <= 0f) return push;
            float length = controls.BodyLength;
            float pace = Vector3.ProjectOnPlane(body.GetPointVelocity(body.position), Vector3.up).magnitude / length;
            float target = controls.Gears.SpeedBL;
            float room = target > 0f ? Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(.80f * target, 1.09f * target, pace)) : 0f;
            float delivered = Mathf.Min(push, 8f * length * body.mass * Time.fixedDeltaTime * room);
            return Mathf.Lerp(push, delivered, weight);
        }

        internal void DiscardMotion()
        {
            impulse = Vector3.zero;
            ribbonImpulse = Vector2.zero;
            unread = 0f;
            foreach (var web in webs)
            {
                if (web == null) continue;
                web.frames = 0;
                web.push = web.lift = 0f;
                web.wet = web.bone != null ? Wet(web) : 0f;
            }
        }
    }
}
