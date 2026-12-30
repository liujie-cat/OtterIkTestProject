using System;
using System.Collections.Generic;
using UnityEngine;

namespace OtterLocomotion
{
    /// <summary>停驻, 慢游, 巡航, 冲刺.</summary>
    public enum Gear { Park, Slow, Cruise, Sprint }

    // Emitted after gesture recognition and eligibility checks, before mutation.
    internal enum SwimRequest { None, Go, Sprint, Lookout, Flip, Dive }

    /// <summary>
    /// How the hind feet swim: at rest between single kicks, taking turns on the back, kicking together on the belly,
    /// or beating as one fluke in the dolphin wave.
    /// </summary>
    public enum Gait { Rest, SupineAlternate, ProneTogether, Dolphin }

    [Serializable]
    public class GearSettings
    {
        [Header("Speeds (body lengths per second)")]
        [Tooltip("Swimming slowly on the back, cruising on the belly and sprinting.")]
        public float slowSpeedBL = 1.15f;
        public float cruiseSpeedBL = 1.2f;
        [InspectorName("Prone Cruise Speed BL")]
        [Tooltip("Belly-down cruise at the surface and at depth. Cruise Speed BL sets the backstroke cruise speed and surface Dolphin thresholds.")]
        public float surfaceProneCruiseSpeedBL = 1.45f;
        public float sprintSpeedBL = 2f;
        [Tooltip("Parked, while it still has more than parkDriftAngle (deg) to turn, it drifts on at this speed, so it draws a small arc rather than spinning on the spot; this also lets an unselected body finish a turn already asked for.")]
        public float parkDriftBL = 0.1f;
        public float parkDriftAngle = 20f;
        [Tooltip("Minimum speed through a maneuver, including the final levelling arc of a dive, unless braking.")]
        public float maneuverSpeedBL = 0.5f;

        [Header("Sprint")]
        [Tooltip("The sprint goes over from kicking to the dolphin wave once the body is this share of the way from cruise to sprint speed, or has kicked toward it for dolphinAfter seconds.")]
        [Range(0f, 1f)] public float dolphinAt = 0.75f;
        public float dolphinAfter = 1.5f;
        [Tooltip("Let go, it keeps the wave, and can jump, while it is faster than this share of the way from cruise to sprint speed, and for at least jumpGrace seconds; then it cruises.")]
        [Range(0f, 1f)] public float dolphinUntil = 0.4f;
        public float jumpGrace = 0.6f;

        [Header("Dive")]
        [Tooltip("Target minimum horizontal pace (body lengths/s) while diving and surfacing. The depth curve sets the vertical speed.")]
        public float diveSpeedBL = 1.85f;

        [Header("Lookout")]
        [Tooltip("Maximum seconds between two back key presses for a surface lookout. A single tap commits when this window closes.")]
        [Range(.15f, .4f)] public float lookoutWindow = .26f;

        [Header("Aim")]
        [Tooltip("How long (s) the head and spine keep aiming where the guide point was, fading out once it is let go.")]
        public float aimFade = 0.6f;
        [Tooltip("The head turns first: the body swims toward where the head looked this long (s) before.")]
        public float headLead = 0.12f;
    }

    public enum ControlEventKind { Kick, Jump, Shift, Select, Deselect, Dive, Surface }

    public struct ControlEvent
    {
        public ControlEventKind kind;
        public float time;
        public float strength;
        public Gear from, to;
        public string reason;

        public override string ToString() => kind switch
        {
            ControlEventKind.Kick => $"Kick {strength:F1}",
            ControlEventKind.Jump => "Jump",
            ControlEventKind.Select => "Select",
            ControlEventKind.Deselect => "Deselect",
            ControlEventKind.Dive => "Dive",
            ControlEventKind.Surface => "Surface",
            _ => $"{from}->{to} ({reason})",
        };
    }

    /// <summary>The body as the gears see it.</summary>
    public struct GearBody
    {
        /// <summary>The body's middle and its head, on the water, and its facing.</summary>
        public Vector3 position, head, forward;
        public float speedBL;
        public bool airborne;
        /// <summary>On its way through the depth (DivePath): under the water, or going under or coming up.</summary>
        public bool underwater;
        /// <summary>Going under or coming back up, which it swims however slow its gear.</summary>
        public bool divingOrSurfacing;
        /// <summary>The depth profile still has travel left, including levelling out after a plunge.</summary>
        public bool changingDepth;
        /// <summary>Swimming a maneuver along the way planned for it, which it swims however slow its gear.</summary>
        public bool maneuvering, postureManeuver;
        /// <summary>A curve-owned jump is still in progress, including the wet launch and recovery.</summary>
        public bool jumping;
        /// <summary>The rig can stand up, but has not yet finished the raise and posture roll.</summary>
        public bool standingPosePending;
    }

    /// <summary>
    /// The gears the go and back keys climb and come down (行动操作). Not picked up, the otter lies parked on its back:
    /// the pointer does not guide it and it does not shift. The first go press selects it and shifts up from
    /// parked to slow and from slow to cruising. Park floats on the back indefinitely. A double tap of back
    /// at the surface stops into an upright lookout (Periscope). Go swims straight out of lookout on the back.
    /// Swimming slowly it lies on its back, cruising and sprinting it swims on its belly. Pressed cruising and held, it sprints along the heading: kicking at first, then in the
    /// dolphin wave, out of which it swims a wide turn on its belly with all four limbs, going back into the wave once
    /// round; while W is held in the wave, pressing the jump key once jumps. Let go before the wave and it cruises on;
    /// let go in the wave and it slows of itself, keeping the wave while still fast and for at least jumpGrace.
    /// A single back tap shifts down (out of the surface Dolphin wave, it rolls into backstroke).
    /// Holding back brakes and releases control. Either one or two taps in lookout return to a free float.
    /// When selected and guided, the head looks at the pointer and the body turns after the
    /// head, headLead behind; on the otter, inside the ring, it gives no guide, and the otter turns on to the heading
    /// it last gave and keeps it, looking on along it. A click of the mouse does nothing to it, in any gear or let go. The dive key sends it
    /// under (a duck dive); held, under water or on the way, it swims deeper, and let go it keeps its depth; a tap of
    /// it under water sends it back up. Under water, and until it is back at the surface, it swims on its belly,
    /// cruising by default and swimming Dolphin while go is held. Back is spent for the entire dive, including
    /// ascent. A fresh tap at the surface shifts back to backstroke. Presses while in the air are spent.
    /// </summary>
    public sealed class GearMachine
    {
        public Gear Gear { get; private set; }
        /// <summary>Sprinting in the dolphin wave, rather than still kicking up to it.</summary>
        public bool Dolphin { get; private set; }
        /// <summary>Sprinting in the wave, out of it for a wide turn, which it swims on the belly with all four limbs.</summary>
        /// <summary>The go key, held, is driving the sprint on.</summary>
        public bool Accelerating { get; private set; }
        public bool Braking { get; private set; }
        /// <summary>Under player control, including a selected float and an upright lookout.</summary>
        public bool Selected { get; private set; }
        /// <summary>The pointer guides it this step: picked up, the pointer off the otter, outside the ring.</summary>
        public bool Guided { get; private set; }
        /// <summary>Where the head looks to go (world, unit, on the water): from the head toward the guide point.</summary>
        public Vector3 Heading { get; private set; } = Vector3.forward;
        /// <summary>Where the body is headed: the head's heading of headLead ago, held steady at rest and during a rise.</summary>
        public Vector3 BodyHeading { get; private set; } = Vector3.forward;
        /// <summary>Where the head and spine aim: the guide point, or with the pointer on the otter along the heading, as far from the head as the guide point last was; and how much (1 while selected, fading after it is let go).</summary>
        public Vector3 AimPoint { get; private set; }
        public float AimBlend { get; private set; }
        /// <summary>Speed asked for (body lengths/s).</summary>
        public float SpeedBL { get; private set; }
        /// <summary>Sent under by the dive key, until a tap of it under water sends it back up.</summary>
        public bool Diving { get; private set; }
        /// <summary>The dive key, held, takes it deeper.</summary>
        public bool Descending { get; private set; }
        /// <summary>Diving, or still under water on its way back up.</summary>
        public bool Underwater => Diving || under;

        // Entering lookout changes Gear to Park and the visible pose to Prone.
        // Preserve the actual stroke, including a manual cruise flip, across that change.
        private Posture beforeLookout;
        private bool proneRest;
        internal Posture GatherPosture => Upright ? beforeLookout : Posture;

        /// <summary>Explicit surface lookout.</summary>
        public bool Upright { get; private set; }

        /// <summary>W is still held in the surface Dolphin wave, so an E press can jump now.</summary>
        public bool JumpEligible => Gait == Gait.Dolphin && Accelerating && !Underwater;
        /// <summary>A dive hold consumed by an active jump, retained only for its wet recovery branch.</summary>
        internal bool JumpDiveHeld => jumpDiveHeld;
        /// <summary>A light dive tap during wet reentry/recovery, switching the rise into an underwater dive.</summary>
        internal bool JumpDiveTapped => jumpDiveTapped;
        internal bool HasCruiseFlip => cruisePosture.HasValue;
        internal bool DolphinTurnover { get; private set; }
        internal bool DolphinBrake { get; private set; }
        // The wave coasts during the tap window, but a previously queued leap must be consumed now.
        internal bool LeavingWave => dolphinBackTap;
        public Posture Posture => Underwater || Upright || proneRest ? Posture.Prone : cruisePosture ?? PostureOf(Gear);
        public static Posture PostureOf(Gear gear) => gear <= Gear.Slow ? Posture.Supine : Posture.Prone;
        public Gait Gait => Gear switch
        {
            Gear.Park => Gait.Rest,
            Gear.Slow when Posture == Posture.Supine => Gait.SupineAlternate,
            Gear.Cruise when Posture == Posture.Supine => Gait.SupineAlternate,
            Gear.Sprint when Dolphin => Gait.Dolphin,
            _ => Gait.ProneTogether,
        };

        private Gear? goGear;
        private bool goHeld, diveHeld;
        internal Func<SwimRequest, bool> PermitMotion;
        bool Allowed(SwimRequest request) => PermitMotion == null || PermitMotion(request);

        // Delayed meals resume the accepted action, never a second key press.
        internal void StartMotion(SwimRequest request, float time, List<ControlEvent> events)
        {
            switch (request)
            {
                case SwimRequest.Go:
                    if (!Selected) holdHeading = true;
                    Select(time, events);
                    if (!Underwater && Gear < Gear.Cruise) Shift(Gear + 1, "go", time, events);
                    break;
                case SwimRequest.Sprint:
                    Accelerating = true;
                    if (Gear != Gear.Sprint)
                    {
                        sprintSince = time;
                        Shift(Gear.Sprint, "go held", time, events);
                    }
                    break;
                case SwimRequest.Lookout:
                    Select(time, events);
                    beforeLookout = Posture;
                    Shift(Gear.Park, "lookout", time, events);
                    Upright = holdHeading = true;
                    break;
                case SwimRequest.Flip:
                    cruisePosture = Posture == Posture.Prone ? Posture.Supine : Posture.Prone;
                    break;
                case SwimRequest.Dive:
                    Dive(true, time, events);
                    Descending = diveHeld;
                    break;
            }
        }
        private Posture? cruisePosture;
        private float sprintSince, releasedAt, aimUntil, aimReach;
        private bool jumpDivePressed, jumpDiveHeld, jumpDiveTapped;
        // under water by the body's way through the depth; and the dive key's press under water, a tap until it is held
        private bool under, diveTap, backSpent, dolphinBackTap;
        private float backDeadline;
        private bool backTapped, holdHeading;
        private readonly List<(float time, Vector3 heading)> looked = new List<(float, Vector3)>();

        /// <param name="initial">Above parked, it starts picked up.</param>
        public void Reset(in GearBody body, Gear initial = Gear.Park)
        {
            Gear = initial;
            cruisePosture = null;
            DolphinTurnover = DolphinBrake = false;
            Dolphin = Accelerating = Braking = false;
            goGear = null;
            goHeld = diveHeld = false;
            Diving = Descending = under = diveTap = backSpent = Upright = false;
            dolphinBackTap = backTapped = holdHeading = false;
            jumpDivePressed = jumpDiveHeld = jumpDiveTapped = false;
            proneRest = false;
            beforeLookout = PostureOf(initial);
            Selected = initial > Gear.Park;
            Guided = false;
            Heading = BodyHeading = Flat(body.forward, Vector3.forward);
            looked.Clear();
            aimReach = 1f;
            AimPoint = body.head + Heading * aimReach;
            AimBlend = 0f;
            SpeedBL = 0f;
            aimUntil = float.NegativeInfinity;
        }

        /// <param name="pointer">The pointer on the water now: selected, the guide point, once it is off the otter.</param>
        public void Step(GearSettings s, List<Gesture> gestures, float time, Vector3 pointer, bool pointerOnOtter, in GearBody b,
            List<ControlEvent> events, bool jumpPressed = false, bool flipPressed = false)
        {
            under = b.underwater;
            if (!b.jumping)
            {
                jumpDivePressed = false;
                jumpDiveHeld = false;
                jumpDiveTapped = false;
            }
            if (b.airborne) jumpDiveTapped = false;
            // Back is emitted before Dive by ControlGestures. A simultaneous Space must
            // win before S can emit a shift, even on the very first frame of entry.
            bool blockBack = b.airborne || b.jumping || Underwater || b.divingOrSurfacing
                || gestures.Exists(g => g.kind == GestureKind.DivePress);
            if (blockBack)
            {
                backSpent = true;
                backTapped = dolphinBackTap = false;
            }
            else if (backTapped && (time > backDeadline || flipPressed || gestures.Exists(g => g.kind == GestureKind.GoPress)))
                CommitBackTap(time, events);
            foreach (var g in gestures)
            {
                switch (g.kind)
                {
                    case GestureKind.GoPress:
                        // only a press that came cruising or sprinting goes on to sprint when held
                        if (b.airborne || b.jumping)
                        {
                            goGear = null; // Its hold may arrive after landing; the whole press was spent.
                            break;
                        }
                        goGear = Selected ? Gear : Gear.Park;
                        if (!Underwater && Gear < Gear.Cruise && !Allowed(SwimRequest.Go))
                            goGear = null;
                        else StartMotion(SwimRequest.Go, time, events);
                        break;
                    case GestureKind.GoHoldBegin:
                        if (b.airborne || !goGear.HasValue) break;
                        goHeld = true;
                        if (Underwater || goGear.Value < Gear.Cruise) break;
                        if (Allowed(SwimRequest.Sprint)) StartMotion(SwimRequest.Sprint, time, events);
                        else goHeld = false;
                        break;
                    case GestureKind.GoRelease:
                        goHeld = false;
                        goGear = null;
                        if (!Accelerating) break;
                        Accelerating = false;
                        releasedAt = time;
                        if (!Dolphin) Shift(Gear.Cruise, "let go before the wave", time, events);
                        break;
                    case GestureKind.BackPress:
                        backSpent = blockBack;
                        if (backSpent) break;
                        // ControlGestures can emit Release + Press on the same frame.
                        // Wait for a real second edge before leaving the current swim curve.
                        if (backTapped && time <= backDeadline)
                        {
                            backTapped = dolphinBackTap = false;
                            backSpent = true;
                            goGear = null;
                            goHeld = false;
                            if (Upright) Deselect(time, events);
                            else if (Allowed(SwimRequest.Lookout)) StartMotion(SwimRequest.Lookout, time, events);
                            break;
                        }
                        backDeadline = time + s.lookoutWindow;
                        Accelerating = false;
                        dolphinBackTap = Gait == Gait.Dolphin;
                        if (dolphinBackTap)
                        {
                            // Coast on the existing wave until the tap commits a turnover
                            // or the hold commits a brake. Don't spend its heave in prone first.
                            goGear = null; // The W press that powered this wave has been spent.
                            goHeld = false;
                            releasedAt = time;
                        }
                        break;
                    case GestureKind.BackHoldBegin:
                        if (backSpent || blockBack) break;
                        DolphinBrake = dolphinBackTap || DolphinTurnover;
                        backSpent = true;
                        backTapped = dolphinBackTap = false;
                        Braking = true;
                        Shift(Gear.Park, "brake", time, events);
                        Deselect(time, events);
                        break;
                    case GestureKind.BackRelease:
                        if (!blockBack && !backSpent)
                        {
                            backTapped = true;
                            if (time > backDeadline) CommitBackTap(time, events);
                        }
                        DolphinBrake = false;
                        Braking = backSpent = false;
                        break;
                    case GestureKind.DivePress:
                        diveHeld = false;
                        if (b.airborne || b.jumping)
                        {
                            jumpDivePressed = true;
                            jumpDiveHeld = false;
                            if (b.jumping && !b.airborne) jumpDiveTapped = true;
                            break;
                        }
                        diveTap = Diving;
                        if (!Diving && Allowed(SwimRequest.Dive)) StartMotion(SwimRequest.Dive, time, events);
                        break;
                    case GestureKind.DiveHoldBegin:
                        diveHeld = true;
                        if (b.jumping)
                        {
                            jumpDiveHeld = jumpDivePressed;
                            if (Diving) Descending = true;
                            break;
                        }
                        diveTap = false;
                        Descending = Diving;
                        break;
                    case GestureKind.DiveRelease:
                        diveHeld = false;
                        if (b.jumping)
                        {
                            jumpDivePressed = jumpDiveHeld = false;
                            Descending = false;
                            break;
                        }
                        Descending = false;
                        if (diveTap) Dive(false, time, events);
                        diveTap = false;
                        break;
                }
            }
            // Depth advances with forward travel, including after Space requests a rise.
            // Keep the route alive from any entry gear. The ribbon blends the wave itself.
            if (Underwater && !b.jumping && !b.airborne)
            {
                Select(time, events);
                Braking = DolphinBrake = false;
                Shift(goHeld ? Gear.Sprint : Gear.Cruise, goHeld ? "dive sprint" : "dive", time, events);
                Accelerating = Dolphin = goHeld;
            }
            if (flipPressed && Selected && Gear == Gear.Cruise && !Underwater && !Braking && !b.airborne && !b.jumping
                && !b.maneuvering && !b.postureManeuver && !b.divingOrSurfacing && !b.changingDepth
                && Allowed(SwimRequest.Flip))
                StartMotion(SwimRequest.Flip, time, events);

            bool leftRestForSwim = holdHeading && Gear > Gear.Park;
            bool parked = Selected && Gear == Gear.Park && !Underwater;
            if (!parked) Upright = false;
            holdHeading = parked && (!Upright || holdHeading && b.standingPosePending);

            if (Gear == Gear.Sprint && !b.airborne && !b.jumping)
            {
                float toSprint = Mathf.InverseLerp(s.cruiseSpeedBL, s.sprintSpeedBL, b.speedBL);
                if (Accelerating && !Dolphin && (toSprint >= s.dolphinAt || time - sprintSince >= s.dolphinAfter))
                    Dolphin = true;
                else if (!Accelerating && Dolphin && !dolphinBackTap && toSprint < s.dolphinUntil
                    && time - releasedAt + 1e-6f >= s.jumpGrace)
                    Shift(Gear.Cruise, "slowed out of the wave", time, events);
            }

            if (holdHeading)
            {
                // Keep the rise in place. Do not queue head directions the body
                // could replay when guidance returns after the raise.
                Heading = BodyHeading = Flat(b.forward, BodyHeading);
                looked.Clear();
            }

            Guided = Selected && !holdHeading && !pointerOnOtter;
            if (Guided)
            {
                Vector3 guide = pointer - b.head;
                guide.y = 0f;
                aimReach = guide.magnitude;
                Heading = Flat(guide, Heading);
                AimPoint = pointer;
            }
            // the pointer on the otter is no input: the head and spine look on along the heading it last gave, which
            // goes with the body, rather than at the point by the ring it left, which the body would swing round
            else if (Selected) AimPoint = b.head + Heading * aimReach;
            if (Selected && !holdHeading) aimUntil = time;
            AimBlend = holdHeading ? 0f : Selected ? 1f : s.aimFade > 0f ? Mathf.Clamp01(1f - (time - aimUntil) / s.aimFade) : 0f;

            if (leftRestForSwim)
            {
                // Swim toward the live aim without
                // waiting out a head-lead interval filled with the held heading.
                BodyHeading = Heading;
                looked.Clear();
            }
            looked.Add((time, Heading));
            float then = time - s.headLead;
            int gone = 0;
            while (gone + 1 < looked.Count && looked[gone + 1].time <= then) gone++;
            looked.RemoveRange(0, gone);
            if (looked[0].time <= then) BodyHeading = looked[0].heading;

            float off = Vector3.Angle(Flat(b.forward, Heading), Heading);
            bool turning = off > s.parkDriftAngle;
            bool proneCruise = Posture == Posture.Prone && !b.airborne && !b.jumping
                && (Underwater || !b.maneuvering && !Braking);
            SpeedBL = Gear switch
            {
                Gear.Park => turning && !Braking && !holdHeading ? s.parkDriftBL : 0f,
                Gear.Slow => s.slowSpeedBL,
                Gear.Cruise when proneCruise => Mathf.Clamp(s.surfaceProneCruiseSpeedBL, 0f, s.sprintSpeedBL),
                Gear.Cruise => s.cruiseSpeedBL,
                // Ease halfway toward cruise while S is undecided. Preserve enough
                // momentum for the roll without accelerating a banked swimmer.
                Gear.Sprint when dolphinBackTap => Mathf.Min(b.speedBL, Mathf.Lerp(s.cruiseSpeedBL, s.sprintSpeedBL, .5f)),
                _ => Accelerating ? s.sprintSpeedBL : s.cruiseSpeedBL,
            };
            if (b.divingOrSurfacing || Descending) SpeedBL = Mathf.Max(SpeedBL, s.diveSpeedBL);
            if ((b.maneuvering || b.changingDepth) && !Braking) SpeedBL = Mathf.Max(SpeedBL, s.maneuverSpeedBL);
            // Jump is an edge, not a queued command: pressing it before W is held or before Dolphin is eligible is spent.
            if (jumpPressed && Accelerating && Selected && JumpEligible && !Braking
                && !b.airborne && !b.jumping && !b.divingOrSurfacing && !Diving)
                events.Add(new ControlEvent { kind = ControlEventKind.Jump, time = time });
        }

        private void CommitBackTap(float time, List<ControlEvent> events)
        {
            backTapped = false;
            if (dolphinBackTap && Gear == Gear.Sprint)
            {
                Shift(Gear.Slow, "Dolphin turnover", time, events);
                DolphinTurnover = true;
            }
            else if (Gear > Gear.Park) Shift(Gear - 1, "back", time, events);
            else Deselect(time, events);
            dolphinBackTap = false;
        }

        private void Dive(bool on, float time, List<ControlEvent> events)
        {
            cruisePosture = null;
            DolphinTurnover = false;
            dolphinBackTap = false;
            Diving = on;
            Descending = false;
            events.Add(new ControlEvent { kind = on ? ControlEventKind.Dive : ControlEventKind.Surface, time = time });
        }

        /// <summary>Transfers a held or tapped jump-time dive directly to the curve recovery branch.</summary>
        internal void BeginJumpRecoveryDive(bool descending = true)
        {
            Diving = true;
            Descending = descending;
            diveTap = jumpDivePressed = jumpDiveHeld = jumpDiveTapped = false;
        }

        // Spend the current W press, as a committed S tap would. The usual
        // posture planner owns the roll, including the turn out of a wave.
        internal void PrepareThrow(float time, List<ControlEvent> events)
        {
            if (Underwater || Upright || Braking || Posture == Posture.Supine) return;
            goGear = null;
            goHeld = backTapped = false;
            bool wave = Dolphin;
            Shift(Gear.Slow, "throw", time, events);
            DolphinTurnover = wave;
        }

        internal void Dock(bool rise, float time, List<ControlEvent> events)
        {
            goGear = null;
            goHeld = backTapped = dolphinBackTap = false;
            Select(time, events);
            if (!Upright) beforeLookout = Posture;
            Shift(Gear.Park, rise ? "lookout" : "dock", time, events);
            proneRest = beforeLookout == Posture.Prone;
            Upright = rise;
            holdHeading = true;
        }

        internal void BeginPickup(float time, List<ControlEvent> events)
        {
            Select(time, events);
            if (Upright) proneRest = beforeLookout == Posture.Prone;
            Upright = false;
            backTapped = dolphinBackTap = false;
        }

        internal void Select(float time, List<ControlEvent> events)
        {
            if (Selected) return;
            Selected = true;
            events.Add(new ControlEvent { kind = ControlEventKind.Select, time = time });
        }

        private void Deselect(float time, List<ControlEvent> events)
        {
            if (!Selected) return;
            Selected = false;
            proneRest = false;
            aimUntil = time;
            events.Add(new ControlEvent { kind = ControlEventKind.Deselect, time = time });
        }

        private void Shift(Gear to, string reason, float time, List<ControlEvent> events)
        {
            if (to == Gear) return;
            var from = Gear;
            Gear = to;
            proneRest = false;
            cruisePosture = null;
            DolphinTurnover = false;
            dolphinBackTap = false;
            if (to != Gear.Sprint)
            {
                Dolphin = false;
                Accelerating = false;
            }
            events.Add(new ControlEvent { kind = ControlEventKind.Shift, time = time, from = from, to = to, reason = reason });
        }

        private static Vector3 Flat(Vector3 v, Vector3 fallback)
        {
            v.y = 0f;
            return v.sqrMagnitude > 1e-8f ? v.normalized : fallback;
        }
    }
}
