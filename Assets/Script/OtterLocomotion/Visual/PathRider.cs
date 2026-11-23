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
    /// middle height there and its wave across the way the middle goes (as far as the fluke is on, coming on and dying
    /// away over a stretch swum, standing in the water), the whole path carried along with the
    /// chest when the body slides sideways. Behind the chest each joint lies on the path a
    /// segment's length from the one ahead of it, as far off the path as it is off the body's line at rest, so the
    /// body passes through the crests and troughs the chest swam, round the curve of a turn, over the dive's crest as the chest plunges; that pose is the spine's base
    /// (SpineComposer.SetBase), each part of it as far as the body was on the track where the chest swam the place it
    /// lies, so it lets go of a bend only as it swims past. Well into the track the other providers' turns of the spine
    /// (the aim's and SpineKickSway's) give way, as does the chain's smoothing, and both give way standing up in the
    /// water too (Periscope). The head (NeckLook) rides the track ahead and the tail (TailRudder) the path behind the
    /// hips. The hips go over a crest at a set point of the fluke's beat.
    /// </summary>
    [DefaultExecutionOrder(910)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    public class PathRider : MonoBehaviour
    {
        [Tooltip("Found on this object when empty.")]
        public LimbStrokeAnimator animator;
        [Tooltip("Found in the scene when empty.")]
        public SpineComposer composer;
        [Tooltip("The track's middle height above the water's surface along the spine (m): below it, so the back breaks the surface over the crests and goes under in the troughs; and how far it rises and falls about that (m).")]
        public float middle = -0.035f;
        public float rise = 0.05f;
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
        [Tooltip("How soon (s) the wave standing in the water is drawn onto the fluke's beat while the beat keeps up with the swim.")]
        public float waveCatchUp = 0.25f;
        [Tooltip("How far (strides) the chest swims while its wave comes on or dies away with the fluke.")]
        public float waveRamp = 0.5f;

        private OtterLocomotionBrain brain;
        private DivePath dive;
        private Buoyancy buoyancy;
        private Rigidbody body;
        private Water water;
        private Periscope periscope;
        private SwimPath path;
        private bool recording;
        // the wave's phase at the chest (cycles), and how much of it the chest swims
        private float wavePhase, waveSize;
        private Vector3 lastPosition, lastShown, going = Vector3.forward;
        // the track's middle line where the chest is, which the wave rises and falls about across the way it goes
        private Vector3 centre;
        private Quaternion centreFrame = Quaternion.identity;
        private float laid;
        // the spine's shadows, hips (0) to chest; each one's segment from the joint ahead of it at rest, in the shadows'
        // root space, and that segment's frame (along it toward the chest, the back up) turned back; how far each joint
        // is off the body's line through the chest at rest, in the body's frame; the body's frame at rest in root space;
        // and how far behind the chest the hips are (m)
        private Transform[] shadows;
        private Vector3[] restSegment, restOff;
        private Quaternion[] restSegmentFrame;
        private Quaternion restBody;
        private float hipsAlong;
        // where along the path each joint lies (m from the chest; behind it, so negative)
        private float[] laidAt = new float[0];
        private float restFlexibility, restDamping;
        // the other providers that turn the spine, and their weights
        private ExpSpinePoseProviderBase[] steering = new ExpSpinePoseProviderBase[0];
        private float[] steeringWeight = new float[0];

        /// <summary>How far the body has gone over to swimming along the track (0..1): the dolphin wave's or the dive's.</summary>
        public float Weight => shadows != null && animator != null && animator.isActiveAndEnabled ? Mathf.Max(animator.Fluke, Diving) : 0f;

        /// <summary>The track's length from crest to crest (m).</summary>
        public float Stride => brain.rhythmSettings.dolphinStrideBL * Mathf.Max(0.1f, brain.Parameters.bodyLength);

        /// <summary>The way the chest has come and is going.</summary>
        public SwimPath Path => path;

        /// <summary>The most that any of the body, the tail too, still lies along the way the chest came (0..1): the
        /// track's weight where the chest swam it, the body letting go of it only as it swims past.</summary>
        public float Laid => laid;

        /// <summary>How high above the water's surface the track runs (m) where a point is along the body, now.</summary>
        public float Height(Vector3 point) =>
            middle + Track(Vector3.Dot(point - shadows[shadows.Length - 1].position, Heading) + Lead, wavePhase);

        /// <summary>How far the way the hips came rises above the line straight back from them along their slope (m)
        /// where a point is behind them, as far as the hips lie along it: what trails straight back from the hips lies
        /// on the way they came once lifted by this much.</summary>
        public float AboveHipsLine(Vector3 point)
        {
            if (laid <= 0f || path == null) return 0f;
            Vector3 heading = Heading;
            PathPoint hips = path.Sample(laidAt[0]);
            float w = hips.weight;
            float behind = Vector3.Dot(point - shadows[0].position, heading);
            if (behind >= 0f) return 0f;
            Vector3 hipsWay = hips.Ahead;
            float slope = hipsWay.y / Mathf.Max(1e-4f, Flat(hipsWay).magnitude);
            // the point on the way back from the hips as far behind them along the body
            float near = laidAt[0], far = laidAt[0] + 3f * behind - 0.05f, y = hips.position.y;
            for (int k = 0; k < 14; k++)
            {
                float mid = 0.5f * (near + far);
                PathPoint p = path.Sample(mid);
                y = p.position.y;
                if (Vector3.Dot(p.position - hips.position, heading) > behind) near = mid;
                else far = mid;
            }
            return w * (y - hips.position.y - slope * behind);
        }

        private Vector3 Heading => Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;

        // how far ahead the body is shown of where the physics has it (m), the dive's way and the wave being the physics'
        private float Lead => Vector3.Dot(Flat(transform.position - body.position), Heading);

        private float Diving => dive != null ? dive.Weight : 0f;

        // the wave's share of the track: all of it on the surface, as far as the fluke is in under water
        private float WaveShare
        {
            get
            {
                float w = Mathf.Max(animator.Fluke, Diving);
                return w > 1e-4f ? animator.Fluke / w : 1f;
            }
        }

        // the track's phase at the chest (cycles): the hips, behind it, on a crest at hipsCrest
        private float Phase(float time) => animator.FlukePhaseAt(time) - hipsCrest - hipsAlong / Stride;

        // how far above its middle the track runs at a place along the body (m ahead of the chest), at a phase: the
        // dive's way and the wave about it
        private float Track(float along, float phase) => (dive != null ? dive.Height(along) : 0f) + WaveShare * Wave(along, phase);

        private float Wave(float along, float phase) => rise * Mathf.Cos(2f * Mathf.PI * (phase + along / Stride));

        private void Awake()
        {
            if (animator == null) animator = GetComponent<LimbStrokeAnimator>();
            if (composer == null)
                composer = FindObjectsByType<SpineComposer>(FindObjectsSortMode.None).FirstOrDefault(c => c.isActiveAndEnabled);
            body = GetComponent<Rigidbody>();
            buoyancy = GetComponent<Buoyancy>();
            periscope = GetComponent<Periscope>();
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
            int n = shadows.Length;
            Transform root = shadows[0].parent;
            restBody = Quaternion.LookRotation(root.InverseTransformDirection(Heading), root.InverseTransformDirection(Vector3.up));
            Vector3 line = restBody * Vector3.forward, up = restBody * Vector3.up;
            restSegment = new Vector3[n];
            restSegmentFrame = new Quaternion[n];
            restOff = new Vector3[n];
            laidAt = new float[n];
            // the composer sets each shadow off the one ahead by its segment turned with that one, which it may have done already
            Vector3 fromChest = Vector3.zero;
            for (int i = n - 2; i >= 0; i--)
            {
                restSegment[i] = Quaternion.Inverse(shadows[i + 1].rotation) * (shadows[i].position - shadows[i + 1].position);
                restSegmentFrame[i] = Quaternion.Inverse(Quaternion.LookRotation(-restSegment[i], up));
                fromChest += restSegment[i];
                restOff[i] = Quaternion.Inverse(restBody) * (fromChest - line * Vector3.Dot(fromChest, line));
            }
            hipsAlong = Vector3.Dot(fromChest, line);
            restFlexibility = composer.flexibility;
            restDamping = composer.dampingHalfLife;
            steering = composer.providers.OfType<ExpShadowAimProvider>().Cast<ExpSpinePoseProviderBase>()
                .Append(GetComponent<SpineKickSway>()).Where(p => p != null).Distinct().ToArray();
            steeringWeight = steering.Select(p => p.globalWeight).ToArray();
        }

        private void OnDisable()
        {
            recording = false;
            if (shadows == null) return;
            composer.flexibility = restFlexibility;
            composer.dampingHalfLife = restDamping;
            composer.ClearBase();
            for (int s = 0; s < steering.Length; s++)
                if (steering[s] != null) steering[s].globalWeight = steeringWeight[s];
        }

        // the spine along the path, before the composer lays it in its LateUpdate
        private void Update()
        {
            if (shadows == null) return;
            float w = Weight, standing = periscope != null && periscope.isActiveAndEnabled ? periscope.Weight : 0f;
            composer.flexibility = Mathf.Lerp(restFlexibility, waveFlexibility, Mathf.Max(w, standing));
            composer.dampingHalfLife = Mathf.Lerp(restDamping, waveDamping, Mathf.Max(w, standing));
            float giveWay = Mathf.Max(Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.5f, 1f, w)), standing);
            for (int s = 0; s < steering.Length; s++)
                if (steering[s] != null) steering[s].globalWeight = steeringWeight[s] * (1f - giveWay);
            Record(w);
            laid = path.Present.weight;
            for (int i = 0; i < path.Past.Count; i++) laid = Mathf.Max(laid, path.Past[i].weight);
            if (laid <= 1e-3f)
            {
                composer.ClearBase();
                return;
            }
            Lay();
        }

        // the chest's way on: as far as the body is shown to have swum, any way, along the way the body faces, to the
        // track's height where it is shown, the wave as far as the fluke is on, coming on and dying away over waveRamp
        // swum; so a bend it swam lets go however it
        // goes on. The dive's way and the wave go on in the physics' steps, as far as the body swam then, and are read
        // as far ahead of that as the body is shown. Only sideways with the chest while it goes nowhere, and afresh
        // after a jump. The wave stands in the water, its phase on by a stride's cycle each stride swum, drawn onto the
        // beat's as long as the beat keeps up with the swim, by no more than a quarter of the way swum so the wave's
        // length holds; and the beat's own while the body is off the track
        private void Record(float w)
        {
            Vector3 chest = shadows[shadows.Length - 1].position, shown = transform.position;
            Vector3 moved = Flat(body.position - lastPosition), went = Flat(shown - lastShown);
            lastPosition = body.position;
            lastShown = shown;
            bool fresh = !recording || moved.magnitude > 0.5f || went.magnitude > 0.5f;
            float travel = fresh ? 0f : moved.magnitude / Stride, t = Time.time, dt = Mathf.Max(1e-4f, Time.deltaTime);
            float beat = Mathf.Repeat(animator.FlukePhaseAt(t + 0.01f) - animator.FlukePhaseAt(t), 1f) / 0.01f;
            float slip = Mathf.Abs(Mathf.Log(Mathf.Max(1e-3f, beat * Stride) / Mathf.Max(1e-3f, Vector3.Dot(Flat(body.velocity), Heading))));
            float behind = Mathf.Repeat(Phase(t) - wavePhase - travel + 0.5f, 1f) - 0.5f;
            float pull = Mathf.Clamp(Mathf.InverseLerp(0.4f, 0.2f, slip) * behind * (1f - Mathf.Exp(-dt / waveCatchUp)), -0.25f * travel, 0.25f * travel);
            wavePhase = w <= 1e-3f || fresh ? Mathf.Repeat(Phase(t), 1f) : Mathf.Repeat(wavePhase + travel + pull, 1f);
            waveSize = w <= 1e-3f || fresh ? animator.Fluke : Mathf.MoveTowards(waveSize, animator.Fluke, travel / Mathf.Max(1e-3f, waveRamp));
            float step = fresh ? 0f : went.magnitude;
            if (!fresh && step <= 1e-6f)
            {
                Vector3 aside = Flat(chest - path.Present.position);
                path.Shift(aside);
                centre += aside;
                return;
            }
            float lead = Lead;
            float height = water.SurfaceY + middle + (dive != null ? dive.Height(lead) : 0f), size = waveSize * Wave(lead, wavePhase);
            if (fresh)
            {
                recording = true;
                going = Heading;
                // the body's length is known only once the brain has run
                float past = pastBL * Mathf.Max(0.1f, brain.Parameters.bodyLength);
                if (path == null || !Mathf.Approximately(path.PastLength, past)) path = new SwimPath(past);
                centre = new Vector3(chest.x, height, chest.z);
                centreFrame = PathPoint.Facing(going, false, Quaternion.identity);
                path.Reset(centre + centreFrame * Vector3.up * size, centreFrame, w);
                return;
            }
            Vector3 onCentre = centre + Heading * step;
            onCentre.y = height;
            if ((onCentre - centre).sqrMagnitude > 1e-10f) centreFrame = PathPoint.Facing(onCentre - centre, false, centreFrame);
            centre = onCentre;
            PathPoint present = path.Present;
            Vector3 next = centre + centreFrame * Vector3.up * size;
            if ((next - present.position).sqrMagnitude > 1e-10f) going = (next - present.position).normalized;
            path.MoveTo(new PathPoint { position = next, frame = PathPoint.Facing(going, false, present.frame), weight = w });
            Vector3 offset = Flat(chest - next);
            path.Shift(offset);
            centre += offset;
        }

        // from the chest back, each joint on the path a segment's length from the one ahead of it, as far off the path
        // as off the body's line at rest; found by halving, the path being as steep as a plunge. The path's frames are
        // rolled about the way on as the body is at the chest, its roll being the providers'. Each segment lies along
        // it as far as the path's weight where it lies
        private void Lay()
        {
            int n = shadows.Length;
            Quaternion fromRoot = shadows[0].parent.rotation, toRoot = Quaternion.Inverse(fromRoot);
            PathPoint present = path.Present;
            Vector3 chest = present.position, ahead = Vector3.zero;
            Vector3 bodyUp = Vector3.ProjectOnPlane(fromRoot * (restBody * Vector3.up), present.Ahead);
            Quaternion roll = bodyUp.sqrMagnitude > 1e-4f
                ? Quaternion.Inverse(present.frame) * Quaternion.LookRotation(present.Ahead, bodyUp)
                : Quaternion.identity;
            float aheadAt = 0f;
            for (int i = n - 2; i >= 0; i--)
            {
                float length = restSegment[i].magnitude, near = aheadAt, far = aheadAt - 3f * length - 0.05f;
                Vector3 at = ahead;
                for (int k = 0; k < 16; k++)
                {
                    float mid = 0.5f * (near + far);
                    PathPoint p = path.Sample(mid);
                    at = toRoot * (p.position - chest + p.frame * (roll * restOff[i]));
                    if ((at - ahead).sqrMagnitude < length * length) near = mid;
                    else far = mid;
                }
                laidAt[i] = 0.5f * (near + far);
                Vector3 joint = ahead + (at - ahead).normalized * length;
                PathPoint along = path.Sample(0.5f * (aheadAt + laidAt[i]));
                Vector3 back = toRoot * (along.frame * (roll * Vector3.up));
                Quaternion turn = Quaternion.LookRotation(ahead - joint, back) * restSegmentFrame[i];
                composer.SetBase(i + 1, Quaternion.Slerp(Quaternion.identity, turn, along.weight));
                ahead = joint;
                aheadAt = laidAt[i];
            }
            // the hips' own bone, which carries the tail and legs, along the path there
            PathPoint hipsAt = path.Sample(laidAt[0]);
            Quaternion hips = toRoot * hipsAt.frame * roll * Quaternion.Inverse(restBody);
            composer.SetBase(0, Quaternion.Slerp(Quaternion.identity, hips, hipsAt.weight));
        }

        private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        // the body held to the track's height at the chest, in the water's place, after Buoyancy has pushed for the step
        private void FixedUpdate()
        {
            float w = Weight;
            if (w <= 1e-3f || buoyancy == null || !buoyancy.isActiveAndEnabled) return;
            float t = Time.time, phase = Phase(t), share = WaveShare;
            float beat = Mathf.Repeat(animator.FlukePhaseAt(t + 0.01f) - animator.FlukePhaseAt(t), 1f) / 0.01f;
            float p = 2f * Mathf.PI * phase, omega = 2f * Mathf.PI * beat;
            float way = dive != null ? dive.Height(0f) : 0f, climb = dive != null ? dive.ClimbRate : 0f;
            float goal = water.SurfaceY + middle + way + share * rise * Mathf.Cos(p) - (shadows[shadows.Length - 1].position.y - transform.position.y);
            float goalSpeed = climb - share * rise * omega * Mathf.Sin(p), goalAccel = -share * rise * omega * omega * Mathf.Cos(p);
            float k = 2f * Mathf.PI * holdFrequency;
            float accel = goalAccel + k * k * (goal - body.position.y) + 2f * holdDamping * k * (goalSpeed - body.velocity.y);
            float hold = body.mass * (accel - Physics.gravity.y) - buoyancy.Push;
            body.AddForce(Vector3.up * (w * hold), ForceMode.Force);
        }
    }
}
