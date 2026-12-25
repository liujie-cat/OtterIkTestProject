using UnityEngine;

namespace OtterLocomotion
{
    public sealed partial class SurfacePickup
    {
        [Header("Throw")]
        [Range(.05f, .5f)] public float holdToAim = .14f;
        [Tooltip("Nominal backstroke range in pickup radii. Lookout and leaping throws reach farther.")]
        [Range(1f, 2f)] public float throwRange = 1.13f;
        [Range(15f, 60f)] public float throwAngle = 36f;
        [Range(0f, 1f)] public float speedShare = .22f;
        [Range(0f, 1f)] public float backstrokeShare = .65f;

        public enum ThrowPose { None, Supine, Lookout, Air }
        public ThrowPose AimPose { get; private set; }
        internal float AimRange => radius * throwRange * (AimPose switch
        {
            ThrowPose.Supine => 1f,
            ThrowPose.Lookout => 1.28f,
            ThrowPose.Air => 1.55f,
            _ => 0f
        });
        public bool ThrowReady { get; private set; }
        public bool InFlight => projectile != null;
        public Vector3 PredictedHit { get; private set; }
        public bool AimingAtObstacle { get; private set; }
        public Vector3 LastHit { get; private set; }
        public float LastRange { get; private set; }
        public float LastSpeed { get; private set; }
        public event System.Action<Vector3, Vector3> BallSplash;

        readonly RaycastHit[] casts = new RaycastHit[16];
        OtterFloatBall projectile;
        ThrowArc previewArc, flight;
        Vector2 pointer;
        bool rebounded;
        float pressedAt = -1f, draw, flightTime, releasedAt = -1f;
        Vector3 launch, releaseDirection;
        bool AirWindow => rider.JumpAirborne && rider.JumpStage == DolphinJumpStage.Airborne;
        float Descent => Mathf.Clamp01(-body.velocity.y / controls.BodyLength);
        bool PreparingJump => rider.JumpStage == DolphinJumpStage.Launch;
        string ThrowStatus => ThrowReady ? "Click to throw" : pressedAt >= 0f ? "Preparing throw" : "Hold Q to aim";

        void CancelAim()
        {
            pressedAt = -1f;
            ThrowReady = AimingAtObstacle = false;
            AimPose = ThrowPose.None;
            markers?.HideAim();
        }

        void ReadThrow(bool held, bool click, Vector2 screen, bool interrupt)
        {
            if (!held || interrupt || Busy || Target?.Gathered != true || !(AtSurface || AirWindow || PreparingJump)
                || (AimPose == ThrowPose.Air && !AirWindow))
            {
                if (held && controls.HoldingBall) waitForRelease = true;
                CancelAim();
                return;
            }

            pointer = screen;
            if (pressedAt < 0f) pressedAt = Time.time;
            if (PreparingJump) return;
            // The airborne opportunity is brief. Spend less of it on the hold.
            if (Time.time - pressedAt < (AirWindow ? Mathf.Min(.04f, holdToAim) : holdToAim)) return;
            if (AirWindow) AimPose = ThrowPose.Air;
            else if (controls.Gears.Upright) AimPose = ThrowPose.Lookout;
            else
            {
                AimPose = ThrowPose.Supine;
                if (!rider.Maneuvering) controls.PrepareThrow();
            }
            // Commit the last *displayed* shot. Advancing the grip another
            // render before launching is a visible miss during a fast jump.
            if (click && ThrowReady && PoseReady && ClearWorld(previewArc.origin, previewArc.origin, Target.Radius))
                Release(previewArc);
        }

        bool PoseReady => AimPose switch
        {
            ThrowPose.Air => AirWindow && body.velocity.y > -controls.BodyLength,
            ThrowPose.Lookout => AtSurface && controls.Gears.Upright && controls.LookoutWeight > .97f,
            ThrowPose.Supine => AtSurface && !controls.Gears.Upright && controls.LookoutWeight < .03f
                && controls.Gears.Posture == Posture.Supine && controls.brain.Posture.Current == Posture.Supine
                && !controls.brain.Posture.IsFlipping && !rider.Maneuvering,
            _ => false
        };

        // The same displacement moves the sphere and both pad targets. Never
        // raise the swimmer's root to get a ball clear of the water.
        internal Vector3 GripOffset(Transform chest)
        {
            float amount = Mathf.SmoothStep(0, 1, draw);
            float stand = controls.LookoutWeight;
            // Extend under the chin as the nose tips toward re-entry.
            float reach = AirWindow ? Mathf.Lerp(.05f, .10f, Descent) : Mathf.Lerp(.067f, .094f, stand);
            return amount * (reach * chest.forward + Mathf.Lerp(-.025f, .155f, stand) * chest.up);
        }

        // Reserve room for the first part of the lob. Use the existing
        // skin-aware grip fit, so the two palms and sphere stay together.
        internal float MuzzleClearance => AimPose == ThrowPose.Supine
            ? .055f * controls.BodyLength * Mathf.SmoothStep(0, 1, draw) : 0f;

        internal Vector3 FollowThrough(Vector3 start, Vector3 goal, Transform girdle, float length)
        {
            float t = (Time.time - releasedAt) / .24f;
            if (t >= 1f) return goal;
            Vector3 send = girdle.InverseTransformDirection(releaseDirection) * (.22f * length);
            return Vector3.Lerp(start + send * Mathf.Sin(t * Mathf.PI), goal, Mathf.SmoothStep(0, 1, t));
        }

        void UpdateThrow()
        {
            if (InFlight) Fly();
            bool ready = PoseReady;
            draw = Mathf.MoveTowards(draw, ready ? 1f : 0f, Time.deltaTime / (AirWindow ? .06f : .16f));
            if (pressedAt < 0f) return;
            Camera cam = controls.PointerCamera;
            if (!cam || !controls.HoldingBall || !Target.Gathered) { CancelAim(); return; }

            Vector3 grip = controls.FloatBallPosition;
            var ray = cam.ScreenPointToRay(pointer);
            ThrowReady = false;
            // At takeoff and re-entry the chest can be dry while the ball is
            // skimming a crest. Wait for enough room for an airborne throw.
            float clearance = Target.Radius + (AirWindow ? .4f * controls.BodyLength : 0f);
            if (ready && draw >= .95f && cam.pixelRect.Contains(pointer)
                && grip.y > water.HeightAt(grip) + clearance
                && ClearWorld(grip, grip, Target.Radius)
                && new Plane(Vector3.up, grip).Raycast(ray, out float distance))
            {
                Vector3 direction = Flat(ray.GetPoint(distance) - grip);
                if (direction.sqrMagnitude < .0001f) direction = Flat(transform.forward);
                Vector3 velocity = LaunchVelocity(grip, direction.normalized);
                var arc = new ThrowArc(grip, velocity, Target.Radius);
                if (arc.Trace(water, body, controls.contactLayers, casts, 0f, 2f, out var hit))
                {
                    ThrowReady = true;
                    PredictedHit = hit.centre;
                    AimingAtObstacle = hit.solid;
                    previewArc = arc;
                    markers.Aim(cam, arc, hit, Target.Radius);
                }
            }
            if (!ThrowReady) markers.Wait(cam, grip, Target.Radius);
        }

        Vector3 LaunchVelocity(Vector3 grip, Vector3 aim)
        {
            // Tune reach in the same world units as the pickup ring. Solve a
            // reference parabola, then let actual release height and travel count.
            bool back = AimPose == ThrowPose.Supine;
            bool air = AimPose == ThrowPose.Air;
            float range = AimRange;
            float angle = back ? Mathf.Min(70f, throwAngle + 20f) : air ? .28f * throwAngle : throwAngle;
            float slope = Mathf.Tan(angle * Mathf.Deg2Rad);
            float drop = air ? .75f * controls.BodyLength : 0f;
            float horizontal = range * Mathf.Sqrt(OtterFloatBall.Gravity / (2f * (range * slope + drop)));
            Vector3 velocity = horizontal * aim + (back ? backstrokeShare : speedShare) * Flat(body.velocity);
            velocity.y = horizontal * slope;
            if (air)
            {
                velocity.y *= 1f - Descent;
                velocity.y += body.velocity.y * (body.velocity.y < 0f ? Mathf.Max(speedShare, .8f) : speedShare);
            }

            // The ring is centred on the swimmer, while the ball leaves the
            // paws. Protect the near side when throwing against the current.
            float height = Mathf.Max(0f, grip.y - Target.Radius - water.HeightAt(grip));
            float time = (velocity.y + Mathf.Sqrt(velocity.y * velocity.y + 2f * OtterFloatBall.Gravity * height))
                / OtterFloatBall.Gravity;
            float shortfall = radius - Vector3.Dot(grip - transform.position + velocity * time, aim);
            if (shortfall > 0f && time > 0f) velocity += aim * (shortfall / time);
            return velocity;
        }

        void Release(ThrowArc arc)
        {
            projectile = Target;
            launch = arc.origin;
            flight = arc;
            flightTime = 0f;
            rebounded = false;
            releasedAt = Time.time;
            releaseDirection = arc.velocity.normalized;
            projectile.Launch(launch, arc.velocity);
            LastSpeed = arc.velocity.magnitude;
            LastRange = 0;
            controls.ReleasePickup();
            TargetIndex = -1;
            waitForRelease = true;
            CancelAim();
        }

        void Fly()
        {
            float age = flight.Age;
            if (!flight.Trace(water, body, controls.contactLayers, casts, flightTime, age, out var hit))
            {
                projectile.FlyTo(flight.At(age));
                flightTime = age;
                markers.Trail(controls.PointerCamera, flight, age);
                return;
            }

            Vector3 p = hit.centre;
            Vector3 speed = flight.Speed(hit.time);
            if (!rebounded)
            {
                LastHit = p;
                LastRange = Flat(p - launch).magnitude;
            }
            if (hit.solid && !rebounded)
            {
                // Lose most of the impulse at the bank and fall back into the river.
                rebounded = true;
                flight = new ThrowArc(p + hit.normal * .004f, Vector3.Reflect(speed, hit.normal) * .22f, projectile.Radius);
                flightTime = 0f;
                projectile.FlyTo(p);
                markers.HideTrail();
                return;
            }

            p.y = water.HeightAt(p);
            projectile.Land(p + .74f * projectile.Radius * Vector3.up);
            projectile = null;
            markers.HideTrail();
            BallSplash?.Invoke(p, speed);
        }
    }
}
