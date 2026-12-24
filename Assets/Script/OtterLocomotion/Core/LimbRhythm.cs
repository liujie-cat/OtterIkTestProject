using System;
using UnityEngine;
using UnityEngine.Serialization;

namespace OtterLocomotion
{
    [Serializable]
    public class RhythmProfile
    {
        [Tooltip("Strokes per second at the lightest and at full drive.")]
        public float minHz = 1f;
        public float maxHz = 2.2f;
        [Tooltip("Share of the cycle spent pushing water; the rest is the recovery.")]
        [Range(0.2f, 0.8f)] public float powerFraction = 0.45f;
        [Tooltip("Pull toward the pair's phase relation: cycles per second per cycle of phase error.")]
        public float coupling = 3f;

        public RhythmProfile() { }

        public RhythmProfile(float minHz, float maxHz, float powerFraction, float coupling)
        {
            this.minHz = minHz;
            this.maxHz = maxHz;
            this.powerFraction = powerFraction;
            this.coupling = coupling;
        }
    }

    [Serializable]
    public class RhythmSettings
    {
        [Tooltip("Hind feet kicking together: cruising and sprinting on the belly, in the dolphin wave, and a single kick from rest. The web drives only while it sweeps back faster than the body moves on, so the push is quick and the relaxed draw long.")]
        [FormerlySerializedAs("hind")]
        public RhythmProfile hindTogether = new RhythmProfile(0.7f, 3f, 0.25f, 3f);
        [Tooltip("How far the body swims for each kick on the belly (body lengths): the hind feet kick together once for each such stride at the speed it is asked for, within hindTogether's rates, so every kick carries the body on; pushing harder makes a kick bigger, not quicker.")]
        public float kickStrideBL = 0.6f;
        [Tooltip("How long the push of a kick on the belly lasts (s), however long its stride, within hindTogether's power fraction: a slower beat draws the foot up more slowly and glides, its web still sweeping back faster than the body moves on.")]
        public float kickPushTime = 0.065f;
        [Tooltip("Cadence multiplier for ordinary prone surface swimming. Stretches both push and recovery; the lumbar kick bend follows the same phase.")]
        [Range(0.4f, 1f)] public float surfaceProneKickCadence = 0.75f;
        [Tooltip("Hind feet beating as one fluke in the dolphin wave: a slow, long beat the whole body swims along, once for each stride (dolphinStrideBL) at the speed it is asked for, within these rates, however hard it pushes.")]
        public RhythmProfile dolphin = new RhythmProfile(0.4f, 1.6f, 0.25f, 3f);
        [Tooltip("How far the body swims for each beat of the dolphin wave (body lengths): the wave's length through the water, which the whole body follows (PathRider).")]
        public float dolphinStrideBL = 2.5f;
        [Tooltip("Hind feet taking turns: swimming slowly on the back, and turning on the spot when parked.")]
        public RhythmProfile hindAlternate = new RhythmProfile(0.6f, 2f, 0.25f, 3f);
        [Tooltip("Forepaws paddling: a slow, full sweep, the outside paw steering a cruise turn round like a single oar. Its rate is set by the turn (foreTurnPerStroke), within these bounds.")]
        public RhythmProfile forePaddle = new RhythmProfile(0.5f, 1.1f, 0.55f, 1.5f);
        [Tooltip("Degrees the body is asked to turn for each forepaw stroke. About the arc the paw sweeps round the shoulder, so the paw holds the water while the body swings round it: a turn takes a few big strokes, not a quick patter.")]
        public float foreTurnPerStroke = 90f;

        [Header("Drive = allocated force / full-drive force")]
        [Tooltip("Allocated force (N) at which a limb strokes at full size and rate.")]
        public float hindFullForce = 2.5f;
        public float foreFullForce = 0.6f;
        [Tooltip("Drive needed to start stroking. Below the release drive a limb finishes its cycle and rests.")]
        public float engageDrive = 0.04f;
        public float releaseDrive = 0.02f;
        [Tooltip("Time constants of the stroke strength following the allocation (s).")]
        public float driveRiseTime = 0.04f;
        public float driveFallTime = 0.2f;

        [Header("Hurried recovery: a fresh demand brings the next power stroke on early")]
        [Tooltip("Last part of the recovery, as a fraction of it, which a fresh demand hurries through.")]
        [Range(0f, 1f)] public float resetWindow = 0.5f;
        [Tooltip("Time a fresh demand takes to draw the foot through that window (s). Not a jump: snapping the leg forward would whip the web through the water and brake the body.")]
        public float resetTime = 0.15f;
        [Tooltip("Rise in drive over the current stroke's, or turn of the stroke direction, that counts as a fresh demand.")]
        public float resetDriveJump = 0.25f;
        public float resetAngleDeg = 60f;
        [Tooltip("A limb joining a stroking partner waits for its place in the pair's rhythm only if that comes this soon (s); otherwise it pushes at once.")]
        public float maxJoinDelay = 0.15f;
    }

    /// <summary>One limb's stroke cycle. Phase 0..powerFraction is the power stroke, the rest the recovery.</summary>
    public struct LimbStroke
    {
        public bool active;
        /// <summary>No longer needed: finishing the current cycle, then resting.</summary>
        public bool parking;
        public float phase;
        /// <summary>Phase rate including the pair coupling (cycles/s).</summary>
        public float rate;
        public float powerFraction;
        /// <summary>Stroke strength 0..1, following the allocation.</summary>
        public float drive;
        public float targetDrive;
        /// <summary>
        /// Paw motion relative to the body in this stroke's power phase, body frame (x forward, y right), unit length:
        /// opposite to the force the stroke puts on the body. Fixed for the whole stroke.
        /// </summary>
        public Vector2 direction;
        public Vector2 targetDirection;
        /// <summary>Drive when this stroke began, for detecting a fresh demand.</summary>
        public float strokeDrive;
        public int strokes;
        /// <summary>Strength of a single kick asked for (Kick), waiting for this limb's next power stroke or driving this one; 0 without one.</summary>
        public float kick;
        /// <summary>This power stroke is a single kick asked for.</summary>
        public bool kicking;
        public bool InPower => active && phase < powerFraction;
    }

    /// <summary>
    /// Per-limb phase oscillators (a small central pattern generator) driven by the allocation: how hard a limb is
    /// asked to push sets its stroke strength and the rate of hind feet taking turns, the force direction sets its
    /// stroke direction, fixed when each power phase begins. A forepaw strokes once for so many degrees the body is asked
    /// to turn; the hind feet on the belly kick once for each stride the body is asked to swim. Left and right of a girdle pull toward alternating strokes; the hind feet kick together in
    /// the gaits on the belly. A limb with nothing to do finishes its cycle and rests; a fresh demand in the late
    /// recovery hurries the rest of it through, and a limb starting from rest pushes immediately, a forepaw once it has
    /// reached forward for its catch. A single kick asked for (Kick, the duck dive's) makes the next power stroke of
    /// both hind feet at least that strong and straight back; from rest they draw up and kick it together, once.
    /// </summary>
    public sealed class LimbRhythm
    {
        public readonly LimbStroke[] limbs = new LimbStroke[OtterRig.LimbCount];
        public event Action<LimbId, LimbStroke> PowerStarted;
        /// <summary>Hind feet kicking together (the belly gaits, or a kick from rest) rather than taking turns.</summary>
        public bool HindTogether { get; private set; }

        private static readonly Vector2 Back = new Vector2(-1f, 0f);
        private readonly bool[] want = new bool[OtterRig.LimbCount];
        private readonly bool[] startedNow = new bool[OtterRig.LimbCount];
        private readonly float[] stepPhase = new float[OtterRig.LimbCount];
        /// <summary>Both hind feet were at rest when a kick came, so they kick it together whatever the gait.</summary>
        private bool kickFromRest, dolphin, belly;
        private float turnRate, speed;
        private float cruiseForeBeat, waveShare, surfaceCadenceShare;
        private bool ribbonPair;

        public void Reset()
        {
            Array.Clear(limbs, 0, limbs.Length);
            HindTogether = false;
            kickFromRest = false;
        }

        internal void FollowDolphinPhase(float phase, float rate)
        {
            kickFromRest = false;
            for (int i = (int)LimbId.HL; i <= (int)LimbId.HR; i++)
            {
                limbs[i].phase = Mathf.Repeat(phase, 1f);
                limbs[i].rate = rate;
                limbs[i].kick = 0f;
                limbs[i].kicking = false;
            }
        }

        private static int Partner(int limb) => limb ^ 1;
        private static bool IsLeft(int limb) => (limb & 1) == 0;
        private static float Wrap(float x) => x - Mathf.Round(x);

        /// <summary>A single kick of the hind feet, strength 0..1; taken up on the next Step.</summary>
        public void Kick(float strength)
        {
            int hl = (int)LimbId.HL, hr = (int)LimbId.HR;
            if (!limbs[hl].active && !limbs[hr].active) kickFromRest = true;
            foreach (int i in new[] { hl, hr })
            {
                limbs[i].kick = Mathf.Max(limbs[i].kick, strength);
                limbs[i].kicking = false;
            }
        }

        /// <param name="gait">The controls' hind gait: together on the belly, taking turns on the back.</param>
        /// <param name="yawRateTarget">Turn rate the body is asked for (deg/s), which paces the forepaws.</param>
        /// <param name="speedBL">Speed the body is asked for, or swims at when faster (body lengths/s), which paces the
        /// kicks on the belly and the fluke by their strides: the wave runs on through the water while the body gathers way.</param>
        /// <param name="dolphinPaddle">Signed outside-paw catch on a large ribbon turn.</param>
        /// <param name="ribbonPace">Actual ribbon speed, used to pace the catch once a sweep has been requested.</param>
        /// <param name="ribbonWaveShare">Drive crossfade for the two ribbon gaits' shared hind beat.</param>
        /// <param name="surfaceCadence">Share of the relaxed surface cadence. Depth changes tuning, not the stroke phase.</param>
        public void Step(RhythmSettings s, ControlAllocator allocation, Gait gait, float yawRateTarget, float speedBL, float dt,
            float dolphinPaddle = 0f, float? ribbonPace = null, float? ribbonWaveShare = null, float surfaceCadence = 1f)
        {
            turnRate = Mathf.Abs(yawRateTarget);
            speed = speedBL;
            ribbonPair = ribbonWaveShare.HasValue;
            waveShare = ribbonWaveShare.GetValueOrDefault();
            surfaceCadenceShare = surfaceCadence;
            cruiseForeBeat = ribbonPace is float pace ? (1f - waveShare) * (0.66f + 0.27f * pace) : 0f;
            ref var hindL = ref limbs[(int)LimbId.HL];
            ref var hindR = ref limbs[(int)LimbId.HR];
            // parked, the kick's pair recovers together and comes to rest together
            if (hindL.kick <= 0f && hindR.kick <= 0f && (gait != Gait.Rest || (!hindL.active && !hindR.active))) kickFromRest = false;
            HindTogether = gait == Gait.ProneTogether || gait == Gait.Dolphin || kickFromRest;
            dolphin = gait == Gait.Dolphin;
            belly = gait == Gait.ProneTogether;

            for (int i = 0; i < OtterRig.LimbCount; i++)
            {
                ref var l = ref limbs[i];
                Vector2 force = allocation.limbs[i].force;
                float full = OtterRig.IsFore((LimbId)i) ? s.foreFullForce : s.hindFullForce;
                float magnitude = force.magnitude;
                l.targetDrive = full > 1e-4f ? Mathf.Clamp01(magnitude / full) : 0f;
                if (magnitude > 1e-4f) l.targetDirection = -force / magnitude;
                else if (l.targetDirection == Vector2.zero) l.targetDirection = Back;
                // The radius responds to the actual wet catch. Let a hard turn request
                // that catch before curvature has built up enough to drive the allocator.
                if ((dolphin || belly) && OtterRig.IsFore((LimbId)i))
                {
                    int side = OtterRig.Side((LimbId)i);
                    float scull = side * dolphinPaddle;
                    if (scull > l.targetDrive)
                    {
                        l.targetDrive = Mathf.Clamp01(scull);
                        l.targetDirection = new Vector2(0f, side);
                    }
                }
                // a kick pushes straight back, unless the allocation asks for a harder stroke of its own
                if (l.kick > l.targetDrive)
                {
                    l.targetDrive = l.kick;
                    l.targetDirection = Back;
                }

                want[i] = l.kick > 0f || l.targetDrive >= (l.active && !l.parking ? s.releaseDrive : s.engageDrive);
                float goal = want[i] ? l.targetDrive : 0f;
                float tau = goal > l.drive ? s.driveRiseTime : s.driveFallTime;
                l.drive += (goal - l.drive) * (1f - Mathf.Exp(-dt / Mathf.Max(1e-3f, tau)));
                startedNow[i] = false;
            }

            // limbs starting from rest; the harder-pushed side of a pair goes first
            for (int pass = 0; pass < 2; pass++)
            {
                for (int pair = 0; pair < OtterRig.LimbCount; pair += 2)
                {
                    int first = limbs[pair].targetDrive >= limbs[pair + 1].targetDrive ? pair : pair + 1;
                    int i = pass == 0 ? first : Partner(first);
                    if (!limbs[i].active && want[i]) Start(s, i);
                }
            }

            // a pair couples on the phases both had at the start of the step: coupling the second on the first's new
            // phase, a pair half a cycle apart would each be pushed back across the half and both slow, locked apart
            for (int i = 0; i < OtterRig.LimbCount; i++) stepPhase[i] = limbs[i].phase;
            for (int i = 0; i < OtterRig.LimbCount; i++)
            {
                ref var l = ref limbs[i];
                if (!l.active) { l.rate = 0f; continue; }
                l.parking = !want[i];
                var profile = Profile(s, i);
                float rate = Rate(s, i, l.drive);
                if (limbs[Partner(i)].active)
                    rate += (RibbonHind(i) ? Mathf.Lerp(s.hindTogether.coupling, s.dolphin.coupling, waveShare) : profile.coupling)
                        * Wrap(stepPhase[Partner(i)] - stepPhase[i] - PartnerLead(i));
                rate = Mathf.Max(0.2f * (RibbonHind(i) ? Mathf.Lerp(s.hindTogether.minHz, s.dolphin.minHz, waveShare) : profile.minHz), rate);

                // a fresh demand hurries the recovery; not the fluke's, which keeps to the wave the body swims along
                float window = (1f - l.powerFraction) * s.resetWindow;
                bool freshKick = l.kick > 0f && !l.kicking;
                if (!l.parking && !startedNow[i] && (RibbonHind(i) ? waveShare < 1f : !Fluking(i))
                    && l.phase >= l.powerFraction && l.phase >= 1f - window &&
                    (freshKick || l.targetDrive > l.strokeDrive + s.resetDriveJump || Vector2.Angle(l.targetDirection, l.direction) > s.resetAngleDeg))
                {
                    float hurry = window / Mathf.Max(1e-3f, s.resetTime);
                    if (RibbonHind(i) && !freshKick) hurry *= ProneCadence(s);
                    rate = Mathf.Lerp(Mathf.Max(rate, hurry), rate, RibbonHind(i) ? waveShare : 0f);
                }
                l.phase += rate * dt;
                l.rate = rate;
                if (l.kicking && l.phase >= l.powerFraction)
                {
                    l.kick = 0f;
                    l.kicking = false;
                }

                if (l.phase < 1f) continue;
                l.phase -= Mathf.Floor(l.phase);
                if (l.parking)
                {
                    l.active = false;
                    l.parking = false;
                    l.phase = 0f;
                    l.rate = 0f;
                }
                else BeginStroke(s, i);
            }
        }

        private RhythmProfile Profile(RhythmSettings s, int limb) =>
            OtterRig.IsFore((LimbId)limb) ? s.forePaddle : dolphin ? s.dolphin : HindTogether ? s.hindTogether : s.hindAlternate;

        private bool Fluking(int limb) => dolphin && !OtterRig.IsFore((LimbId)limb);
        private bool KickingOnBelly(int limb) => belly && !OtterRig.IsFore((LimbId)limb);
        private bool RibbonHind(int limb) => ribbonPair && !OtterRig.IsFore((LimbId)limb);

        /// <summary>Stroke rate (cycles/s) at a drive: a hind foot's by how hard it pushes, or on the belly and in the
        /// dolphin wave once for each stride the body swims; a forepaw's by how fast the body is asked to turn.</summary>
        private float Rate(RhythmSettings s, int limb, float drive)
        {
            var profile = Profile(s, limb);
            if (OtterRig.IsFore((LimbId)limb))
                return Mathf.Clamp(Mathf.Max(cruiseForeBeat, turnRate / Mathf.Max(1f, s.foreTurnPerStroke)), profile.minHz, profile.maxHz);
            if (RibbonHind(limb))
                return Mathf.Lerp(KickRate(s) * (limbs[limb].kick > 0f ? 1f : ProneCadence(s)), FlukeRate(s), waveShare);
            if (Fluking(limb)) return FlukeRate(s);
            if (KickingOnBelly(limb)) return KickRate(s);
            return Mathf.Lerp(profile.minHz, profile.maxHz, drive);
        }

        private float KickRate(RhythmSettings s) =>
            Mathf.Clamp(speed / Mathf.Max(0.05f, s.kickStrideBL), s.hindTogether.minHz, s.hindTogether.maxHz);
        private float ProneCadence(RhythmSettings s) => Mathf.Lerp(1f, Mathf.Clamp(s.surfaceProneKickCadence, 0.4f, 1f), surfaceCadenceShare);
        private float FlukeRate(RhythmSettings s) =>
            Mathf.Clamp(speed / Mathf.Max(0.1f, s.dolphinStrideBL), s.dolphin.minHz, s.dolphin.maxHz);

        private float PowerFraction(RhythmSettings s, int limb)
        {
            if (RibbonHind(limb))
            {
                // A relaxed surface stroke spends a larger share of the same
                // cycle driving water. Keep the fast pulse for a requested kick.
                float pushTime = s.kickPushTime / (limbs[limb].kick > 0f ? 1f : ProneCadence(s));
                return Mathf.Lerp(Mathf.Min(s.hindTogether.powerFraction, pushTime * KickRate(s)), s.dolphin.powerFraction, waveShare);
            }
            float fraction = Profile(s, limb).powerFraction;
            return KickingOnBelly(limb) ? Mathf.Min(fraction, s.kickPushTime * Rate(s, limb, limbs[limb].drive)) : fraction;
        }

        /// <summary>How far the partner's phase should run ahead of this limb's (cycles).</summary>
        private float PartnerLead(int limb)
        {
            bool together = !OtterRig.IsFore((LimbId)limb) && HindTogether;
            float rightAhead = together ? 0f : 0.5f;
            return IsLeft(limb) ? rightAhead : -rightAhead;
        }

        private void Start(RhythmSettings s, int i)
        {
            ref var l = ref limbs[i];
            ref var p = ref limbs[Partner(i)];
            l.powerFraction = PowerFraction(s, i);
            // a kick from rest draws the foot up through the late recovery first: pushing straight from the rest pose
            // the stroke's loop grows out ahead of the foot and sweeps the web forward, backing the body. A forepaw
            // likewise reaches forward for its catch first, or it would cut into its sweep halfway round
            bool reach = l.kick > 0f || OtterRig.IsFore((LimbId)i);
            float phase = reach ? 1f - (1f - l.powerFraction) * s.resetWindow : 0f;
            if (p.active)
            {
                float slot = Mathf.Repeat(p.phase - PartnerLead(i), 1f);
                float rate = Mathf.Max(0.1f, Rate(s, i, l.targetDrive));
                bool soon = slot < 0.5f * l.powerFraction || (1f - slot) / rate <= s.maxJoinDelay;
                // a pair starting together has to split up to alternate, so the second one always takes its slot
                if (soon || startedNow[Partner(i)]) phase = slot;
            }
            l.active = true;
            l.parking = false;
            l.phase = phase;
            startedNow[i] = true;
            l.direction = l.targetDirection;
            l.strokeDrive = l.targetDrive;
            if (phase < l.powerFraction) BeginStroke(s, i);
        }

        // a stroke keeps the split it began with: changing gait mid-stroke would throw a recovering foot back into its push
        private void BeginStroke(RhythmSettings s, int i)
        {
            ref var l = ref limbs[i];
            l.powerFraction = PowerFraction(s, i);
            l.direction = l.targetDirection;
            l.strokeDrive = l.targetDrive;
            l.kicking = l.kick > 0f;
            l.strokes++;
            PowerStarted?.Invoke((LimbId)i, l);
        }
    }
}
