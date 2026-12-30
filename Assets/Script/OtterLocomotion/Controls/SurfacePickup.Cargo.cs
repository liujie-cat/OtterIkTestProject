using UnityEngine;

namespace OtterLocomotion
{
    public sealed partial class SurfacePickup
    {
        enum CargoUse { None, Swim, Pickup, Strike }
        const float ConfirmWindow = 1.2f;
        CargoUse warning;
        int warnedItem = -1, warnedTarget;
        float warnedAt, glanceAt = float.NegativeInfinity;
        SwimRequest waitingMotion;
        bool finishMeal, releaseOnTilt;
        int sliding = -1;
        public int SlidingItem => sliding;
        float slideTime;
        Vector3 slideFrom, slideTo;
        AudioSource chime;
        Renderer flashing;
        MaterialPropertyBlock savedTint, pulseTint;

        public bool AwaitingDrop => warning != CargoUse.None && warnedItem == mounted
            && Time.time - warnedAt <= ConfirmWindow;
        public float ChestGlance
        {
            get
            {
                // A quick second press can clear the warning at the peak of
                // the nod. Let the neck finish its own return curve.
                float t = Time.time - glanceAt;
                if (t >= .51f) return 0f;
                return Mathf.SmoothStep(0, 1, t / .13f) * Mathf.SmoothStep(1, 0, (t - .20f) / .31f);
            }
        }

        void ClearWarning()
        {
            warning = CargoUse.None;
            warnedItem = -1;
            RestoreTint();
        }

        void RestoreTint()
        {
            if (flashing) flashing.SetPropertyBlock(savedTint.isEmpty ? null : savedTint);
            flashing = null;
        }

        void ResetCargo()
        {
            ClearWarning();
            waitingMotion = SwimRequest.None;
            glanceAt = float.NegativeInfinity;
            finishMeal = releaseOnTilt = false;
            if (sliding >= 0) LandCargo();
        }

        void Chime()
        {
            if (!chime)
            {
                chime = gameObject.AddComponent<AudioSource>();
                chime.playOnAwake = false;
                chime.spatialBlend = 0f;
                const int rate = 24000;
                var samples = new float[rate / 6];
                for (int i = 0; i < samples.Length; ++i)
                {
                    float t = i / (float)rate, phase = 2f * Mathf.PI * 720f * t;
                    samples[i] = Mathf.Min(1f, t * 150f) * Mathf.Exp(-32f * t)
                        * (Mathf.Sin(phase) + .24f * Mathf.Sin(1.5f * phase));
                }
                chime.clip = AudioClip.Create("Chest reminder", samples.Length, 1, rate, false);
                chime.clip.SetData(samples, 0);
            }
            chime.PlayOneShot(chime.clip, .14f);
        }

        // Called only for an accepted action, before moving a prop or swimmer.
        bool ConfirmCargo(CargoUse use, int target)
        {
            if (mounted < 0) return true;
            if (AwaitingDrop && warning == use && warnedTarget == target)
            {
                ClearWarning();
                return true;
            }
            ClearWarning();
            warning = use;
            warnedItem = mounted;
            warnedTarget = target;
            warnedAt = Time.time;
            if (ChestGlance < .01f) glanceAt = warnedAt;
            flashing = balls[mounted].View.GetComponentInChildren<Renderer>();
            if (flashing)
            {
                savedTint ??= new MaterialPropertyBlock();
                pulseTint ??= new MaterialPropertyBlock();
                flashing.GetPropertyBlock(savedTint);
                flashing.GetPropertyBlock(pulseTint);
                var tint = new Color(2.1f, 1.66f, .85f);
                pulseTint.SetColor("_BaseColor", tint);
                pulseTint.SetColor("_Color", tint);
                flashing.SetPropertyBlock(pulseTint);
            }
            Chime();
            return false;
        }

        internal void OtherInput(bool backPress)
        {
            // The first S of a repeated double tap is not a separate decision.
            if (backPress && warning == CargoUse.Swim && warnedTarget == (int)SwimRequest.Lookout) return;
            ClearWarning();
            waitingMotion = SwimRequest.None;
        }

        internal bool PermitMotion(SwimRequest request)
        {
            if (!isActiveAndEnabled || balls == null) return true;
            if (action == PocketMove.Eat && waitingMotion == request) return false;
            bool changesPose = request switch
            {
                SwimRequest.Go => controls.Gears.Posture != GearMachine.PostureOf(controls.Gears.Gear + 1) || controls.Gears.Upright,
                SwimRequest.Sprint => controls.Gears.Posture == Posture.Supine,
                _ => true
            };
            if (!changesPose) { OtherInput(false); return true; }
            if (action == PocketMove.Eat) finishMeal = true;
            bool risk = mounted >= 0 && rider.TipsCargo(request);
            if (risk && !ConfirmCargo(CargoUse.Swim, (int)request))
            {
                waitingMotion = SwimRequest.None;
                return false;
            }
            ClearWarning();
            if (action == PocketMove.Eat)
            {
                waitingMotion = request;
                return false;
            }
            releaseOnTilt = risk;
            return true;
        }

        internal SwimRequest ResumeMealMotion()
        {
            if (action == PocketMove.Eat || waitingMotion == SwimRequest.None) return SwimRequest.None;
            var request = waitingMotion;
            waitingMotion = SwimRequest.None;
            if (request == SwimRequest.Sprint && !controls.GoHeld) return SwimRequest.None;
            releaseOnTilt = mounted >= 0 && rider.TipsCargo(request);
            return request;
        }

        // Follow the real chest until the downhill edge starts to tip. Keep
        // the released item reserved and visible during the slide, then hand
        // it back to the ordinary floating-item simulation at the live surface.
        void SlideCargo()
        {
            ClearWarning();
            releaseOnTilt = false;
            sliding = mounted;
            mounted = -1;
            slideFrom = bib.position;
            Vector3 downhill = Flat(controls.ChestBone.forward);
            if (downhill.sqrMagnitude < .03f) downhill = Flat(controls.ChestBone.right);
            slideTo = slideFrom + downhill.normalized * (.40f * Size);
            slideTime = Time.time;
        }

        void LandCargo()
        {
            var item = balls[sliding];
            item.Suspended = item.Resting = false;
            item.Land(Surface(slideTo) + Vector3.up * (.74f * item.Radius));
            sliding = -1;
        }

        void StepCargo()
        {
            if (warning != CargoUse.None && !AwaitingDrop) ClearWarning();
            if (flashing && Time.time - warnedAt >= .16f) RestoreTint();
            if (mounted >= 0 && releaseOnTilt && (controls.ChestBone.forward.y < .67f || Mathf.Abs(ShownRoll) >= 55f))
                SlideCargo();
            if (sliding < 0) return;
            float u = Mathf.Clamp01((Time.time - slideTime) / .24f);
            Vector3 p = Vector3.Lerp(slideFrom, slideTo, Screw.Ease(u));
            p.y = Mathf.Lerp(slideFrom.y, water.HeightAt(p) + .74f * balls[sliding].Radius, u * u);
            balls[sliding].FlyTo(p);
            if (u >= 1f) LandCargo();
        }
    }
}
