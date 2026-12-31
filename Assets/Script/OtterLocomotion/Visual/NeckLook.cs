using System;
using System.Linq;
using UnityEngine;

namespace OtterLocomotion
{
    /// <summary>
    /// Turns the neck and head (OtterRig.Neck) toward where the otter is headed, each joint a share of the way, so the
    /// neck bends in an arc. On its front it looks where it goes, as far as the neck reaches. On its back it lifts its
    /// head and curls the neck over toward its chest, looking down at its belly, and turns only a little toward the
    /// heading, keeping it in the corner of its eye. How far the chest has rolled over decides between the two, so the
    /// curl comes and goes with the roll. Round a roll's coil it looks ahead along the way the body swims (PathRider),
    /// up and down too, rather than where it is headed, uncurled however far over it is, so it goes with the coil
    /// rather than against it; from wayLetGo of the roll on it comes round to where it looks off the coil, curled
    /// over by the end onto the back. Stood up in the water (Periscope) it looks as from the chest lying level, so
    /// the head looks out level over the water, most of the bend forward off the upright chest at the head's own joint
    /// with the neck standing up under it, and it is not taken for on its back. In the dolphin wave the head rides the
    /// track the body swims along (PathRider) instead of holding level. On the surface ribbon the entire
    /// neck uses the same three-dimensional route and bank as the spine. On other wave paths the neck pitches to carry the head joint
    /// onto it where it is along the body, and the head pitches to put the nose onto it further on, so the snout
    /// points along the track and bores in nose first as it dips. Going under, its look also hands over from the
    /// pointer to that continuously replanned three-dimensional way; the pointer keeps steering the way's eventual
    /// heading without turning the neck straight across the dive. The neck is set on the chest every frame from the skin's rest shape, so it keeps its
    /// length whatever moved or regrouped the bones before.
    /// </summary>
    // Finish the head before the held target (200) and forelimb IK goals (300).
    [DefaultExecutionOrder(190)]
    [DisallowMultipleComponent]
    public class NeckLook : MonoBehaviour
    {
        [Tooltip("Found on this object when empty.")]
        public OtterControls controls;
        [Tooltip("How far ahead of the neck it looks along the heading (m), when the pointer does not guide it.")]
        public float reach = 1.2f;
        [Tooltip("How quickly the neck follows where it is told to look (1/s).")]
        public float followSpeed = 10f;

        [Header("On the front (deg from the neck's rest line on the chest)")]
        [Tooltip("Most it turns to either side.")]
        public float maxSide = 60f;
        [Tooltip("Most it lifts toward the back.")]
        public float maxUp = 35f;
        [Tooltip("Most it dips toward the belly.")]
        public float maxDown = 35f;

        [Tooltip("Extra head lead toward the pointer, relative to the surface ribbon frame. Zero locks the gaze to the ribbon.")]
        [Range(0f, 35f)] public float surfaceGlance = 23f;

        [Header("On the back")]
        [Tooltip("How far the neck curls over toward the belly (deg): the head ends this much more tucked than at rest.")]
        public float bellyCurl = 125f;
        [Tooltip("Extra curl toward the paws at full backstroke, shared across the neck and head (degrees).")]
        [Range(0f, 46f)] public float backstrokeTuck = 33f;
        [Tooltip("Share of the heading's angle to the side that the curled head turns by.")]
        [Range(0f, 1f)] public float glance = 0.35f;

        [Header("In the dolphin wave")]
        [Tooltip("Found on this object when empty. Without it, or without a Water, the head only looks where it goes in the wave; without it, round a roll's coil too.")]
        public PathRider track;
        [Tooltip("How far above the track the head joint and the nose ride (m): the track runs along the spine, and the head sits higher on the neck.")]
        public float rideHeight = 0.02f;
        [Tooltip("Most the neck pitches up or down to carry the head on the track, and the head from where it looks to put the nose on it, on top of where it looks (deg).")]
        public float maxBob = 40f;
        public float maxTilt = 30f;

        [Header("Along a three-dimensional way")]
        [Tooltip("How far ahead of the chest along the way the body swims (track) the head looks while diving or while that way swings round a roll's coil (m).")]
        public float wayReach = 0.3f;
        [Tooltip("How far through the roll (share) the head starts letting go of the way, to come round to where it looks off the coil, curled over too onto the back, as the roll ends.")]
        [Range(0f, 1f)] public float wayLetGo = 0.5f;

        [Header("Standing up in the water")]
        [Tooltip("Found on this object when empty. Without it the head looks from the chest as it stands.")]
        public Periscope periscope;
        [Tooltip("Share of the bend forward off the upright chest that the neck takes; the head takes the rest at its joint, so the neck stands up under it.")]
        [Range(0f, 1f)] public float neckRaise = 0.3f;

        /// <summary>Where the neck is told to look (world): ahead along the heading, or at the pointer while guided;
        /// diving or round a roll's coil, handed over to the way the body swims.</summary>
        public Vector3 LookPoint { get; private set; }
        /// <summary>How far over on its back the chest is (0 on the front .. 1 on the back), which sets the curl.</summary>
        public float OnBack { get; private set; }

        private Transform chest;
        float brace;
        private FloatingIdle idle;
        private Transform[] joints;
        // each joint at rest, in the chest's space
        private Quaternion[] restRotation;
        private Vector3[] restPosition;
        // Head-following skin samples in metres relative to the head joint.
        internal Vector3[] HeadSurface { get; private set; }
        // where the neck points, in the space of the chest as it would lie level, from its rest line (+Y, along the spine)
        private Quaternion look = Quaternion.identity;
        private Quaternion[] previousWorld, incomingWorld;
        private int incomingId = -1;
        private bool haveWorld;
        // stood up, the turn from the chest's space to that of the chest lying level
        private Quaternion raise = Quaternion.identity;
        // the nose from the head joint at rest, in the chest's space; how far the neck pitches up to carry the head onto
        // the track, and the head from where it looks to put the nose on it (deg)
        private Vector3 noseRest;
        private float bob, tilt;
        private float ribbonPose, previewYaw;
        private float gazeYaw;
        private Quaternion ribbonChest;
        private Quaternion[] ribbonTurns;
        private Quaternion[] ribbonRoute;
        private Vector3[] ribbonAngularRate;
        private float[] ribbonStations;
        private const float RibbonForecastTurnRate = 520f;
        private const float RibbonHandoffTurnAccel = 11000f;
        // Chest bind axes: +Y is ahead, -Z is dorsal. Route frames use +Z and +Y.
        private static readonly Quaternion ChestToRoute = Quaternion.Inverse(Quaternion.LookRotation(Vector3.up, Vector3.back));

        private SkinnedMeshRenderer skin;
        internal float ThroatCompression { get; private set; }
        private int throatFold = -1, savour = -1, chew = -1;

        void SetFace(float eyes, float jaw)
        {
            if (savour >= 0) skin.SetBlendShapeWeight(savour, eyes * 100f);
            if (chew >= 0) skin.SetBlendShapeWeight(chew, jaw * 100f);
        }

        private void OnDisable()
        {
            haveWorld = false;
            incomingId = -1;
            ThroatCompression = 0f;
            if (skin) SetFace(0f, 0f);
            if (skin && throatFold >= 0) skin.SetBlendShapeWeight(throatFold, 0f);
        }

        private void Awake()
        {
            if (controls == null) controls = GetComponent<OtterControls>();
            if (track == null) track = GetComponent<PathRider>();
            if (periscope == null) periscope = GetComponent<Periscope>();
            idle = GetComponent<FloatingIdle>();
            if (track && controls && !TryGetComponent<NeckHandoff>(out _))
                gameObject.AddComponent<NeckHandoff>();
        }

        // the bones are found by name: SpineDecouplerWithShadows and the old neck controller regroup them as they wake
        private void Start()
        {
            chest = OtterRig.FindActiveBone(transform, OtterRig.Chest);
            joints = OtterRig.Neck.Select(n => OtterRig.FindActiveBone(transform, n)).ToArray();
            Transform[] bones = null;
            if (chest != null && !joints.Contains(null))
                foreach (var r in chest.root.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    bones = r.bones;
                    if (r.sharedMesh != null && bones.Contains(chest) && joints.All(bones.Contains)) { skin = r; break; }
                }
            if (skin == null)
            {
                string found = string.Join(", ", OtterRig.Neck.Prepend(OtterRig.Chest).Select(n => $"{n} {(OtterRig.FindActiveBone(transform, n) != null ? "ok" : "missing")}"));
                Debug.LogWarning($"[NeckLook] No skin under '{name}' that the neck's bones all move ({found}).");
                enabled = false;
                return;
            }
            // the bind pose, as the bones may have been posed already when this starts
            throatFold = skin.sharedMesh.GetBlendShapeIndex("ThroatFold");
            savour = skin.sharedMesh.GetBlendShapeIndex("Savour");
            chew = skin.sharedMesh.GetBlendShapeIndex("Chew");
            var bind = skin.sharedMesh.bindposes;
            Matrix4x4 chestBind = bind[Array.IndexOf(bones, chest)];
            restRotation = new Quaternion[joints.Length];
            restPosition = new Vector3[joints.Length];
            for (int i = 0; i < joints.Length; i++)
            {
                Matrix4x4 rest = chestBind * bind[Array.IndexOf(bones, joints[i])].inverse;
                restRotation[i] = rest.rotation;
                restPosition[i] = rest.GetColumn(3);
            }
            // the nose: the point of the head's skin farthest from the chest
            Transform head = joints[joints.Length - 1];
            var headSkin = OtterRig.FollowingVertices(head);
            if (headSkin != null && headSkin.Count > 0)
            {
                var toHead = Quaternion.Inverse(head.rotation);
                HeadSurface = headSkin.Select(p => toHead * (p - head.position)).ToArray();
                Vector3 nose = headSkin.OrderByDescending(p => (p - chest.position).sqrMagnitude).First();
                Matrix4x4 headRest = chestBind * bind[Array.IndexOf(bones, head)].inverse;
                noseRest = headRest.MultiplyPoint3x4(head.InverseTransformPoint(nose)) - restPosition[joints.Length - 1];
            }
            ribbonTurns = new Quaternion[joints.Length];
            previousWorld = new Quaternion[joints.Length];
            incomingWorld = new Quaternion[joints.Length];
            ribbonRoute = new Quaternion[joints.Length];
            ribbonAngularRate = new Vector3[joints.Length];
            ribbonStations = new float[joints.Length];
            float at = chest.TransformVector(restPosition[0]).magnitude;
            for (int i = 0; i < joints.Length - 1; i++)
            {
                float length = chest.TransformVector(restPosition[i + 1] - restPosition[i]).magnitude;
                ribbonStations[i] = at + 0.5f * length;
                at += length;
            }
            ribbonStations[joints.Length - 1] = at;
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (restRotation == null || dt <= 0f) return;

            Vector3 neck = chest.TransformPoint(restPosition[0]);
            // Attend to the hovered item without handing the selection cursor
            // back to the yaw controller. Keep the gaze bounded even astern.
            var selection = controls ? controls.Pickup : null;
            float glance = 0f;
            if (selection && selection.Preview && selection.Hovered >= 0)
            {
                var ray = Vector3.ProjectOnPlane(selection.Position(selection.Hovered) - neck, Vector3.up);
                float sideAngle = Vector3.SignedAngle(transform.forward, ray, Vector3.up);
                glance = Mathf.Clamp(sideAngle * .54f, -32f, 32f) * Mathf.InverseLerp(180f, 155f, Mathf.Abs(sideAngle));
            }
            previewYaw = Mathf.Lerp(previewYaw, glance, 1f - Mathf.Exp(-9f * dt));
            bool ribbon = SampleRibbonNeck(dt);
            float forecast = ribbon ? track.RibbonNeckWeight * (1f - Mathf.Abs(previewYaw) / 42f) : 0f;
            // As the flank turns up, let the neck curl toward the ball. Return
            // to the ribbon preview on the same roll as the torso.
            if (controls && controls.SwimmingToBall)
                forecast *= 1f - controls.Pickup.Focus;
            ribbonPose = Mathf.MoveTowards(ribbonPose, forecast, 8f * dt);
            Vector3 heading = controls != null ? controls.Gears.Heading : transform.forward;
            LookPoint = neck + heading * reach;
            if (controls != null) LookPoint = Vector3.Lerp(LookPoint, controls.Gears.AimPoint, controls.Gears.AimBlend);
            if (controls && controls.SwimmingToBall)
                LookPoint = Vector3.Lerp(neck + controls.Pickup.Heading * reach, controls.FloatBallPosition, controls.Pickup.LookWeight);
            if (Mathf.Abs(previewYaw) > .01f)
                LookPoint = neck + Quaternion.AngleAxis(previewYaw, Vector3.up) * (LookPoint - neck);
            Vector3 toward = Vector3.ProjectOnPlane(LookPoint - neck, Vector3.up);
            if (toward.sqrMagnitude < 1e-4f) toward = heading;
            float coiling = track != null && track.isActiveAndEnabled
                ? track.Coiling * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(wayLetGo, 1f, track.CoilRolled)))
                : 0f;
            float diving = controls != null && controls.DivePath != null ? controls.DivePath.Weight : 0f;
            float pathLook = track != null && track.isActiveAndEnabled ? Mathf.Max(coiling, Mathf.Min(track.Riding, diving)) : 0f;
            if (track != null) pathLook = Mathf.Max(pathLook, track.JumpPose);
            if (pathLook > 0f)
            {
                Vector3 way = track.WayAhead(wayReach) - neck;
                toward = BlendPathLook(toward, way, pathLook);
                LookPoint = Vector3.Lerp(LookPoint, neck + way, pathLook);
            }
            // the chest bone: +Y along the spine toward the head, +Z ventral, +X to the right on the front; stood up, as
            // it would lie level
            Quaternion level = periscope != null && periscope.isActiveAndEnabled ? Quaternion.AngleAxis(Mathf.Max(0f, periscope.Raised), transform.right) * chest.rotation : chest.rotation;
            Vector3 t = Quaternion.Inverse(level) * toward.normalized;
            float side = Mathf.Atan2(t.x, t.y) * Mathf.Rad2Deg;
            float dip = Mathf.Atan2(t.z, new Vector2(t.x, t.y).magnitude) * Mathf.Rad2Deg;

            OnBack = Mathf.SmoothStep(0f, 1f, 0.5f + 0.5f * Vector3.Dot(level * Vector3.forward, Vector3.up));
            Vector3 front = Direction(Mathf.Clamp(side, -maxSide, maxSide), Mathf.Clamp(dip, -maxUp, maxDown));
            // Follow the pelvis's eased backstroke entry. Cross-fade into the
            // deeper resting curl so the two never stack when paddling stops.
            float tuck = track != null && track.isActiveAndEnabled ? backstrokeTuck * track.BackstrokePose : 0f;
            if (idle != null && idle.isActiveAndEnabled)
                tuck = Mathf.Lerp(tuck, 46f, idle.PoseWeight) + idle.HeadBreath;
            // Keep the anatomical curl axis when looking back along the spine.
            // Recovering a rotation from the near-antipodal direction alone
            // turns a small sideways glance into a large axial twist.
            Quaternion back = Quaternion.AngleAxis(bellyCurl + tuck, Vector3.right)
                * Quaternion.AngleAxis(-Mathf.Clamp(glance * side, -maxSide, maxSide), Vector3.forward);
            Quaternion gaze = Quaternion.Slerp(Quaternion.FromToRotation(Vector3.up, front), back, OnBack * (1f - coiling));
            look = Quaternion.Slerp(look, gaze, 1f - Mathf.Exp(-followSpeed * dt));

            // Keep the neck upright under a high reach. The head joint still
            // looks forward, leaving room for both paws to lift the stone.
            float support = controls && controls.Pickup ? controls.Pickup.HighReach * controls.LookoutWeight : 0f;
            brace = Mathf.MoveTowards(brace, support, 5f * dt);
            raise = Quaternion.Inverse(chest.rotation) * level;
            Quaternion full = raise * look;
            if (idle != null && idle.NoticeWeight > 0f)
            {
                // Yaw the finished curl. Feeding a side angle into FromToRotation's
                // near-backward target can turn a small glance into a large head twist.
                float yaw = idle.GlanceYaw(chest.rotation * (full * Vector3.up), dt);
                full = Quaternion.AngleAxis(yaw, Quaternion.Inverse(chest.rotation) * Vector3.up) * full;
            }
            Quaternion head = full;
            // The air-seeking correction is for surface breathing. While diving
            // it must not turn the neck away from the sampled route.
            float wave = (track != null && track.isActiveAndEnabled ? track.Riding : 0f)
                * (1f - Mathf.SmoothStep(0f, 1f, diving));
            if (ribbonPose < 1f && wave > 1e-3f && noseRest != Vector3.zero)
            {
                // Newton steps on each, from where they were last frame
                for (int k = 0; k < 2; k++)
                {
                    float h = HeadOff(Pitched(full, bob)), slope = HeadOff(Pitched(full, bob + 1f)) - h;
                    if (slope > 1e-5f) bob = Mathf.Clamp(bob - h / slope, -maxBob, maxBob);
                }
                for (int k = 0; k < 2; k++)
                {
                    float h = NoseOff(Pitched(full, bob), Pitched(full, tilt)), slope = NoseOff(Pitched(full, bob), Pitched(full, tilt + 1f)) - h;
                    if (slope > 1e-5f) tilt = Mathf.Clamp(tilt - h / slope, -maxTilt, maxTilt);
                }
                head = Pitched(full, wave * tilt);
                full = Pitched(full, wave * bob);
            }
            else bob = tilt = 0f;
            // The throat is wider than the radius of a tightly curled neck.
            // Let its centreline travel forward as it folds, in chest bind
            // units. Ease off before rejoining a sampled trajectory.
            float fold = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(42f, 123f,
                Vector3.Angle(Vector3.up, full * Vector3.up)));
            float neckSlide = (restPosition[joints.Length - 1] - restPosition[0]).magnitude
                * fold * Mathf.Lerp(.67f, 1f, OnBack) * (1f - ribbonPose) * (1f - wave) * (1f - coiling);
            // A new ribbon replaces the roll's chest frame. Interpolate from
            // the outgoing world pose, never re-evaluate it against the new
            // path's draft or the rapidly changing chest-local breathing IK.
            bool available = haveWorld && controls != null && !controls.SwimmingToBall && track != null;
            // Physics can relinquish the completed roll before the first
            // stroke owns a preview. No intervening pose belongs to free float.
            bool awaitingStroke = available && track.CanJoinProneRibbon && !controls.RibbonSteering &&
                (controls.CanSteerProneSwim || controls.CanSteerDolphinSwim);
            // The basic entry may already be complete while landing still
            // owns most of the neck. Release the held gaze on the same blend
            // as the forecast, so an early turn cannot snap back to the aim.
            bool joining = available && controls.RibbonSteering && track.RibbonNeckWeight < 1f && ribbonPose < 1f;
            if (joining && incomingId != controls.RibbonEntryId)
            {
                incomingId = controls.RibbonEntryId;
                Array.Copy(previousWorld, incomingWorld, joints.Length);
            }
            Quaternion toChest = Quaternion.Inverse(chest.rotation);
            var meal = selection ? selection.Meal : default;
            SetFace(meal.squint, meal.jaw);
            // Keep both food contacts. During the lift the meal already
            // supplies the downward glance, so don't double the neck curl.
            float nod = meal.nod + (selection ? 14f * selection.ChestGlance * (1f - meal.lift) : 0f);
            Quaternion before = Quaternion.identity;
            float chinTuck = 0f;
            Vector3 at = restPosition[0];
            for (int i = 0; i < joints.Length; i++)
            {
                if (i > 0) at += before * (restPosition[i] - restPosition[i - 1]);
                Quaternion turn = i == joints.Length - 1 ? head : Neck(full, (i + 1f) / joints.Length);
                if (awaitingStroke) turn = toChest * previousWorld[i];
                else if (joining) turn = toChest * incomingWorld[i];
                if (ribbonPose > 0f) turn = Quaternion.Slerp(turn, ribbonTurns[i], ribbonPose);
                // Keep additive nods out of the next stroke's starting frame.
                previousWorld[i] = chest.rotation * turn;
                // Add a local nod to the solved neck, including a live swim
                // ribbon. Let the upper neck do most of the tilt.
                if (nod != 0f || meal.tilt != 0f)
                {
                    float share = (i + 1f) / joints.Length;
                    turn *= Quaternion.AngleAxis(nod * share, Vector3.right)
                        * Quaternion.AngleAxis(meal.tilt * share * share, Vector3.up);
                }
                float portion = (float)i / (joints.Length - 1);
                Vector3 cushion = Vector3.up * (.06f + .63f * portion)
                    + Vector3.forward * (.135f * portion);
                joints[i].SetPositionAndRotation(chest.TransformPoint(at + cushion * neckSlide),
                    chest.rotation * turn * restRotation[i]);
                if (i == joints.Length - 1)
                    chinTuck = (Quaternion.Inverse(before) * (turn * Vector3.up)).z;
                before = turn;
            }
            haveWorld = true;
            // Use the final neck pose, including breathing and path handoff.
            // Project onto the ventral axis so yaw alone cannot bunch the bib.
            if (throatFold >= 0)
            {
                Vector3 axis = before * Vector3.up;
                float bend = Vector3.Angle(Vector3.up, axis);
                float ventral = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, .55f, axis.z));
                // Looking out can concentrate almost all the bend at the
                // skull. Support the bib as the chin approaches the neck,
                // even when the whole neck is only moderately curved.
                float curl = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(32f, 134f, bend));
                float localFold = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.70f, .90f, chinTuck));
                ThroatCompression = ventral * Mathf.Lerp(curl, 1f, .4f * localFold);
                skin.SetBlendShapeWeight(throatFold, 100f * ThroatCompression);
            }
            if (ribbonPose > 0f)
                LookPoint = Vector3.Lerp(LookPoint, joints[joints.Length - 1].position +
                    chest.rotation * before * Vector3.up * wayReach, ribbonPose);
        }

        private bool SampleRibbonNeck(float dt)
        {
            if (track == null || !track.isActiveAndEnabled) return false;
            int headIndex = joints.Length - 1;
            if (!track.TryRibbonFrame(ribbonStations[headIndex], out Quaternion headFrame)) return false;
            Vector3 aim = controls != null ? controls.SurfaceAim : Vector3.zero;
            Vector3 ahead = Vector3.ProjectOnPlane(headFrame * Vector3.forward, Vector3.up);
            float residual = aim != Vector3.zero && ahead.sqrMagnitude > 1e-6f
                ? Vector3.SignedAngle(ahead, aim, Vector3.up) : 0f;
            // Near directly behind, the same side lock as the path prevents +180/-180 gaze flips.
            if (controls != null && Mathf.Abs(residual) > 135f && Mathf.Abs(controls.RibbonSteeringError) > 90f)
                residual = Mathf.Abs(residual) * Mathf.Sign(controls.RibbonSteeringError);
            gazeYaw = Mathf.Lerp(gazeYaw, Mathf.Clamp(residual, -surfaceGlance, surfaceGlance), 1f - Mathf.Exp(-9f * dt));
            Quaternion toChest = Quaternion.Inverse(chest.rotation);
            float handoff = track.SurfaceNeckHandoff;
            float follow = 1f - Mathf.Exp(-24f * dt);
            for (int i = 0; i < joints.Length; i++)
            {
                Quaternion frame = headFrame;
                if (i != headIndex && !track.TryRibbonFrame(ribbonStations[i], out frame)) return false;
                // Each segment uses the frame halfway along it. Rotate the bind-pose
                // offsets instead of stretching the bones onto individual path samples.
                // Smooth changes to the untravelled forecast, separately from the gaze.
                ribbonRoute[i] = ribbonPose > 0f
                    ? Quaternion.Slerp(ribbonRoute[i], frame, follow) : frame;
                float glanceShare = i == headIndex ? 1f : 0.3f * i / Mathf.Max(1, headIndex - 1);
                Quaternion world = ribbonRoute[i] * Quaternion.AngleAxis(gazeYaw * glanceShare, Vector3.up) * ChestToRoute;
                // A mouse reversal can change the untraversed preview at once. Bound only
                // that catch-up in world space, so steady turns do not pick up a second lag.
                if (ribbonPose > 0f)
                {
                    Quaternion before = ribbonChest * ribbonTurns[i];
                    world = Quaternion.RotateTowards(before, world, RibbonForecastTurnRate * dt);
                    (world * Quaternion.Inverse(before)).ToAngleAxis(out float angle, out Vector3 axis);
                    Vector3 rate = axis * (Mathf.DeltaAngle(0f, angle) / dt);
                    // A simultaneous pointer reversal and wave exit can reverse
                    // the neck's angular velocity abruptly despite the speed cap.
                    // Carry that velocity briefly without narrowing the gaze.
                    if (handoff > 0f)
                    {
                        rate = Vector3.Lerp(rate, Vector3.MoveTowards(ribbonAngularRate[i], rate, RibbonHandoffTurnAccel * dt), handoff);
                        world = Quaternion.AngleAxis(rate.magnitude * dt, rate) * before;
                    }
                    ribbonAngularRate[i] = rate;
                }
                else ribbonAngularRate[i] = Vector3.zero;
                ribbonTurns[i] = toChest * world;
            }
            ribbonChest = chest.rotation;
            return true;
        }

        // The neck's turn pitched up toward the back by deg, about the chest's side axis (+X; +Z is ventral)
        private static Quaternion Pitched(Quaternion full, float deg) => Quaternion.AngleAxis(-deg, Vector3.right) * full;

        // A neck joint's turn, its share of the neck's turn full; of the bend off the upright chest, only neckRaise of
        // its share
        private Quaternion Neck(Quaternion full, float share) =>
            Quaternion.Slerp(Quaternion.identity, raise, neckRaise * (1f - brace) * share) * Quaternion.Slerp(Quaternion.identity, Quaternion.Inverse(raise) * full, share);

        // Where the head joint would be, in the chest's space, with the neck turned by full, each joint its share as
        // LateUpdate sets them
        private Vector3 HeadAt(Quaternion full)
        {
            Vector3 at = restPosition[0];
            for (int i = 1; i < joints.Length; i++)
                at += Neck(full, (float)i / joints.Length) * (restPosition[i] - restPosition[i - 1]);
            return at;
        }

        // How high the head joint, and the nose with the head turned by head, would be above where they ride on the track (m)
        private float HeadOff(Quaternion full) => OffTrack(chest.TransformPoint(HeadAt(full)));
        private float NoseOff(Quaternion full, Quaternion head) => OffTrack(chest.TransformPoint(HeadAt(full) + head * noseRest));
        private float OffTrack(Vector3 point) => point.y - track.TrackWorldY(point) - rideHeight;

        /// <summary>Hands a pointer look over to the swim path without discarding either direction during the handoff.</summary>
        public static Vector3 BlendPathLook(Vector3 pointer, Vector3 way, float weight)
        {
            if (pointer.sqrMagnitude < 1e-8f) pointer = way.sqrMagnitude > 1e-8f ? way : Vector3.forward;
            if (way.sqrMagnitude < 1e-8f) return pointer.normalized;
            return Vector3.Slerp(pointer.normalized, way.normalized, Mathf.Clamp01(weight)).normalized;
        }

        // A direction in the chest's space from angles off the spine (+Y): to the right (+X) and toward the belly (+Z).
        private static Vector3 Direction(float side, float dip)
        {
            float s = side * Mathf.Deg2Rad, d = dip * Mathf.Deg2Rad;
            return new Vector3(Mathf.Cos(d) * Mathf.Sin(s), Mathf.Cos(d) * Mathf.Cos(s), Mathf.Sin(d));
        }
    }
}
