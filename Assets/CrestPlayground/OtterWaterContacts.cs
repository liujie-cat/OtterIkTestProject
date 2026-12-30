using UnityEngine;

namespace OtterLocomotion.Playground
{
    // Read the final pose, including the path, IK, flipper rotation and secondary motion.
    [DefaultExecutionOrder(1100), DisallowMultipleComponent]
    public sealed class OtterWaterContacts : MonoBehaviour
    {
        public CrestRiver river;
        public RiverParticles particles;
        public Transform muzzle, chest, tail, leftPaw, rightPaw, leftWeb, rightWeb;
        [Range(0, 2)] public float wake = 1, paddle = 1, spray = 1, bubbles = 1;
        [Range(0, 2)] public float strokeLines = 1;

        struct Sample
        {
            public Transform anchor;
            public Transform girdle;
            public Vector3 previousLocal;
            public Vector3 previous;
            public float cooldown;
            public bool wet;
        }

        Sample[] samples;
        const int Chest = 4, Tail = 5, Nose = 6;
        public int PawEvents { get; private set; }
        public int WebEvents { get; private set; }
        public int WakeEvents { get; private set; }
        public int Entries { get; private set; }
        float air, breathTime;
        float settle;
        OtterLocomotionBrain brain;
        LimbStrokeAnimator limbs;
        SurfacePickup pickup;

        void OnEnable()
        {
            pickup = GetComponent<SurfacePickup>();
            if (pickup) pickup.BallSplash += OnBallSplash;
            Transform[] anchors = { leftPaw, rightPaw, leftWeb, rightWeb, chest, tail, muzzle };
            brain = GetComponent<OtterLocomotionBrain>();
            limbs = GetComponent<LimbStrokeAnimator>();
            var hip = OtterRig.FindActiveBone(transform, OtterRig.Hip);
            samples = new Sample[anchors.Length];
            for (int i = 0; i < anchors.Length; ++i)
            {
                samples[i].anchor = anchors[i];
                samples[i].girdle = i < 2 ? chest : hip;
            }
            // Let the rig roll out of its bind pose without throwing up an initial splash.
            settle = .52f;
            air = breathTime = 0;
        }

        void OnDisable()
        {
            if (pickup) pickup.BallSplash -= OnBallSplash;
        }

        void OnBallSplash(Vector3 point, Vector3 velocity)
        {
            Vector3 drift = Vector3.ProjectOnPlane(velocity, Vector3.up);
            float energy = Mathf.Clamp(-velocity.y * .16f, .18f, .56f);
            river.Disturb(point, drift.normalized, energy * .48f, .043f, .12f);
            particles.Splash(point, drift, energy * spray, true);
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0 || !river || !particles || !chest) return;
            Vector3 advance = chest.position - samples[Chest].previous;
            if (settle > 0 || advance.sqrMagnitude > .25f || dt > .18f)
            {
                for (int i = 0; i < samples.Length; i++)
                {
                    ref Sample s = ref samples[i];
                    if (!s.anchor) continue;
                    s.previous = s.anchor.position;
                    if (s.girdle) s.previousLocal = s.girdle.InverseTransformPoint(s.previous);
                    s.wet = s.previous.y + (i == Chest ? .082f : 0) < river.Height(s.previous);
                    s.cooldown = 0;
                }
                settle -= dt;
                return;
            }

            Vector3 drift = advance / dt - river.VelocityAt(chest.position);
            // The chest briefly dips during a surface roll too. Only a dive should
            // start underwater strokes. Already shed segments expire independently.
            float dive = brain && brain.controls
                ? Mathf.InverseLerp(.08f, .21f, brain.controls.DivePath.Depth) : 0;
            for (int i = 0; i < samples.Length; i++)
            {
                ref Sample s = ref samples[i];
                if (!s.anchor) continue;
                Vector3 p = s.anchor.position, v = (p - s.previous) / dt - river.VelocityAt(p);
                float depth = river.Height(p) - p.y;
                if (i < Chest && s.girdle)
                {
                    // Cancel the rotating shoulder/hip frame so a bank, plunge or
                    // passive glide cannot light up four trails on its own.
                    Vector3 sweep = (p - s.girdle.TransformPoint(s.previousLocal)) / dt;
                    s.previousLocal = s.girdle.InverseTransformPoint(p);
                    float immersed = dive * Mathf.InverseLerp(.13f, .24f, depth)
                        * Mathf.InverseLerp(.08f, .21f, river.water.Datum(chest.position) - chest.position.y);
                    if (immersed > 0 && brain && limbs && strokeLines > 0)
                    {
                        var beat = brain.Rhythm.limbs[i];
                        float press = beat.InPower && beat.active && !beat.parking ? 1 : 0;
                        if (i >= 2) press = Mathf.Max(press, limbs.FlipperState((LimbId)i).y);
                        float intensity = Mathf.InverseLerp(.14f, .67f, sweep.magnitude)
                            * Mathf.Lerp(.34f, 1, press) * immersed * strokeLines;
                        particles.Stroke(i, p, sweep, intensity);
                    }
                }
                // A small dead band rejects chatter as ripples pass a stationary limb.
                // The bow ploughs through the surface with its centre already wet.
                // Detect the moment the upper edge passes under, including a duck dive.
                float submersion = depth - (i == Chest ? .082f : 0);
                bool wet = submersion > (s.wet ? -.008f : .008f);
                bool crossing = wet != s.wet;
                Vector3 from = s.previous;
                s.previous = p;
                s.wet = wet;
                s.cooldown -= dt;

                if (i == Nose)
                {
                    if (wet && crossing) breathTime = 0;
                    if (depth > .072f)
                    {
                        breathTime += dt;
                        air += bubbles * dt * (breathTime < .4f ? 32 : 5 + 5 * Mathf.Max(0, Mathf.Sin(breathTime * 6)));
                        while (air >= 1)
                        {
                            particles.Bubble(p);
                            air--;
                        }
                    }
                    continue;
                }

                bool hull = i == Chest;
                float radius = hull ? .096f : i == Tail ? .034f : i < 2 ? .027f : .044f;
                float speed = Mathf.Min(3, v.magnitude);
                // Web and paw sweeps are relative to the moving chest. A tucked limb
                // travelling at the same velocity as the otter should not paddle.
                float stroke = hull ? speed : (v - drift).magnitude;
                float reach = hull ? .17f : i < 2 ? .185f : .165f;
                float coupling = Mathf.InverseLerp(reach, radius, depth)
                               * Mathf.InverseLerp(-radius, 0, depth);
                // Travel along a ramp does not strike the water.
                float normalSpeed = Mathf.Abs(v.y - Vector3.Dot(river.water.Grade(p), v));
                float incident = normalSpeed + (hull ? .4f * speed : 0);
                float impact = crossing ? Mathf.InverseLerp(.13f, 1.1f, incident) : 0;
                float motion = Mathf.InverseLerp(hull ? .08f : .22f, hull ? .8f : 1.45f, stroke);
                float energy = Mathf.Max(coupling * motion, impact) * (hull ? wake : paddle);
                if (i == Tail) energy *= .48f;
                if (energy < .055f || (s.cooldown > 0 && impact < .28f && !(hull && crossing))) continue;
                s.cooldown = hull ? .086f : .115f;

                if (crossing)
                {
                    float before = river.Height(from) - from.y - (hull ? .082f : 0f);
                    float after = river.Height(p) - p.y - (hull ? .082f : 0f);
                    if (Mathf.Abs(before - after) > .001f) p = Vector3.Lerp(from, p, before / (before - after));
                }
                Vector3 push = Vector3.ProjectOnPlane(hull ? v : v - drift, Vector3.up);
                Vector3 direction = push.normalized * (hull ? .9f : .58f) * (1 - impact);
                float white = hull ? .23f + impact : .8f;
                river.Disturb(p, direction, energy, radius, white);
                if (hull) WakeEvents++;
                else if (i < 2) PawEvents++;
                else if (i != Tail) WebEvents++;

                if (hull && crossing && wet && impact > 0)
                {
                    Entries++;
                    for (int b = 0; b < Mathf.RoundToInt(bubbles * impact * 18); b++)
                        particles.Bubble(p + Vector3.down * (.035f + b * .005f));
                }
                bool splash = impact > .12f || (!hull && depth < radius && normalSpeed > .34f);
                float amount = splash ? energy * (hull ? 2.6f : 1.05f) : energy * (hull ? .27f : .56f);
                particles.Splash(p, Vector3.ClampMagnitude(push, 1.4f), spray * amount, splash);
            }
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.cyan;
            foreach (var p in new[] { muzzle, chest, tail, leftPaw, rightPaw, leftWeb, rightWeb })
                if (p) Gizmos.DrawWireSphere(p.position, .018f);
        }
    }
}
