using System.Linq;
using OtterIK.Neo.Experiment;
using UnityEngine;

namespace OtterLocomotion
{
    /// <summary>
    /// When selected and parked at the surface, turn under the water and follow a short
    /// rising arc onto the hind feet. A second arc leads back into a float or a swim.
    /// PathRider rolls on the same phase as the chest. The spine takes
    /// the arc's tangent from chest to hips, then treading keeps the chest out of the water.
    /// A straight raise is available by setting entryRunBL to zero.
    /// </summary>
    [DefaultExecutionOrder(905)]
    [DisallowMultipleComponent]
    public class Periscope : ExpSpinePoseProviderBase
    {
        [Tooltip("Found on this object when empty.")]
        public OtterControls controls;
        [Tooltip("Found in the scene when empty.")]
        public SpineComposer composer;
        [Tooltip("How far up from lying level the spine stands (deg): short of straight up, where the composer's angles fold over.")]
        [Range(0f, 85f)] public float pitch = 80f;
        [Tooltip("How long standing up and lying back down take (s).")]
        public float standTime = 0.6f;
        public float lieTime = 0.5f;
        [Tooltip("Forward travel into the upright arc (body lengths). Zero gives a straight raise.")]
        [Range(0f, .65f)] public float entryRunBL = .51f;
        [Tooltip("Dip below the starting chest (body lengths).")]
        [Range(0f, .35f)] public float entryDipBL = .21f;
        [Tooltip("Extra time for the half roll from the back (s).")]
        [Range(0f, .7f)] public float rollInTime = .36f;
        [Tooltip("Extra height before settling into the tread (body lengths).")]
        [Range(0f, .16f)] public float crestBL = .085f;
        [Tooltip("Reach over the surface when swimming away. Returning to a drift uses a shorter arc. Zero disables it.")]
        [Range(0f, .8f)] public float exitRunBL = .52f;
        [Tooltip("How high the chest joint stands out of the water upright (m); afloat on its own it rides at about the surface.")]
        public float standHeight = 0.045f;
        [Tooltip("How stiffly the treading holds it there: the frequency (Hz) and damping (share of critical) it settles onto it with.")]
        public float holdFrequency = 1.5f;
        public float holdDamping = 1f;
        [Tooltip("How far the chest rises and falls with the treading's strokes (m, half the swing): lowest mid-push, where the push is strongest, lifted from there to highest as the feet turn over.")]
        public float bob = 0.008f;
        [Tooltip("The water's drag on the trunk stood broadside to its way, on top of the body's own (WaterDrag), per (m/s)² (N): half the water's density times a cylinder's drag coefficient of about 1 times the trunk's side under water, about 0.035 m².")]
        public float uprightDrag = 18f;

        public override bool Additive => true;

        /// <summary>How far it has stood up (0 lying .. 1 upright).</summary>
        public float Weight { get; private set; }
        /// <summary>How far up from lying level it has stood the spine (deg).</summary>
        public float Raised => PitchAt(0f);
        /// <summary>Standing up or stood, rather than lying back down or lying.</summary>
        public bool Up { get; private set; }
        /// <summary>The treading's push up on the body last physics step, holding the chest at standHeight, without its rise and fall with the strokes (N).</summary>
        public float Lift { get; private set; }

        private float progress;
        private bool ready, added;
        private Rigidbody body;
        private Buoyancy buoyancy;
        private PathRider track;
        private Water water;
        private Transform chest;
        private LimbStrokeAnimator limbs;

        private void Awake()
        {
            if (controls == null) controls = GetComponent<OtterControls>();
            if (composer == null)
                composer = FindObjectsByType<SpineComposer>(FindObjectsSortMode.None).FirstOrDefault(c => c.isActiveAndEnabled);
        }

        // after SpineDecouplerWithShadows has made the shadows in Awake, and the components added after this one have woken
        private void Start()
        {
            var decoupler = composer != null ? composer.decoupler : null;
            if (controls == null || decoupler == null || decoupler.shadowNodes.Count < 2)
            {
                Debug.LogWarning($"[Periscope] Needs OtterControls on '{name}' and a SpineComposer with its shadows; the otter does not stand up in the water.", this);
                enabled = false;
                return;
            }
            ready = true;
            body = GetComponent<Rigidbody>();
            buoyancy = GetComponent<Buoyancy>();
            track = GetComponent<PathRider>();
            water = FindFirstObjectByType<Water>();
            chest = OtterRig.FindActiveBone(transform, OtterRig.Chest);
            limbs = GetComponent<LimbStrokeAnimator>();
            if (!composer.providers.Contains(this))
            {
                composer.providers.Add(this);
                added = true;
            }
        }

        private void OnDisable()
        {
            Up = false;
            motion = Motion.None;
            pitchOffset = 0f;
            releaseTime = 0f;
            progress = 0f;
            Weight = 0f;
        }

        private void OnDestroy()
        {
            if (added && composer != null) composer.providers.Remove(this);
        }

        // Quartic in the vertical plane. The chest travels on the curve;
        // joints behind the chest read progressively earlier tangents.
        private struct SurfaceArc
        {
            public Vector2 first, middle, last, end;
            public Vector3 origin, forward;
            public float duration, carry;
            public bool swim;

            public Vector2 Sample(float t, out Vector2 tangent)
            {
                // Ease the ends while keeping a steady pace through the bend.
                const float ramp = .21f;
                float distance = Mathf.Clamp01(Mathf.Min(t, 1f - t));
                float x = Mathf.Clamp01(distance / ramp);
                float u = (distance < ramp ? ramp * x * x * x * (1f - .5f * x) : distance - .5f * ramp) / (1f - ramp);
                if (t > .5f) u = 1f - u;
                float v = 1f - u;
                Vector2 a = (3f * v * v * u) * first + (3f * v * u * u) * middle + u * u * u * last;
                Vector2 b = v * v * v * first + (3f * v * v * u) * middle + (3f * v * u * u) * last + u * u * u * end;
                tangent = b - a;
                Vector2 point = Vector2.Lerp(a, b, u);
                // Arrive with the stroke's remaining speed instead of braking
                // to a dead stop at the first (eased) sample.
                t = Mathf.Clamp01(t);
                point.x += carry * t * (1f - t) * (1f - t) * (1f - t);
                return point;
            }
        }

        private SurfaceArc arc;
        private enum Motion { None, Rising, Reclining, Unwinding }
        private Motion motion;
        private const float ReleaseDuration = .24f;
        private float phase, releaseTime, arcStart, pitchOffset;
        private float unwindFrom, unwindTime;
        private bool fromBack;
        internal int RollSide { get; private set; }
        internal bool FollowingArc => motion is Motion.Rising or Motion.Reclining;
        internal bool Unwinding => motion == Motion.Unwinding;
        internal float TimeToStand => motion == Motion.Rising ? (1f - phase) * arc.duration : 0f;
        // When swimming away, distribute the half-turn over the same arc
        // that lowers the chest and returns the camera to its swimming view.
        // The shorter drift still settles on its back before the arc ends.
        internal float RollProgress => motion == Motion.Rising || Unwinding
            ? Mathf.Clamp01(phase / .46f)
            : arc.swim ? phase : Mathf.InverseLerp(.025f, .79f, phase);

        private void BeginArc(Motion direction)
        {
            motion = direction;
            phase = 0f;
            arcStart = Time.time - Time.deltaTime;
            arc = new SurfaceArc { origin = chest.position, forward = transform.forward };
            float size = controls.BodyLength;
            if (direction == Motion.Rising)
            {
                var brain = GetComponent<OtterLocomotionBrain>();
                float back = brain != null ? brain.Posture.SupineFraction : 0f;
                fromBack = back > .99f;
                // A prone resurfacing needs only the last scoop. From a moving
                // backstroke, use the extra distance to round off the stop.
                float scale = size * Mathf.Lerp(.55f, 1f, back);
                arc.duration = Mathf.Max(.1f, standTime + Mathf.Lerp(.12f, rollInTime, back));
                arc.carry = Mathf.Clamp(Vector3.Dot(body.velocity, arc.forward) * arc.duration, 0f, .85f * scale);
                float run = entryRunBL * scale + .16f * arc.carry;
                if (controls.Pickup && controls.Pickup.Treading)
                    run = Mathf.Min(run, size * controls.Pickup.RiseRoom);
                float dip = Mathf.Min(entryDipBL * scale, Mathf.Max(0f, chest.position.y - water.BedAt(chest.position) - .5f * size));
                float rise = water.HeightAt(chest.position) + standHeight + (controls.Pickup ? controls.Pickup.StandLift : 0f) - chest.position.y;
                arc.first = new Vector2(.35f * run, 0f);
                arc.middle = new Vector2(.68f * run, -2.4f * dip - .15f * rise);
                arc.last = new Vector2(run, Mathf.Min(-.70f * dip, rise - .04f * size));
                arc.end = new Vector2(run, rise + crestBL * size * back);
            }
            else
            {
                arc.swim = controls.Gears.Gear != Gear.Park;
                float run = exitRunBL * size * (arc.swim ? 1f : .55f);
                float drop = Mathf.Max(water.BedAt(chest.position) + .5f * size,
                    water.HeightAt(chest.position) - (arc.swim ? .155f : .13f) * size) - chest.position.y;
                // Lead up and over, then skim out level. Let a swim carry on
                // through the last tangent, a drift settle close to the start.
                arc.duration = Mathf.Max(.1f, lieTime + rollInTime);
                arc.first = new Vector2(0f, Mathf.Max(.015f, 2.05f * crestBL) * size);
                arc.middle = new Vector2(.30f * run, .45f * crestBL * size);
                arc.last = new Vector2((arc.swim ? .65f : .94f) * run, drop);
                arc.end = new Vector2(run, drop);
            }
            // Choose the side once. A reversal while submerged changes the
            // first look above water without unwinding a half-finished roll.
            float side = Vector3.Dot(controls.PointerPoint - chest.position, transform.right);
            RollSide = controls.PointerOverOtter || Mathf.Abs(side) < .12f * size ? 0 : (side > 0f ? 1 : -1);
        }

        private float PitchAt(float behind)
        {
            if (motion == Motion.None) return pitch * Weight + pitchOffset * (Up ? 1f - Weight : Weight);
            // Average tangents over a short span, with the hips trailing.
            float span = 4f * phase * (1f - phase);
            float t = phase - .09f * behind * span;
            return .5f * ArcPitch(t) + .25f * (ArcPitch(t - .12f * span) + ArcPitch(t + .12f * span));
        }

        private float ArcPitch(float t)
        {
            arc.Sample(t, out Vector2 tangent);
            float angle = Mathf.Atan2(tangent.y, tangent.x) * Mathf.Rad2Deg;
            if (motion == Motion.Reclining)
                return angle > 0f ? angle * pitch / 90f : angle * .38f;
            return angle > 0f ? angle * pitch / 90f : Mathf.Max(-46f, angle);
        }

        private void Update()
        {
            if (!ready) return;
            bool want = controls.isActiveAndEnabled && controls.Gears.Upright;
            bool toBack = controls.isActiveAndEnabled && controls.Gears.Posture == Posture.Supine;
            if (want != Up || ((motion == Motion.Reclining || Unwinding) && !toBack))
            {
                // Only launch from a settled endpoint. On a gear change keep
                // the current inclination and relinquish the old world path.
                float tilt = Raised;
                releaseTime = !want && motion == Motion.Rising ? ReleaseDuration : 0f;
                bool unwind = releaseTime > 0f && toBack && fromBack && RollProgress < 1f;
                motion = unwind ? Motion.Unwinding : Motion.None;
                if (unwind)
                {
                    unwindFrom = progress;
                    unwindTime = 0f;
                }
                Up = want;
                pitchOffset = (tilt - pitch * Weight) / Mathf.Max(1e-5f, Up ? 1f - Weight : Weight);
                if (body && chest && water)
                {
                    if (Up && progress <= 0f && entryRunBL > 0f) BeginArc(Motion.Rising);
                    if (!Up && progress >= 1f && toBack && exitRunBL > 0f) BeginArc(Motion.Reclining);
                }
            }
            if (Unwinding)
            {
                // Retain the incoming phase velocity, then retrace the same pitch
                // and roll together. Release the world-space drive immediately.
                float duration = Mathf.Max(ReleaseDuration, 2.1f * unwindFrom * arc.duration);
                unwindTime += Time.deltaTime;
                phase = progress = SwimTrajectoryHandoff.Carry(unwindFrom, 1f / arc.duration,
                    Mathf.Clamp01(unwindTime / duration), duration);
                Weight = Mathf.SmoothStep(0f, 1f, progress);
                if (progress <= 0f) motion = Motion.None;
                return;
            }
            float span = FollowingArc ? arc.duration : Up ? standTime : lieTime;
            progress = Mathf.MoveTowards(progress, Up ? 1f : 0f, Time.deltaTime / Mathf.Max(1e-3f, span));
            Weight = Mathf.SmoothStep(0f, 1f, progress);
            phase = Up ? progress : 1f - progress;
            if (phase >= 1f) motion = Motion.None;
        }

        private void FollowArc(float t, float ownership)
        {
            float dt = Time.fixedDeltaTime, h = dt / arc.duration;
            Vector2 at = arc.Sample(t, out _);
            Vector2 before = arc.Sample(t - h, out _), next = arc.Sample(t + h, out _);
            Vector2 velocity = (next - before) / (2f * dt);
            Vector2 accel = (next - 2f * at + before) / (dt * dt);
            float k = 2f * Mathf.PI * holdFrequency;
            Vector3 moved = chest.position - arc.origin;
            float drive = accel.x + k * k * (at.x - Vector3.Dot(moved, arc.forward))
                + 2f * k * holdDamping * (velocity.x - Vector3.Dot(body.velocity, arc.forward));
            float heave = accel.y + k * k * (at.y - moved.y)
                + 2f * k * holdDamping * (velocity.y - body.velocity.y);
            float gravity = body.useGravity ? Physics.gravity.y : 0f;
            // The rolling webs, drag and buoyancy have already submitted forces.
            // Track the two components of the arc once, keeping yaw and side slip.
            Vector3 pending = body.GetAccumulatedForce(dt);
            float forward = body.mass * drive - Vector3.Dot(pending, arc.forward);
            // Release the forward drive as the player steers off the exit tangent.
            if (arc.swim) forward *= Mathf.Clamp01(Vector3.Dot(arc.forward, transform.forward));
            float vertical = body.mass * (heave - gravity) - pending.y;
            body.AddForce(ownership * (forward * arc.forward + vertical * Vector3.up), ForceMode.Force);
        }

        // After buoyancy, blend the surface arc into the upward push of treading.
        // A dive or jump takes priority over both.
        private void FixedUpdate()
        {
            Lift = 0f;
            if (body == null || (track != null && track.JumpActive) || (Weight <= 1e-3f && releaseTime <= 0f)) return;
            float available = 1f - (track != null && track.isActiveAndEnabled ? track.PeriscopeHeaveBlock : 0f);
            // Releasing mid-roll uncovers the full buoyancy and web impulse
            // at once. Blend back to the free float without holding the heading.
            if (releaseTime > 0f && chest)
            {
                float dt = Time.fixedDeltaTime;
                float lift = body.GetAccumulatedForce(dt).y / body.mass + (body.useGravity ? Physics.gravity.y : 0f);
                float spring = 2f * Mathf.PI * holdFrequency;
                float settle = Mathf.Clamp(spring * spring * (arc.origin.y - chest.position.y) - 2f * spring * body.velocity.y, -5f, 5f);
                float share = Mathf.SmoothStep(0f, 1f, releaseTime / ReleaseDuration);
                body.AddForce(Vector3.up * (available * share * (settle - lift)), ForceMode.Acceleration);
                releaseTime = Mathf.Max(0f, releaseTime - dt);
            }
            if (Weight <= 1e-3f || releaseTime > 0f) return;
            Vector3 drift = Vector3.ProjectOnPlane(body.velocity, Vector3.up);
            // The dock controller already prescribes the horizontal velocity.
            // Applying the parking drag again feeds its error into the next chord.
            if (!controls.Pickup || !controls.Pickup.Treading || FollowingArc)
                body.AddForce(-Weight * uprightDrag * drift.magnitude * drift, ForceMode.Force);
            // Several physics steps can share a rendered frame.
            float t = FollowingArc ? Mathf.Clamp01((Time.fixedTime - arcStart) / arc.duration) : 0f;
            float tail = arc.swim ? .34f : .15f;
            float follow = Mathf.SmoothStep(0f, 1f, Mathf.Min(t / .10f, (1f - t) / tail));
            float w = Weight * (1f - follow) * available;
            if (buoyancy == null || !buoyancy.isActiveAndEnabled || water == null || chest == null) return;
            if (follow > 0f) FollowArc(t, follow * available);
            if (w <= 1e-3f) return;
            float goal = buoyancy.SurfaceHeight + standHeight + (controls.Pickup ? controls.Pickup.StandLift : 0f) - (chest.position.y - body.position.y);
            // two pushes a beat, the feet half a beat apart; held to the rise and fall rather than against it
            float rise = 0f, riseSpeed = 0f, riseAccel = 0f;
            if (limbs != null && limbs.isActiveAndEnabled && limbs.tread.enabled)
            {
                float a = 4f * Mathf.PI * limbs.TreadBeat, omega = 4f * Mathf.PI * limbs.TreadRate;
                rise = bob * Mathf.Cos(a);
                riseSpeed = -bob * omega * Mathf.Sin(a);
                riseAccel = -bob * omega * omega * Mathf.Cos(a);
            }
            float k = 2f * Mathf.PI * holdFrequency;
            float accel = k * k * (goal + rise - body.position.y) - 2f * holdDamping * k * (body.velocity.y - riseSpeed);
            float hold = Mathf.Max(0f, body.mass * (accel - Physics.gravity.y) - buoyancy.Push);
            Lift = w * hold;
            body.AddForce(Vector3.up * (w * Mathf.Max(0f, hold + body.mass * riseAccel)), ForceMode.Force);
        }

        // the shadows' root space has the spine along +Z and the body's side along +X, as the composer rolls about +Z;
        // a turn about +X alone keeps the roll it reads off the angles at nothing
        public override bool Evaluate(int index, SpineChainDefinition spine, Transform jointOrShadow, Quaternion bindLocalRot, out Quaternion targetLocalRot, out float weight)
        {
            targetLocalRot = bindLocalRot;
            weight = 0f;
            if (Weight <= 1e-4f) return false;
            float behind = 1f - (float)index / (composer.decoupler.shadowNodes.Count - 1);
            targetLocalRot = Quaternion.AngleAxis(-PitchAt(behind), Vector3.right) * bindLocalRot;
            weight = 1f;
            return true;
        }
    }
}
