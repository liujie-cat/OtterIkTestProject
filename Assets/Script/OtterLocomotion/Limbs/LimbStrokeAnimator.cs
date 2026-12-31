using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace OtterLocomotion
{
    /// <summary>
    /// Forepaw paddle, round the shoulder. For the catch the shoulder blade reaches the shoulder forward and up, and the
    /// paw goes in out ahead under the chin; the arm then sweeps a wide arc back and out round the shoulder, stretched,
    /// the paw square to its sweep, while the shoulder blade draws the shoulder back. For the recovery the paw turns
    /// edge-on and slices forward again folded in close to the body. The arc lies in a plane through the shoulder
    /// tilted down from the chest's level toward the belly, so the paw stays in the water, and rides on the chest bone,
    /// so it turns, banks and pitches with the chest. Sculling out, the oar on the outside of a cruise turn, it sweeps
    /// from ahead round to the side; a push back turns it further round, a brake further forward.
    /// </summary>
    [Serializable]
    public class ForePaddle
    {
        [Header("Arc round the shoulder: angles from straight ahead round toward the side (deg)")]
        [Tooltip("Where the sweep catches the water and where it finishes, sculling out at full drive.")]
        public float catchAngle = 10f;
        public float finishAngle = 155f;
        [Tooltip("Tilt of the arc's plane from the chest's level down toward the belly (deg).")]
        public float dip = 25f;
        [Tooltip("How far the push turns the arc round from sculling straight out (deg): back for a thrust, forward for a brake.")]
        public float maxTurnBack = 35f;
        public float maxTurnForward = 45f;
        [Tooltip("Arc span at the lightest drive that paddles, as a share of the full one.")]
        [Range(0.1f, 1f)] public float lightAmplitude = 0.5f;
        [Header("Reach: shoulder to wrist over the arm's length")]
        [Tooltip("Stretched through the sweep, folded in close through the recovery.")]
        public float sweepReach = 0.95f;
        public float recoveryReach = 0.5f;
        [Tooltip("How far the sweep bows down toward the belly at its middle, and the recovery comes up in toward the chest (arm lengths).")]
        public float sweepDepth = 0.1f;
        public float recoveryLift = 0.15f;
        [Header("Shoulder blade")]
        [Tooltip("How far it reaches the shoulder forward for the catch and draws it back at the finish, and lifts it at the catch (m).")]
        public float protract = 0.03f;
        public float retract = 0.02f;
        public float lift = 0.012f;
        [Header("Paw")]
        [Tooltip("Share of the recovery at either end over which the paw turns between square and edge-on.")]
        [Range(0.05f, 0.5f)] public float featherTurn = 0.2f;
        [Tooltip("The most the wrist turns the paw from where the forearm carries it (deg).")]
        public float wristRange = 100f;
        [Tooltip("Where the elbow points while paddling, from the shoulder (arm lengths): back along the body, up toward the back, out to the side.")]
        public float elbowBack = 1f;
        public float elbowUp = 0.5f;
        public float elbowOut = 0.2f;

        /// <summary>Arc span at a drive, as a share of the full one.</summary>
        public float Amplitude(float drive) => Mathf.Lerp(lightAmplitude, 1f, drive);

        /// <summary>How far round the arc the paw is at a phase: 0 at the catch, 1 at the finish; out through the sweep, back through the recovery.</summary>
        public static float Along(float phase, float powerFraction)
        {
            float pf = Mathf.Clamp(powerFraction, 0.05f, 0.95f);
            return phase < pf ? Smooth(phase / pf) : 1f - Smooth((phase - pf) / (1f - pf));
        }

        /// <summary>Wrist at a phase on an arc of the given span turned round by <paramref name="turn"/> (deg, + = back),
        /// in arm lengths from the shoulder: x forward, y out to the paw's side, z toward the belly.</summary>
        public Vector3 Point(float phase, float powerFraction, float amplitude, float turn)
        {
            float pf = Mathf.Clamp(powerFraction, 0.05f, 0.95f);
            bool sweep = phase < pf;
            float bulge = Mathf.Sin(Mathf.PI * (sweep ? phase / pf : (phase - pf) / (1f - pf)));
            float reach = sweep ? sweepReach : Mathf.Lerp(sweepReach, recoveryReach, bulge);
            float down = sweep ? sweepDepth * bulge : -recoveryLift * bulge;
            float mid = 0.5f * (catchAngle + finishAngle) + turn, half = 0.5f * (finishAngle - catchAngle) * amplitude;
            float a = (mid - half + 2f * half * Along(phase, powerFraction)) * Mathf.Deg2Rad, d = dip * Mathf.Deg2Rad;
            float side = Mathf.Sin(a) * reach;
            return new Vector3(Mathf.Cos(a) * reach, side * Mathf.Cos(d), side * Mathf.Sin(d) + down);
        }

        /// <summary>Where the shoulder blade takes the shoulder at a point round the arc (m): forward, and up toward the back.</summary>
        public Vector2 Shoulder(float along) => new Vector2(Mathf.Lerp(protract, -retract, along), lift * (1f - along) * (1f - along));

        /// <summary>How square the paw is at a phase: 1 through the sweep, 0 edge-on through the recovery.</summary>
        public float Square(float phase, float powerFraction)
        {
            float pf = Mathf.Clamp(powerFraction, 0.05f, 0.95f);
            if (phase < pf) return 1f;
            float u = (phase - pf) / (1f - pf);
            return Mathf.SmoothStep(0f, 1f, Mathf.Max(1f - u / featherTurn, (u - 1f + featherTurn) / featherTurn));
        }

        private static float Smooth(float u) => u * u * (3f - 2f * u);
    }

    /// <summary>
    /// Hind foot kick, drawn in and kicked out. In the hip's own up-and-down plane, about hip width apart, the ankle
    /// runs a smooth closed loop between a tucked pose (knee drawn forward) and a stretched one (leg out behind), so the
    /// whole leg swings through the kick: the push kicks the foot out back, its web square to the back (FlipperPose),
    /// and the draw brings it forward again along the belly side of the push. On the belly the loop runs toward the
    /// belly, down into the water and clear of the tail, which runs back from the hips at their own level. On the back
    /// the belly side is the air, so there the loop runs on the other side: tucked, the foot sits under the hip with
    /// the knee drawn forward, and it kicks straight back and a little down past the sides of the tail. Lighter kicks
    /// run a smaller loop about the same middle. The loop rides on the hip bone, so it pitches and rolls with the spine.
    /// In time the push is quicker than the draw, and the foot eases through the turnovers at either end of the loop
    /// without stopping.
    /// </summary>
    [Serializable]
    public class HindKick
    {
        [Header("Shape: ankle from the hip joint, in leg lengths; angles from straight back toward the belly")]
        [Tooltip("Tucked pose at the start of the push: hip joint to ankle over the leg's length, and its angle (deg); past 90 the foot is drawn up ahead of the hip.")]
        public float tuckedReach = 0.42f;
        public float tuckedAngle = 125f;
        [Tooltip("Stretched pose at the end of the push. Low enough to drive the foot well back, high enough toward the belly that the push rises toward it and the foot clears the tail.")]
        public float stretchedReach = 0.98f;
        public float stretchedAngle = 45f;
        [Tooltip("Out from the hip joint (leg lengths) when tucked and when stretched: about hip width, the legs neither splayed nor crossing.")]
        public float tuckedOut = 0.15f;
        public float stretchedOut = 0.2f;
        [Tooltip("How far the push bows away from the belly and the draw comes back toward it, off the straight line from tucked to stretched (leg lengths), so the loop is not flat.")]
        public float pushBow = 0.05f;
        [Range(0f, 0.6f)] public float drawFold = 0.35f;
        [Tooltip("Where the knee points, from the hip joint: forward, toward the belly and out (leg lengths; the IK's pole). Drawn forward along the flank, not opened out to the side like a frog's; well off the tucked foot's line, so the knee never flips.")]
        public float kneeForward = 1f;
        public float kneeBelly = 0.3f;
        public float kneeOut = 0.15f;
        [Tooltip("Loop size at the lightest drive that kicks, as a fraction of the full loop.")]
        [Range(0.1f, 1f)] public float lightAmplitude = 0.5f;
        [Header("Timing")]
        [Tooltip("How fast the foot rounds the turnovers at the ends of the loop, as a share of its average pace over the cycle (0 = it stops there, 1 = it barely slows).")]
        [Range(0f, 1f)] public float turnover = 0.5f;
        [Header("Limits")]
        [Tooltip("How far toward the midline a foot may swing, as a fraction of its rest distance from it; held off softly so the feet never cross.")]
        [Range(0f, 1f)] public float midlineReach = 0.6f;

        /// <summary>Loop size at a drive, as a fraction of the full loop.</summary>
        public float Amplitude(float drive) => Mathf.Lerp(lightAmplitude, 1f, drive);

        /// <summary>Convert rhythm phase to loop position (0 tucked, 0.5 extended).
        /// Each half eases in and out at the same pace, so the foot rounds both ends without a jolt.</summary>
        public float LoopAt(float phase, float powerFraction)
        {
            float pf = Mathf.Clamp(powerFraction, 0.05f, 0.95f);
            // Let the heel begin to open during the web's catch. Widen the
            // short push without moving its endpoint or the rhythm clock.
            float lead = Mathf.Clamp(.265f - pf, 0f, .095f);
            phase = Mathf.Repeat(phase + lead, 1f);
            pf += lead;
            if (phase < pf) return 0.5f * Ease(phase / pf, 2f * turnover * pf);
            return 0.5f + 0.5f * Ease((phase - pf) / (1f - pf), 2f * turnover * (1f - pf));
        }

        /// <summary>Ankle at loop position s on a loop of the given size, in leg lengths from the hip joint: x back along
        /// the body, y out toward the leg's side, z toward the belly.</summary>
        public Vector3 Point(float s, float amplitude, float tailwardDeg = 0f, float openingDeg = 0f)
        {
            Poses(amplitude, tailwardDeg, openingDeg, out var tuck, out var stretch);
            Vector3 mid = 0.5f * (tuck + stretch), half = 0.5f * (tuck - stretch);
            // off the straight line between the poses: the push bows away from the belly, the draw comes back on its
            // belly side, so the loop is not flat; both blend in and out smoothly around it
            Vector3 along = stretch - tuck;
            Vector3 belly = new Vector3(-along.z, 0f, along.x);
            belly = belly.sqrMagnitude > 1e-10f ? belly.normalized * amplitude : Vector3.zero;
            Vector3 bow = -belly * pushBow, fold = belly * drawFold;
            float a = 2f * Mathf.PI * s, cos = Mathf.Cos(a), sin = Mathf.Sin(a);
            Vector3 point = mid + half * cos + 0.5f * (bow - fold) * sin + 0.5f * (bow + fold) * (sin * sin);
            if (s >= .5f) return point;
            // Crossing the chord of a wide kick draws the heel even closer
            // to the hip mid-push. Open the knee along the arc instead.
            // With fixed segment lengths, squared reach is affine in
            // the cosine of the knee angle (law of cosines).
            float squared = Mathf.Lerp(tuck.sqrMagnitude, stretch.sqrMagnitude, 2f * s);
            return point.normalized * Mathf.Sqrt(squared);
        }

        /// <summary>A point on the line from the tucked pose (0) to the stretched one (1) of a loop of the given size, in the same frame as Point.</summary>
        public Vector3 Along(float amplitude, float t, float tailwardDeg = 0f, float openingDeg = 0f)
        {
            Poses(amplitude, tailwardDeg, openingDeg, out var tuck, out var stretch);
            return Vector3.Lerp(tuck, stretch, t);
        }

        // the two poses for a loop size, shrunk toward each other about their middle
        private void Poses(float amplitude, float tailwardDeg, float openingDeg, out Vector3 tuck, out Vector3 stretch)
        {
            float catchAngle = tuckedAngle + openingDeg, finishAngle = stretchedAngle - 0.5f * openingDeg;
            float midAngle = 0.5f * (catchAngle + finishAngle), midReach = 0.5f * (tuckedReach + stretchedReach);
            float midOut = 0.5f * (tuckedOut + stretchedOut);
            tuck = Pose(midAngle + amplitude * (catchAngle - midAngle) - tailwardDeg, midReach + amplitude * (tuckedReach - midReach), midOut + amplitude * (tuckedOut - midOut));
            stretch = Pose(midAngle + amplitude * (finishAngle - midAngle) - tailwardDeg, midReach + amplitude * (stretchedReach - midReach), midOut + amplitude * (stretchedOut - midOut));
        }

        // back along the body and toward the belly at an angle (deg) from straight back, and out to the side
        private static Vector3 Pose(float angle, float reach, float outward) =>
            new Vector3(Mathf.Cos(angle * Mathf.Deg2Rad) * reach, outward, Mathf.Sin(angle * Mathf.Deg2Rad) * reach);

        // 0..1 over u, leaving 0 and reaching 1 at a slope of m (monotonic up to m = 3)
        private static float Ease(float u, float m) => u * u * (3f - 2f * u) + m * u * (1f - u) * (1f - 2f * u);
    }

    /// <summary>
    /// Turning, the hind feet kick out to either side: the hip opens each leg out round its dorso-ventral axis as the
    /// leg stretches through the push, none of it tucked and all of it stretched, and closes it again through the draw.
    /// Turned at the hip joint, the foot keeps its reach all round the loop: the leg neither folds up into the hip nor
    /// runs out of reach. The foot on the inside of the turn does the turning: it kicks back and out toward the
    /// middle of the turn, pushing the hindquarters the other way, so the head comes round. The outside foot kicks
    /// nearly straight back and carries the body on along its path. Turning on the spot, the inside foot's kick swings
    /// on round toward the middle of the turn, sculling the hindquarters around.
    /// </summary>
    [Serializable]
    public class HindTurn
    {
        [Tooltip("Yaw rate target (deg/s) that counts as a full turn.")]
        public float fullTurnRate = 90f;
        [Tooltip("Speed target (body lengths/s) from which the otter swims through its turns rather than turning on the spot.")]
        public float travelSpeedBL = 0.15f;
        [Tooltip("How far out the outside foot's kick swings, and the inside one's, at a full turn (deg).")]
        public float outerYaw = 8f;
        public float innerYaw = 45f;
        [Tooltip("Turning on the spot, how far round toward the middle of the turn (90 deg out) the inside foot's kick swings at a full turn.")]
        [Range(0f, 1f)] public float innerSteer = 0.75f;
        [Tooltip("Time constant of the kicks following the turn (s).")]
        public float response = 0.15f;
    }

    /// <summary>
    /// Sprinting prone the hind feet stop kicking: the legs stretch out behind along the hips, feet together under the
    /// tail and webs flat side by side, and heave up and down with the spine as one fluke, the feet running behind the
    /// hips like the end of a whip and the webs pitched into the water they meet; the tail keeps out of their way
    /// (TailRudder). The wave keeps the hind rhythm's beat, and the body swims along it (PathRider).
    /// </summary>
    [Serializable]
    public class FlukeStroke
    {
        public bool enabled = true;
        [Tooltip("Time constant of changing between kicking and the fluke (s).")]
        public float blendTime = 0.3f;
        [Header("Legs held out behind, from the hip joint")]
        [Tooltip("Ankle distance over the leg's length, and its angle toward the belly from straight back (deg): the legs run back under the tail, whose root sits just behind and above the hip joints, so held straight back they would run through it.")]
        public float reach = 0.96f;
        public float angle = 40f;
        [Tooltip("Gap between the webs' inner edges (m): each ankle sits half its web's width out from the hips' midline, so the webs lie together as one fluke.")]
        public float apart = 0.005f;
        [Header("Wave")]
        [Tooltip("How far the legs swing up and down about the hips on top of the hips' own pitch (deg), and how far behind the beat they run (cycles).")]
        public float sweep = 44f;
        [Range(0f, 1f)] public float lag = 0.75f;
        [Tooltip("Web pitch into the water it meets: its trailing edge rises as it sweeps down and drops as it sweeps up, by this share of the angle its path through the water makes with the heading (a short flat plate drives hardest at about half), at most attack (deg).")]
        public float feather = 0.5f;
        public float attack = 40f;
        [Tooltip("Time constant of the web turning to its pitch (s). With little way on the pitch flips right over at each end of the beat; flipping slower than the beat turns, the web spends the stroke pitched the wrong way and pushes the body back.")]
        public float pitchTime = 0.02f;
        [Tooltip("Web width as a multiple of its rest width.")]
        public float width = 1.3f;
    }

    /// <summary>
    /// Standing up in the water (Periscope) the hind feet tread water, pedalling half a cycle apart so one or the other
    /// always presses down, the body rising a little with each push (Periscope.bob). Each ankle runs an upright
    /// ellipse below the hip joint and a little ahead of it: the push comes down its front side, down and a little
    /// back, the web spread with its sole square to the push; the
    /// recovery goes up its back side, the ankle relaxed, so the web trails down edge-on and slices up through the
    /// water (FlipperPose, hinged about the push). The ankle turns the web over at the top and the bottom, where the
    /// foot barely moves up or down. The more lift the stand asks of the treading (Periscope.Lift), the deeper and
    /// quicker the strokes. The ellipse is set in the world, upright whatever the spine's lean. Turning there, each
    /// foot's push tilts from down toward a sweep of its own: the outside foot's back and out along its side, in
    /// bigger strokes, the inside one's forward and in, in smaller ones, so the two push the hips round as a couple
    /// while still holding the body up.
    /// </summary>
    [Serializable]
    public class HindTread
    {
        public bool enabled = true;
        [Header("Ellipse from the hip joint, in leg lengths")]
        [Tooltip("Its middle: down from the hip joint, ahead of it toward where the belly faces, and out to the leg's side.")]
        public float down = 0.62f;
        public float ahead = 0.15f;
        public float outward = 0.2f;
        [Tooltip("Half its length along the push and half its width across it, at full size.")]
        public float depth = 0.36f;
        public float width = 0.08f;
        [Tooltip("How far the push leans back from straight down (deg).")]
        public float lean = 15f;
        [Tooltip("Where the knee points from the hip joint: ahead and out (leg lengths; the IK's pole).")]
        public float kneeAhead = 1f;
        public float kneeOut = 0.3f;
        [Tooltip("Share of the stroke over which the web turns over between square and edge-on, about the top and about the bottom.")]
        [Range(0.05f, 0.4f)] public float turnover = 0.2f;
        [Header("Size and pace")]
        [Tooltip("Lift asked of the treading (N) that takes the strokes to their full size and pace.")]
        public float fullLift = 3f;
        [Tooltip("Stroke size with no lift asked, as a share of the full one.")]
        [Range(0.1f, 1f)] public float lightAmplitude = 0.5f;
        [Tooltip("Strokes per second with no lift asked and at full lift.")]
        public float lightRate = 0.6f;
        public float fullRate = 0.9f;
        [Header("Turning, at a full turn (HindTurn.fullTurnRate)")]
        [Tooltip("How far each foot's push tilts from down toward its sweep (deg).")]
        public float sweep = 35f;
        [Tooltip("Which way the outside foot sweeps: back, turned out toward its side (deg); and the inside one: forward, turned in (deg).")]
        public float outerSwing = 30f;
        public float innerSwing = 30f;
        [Tooltip("How much bigger the outside foot's strokes get and how much smaller the inside one's, as shares of the stroke.")]
        public float outerGrow = 0.3f;
        public float innerShrink = 0.3f;

        /// <summary>How square the web is at a phase (0 = top, the push to 0.5, the recovery after): 1 through the push, 0 edge-on through the recovery.</summary>
        public float Square(float phase)
        {
            float u = Mathf.Repeat(phase + 0.5f * turnover, 1f);
            return u < turnover ? Mathf.SmoothStep(0f, 1f, u / turnover)
                : u < 0.5f ? 1f
                : u < 0.5f + turnover ? 1f - Mathf.SmoothStep(0f, 1f, (u - 0.5f) / turnover)
                : 0f;
        }
    }

    /// <summary>
    /// Turns the hind flippers at the ankle and toes, on top of the IK. Kicking, the web hinges at the ankle, about the
    /// axis across the foot: from trailing straight back along the heading to square to it, toes toward the belly and
    /// turned out to the side, more so on the back, where the belly side is the surface. Through the push the ankle
    /// sets the sole square to the push and the web spreads; over the last of it the ankle points the foot, whipping the
    /// web back through the water. Through the draw the ankle is relaxed: the web folds back on its hinge to trail
    /// straight back along the heading, out of the water streaming past, and closes. Throughout it gives way to the
    /// water pressing on its top, so it never hooks forward against the flow. The hinge is set in the kick's own frame,
    /// its loop swung out for a turn, so the web pushes square to the way the leg actually sweeps. Treading water
    /// (HindTread) the push is down: square, the sole presses down, toes ahead; relaxed, the toes trail down.
    /// In the fluke the web lies level, toes trailing back, and pitches into the water it meets.
    /// The web is carried on the shin by its joints: the ankle flexes it about the axis across the foot, and it turns out
    /// about the foot's length and splays in its own plane, each only so far. Its pose is held in the hip's space, so it
    /// keeps its line while the shin swings under it, as those three angles within their ranges: wherever the leg takes
    /// the foot, the web turns only as far as its joints let it and stops there, rather than swinging the long way round.
    /// </summary>
    [Serializable]
    public class FlipperPose
    {
        public bool enabled = true;
        [Header("Hinge at the ankle: from trailing straight back to square, toes toward the belly")]
        [Tooltip("How far the flexed toes turn out from the belly to the side, on the belly and on the back (deg). On the back the belly side is the surface: turned out, the standing web stays under it.")]
        public float turnOut = 15f;
        public float backTurnOut = 45f;
        [Header("Push: set square, then whipped back")]
        [Tooltip("How fast the ankle flexes the web on its own as the push begins (deg/s), while its sole still faces across the heading; the water pressing on the sole flexes it square.")]
        public float catchSpeed = 1600f;
        [Tooltip("Last share of the push over which the ankle points the foot, whipping the web back.")]
        [Range(0f, 0.6f)] public float whip = 0.3f;
        [Header("Swing on the hinge")]
        [Tooltip("Time constant of the web swinging on its hinge (s), and the fastest it swings (deg/s).")]
        public float hingeTime = 0.02f;
        public float maxHingeSpeed = 1500f;
        [Header("Joints, from the web's rest in the plane the leg bends in")]
        [Tooltip("How far the ankle flexes the web about the axis across the foot, parallel to the knee (deg): + the toes toward the belly side, the sole toward where they pointed (90 = square to the shin), - pointing the foot. On the back the shin hangs down from the raised knee, so the web trailing back is already flexed about 90.")]
        public Vector2 flex = new Vector2(-80f, 155f);
        [Tooltip("How far the sole then turns about the foot's length, + out to the leg's side (deg). Kept well short of 90, where flex and splay would lose their meaning.")]
        public Vector2 evert = new Vector2(-45f, 70f);
        [Tooltip("How far the toes then splay in the web's own plane, + out to the leg's side (deg). On the back the leg bends in a plane skewed out from the knee, and the web turned out under the surface lies well round from the shin's line.")]
        public Vector2 splay = new Vector2(-145f, 55f);
        [Tooltip("How far short of each end of a joint's range its stop begins to take the web along as the leg swings under it (deg). The web eases onto the leg's swing instead of being caught at the end all at once.")]
        public float cushion = 20f;
        [Tooltip("Share of the flex taken at the ankle (the IK chain's end bone); the toe fan takes the rest of the turn. Only when the IK leaves the end bone's rotation alone.")]
        [Range(0f, 1f)] public float ankleShare = 0.5f;
        [Tooltip("Time constant of the web following its hinge (s). The water damps it far more than its weight carries it on, so it eases straight in, never swinging past.")]
        public float turnTime = 0.02f;
        [Tooltip("Time constant of filtering the ankle and web velocities inferred from consecutive IK poses (s). This removes frame-to-frame IK noise before it can turn the web.")]
        public float flowFilterTime = 0.05f;
        [Tooltip("Time constant of the web taking up its kicking pose as a kick starts and lying back as it stops (s).")]
        public float standTime = 0.25f;
        [Tooltip("Web width while pushing and while drawing forward, as multiples of its rest width: toes spread wide and drawn together.")]
        public float spread = 1.25f;
        public float fold = 0.75f;
        [Header("Prone kick")]
        [Tooltip("How strongly the short prone kick sets the web by phase rather than waiting for water to set the hinge.")]
        [Range(0f, 1f)] public float surfaceSet = 1f;
        [Tooltip("Maximum turn from ribbon-back toward this flipper's own power sweep (deg). Zero aims only along the ribbon.")]
        [Range(0f, 80f)] public float surfaceSweepAim = 76f;
        [Tooltip("Additional toe-fan width at the catch, relative to the rest width.")]
        [Range(0f, 0.5f)] public float surfaceSpread = 0.16f;
        [Tooltip("Additional outward ankle travel during the catch, as a fraction of leg length.")]
        [Range(0f, 0.2f)] public float surfaceOpen = 0.08f;

        /// <summary>Follows a measured flow without passing its frame-to-frame finite-difference noise straight on.</summary>
        public static Vector3 FilterFlow(Vector3 current, Vector3 measured, float timeConstant, float dt) =>
            Vector3.Lerp(current, measured, 1f - Mathf.Exp(-dt / Mathf.Max(1e-4f, timeConstant)));
    }

    /// <summary>
    /// The supine and upright poses hold the paws against the chest. Prone wrists start
    /// farther apart under the ribs, fingers pointing aft. As the dolphin drive rises the
    /// scapulae retract and each arm folds along its side unless it is working a stroke.
    /// </summary>
    [Serializable]
    public class ChestRest
    {
        public bool enabled = true;
        [Tooltip("How far toward their place on the chest and belly the forepaws tuck in the dolphin wave.")]
        [Range(0f, 1f)] public float sprintTuck = 1f;
        [Tooltip("How far out from the midline each wrist lies, as a share of the trunk's half width.")]
        [Range(0f, 1f)] public float apart = 0.4f;
        [Tooltip("How far the wrist reaches back over the chest from the shoulder, as a share of the arm's length: as far back from the head as the arm lies at ease.")]
        [Range(0.3f, 1f)] public float reach = 0.9f;
        [Tooltip("Wrist height above the skin (m): the paw's thickness from the wrist to its palm, and a little more.")]
        public float lift = 0.012f;
        [Tooltip("How far the fingers turn in toward the midline from pointing straight back along the belly (deg).")]
        [Range(0f, 90f)] public float inward = 25f;
        [Header("Upright rest")]
        [Tooltip("From the shoulder in arm lengths, along the trunk toward the tail, outward from the midline, and out from the belly.")]
        public Vector3 uprightWrist = new Vector3(.945f, -.095f, .54f);
        [Tooltip("Fingers inward along the ribs while treading (degrees).")]
        [Range(0f, 90f)] public float uprightInward = 27f;
        [Header("Prone and Dolphin rest")]
        [Tooltip("Use separate, chest-local wrist and elbow poses under the sternum, rather than the model's dangling rest and the supine tuck.")]
        public bool proneTuck = true;
        [Tooltip("Distance of the prone wrists off the midline, as a share of the measured chest half width.")]
        [Range(0.2f, 0.8f)] public float proneApart = 0.50f;
        [Tooltip("How far behind the shoulders the prone wrists lie, in arm lengths.")]
        [Range(0.1f, 0.9f)] public float proneBack = 0.85f;
        [Tooltip("Ventral reach from the shoulder in arm lengths when resting under the ribs.")]
        [Range(0.35f, 0.65f)] public float proneDrop = 0.49f;
    }

    /// <summary>
    /// A forepaw in the water trails the chest's turning: as the chest swings it round on its shoulder the water holds it
    /// back, and it catches up as the chest settles, so it lags the chest's turn, bank and pitch by the chest's turning
    /// rate times lagTime. A stroking paw drives itself; one out of the water, on the chest on the back, rides with it
    /// and eases back from however far it trailed.
    /// </summary>
    [Serializable]
    public class ForeFollow
    {
        public bool enabled = true;
        [Tooltip("Time constant of a trailing paw easing back to rest on the chest (s).")]
        public float lagTime = 0.08f;
        [Tooltip("The most a paw trails the chest (deg).")]
        public float maxLag = 40f;
        [Tooltip("Depth over which the wrist goes from out of the water to in it (m), about the paw's thickness.")]
        public float wetDepth = 0.01f;
    }

    /// <summary>
    /// Forepaws in a roll over, paced by how far the chest has rolled, as the spine actually rolls it; round a roll's
    /// coil the way's paddle takes its place (LimbStrokeAnimator.foreCurve). The paw on the
    /// side the body rolls down onto takes one big stroke across the roll, in the plane the shoulder turns in about the
    /// chest's length: reaching out for the catch toward the side facing down as the roll starts (the belly, rolling
    /// onto the back; the back, rolling onto the belly) and riding round with the chest, it sweeps round the shoulder
    /// to the side facing down as the roll ends, faster than the chest rolls, so it goes back through the water against
    /// the roll and pulls the body over; the shoulder blade reaches it out and draws it back. The spine sets off fast
    /// and slows as it settles, so the sweep is in the later part of the roll, which a shoulder can outrun; as the roll
    /// settles the paw comes round, folding in to its new rest. The paw on the side coming up presses in, its shoulder
    /// blade drawn back, and is at its new rest by the time the chest is half over. Standing up in the water (Periscope)
    /// the stroke gives way as far as the otter stands: the sweep goes round level at the shoulder there, out of the
    /// water, and the paws stay on the chest.
    /// </summary>
    [Serializable]
    public class ForeRoll
    {
        public bool enabled = true;
        [Header("Arc round the shoulder: angles from straight out toward the side facing down (deg)")]
        [Tooltip("Where the arm catches the water, toward the side facing down as the roll starts, and where it finishes, toward the side facing down as it ends: the sweep between them must outrun the chest's roll through it.")]
        public float catchAngle = 60f;
        public float finishAngle = 60f;
        [Tooltip("Where the arm comes round to, toward the belly, as it folds in to its new rest.")]
        public float foldAngle = 70f;
        [Tooltip("How far ahead of the shoulder the wrist reaches at the catch and at the finish (arm lengths).")]
        public float catchForward = 0.35f;
        public float finishForward = -0.1f;
        [Tooltip("Shoulder to wrist over the arm's length through the sweep, and folded in at its new rest.")]
        public float reach = 0.95f;
        public float foldReach = 0.5f;
        [Header("Pace: shares of the roll (the angle rolled over 180 deg)")]
        [Tooltip("By when the arm has reached out for its catch, where its sweep starts and finishes, and by when the paw coming up has settled at its new rest.")]
        [Range(0.01f, 0.5f)] public float reachBy = 0.15f;
        [Range(0f, 0.8f)] public float sweepFrom = 0.4f;
        [Range(0.3f, 0.95f)] public float finishAt = 0.85f;
        [Range(0.05f, 1f)] public float settleBy = 0.5f;
        [Tooltip("Roll the chest keeps from the bank into a turn not quite taken out (deg); within it of either posture the roll is over.")]
        public float settled = 10f;
        [Tooltip("Time constant of the stroke taking hold and letting go (s): the chest rolls fastest as it sets off.")]
        public float holdTime = 0.04f;

        /// <summary>How much of the stroke the leading paw is taking at a share of the roll: reaching out, then folding in.</summary>
        public float Hold(float progress) =>
            Mathf.SmoothStep(0f, 1f, progress / reachBy) * (1f - Mathf.SmoothStep(0f, 1f, (progress - finishAt) / (1f - finishAt)));

        /// <summary>The leading wrist's direction from the shoulder at a share of the roll, in the shoulder's frame (x forward,
        /// y out, z toward the belly) and over the arm's length; how far round the sweep it is (0 at the catch, 1 at the
        /// finish) and how far it has folded in. <paramref name="toBack"/>: rolling onto the back, the belly faces down first.</summary>
        public Vector3 Point(float progress, bool toBack, out float along, out float fold)
        {
            along = Mathf.SmoothStep(0f, 1f, (progress - sweepFrom) / Mathf.Max(1e-3f, finishAt - sweepFrom));
            fold = Mathf.SmoothStep(0f, 1f, (progress - finishAt) / (1f - finishAt));
            float down = toBack ? 1f : -1f;
            float a = Mathf.Lerp(down * Mathf.Lerp(catchAngle, -finishAngle, along), foldAngle, fold) * Mathf.Deg2Rad;
            var dir = new Vector3(Mathf.Lerp(catchForward, finishForward, along), Mathf.Cos(a), Mathf.Sin(a)).normalized;
            return dir * Mathf.Lerp(reach, foldReach, fold);
        }
    }

    /// <summary>
    /// Moves the limb IK targets along stroke paths from OtterLocomotionBrain's rhythm: phase and strength per limb,
    /// so the limbs show what the allocation asks of them. Hind feet draw in and kick out on a loop about the hip joint
    /// (HindKick), splay out to either side in a turn (HindTurn), sprinting prone hold out behind as a fluke
    /// (FlukeStroke), and standing up in the water tread it (HindTread); forepaws paddle round the shoulder, the
    /// shoulder blade reaching and drawing it (ForePaddle), and rest when they have nothing to do: under the chest on the belly, on
    /// the chest and belly on the back and tucked there in the dolphin wave (ChestRest), and standing up in the water
    /// (Periscope) they are held there and do not paddle, nor stroke rolling over; in the water they trail the chest's turning (ForeFollow). Rolling
    /// over, the paw on the side going down sweeps back through the water against the roll and the other settles at its
    /// new rest, both as far as the chest has actually rolled (ForeRoll); round a roll's coil the paw on the outside of
    /// the way's bend sideways paddles it round instead, as round a turn (foreCurve). Paths hang
    /// off the chest / hip bone, so they follow the spine's bend and roll. After the IK solve the hind flippers are turned at
    /// the ankle and toes (FlipperPose) to paddle, square through the push and trailing in the flow through the draw;
    /// the forepaws are turned square through their sweep and edge-on through the recovery, and on the back laid flat on the chest.
    /// Runs after the spine and before the IK solve.
    /// </summary>
    [DefaultExecutionOrder(300)]
    [DisallowMultipleComponent]
    public class LimbStrokeAnimator : MonoBehaviour
    {
        [Tooltip("Found on this object when empty.")]
        public OtterLocomotionBrain brain;
        [Tooltip("Found on this object when empty; without it the forepaws paddle and hang under the chest standing up as lying on the belly.")]
        public Periscope periscope;
        [Tooltip("Found on this object when empty; without it the forepaws take no part in a maneuver's curve.")]
        public PathRider track;
        private FloatingIdle floatingIdle;
        [Tooltip("The kick on the belly.")]
        public HindKick hindKick = new HindKick();
        [Tooltip("Tip the hind kick toward the tail by this many degrees in ordinary prone surface cruise, so the feet push back even when the rump stays level.")]
        [Range(0f, 30f)] public float surfaceCruiseKickTilt = 24f;
        [Tooltip("Widen the rear kick's arc on the prone ribbon: tuck forward before the feet sweep back (degrees).")]
        [Range(0f, 20f)] public float surfaceCruiseKickOpening = 12f;
        [Tooltip("Under water the body lies straight along its way, where on the surface the pushes hold the rump up and the kick with it (SpineKickWave): the kick on the belly tilts round toward the tail as far (deg), so the feet drive along the way as they do there.")]
        public float underwaterTilt = 30f;
        [Tooltip("Ankle path from a flexed knee to a downward, tailward drive on the back. Positive angles point toward the belly.")]
        public HindKick backKick = new HindKick
        {
            tuckedReach = 0.44f, tuckedAngle = 63f, stretchedReach = 0.94f, stretchedAngle = -15f,
            tuckedOut = 0.36f, stretchedOut = 0.36f, drawFold = 0.1f, pushBow = 0.055f,
            kneeForward = 0.44f, kneeBelly = 0.82f, kneeOut = 0.1f, lightAmplitude = 1f,
        };
        public HindTurn hindTurn = new HindTurn();
        public FlukeStroke fluke = new FlukeStroke();
        public HindTread tread = new HindTread();
        public FlipperPose flipper = new FlipperPose();
        public ForePaddle forePaddle = new ForePaddle();
        public ChestRest chestRest = new ChestRest();
        public ForeFollow foreFollow = new ForeFollow();
        public ForeRoll foreRoll = new ForeRoll();
        [Tooltip("Round a roll's coil the forepaws paddle the way the body turns, the coil and any turn under it as one, its roll about the spine first (curveRollWeight; PathRider.TurnAhead): one paw sweeps its arc round the shoulder turned so the fan it sweeps goes round against the turn, pressing the water the way that turns the body (a roll and a rise as one push down and out), once for so many degrees it turns (the rhythm's foreTurnPerStroke, at its paddling rates), and only in the water; the paw whose arc does so best, neither where none would. The rhythm's paddles and the roll's own stroke (ForeRoll) give way to it.")]
        public bool foreCurve = true;
        [Tooltip("How many times over the body's roll about its spine counts against the rest of its turn in which way a forepaw's fan round a roll's coil goes round.")]
        [Min(1f)] public float curveRollWeight = 2f;
        [Tooltip("The most a forepaw's arc round a roll's coil is turned from the paddle's own sweep back so its fan goes round against the body's turn (deg); its middle never rises over the shoulder toward the back.")]
        [Range(0f, 120f)] public float maxCurveTurn = 90f;
        [Tooltip("How far ahead the forepaws read the way round a roll's coil (s): a paw reaches for its catch as a bend comes and sweeps through it, and a bend turning the way through less than half a stroke's worth there is let pass.")]
        public float curveAhead = 0.5f;
        [Tooltip("Time constant of a stroke growing in when a limb starts and fading out when it rests (s).")]
        public float sizeTime = 0.1f;
        [Tooltip("Time constant of the written IK targets (s); hides the jump when a new stroke changes direction.")]
        public float targetSmoothing = 0.03f;
        public bool drawGizmos = true;
        [Header("Paw paths")]
        [Tooltip("How much a hind sweep bends with the swum path at its own hip. Does not change the kick phase or the body wave.")]
        [Range(0f, 1f)] public float hindPathFollow = 0.65f;
        [Tooltip("How much a wet outside forepaw resists sliding forward through the power stroke. Does not add thrust.")]
        [Range(0f, 1f)] public float foreWaterGrip = 0.65f;
        [Tooltip("Optional inside-paw support on a sharp turn. Zero uses the outside paw alone, as in Otter-Ribbon-Final.")]
        [Range(0f, 1f)] public float insideBraceStrength;
        [Tooltip("Draw the four solved wrists/ankles in world space in Play Mode. Pale traces are out of water or recovering.")]
        public bool drawSolvedPawPaths;
        [Tooltip("Show the solved shoulder, elbow, wrist and digit base through the skin in Play Mode.")]
        public bool drawForelimbBones;

        private struct Limb
        {
            public bool valid;
            public Transform target, girdle;
            public Vector3 restLocal, forwardLocal, upLocal, currentLocal;
            /// <summary>The goals the written target and the web's angles were last easing toward (Ease).</summary>
            public Vector3 goalLocal, ankleGoal;
            /// <summary>Forepaw: where the wrist lies on the chest on the back (ChestRest), in girdle space; its rest without a chest.</summary>
            public Vector3 chestLocal, proneWristLocal, sprintOffset;
            public float foreTuck, ribRise, ribWrap;
            public float WristRise => Mathf.Clamp(ribRise, -.028f, .028f);
            public Vector3 fingerAxis, ribAnchor, midAnchor, rearAnchor;
            public bool hasProneWrist;
            /// <summary>Forepaw: the chain's end bone and its rest on the forearm; the normal of its inner face (toward the
            /// midline at rest, the palm laid on the chest on the back) and where its fingers point, in the paw's space.</summary>
            public Transform paw;
            public Quaternion pawRest;
            public Transform digits;
            public Quaternion digitsRest;
            public ForearmSkin forearmSkin;
            public SkinnedMeshRenderer hindSkin;
            public Mesh hindMesh;
            public int hindShape;
            public int hindFold;
            public float chestFold;
            public Vector3 palmLocal, fingersLocal;
            public float padReach;
            public bool hasCarryPose;
            public Quaternion graspRotation, lastCarryTurn, lastCarryPalm;
            public Vector3 lastCarrySlide, lastCarryPole;
            public Vector3 armAxisLocal, elbowLocal;
            public Vector3 reachFrom, sendFrom;
            public bool gripping;
            public float scoop, grasp;
            /// <summary>Forepaw: the chest's turn as the water lets the paw follow it (world, ForeFollow) and the chest's
            /// rotation it was taken against, how far the paw trails it (deg), and how much of the paw is in the water (0..1).</summary>
            public Quaternion carried, chestBefore;
            public bool hasCarried;
            public float lag, wet;
            // Previous free wrist and the horizontal difference from it while the paw catches water.
            public Vector3 freeWrist, waterSlip;
            public bool hasFreeWrist;
            public float brace;
            /// <summary>Forepaw: the shoulder blade (the chain root's parent, below the chest) and its rest; null without one.</summary>
            public Transform blade;
            public Quaternion bladeRest;
            public Vector3 bladeHome;
            /// <summary>Forepaw tangent oriented along the push (world), and how square the pad is to it (ForePaddle.Square).</summary>
            public Vector3 sweep;
            public float square;
            /// <summary>Forepaw: how far it has gone over to its rest on the chest (0..1, ChestRest), and how much of a roll's stroke it is taking (ForeRoll).</summary>
            public float supine, rolling;
            /// <summary>The chain's root joint (shoulder / hip joint) in girdle space.</summary>
            public Vector3 jointLocal;
            public float length;
            /// <summary>Current stroke size, a fraction of the full stroke: the paddle's arc for a forepaw, the kick loop for a hind foot.</summary>
            public float size;
            /// <summary>Forepaw: the size of its paddle round a roll's coil (foreCurve), as size is of the rhythm's, and how
            /// far it has taken it up (0..1).</summary>
            public float curve, curving;
            public float surfaceFollow, dolphinBend, hindBend;
            public Vector3 flowBend;
            public float fin;
            public Quaternion previousPalm;
            public bool previousPalmReady;
            /// <summary>Hind foot: how far its kick loop swings about the hip's dorso-ventral axis (deg, + = out).</summary>
            public float yaw;
            public AdvancedTwoBoneIK ik;
            /// <summary>Whether the scene limits the chain's mid joint (knee / elbow) about its rest pose.</summary>
            public bool kneeLimited;
            /// <summary>The IK's pole, which this places (a hind leg's always, a forepaw's while it paddles), and where the scene put it.</summary>
            public Transform pole;
            public Vector3 poleRestLocal;

            // hind flipper: the chain's end bone (the foot, hinged at the ankle) and the toe fan below it
            public Transform end, web;
            public Quaternion endRest, webRest;
            /// <summary>Web normal in the flipper's space (the face that is dorsal at rest), and where its toes point.</summary>
            public Vector3 normalLocal, toesLocal;
            /// <summary>The web's pose (toes forward, normal up) in girdle space; its rest in the leg's own frame (LegFrame);
            /// and whether the axis across it at rest (normal × toes) points out to the leg's side (+1) or in (-1).</summary>
            public Quaternion poseLocal, onLeg;
            public float side;
            /// <summary>That pose as the ankle's flex, evert and splay from the web's rest on the leg (deg, Angles), and the
            /// normal's turn from there (deg).</summary>
            public Vector3 ankle;
            public float turned;
            /// <summary>Middle of the web in the flipper's space, and half its width (m) from the skin's spread across it.</summary>
            public Vector3 centerLocal;
            public float webHalfWidth;
            public Vector3 webScale;
            public int widthAxis;
            /// <summary>How far the ankle is set for the push, and the web spread: 1 through the power stroke, falling to 0
            /// as the whip points the foot at its end, 0 through the relaxed draw.</summary>
            public float push;
            public float width;
            /// <summary>Hind foot: whether it is kicking, and its stroke's phase this frame, how fast that runs (cycles/s)
            /// and the power stroke's share of it, so its set for the push can be taken anywhere through the frame (PushBefore).</summary>
            public bool kicks;
            public float phase, rate, powerFraction;
            /// <summary>The web's swing on its ankle hinge (deg, FlipperPose), and how far it has taken up its kicking pose from rest (0..1).</summary>
            public float hinge, stand;
            /// <summary>The ankle in the world last frame, for its path through the water.</summary>
            public Vector3 lastAnkle;
            public bool hasLastAnkle;
            public Vector3 ankleFlow;
            public Vector3 surfaceAnkleFlow;
            /// <summary>In the fluke, which of the web's faces meets the water (±1, kept until the other is clearly nearer), 0 out of it.</summary>
            public float flukeFace;
            /// <summary>The web's middle in the world last frame where the leg carried it, before its turn, and the
            /// web's pitch into that path (deg).</summary>
            public Vector3 lastCarried;
            public bool hasLastCarried;
            public Vector3 carriedFlow;
            public float flukePitch;
        }

        private readonly Limb[] limbs = new Limb[OtterRig.LimbCount];
        private float surfaceKickAlignment;
        private const int PawTraceCapacity = 96;
        private struct PawTraceSample
        {
            public Vector3 position;
            public bool wetPower;
        }
        private PawTraceSample[,] pawTrace;
        private readonly int[] pawTraceNext = new int[OtterRig.LimbCount], pawTraceCount = new int[OtterRig.LimbCount];
        /// <summary>The chest and belly the forepaws lie on when on the back: its corners in the chest's space.</summary>
        private Vector3[] chestArea;
        private Transform chestBone, midRibs, rearRibs;
        private AfterLimbIK afterIK;
        private Water water;
        private DivePath dive;
        private bool started;
        /// <summary>The turn the hind kicks follow, -1..1 of a full turn, + = right.</summary>
        private float turn;
        /// <summary>The treading's beat (cycles, the left foot's; the right runs half a cycle on), and how far toward
        /// its full size and pace the lift asked of it takes it (0..1).</summary>
        private float treadPhase, treadLift;
        /// <summary>The roll over (ForeRoll): the posture it goes to, whether the chest is still on its way there, how far
        /// it has gone (0..1), which side leads (-1 left, +1 right, 0 not yet known), and how much of its stroke is under way.</summary>
        private Posture rollTo;
        private bool rollingOver;
        private float rollProgress = 1f;
        private int rollLead;
        private float rolling;
        /// <summary>The forepaws' paddle round a roll's coil (foreCurve): one stroke, the side whose paw takes it (-1
        /// left, +1 right, 0 neither), its arc's turn from the paddle's own (CurveTurn, on the chest) through this sweep
        /// and through the last, how far its fan was reckoned to go round against the body's turn (CurveFan), and whether
        /// it goes on after this cycle.</summary>
        private LimbStroke curve;
        private int curveSide;
        private Quaternion curveTurn = Quaternion.identity, curveTurnWas = Quaternion.identity;
        private float curveFan;
        private bool curveGoesOn;
        // the way the body turns (CurveAxis, unit), and how the way carries it, at each of CurveFan's points through a
        // sweep to come (world)
        private const int CurvePoints = 4;
        private readonly Vector3[] curveAxes = new Vector3[CurvePoints];
        private readonly Matrix4x4[] curveCarries = new Matrix4x4[CurvePoints];

        public bool HasLimbs => limbs.Any(l => l.valid);

        // Read the solved ankle, not its goal or the skin's extension blend shape.
        internal float HindExtension(LimbId id)
        {
            ref readonly var l = ref limbs[(int)id];
            if (!l.valid || l.ik == null || !l.ik.isActiveAndEnabled || l.length <= 1e-5f) return 0f;
            float reach = Vector3.Distance(l.ik.root.bone.position, l.ik.end.bone.position) / l.length;
            return Mathf.InverseLerp(0.64f, 0.98f, reach);
        }

        /// <summary>How far a hind foot's kick loop swings out for the turn (deg); 0 for a forepaw.</summary>
        public float KickYaw(LimbId limb) => limbs[(int)limb].yaw;

        /// <summary>How far the hind legs have gone over from kicking to the fluke (0..1).</summary>
        public float Fluke { get; private set; }
        /// <summary>The treading's beat (cycles from the left foot's top, HindTread) and its pace (cycles/s).</summary>
        public float TreadBeat => treadPhase;
        public float TreadRate => Mathf.Lerp(tread.lightRate, tread.fullRate, treadLift);
        /// <summary>The fluke's beat (cycles; the hind rhythm's phase) and strength (the hind drive, 0..1).</summary>
        public float FlukePhase { get; private set; }
        public float FlukeDrive { get; private set; }
        private float TuckAt(Vector3 position) => track != null ? track.JumpTuckAt(position) : 0f;

        private float Tuck(in Limb limb) => TuckAt(limb.web != null ? limb.web.TransformPoint(limb.centerLocal)
            : limb.ik != null && limb.ik.end.bone != null ? limb.ik.end.bone.position : transform.position);

        internal float JumpStreamline(LimbId limb) => Tuck(limbs[(int)limb]);

        internal void FollowDolphinPhase(float phase) => FlukePhase = Mathf.Repeat(phase, 1f);

        /// <summary>A hind flipper's ankle turn from rest (deg), how far it is set for the push (0..1), its web width, and
        /// its swing on the ankle hinge (deg, 0 = trailing straight back, 90 = square); zeros for a forepaw.</summary>
        public Vector4 FlipperState(LimbId limb)
        {
            var l = limbs[(int)limb];
            return l.web != null ? new Vector4(l.turned, l.push, l.width, l.hinge) : Vector4.zero;
        }

        internal Vector3 WebNormal(LimbId limb)
        {
            ref readonly var l = ref limbs[(int)limb];
            return l.web != null ? l.web.TransformDirection(l.normalLocal) : Vector3.zero;
        }

        /// <summary>The chest's roll over from the belly as the spine rolls it, without its bank into a turn (deg, + = right side down): 0 on the belly, ±180 on the back.</summary>
        public float ChestRoll { get; private set; }

        /// <summary>While the chest rolls over, the side whose forepaw takes the roll's stroke (-1 left, +1 right); 0 otherwise.</summary>
        public int RollLead => rollingOver ? rollLead : 0;

        /// <summary>How much of a roll's stroke a forepaw is taking (ForeRoll, 0..1), how far it has gone over to its rest on
        /// the chest (0..1), and the arm's angle about the chest's length in the world, shoulder to wrist from straight down
        /// (deg, the same way round as the chest turns when ChestRoll falls); zeros for a hind foot.</summary>
        public Vector3 ForeRolling(LimbId limb)
        {
            var l = limbs[(int)limb];
            if (!l.valid || !OtterRig.IsFore(limb)) return Vector3.zero;
            Vector3 axis = l.girdle.TransformDirection(l.forwardLocal);
            Vector3 arm = Vector3.ProjectOnPlane(l.ik.end.bone.position - l.ik.root.bone.position, axis);
            return new Vector3(l.rolling, l.supine, Vector3.SignedAngle(Vector3.ProjectOnPlane(-transform.up, axis), arm, axis));
        }

        /// <summary>How far a forepaw trails the chest's turning (deg, ForeFollow), and how much of it is in the water (0..1); zeros for a hind foot.</summary>
        public Vector2 ForeTrail(LimbId limb)
        {
            var l = limbs[(int)limb];
            return OtterRig.IsFore(limb) ? new Vector2(l.lag, l.wet) : Vector2.zero;
        }

        /// <summary>A forepaw's paddle (ForePaddle): the wrist from where the shoulder lies at rest, forward and out to its
        /// side (cm), how far the shoulder blade has taken the shoulder forward (cm), and how far it has taken up the
        /// paddle from rest (0..1), the rhythm's or round a roll's coil; zeros for a hind foot.</summary>
        public Vector4 ForePaddleState(LimbId limb)
        {
            var l = limbs[(int)limb];
            if (!l.valid || !OtterRig.IsFore(limb)) return Vector4.zero;
            KickAxes(l, out var joint, out var back, out var outward, out _);
            Vector3 wrist = l.ik.end.bone.position - joint;
            float reached = -Vector3.Dot(l.ik.root.bone.position - joint, back);
            return new Vector4(-Vector3.Dot(wrist, back) * 100f, Vector3.Dot(wrist, outward) * 100f, reached * 100f, Mathf.Max(PaddleEngagement(l.size), l.curving));
        }

        /// <summary>The forepaws' paddle round a roll's coil (foreCurve): the side whose paw takes it (-1 left, +1 right),
        /// how far through its cycle it is (0 at the catch), how far its arc is turned from the paddle's own (deg), and
        /// how far its fan was reckoned to go round against the body's turn as it was last aimed (CurveFan, cm²/s); zeros
        /// without one.</summary>
        public Vector4 CurvePaddle => curve.active
            ? new Vector4(curveSide, curve.phase, Quaternion.Angle(Quaternion.identity, CurveTurnAt(curve.phase)), curveFan * 1e4f) : Vector4.zero;

        /// <summary>The shoulder joint a forepaw's arcs go round, where it rests on the chest (world); zero for a hind foot.</summary>
        public Vector3 ForeShoulder(LimbId limb)
        {
            var l = limbs[(int)limb];
            return l.valid && OtterRig.IsFore(limb) ? l.girdle.TransformPoint(l.jointLocal) : Vector3.zero;
        }

        /// <summary>How square a forepaw is set to press on the water (0 edge-on .. 1 square); zero for a hind foot.</summary>
        public float ForeSquare(LimbId limb) => OtterRig.IsFore(limb) ? limbs[(int)limb].square : 0f;
        internal float DolphinPaddleBend(LimbId limb) => limbs[(int)limb].dolphinBend;
        /// <summary>Magnitude of the hip path correction applied to this ankle target, in metres.</summary>
        public float HindSweepBend(LimbId limb) => limbs[(int)limb].hindBend;
        /// <summary>Additional sweep displacement from current shear, in world metres.</summary>
        public Vector3 FlowBend(LimbId limb) => limbs[(int)limb].flowBend;
        internal float ForeSlip(LimbId limb) => limbs[(int)limb].waterSlip.magnitude;
        internal float InsideBraceWeight(LimbId limb) => limbs[(int)limb].brace;

        // Only the loaded part of a real sweep contributes, not the requested turn or the recovery stroke.
        internal float EffectiveForeStroke(LimbId limb)
        {
            if (!isActiveAndEnabled || brain == null || brain.Posture.Current != Posture.Prone
                || brain.Posture.IsFlipping || Upright > 0.25f || !OtterRig.IsFore(limb)) return 0f;
            ref readonly var l = ref limbs[(int)limb];
            var st = brain.Rhythm.limbs[(int)limb];
            if (!l.valid || !st.InPower || st.parking || water == null) return 0f;
            return PressWet(l.ik.end.bone.position) * PowerPulse(st, st.phase)
                * st.drive * PaddleEngagement(l.size) * l.square * (1f - l.brace);
        }

        /// <summary>For a turn of the chest (world, rad/s), the way a forepaw's fan round a roll's coil is to go round
        /// against (unit; zero for none): the turn with its roll about the spine counted curveRollWeight times over.</summary>
        public Vector3 CurveAxis(Vector3 spin)
        {
            var l = limbs[(int)(limbs[(int)LimbId.FL].valid ? LimbId.FL : LimbId.FR)];
            if (!l.valid) return Vector3.zero;
            KickAxes(l, out _, out var back, out _, out _);
            return (spin + (curveRollWeight - 1f) * Vector3.Project(spin, back)).normalized;
        }

        /// <summary>The way a forepaw's palm faces (world, unit; toward the midline at rest); zero for a hind foot.</summary>
        public Vector3 ForePalm(LimbId limb)
        {
            var l = limbs[(int)limb];
            return l.valid && l.paw != null && OtterRig.IsFore(limb) ? l.paw.TransformDirection(l.palmLocal).normalized : Vector3.zero;
        }

        /// <summary>A hind flipper's turn from its rest on the shin as the ankle's flex, evert and splay (deg, Angles); zeros for a forepaw.</summary>
        public Vector3 AnkleAngles(LimbId limb)
        {
            var l = limbs[(int)limb];
            return l.web != null ? l.ankle : Vector3.zero;
        }

        private void Awake()
        {
            if (brain == null) brain = GetComponent<OtterLocomotionBrain>();
            if (periscope == null) periscope = GetComponent<Periscope>();
        }

        // limb chains are captured on Start: when added while the scene loads, the IK components are not enabled yet;
        // and the track may be added after this
        private void Start()
        {
            if (track == null) track = GetComponent<PathRider>();
            floatingIdle = GetComponent<FloatingIdle>();
            Capture();
            water = FindFirstObjectByType<Water>();
            dive = brain != null && brain.controls != null ? brain.controls.DivePath : null;
            started = true;
            FreeKnees(true);
            afterIK = gameObject.AddComponent<AfterLimbIK>();
            afterIK.hideFlags = HideFlags.HideInInspector | HideFlags.DontSave;
            afterIK.Solved += PoseFlippers;
            afterIK.Solved += PosePaws;
            afterIK.Solved += UpdateForearmSkin;
            afterIK.Solved += RecordSolvedPawPaths;
        }

        private void OnEnable()
        {
            if (!started) return;
            FreeKnees(true);
        }

        private void OnDisable()
        {
            System.Array.Clear(pawTraceCount, 0, pawTraceCount.Length);
            RestoreFlippers();
            FreeKnees(false);
            for (int i = 0; i < limbs.Length; i++)
            {
                ref var l = ref limbs[i];
                if (!l.valid) continue;
                l.gripping = l.hasCarryPose = false;
                l.grasp = 0f;
                l.hasFreeWrist = false;
                l.armAxisLocal = l.elbowLocal = Vector3.zero;
                l.waterSlip = Vector3.zero;
                l.brace = 0f;
                if (l.pole != null) l.pole.localPosition = l.poleRestLocal;
                if (l.paw != null && !l.ik.alignEndRotation) l.paw.localRotation = l.pawRest;
                if (l.digits != null) l.digits.localRotation = l.digitsRest;
                if (l.blade != null) l.blade.SetLocalPositionAndRotation(l.bladeHome, l.bladeRest);
                l.forearmSkin?.Reset();
                if (l.hindSkin && l.ik) SetHindReach(ref l, 0f);
            }
        }

        // The hind knee's limits are set about the rig's nearly straight rest pose, which stops it short of the tuck the
        // draw folds it into; the IK's pole keeps it bending the right way.
        private void FreeKnees(bool free)
        {
            for (int i = 0; i < OtterRig.LimbCount; i++)
            {
                ref var l = ref limbs[i];
                if (l.valid && l.ik != null && l.kneeLimited && !OtterRig.IsFore((LimbId)i)) l.ik.mid.useEulerLimits = !free;
            }
        }

        private void OnDestroy()
        {
            if (afterIK != null) Destroy(afterIK);
        }

        // The stretch bones carry the chain. Their short twist children only
        // deform the skin. Never scale a parent of the paw or change the solver.
        private sealed class ForearmSkin
        {
            readonly Transform elbow, wrist, upperRoll, lowerRoll;
            readonly Vector3 upper, lower, rollOrigin, upperScale, lowerScale;
            readonly Quaternion elbowBind, wristBind, upperBind, lowerBind, shoulderBind;
            float extension;

            readonly SkinnedMeshRenderer skin;
            readonly int foldIndex;
            readonly int cuffIndex = -1;
            float cuffWeight;
            readonly Quaternion chestPose;
            public static ForearmSkin Find(Transform root, Transform mid, Transform end, SkinnedMeshRenderer[] skins)
            {
                if (mid.parent != root || end.parent != mid || !root.name.StartsWith("thigh_stretch_dupli_001.")) return null;
                Transform a = root.Find(root.name.Replace("stretch", "twist"));
                Transform b = mid.Find(mid.name.Replace("stretch", "twist"));
                return a && b && b != end ? new ForearmSkin(mid, end, a, b, skins) : null;
            }

            ForearmSkin(Transform mid, Transform end, Transform a, Transform b, SkinnedMeshRenderer[] skins)
            {
                string key = mid.name.EndsWith(".l", System.StringComparison.Ordinal) ? "ChestFoldL" : "ChestFoldR";
                // Fold orientation in spine_03.x space from the mirrored sculpt.
                // Fitting an axis to the spread of the bent fingers is ambiguous.
                float sign = key == "ChestFoldL" ? 1f : -1f;
                chestPose = Quaternion.LookRotation(new Vector3(sign * .358f, .293f, .88656f),
                    new Vector3(sign * .63538f, -.7722f, -.00137f));
                foreach (var renderer in skins)
                {
                    var mesh = renderer.sharedMesh;
                    if (!mesh) continue;
                    for (int i = 0; i < mesh.blendShapeCount; i++)
                    {
                        var name = mesh.GetBlendShapeName(i);
                        if (name != key && !name.EndsWith("." + key, System.StringComparison.Ordinal)) continue;
                        skin = renderer;
                        cuffIndex = mesh.GetBlendShapeIndex(key == "ChestFoldL" ? "GripCuffL" : "GripCuffR");
                        foldIndex = i;
                        break;
                    }
                    if (skin) break;
                }
                elbow = mid;
                wrist = end;
                upperRoll = a;
                lowerRoll = b;
                upper = mid.localPosition;
                lower = end.localPosition;
                elbowBind = mid.localRotation;
                wristBind = end.localRotation;
                upperBind = a.localRotation;
                upperScale = a.localScale;
                lowerScale = b.localScale;
                shoulderBind = mid.parent.localRotation;
                lowerBind = b.localRotation;
                rollOrigin = b.localPosition;
            }

            public void Reach(float ratio, float dt)
            {
                float extra = Mathf.Clamp(ratio - .96f, 0f, .09f);
                extension = Mathf.Lerp(extension, extra, 1f - Mathf.Exp(-19f * dt));
                elbow.localPosition = upper * (1f + extension);
                wrist.localPosition = lower * (1f + extension);
            }

            // Bounded axial component of the relative rotation. The product
            // is invariant under q -> -q and vanishes at a folded-back wrist.
            static Quaternion Roll(Quaternion delta, Vector3 axis, float amount)
            {
                axis.Normalize();
                float sin = 2f * delta.w * Vector3.Dot(new Vector3(delta.x, delta.y, delta.z), axis);
                return Quaternion.AngleAxis(amount * sin, axis);
            }

            public Quaternion Fold(Quaternion paw, Transform chest, float weight) =>
                skin ? Quaternion.Slerp(paw, chest.rotation * chestPose, weight) : paw;

            public void Turn(float fold, float grasp)
            {
                if (skin) skin.SetBlendShapeWeight(foldIndex, 100f * Mathf.SmoothStep(0f, 1f, fold));
                cuffWeight = Mathf.MoveTowards(cuffWeight, grasp, 6f * Time.deltaTime);
                float grip = Mathf.SmoothStep(0f, 1f, cuffWeight);
                if (skin && cuffIndex >= 0) skin.SetBlendShapeWeight(cuffIndex, 100f * grip);
                // Large reaches can wind the upper arm against the scapula.
                // Counter-rotate the twist helper around the humerus only.
                // The stretch bones and the solved paw stay untouched.
                Quaternion back = Quaternion.Inverse(elbow.parent.localRotation) * shoulderBind;
                AdvancedTwoBoneIK.SwingTwist(back, upper, out _, out var unwind);
                float brace = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(90f, 127f, Quaternion.Angle(back, Quaternion.identity)));
                brace *= Mathf.SmoothStep(0f, 1f, Mathf.Abs(unwind.w) / .16f);
                Quaternion roll = Roll(elbow.localRotation * Quaternion.Inverse(elbowBind), upper, 29f);
                upperRoll.localRotation = Quaternion.Slerp(roll, unwind, .8f * brace) * upperBind;
                // Only about a quarter of the shoulder ring follows the helper.
                // Recover the volume lost to linear blending of opposed rotations.
                upperRoll.localScale = upperScale * (1f + .78f * brace);
                // Carry some wrist flex as well as roll. Rotate the virtual
                // pivot near the wrist itself, keeping the mitt full in a tuck.
                Quaternion wristDelta = wrist.localRotation * Quaternion.Inverse(wristBind);
                // A strongly pronated free paw needs more support at the cuff.
                // Fade the ambiguous shortest arc near a half-turn.
                float cosine = Mathf.Abs(wristDelta.w);
                float wrapAmount = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.65f, .35f, cosine));
                float follow = Mathf.Lerp(.54f, .68f, wrapAmount) * Mathf.SmoothStep(0f, 1f, cosine / .13f);
                Quaternion cuff = Quaternion.Slerp(Quaternion.identity, wristDelta, follow);
                if (grip > 0f)
                {
                    // Twist Correction on the rig's existing, parallel skin bone.
                    // Both bones have roughly half the forearm weight. Pass the
                    // axial roll down the arm, keeping most flexion at the wrist.
                    AdvancedTwoBoneIK.SwingTwist(wristDelta, lower, out var swing, out var twist);
                    float stable = Mathf.SmoothStep(0f, 1f, Mathf.Abs(wristDelta.w) / .18f);
                    Quaternion wrap = Quaternion.Slerp(Quaternion.identity, swing, .21f)
                        * Quaternion.Slerp(Quaternion.identity, twist, .88f);
                    cuff = Quaternion.Slerp(cuff, wrap, grip * stable);
                }
                float tension = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(45f, 76f,
                    Quaternion.Angle(elbow.localRotation, elbowBind)));
                // A folded elbow compresses the cuff even before a grasp.
                // Keep this support through the handoff into a free stroke.
                float flex = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.9f, .68f, cosine));
                float volume = 1f + Mathf.Max(.62f * wrapAmount * (1f - grip),
                    .4f * tension * Mathf.Max(flex, grip));
                Vector3 pivot = wrist.localPosition * Mathf.Lerp(.85f, 1f, wrapAmount * (1f - grip));
                lowerRoll.localScale = lowerScale * volume;
                lowerRoll.localPosition = pivot + cuff * ((rollOrigin - pivot) * volume);
                lowerRoll.localRotation = cuff * lowerBind;
            }

            public void Reset()
            {
                extension = 0f;
                if (skin) skin.SetBlendShapeWeight(foldIndex, 0f);
                if (skin && cuffIndex >= 0) skin.SetBlendShapeWeight(cuffIndex, 0f);
                cuffWeight = 0f;
                if (elbow) elbow.localPosition = upper;
                if (wrist) wrist.localPosition = lower;
                if (upperRoll) { upperRoll.localScale = upperScale; upperRoll.localRotation = upperBind; }
                if (lowerRoll) { lowerRoll.localScale = lowerScale; lowerRoll.localRotation = lowerBind; lowerRoll.localPosition = rollOrigin; }
            }
        }

        private void UpdateForearmSkin()
        {
            if (!isActiveAndEnabled) return;
            for (int i = 0; i < limbs.Length; ++i)
            {
                ref var l = ref limbs[i];
                if (!l.valid || l.forearmSkin == null) continue;
                if (l.ik && l.ik.isActiveAndEnabled && l.ik.globalWeight > 0f) l.forearmSkin.Turn(l.chestFold * l.ik.globalWeight, l.grasp);
                else l.forearmSkin.Reset();
            }
        }

        private float FloatRest => floatingIdle && floatingIdle.isActiveAndEnabled ? floatingIdle.PoseWeight : 0f;

        private void RecordSolvedPawPaths()
        {
            if (!drawSolvedPawPaths || !isActiveAndEnabled)
            {
                if (pawTrace != null) System.Array.Clear(pawTraceCount, 0, pawTraceCount.Length);
                return;
            }
            if (brain == null || !brain.HasLimbGeometry) return;
            pawTrace ??= new PawTraceSample[OtterRig.LimbCount, PawTraceCapacity];
            float resetSpan = 0.6f * brain.Parameters.bodyLength;
            for (int i = 0; i < limbs.Length; i++)
            {
                ref readonly var l = ref limbs[i];
                if (!l.valid || !l.ik.isActiveAndEnabled) { pawTraceCount[i] = 0; continue; }
                Vector3 p = l.ik.end.bone.position;
                if (TryLastSolvedPaw((LimbId)i, out Vector3 last) && (p - last).sqrMagnitude > resetSpan * resetSpan)
                    pawTraceCount[i] = 0;
                bool wetPower = water != null && water.Depth(p) > 0f && (OtterRig.IsFore((LimbId)i)
                    ? l.square * Mathf.Max(Mathf.Max(PaddleEngagement(l.size), l.brace), l.curving, l.rolling) > 0.4f : l.push > 0.4f);
                pawTrace[i, pawTraceNext[i]] = new PawTraceSample { position = p, wetPower = wetPower };
                pawTraceNext[i] = (pawTraceNext[i] + 1) % PawTraceCapacity;
                pawTraceCount[i] = Mathf.Min(pawTraceCount[i] + 1, PawTraceCapacity);
            }
        }

        internal bool TryLastSolvedPaw(LimbId limb, out Vector3 position)
        {
            int i = (int)limb;
            position = pawTraceCount[i] == 0 ? Vector3.zero : pawTrace[i, (pawTraceNext[i] + PawTraceCapacity - 1) % PawTraceCapacity].position;
            return pawTraceCount[i] > 0;
        }

        private void Capture()
        {
            var chains = OtterRig.FindLimbChains(transform);
            var skins = GetComponentsInChildren<SkinnedMeshRenderer>();
            for (int i = 0; i < OtterRig.LimbCount; i++)
            {
                var ik = chains[i];
                if (ik == null || ik.target == null) { limbs[i] = default; continue; }
                var girdle = OtterRig.Girdle(ik.root.bone);
                Vector3 a = ik.root.bone.position, b = ik.mid.bone.position, c = ik.end.bone.position;
                Vector3 rest = girdle.InverseTransformPoint(ik.target.position);
                limbs[i] = new Limb
                {
                    valid = true,
                    target = ik.target,
                    girdle = girdle,
                    restLocal = rest,
                    chestLocal = rest,
                    currentLocal = rest,
                    goalLocal = rest,
                    forwardLocal = girdle.InverseTransformDirection(transform.forward),
                    upLocal = girdle.InverseTransformDirection(transform.up),
                    jointLocal = girdle.InverseTransformPoint(a),
                    length = Vector3.Distance(a, b) + Vector3.Distance(b, c),
                    ik = ik,
                    kneeLimited = ik.mid.useEulerLimits,
                    pole = ik.pole,
                    poleRestLocal = ik.pole != null ? ik.pole.localPosition : Vector3.zero,
                };
                if (OtterRig.IsFore((LimbId)i))
                {
                    CapturePaw(ref limbs[i], ik);
                    limbs[i].forearmSkin = ForearmSkin.Find(ik.root.bone, ik.mid.bone, ik.end.bone, skins);
                }
                else
                {
                    CaptureFlipper(ref limbs[i], ik);
                    foreach (var skin in skins)
                    {
                        if (!skin.sharedMesh || System.Array.IndexOf(skin.bones, ik.root.bone) < 0) continue;
                        limbs[i].hindSkin = skin;
                        break;
                    }
                }
            }
            if (!HasLimbs) Debug.LogWarning($"[LimbStrokeAnimator] No limb IK chains with targets under '{name}'.", this);
            MeasureChest();
        }

        // The chest and belly the forepaws lie on when on the back: the trunk's skin, all of it but what follows the neck
        // and the forelimbs, from the shoulders back to the hip joint, mapped as the height of its belly side over a grid
        // along the chest's own axes. Each wrist lies out from the midline, as far back from the head as the arm reaches
        // at ease.
        private void MeasureChest()
        {
            chestArea = null;
            var left = limbs[(int)LimbId.FL];
            var right = limbs[(int)LimbId.FR];
            var neck = OtterRig.FindActiveBone(transform, OtterRig.Neck[0]);
            var hip = OtterRig.FindActiveBone(transform, OtterRig.Hip);
            if (!left.valid || !right.valid || left.girdle != right.girdle || neck == null || hip == null) return;
            var chest = left.girdle;
            Vector3 origin = chest.position;
            Vector3 fwd = chest.TransformDirection(left.forwardLocal).normalized;
            Vector3 dorsal = Vector3.ProjectOnPlane(chest.TransformDirection(left.upLocal), fwd).normalized;
            Vector3 side = Vector3.Cross(dorsal, fwd);
            Vector3 Axes(Vector3 w) { w -= origin; return new Vector3(Vector3.Dot(w, fwd), Vector3.Dot(w, side), Vector3.Dot(w, dorsal)); }
            Vector3 Local(Vector3 a) => chest.InverseTransformPoint(origin + fwd * a.x + side * a.y + dorsal * a.z);

            var skipped = new HashSet<Vector3Int>();
            foreach (var bone in new[] { neck, left.ik.root.bone, right.ik.root.bone })
            {
                var skin = OtterRig.FollowingVertices(bone);
                if (skin != null) foreach (var p in skin) skipped.Add(Key(p));
            }
            float front = 0.5f * (Axes(left.ik.root.bone.position).x + Axes(right.ik.root.bone.position).x);
            float back = Axes(hip.position).x;
            var trunk = new List<Vector3>();
            var baked = new Mesh();
            foreach (var skin in GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!skin.enabled || skin.sharedMesh == null) continue;
                skin.BakeMesh(baked, true);
                foreach (var v in baked.vertices)
                {
                    Vector3 w = skin.transform.TransformPoint(v);
                    Vector3 a = Axes(w);
                    if (a.x <= front && a.x >= back && !skipped.Contains(Key(w))) trunk.Add(a);
                }
            }
            Destroy(baked);
            if (trunk.Count < 16) return;

            var widths = trunk.Select(a => Mathf.Abs(a.y)).OrderBy(y => y).ToList();
            float half = widths[Mathf.RoundToInt(0.9f * (widths.Count - 1))];
            if (half <= 1e-4f) return;
            float cell = half / 6f;
            var belly = new Dictionary<Vector2Int, float>();
            foreach (var a in trunk)
            {
                var k = new Vector2Int(Mathf.FloorToInt(a.x / cell), Mathf.FloorToInt(a.y / cell));
                belly[k] = belly.TryGetValue(k, out var z) ? Mathf.Min(z, a.z) : a.z;
            }
            // the belly side under a point: the lowest skin in its cell and those about it
            bool Under(float x, float y, out float h)
            {
                h = float.MaxValue;
                int i = Mathf.FloorToInt(x / cell), j = Mathf.FloorToInt(y / cell);
                for (int di = -1; di <= 1; di++)
                    for (int dj = -1; dj <= 1; dj++)
                        if (belly.TryGetValue(new Vector2Int(i + di, j + dj), out var z)) h = Mathf.Min(h, z);
                return h < float.MaxValue;
            }

            midRibs = OtterRig.FindActiveBone(transform, "spine_02.x");
            rearRibs = OtterRig.FindActiveBone(transform, OtterRig.Lumbar);
            var r = chestRest;
            float arm = Mathf.Min(left.length, right.length);
            float proneX = Mathf.Max(back, front - r.proneBack * arm);
            float proneY = r.proneApart * half;
            float shoulderHeight = 0.5f * (Axes(left.ik.root.bone.position).z + Axes(right.ik.root.bone.position).z);
            float drop = r.proneDrop * arm;
            // Use the measured shoulder plane for both sides. The folded elbows
            // can be lower than the belly in the skinned mesh at bind time.
            var proneLeft = new Vector3(proneX, -proneY, shoulderHeight - drop);
            var proneRight = new Vector3(proneX, proneY, shoulderHeight - drop);
            bool proneFits = Vector3.Distance(proneLeft, Axes(left.ik.root.bone.position)) < 0.99f * left.length
                && Vector3.Distance(proneRight, Axes(right.ik.root.bone.position)) < 0.99f * right.length;
            for (int i = 0; i < OtterRig.LimbCount; i++)
            {
                if (!OtterRig.IsFore((LimbId)i)) continue;
                ref var l = ref limbs[i];
                Vector3 shoulder = Axes(l.ik.root.bone.position);
                if (proneFits)
                {
                    l.proneWristLocal = Local((LimbId)i == LimbId.FL ? proneLeft : proneRight);
                    KickAxes(l, out _, out var tailward, out var outside, out var underside);
                    // Give each relaxed paw its own channel outside the sternum. The
                    // shoulder blade retracts as drive rises, bringing it back along the ribs.
                    l.proneWristLocal += l.girdle.InverseTransformVector(
                        arm * (.022f * tailward + .112f * outside + .066f * underside));
                    l.sprintOffset = l.girdle.InverseTransformVector(
                        arm * (.069f * tailward - .039f * outside - .037f * underside));
                    if (midRibs && rearRibs)
                    {
                        Vector3 pad = chest.TransformPoint(l.proneWristLocal) + .28f * arm * tailward;
                        l.ribAnchor = chest.InverseTransformPoint(pad);
                        l.midAnchor = midRibs.InverseTransformPoint(pad);
                        l.rearAnchor = rearRibs.InverseTransformPoint(pad);
                    }
                    l.hasProneWrist = true;
                }
                float y = Mathf.Sign(shoulder.y) * r.apart * half;
                for (float x = front; x >= back; x -= 0.25f * cell)
                {
                    // right behind the shoulders the chest's own skin goes with the arms, only the back's is left
                    if (!Under(x, y, out var h) || h > 0f) continue;
                    var wrist = new Vector3(x, y, h - r.lift);
                    if ((wrist - shoulder).magnitude > r.reach * l.length) break;
                    l.chestLocal = Local(wrist);
                }
            }
            float level = Under(0.5f * (front + back), 0f, out var mid) ? mid : 0f;
            chestBone = chest;
            chestArea = new[] { Local(new Vector3(front, -half, level)), Local(new Vector3(front, half, level)), Local(new Vector3(back, half, level)), Local(new Vector3(back, -half, level)) };
        }

        private static Vector3Int Key(Vector3 w) => new Vector3Int(Mathf.RoundToInt(w.x * 1e4f), Mathf.RoundToInt(w.y * 1e4f), Mathf.RoundToInt(w.z * 1e4f));

        // a forepaw on the back lies on the chest; rolling over, it moves between there and its rest under the chest
        private Vector3 RestLocal(int i, in Limb l) =>
            OtterRig.IsFore((LimbId)i) && chestRest.enabled
                ? Vector3.Lerp(HasBellyRest(l) ? l.proneWristLocal + l.foreTuck * l.sprintOffset : l.restLocal, l.chestLocal, OnChest(l)) : l.restLocal;

        private bool HasBellyRest(in Limb l) => chestRest.enabled && chestRest.proneTuck && l.hasProneWrist;
        private float BellyRest(in Limb l) => HasBellyRest(l) ? 1f - Mathf.Max(l.supine, Upright) : 0f;

        // Supine and upright arms share the old chest pose. Only a rig without the
        // separate prone tuck needs the old flat palm for Dolphin as well.
        private float OnChest(in Limb l, float flukeTuck = 1f) =>
            chestRest.enabled ? Mathf.Max(Mathf.Max(l.supine, Upright), HasBellyRest(l) ? 0f : flukeTuck * Fluke * chestRest.sprintTuck) : 0f;

        // how far the otter has stood up in the water (Periscope)
        private float Upright => periscope != null && periscope.isActiveAndEnabled ? periscope.Weight : 0f;

        // how far the hind feet tread water rather than kick (HindTread)
        private float Tread => tread.enabled ? Upright : 0f;

        // The web's normal from the skinned mesh, signed to the face that is dorsal with the leg trailing at rest. Its
        // width runs across the toes.
        private void CaptureFlipper(ref Limb l, AdvancedTwoBoneIK ik)
        {
            var end = ik.end.bone;
            var web = OtterRig.Flipper(end);
            if (web == end || web.childCount == 0 || !OtterRig.TryFootPlane(web, out var normal, out _, out var center, out var spread)) return;
            Vector3 n = web.TransformDirection(normal);
            if (Vector3.Dot(n, l.girdle.TransformDirection(l.upLocal)) < 0f) n = -n;
            Vector3 toes = Vector3.ProjectOnPlane(web.GetChild(0).position - web.position, n).normalized;
            Vector3 across = web.InverseTransformDirection(Vector3.Cross(n, toes));
            int axis = 0;
            for (int k = 1; k < 3; k++)
                if (Mathf.Abs(across[k]) > Mathf.Abs(across[axis])) axis = k;
            l.ik = ik;
            l.end = end;
            l.web = web;
            l.endRest = end.localRotation;
            l.webRest = web.localRotation;
            l.webScale = web.localScale;
            l.normalLocal = web.InverseTransformDirection(n);
            l.toesLocal = web.InverseTransformDirection(toes);
            l.poseLocal = Quaternion.Inverse(l.girdle.rotation) * Quaternion.LookRotation(toes, n);
            l.onLeg = Quaternion.Inverse(LegFrame(l)) * Quaternion.LookRotation(toes, n);
            KickAxes(l, out _, out _, out var outward, out _);
            l.side = Vector3.Dot(Vector3.Cross(n, toes), outward) >= 0f ? 1f : -1f;
            l.centerLocal = center;
            // the spread is one sigma; evenly across a width that is half of it over the square root of three
            l.webHalfWidth = Mathf.Sqrt(3f) * spread.y;
            l.widthAxis = axis;
            l.width = 1f;
        }

        // The paw's flat from the skinned mesh: the face toward the midline, and the fingers toward the toes. The shoulder
        // blade is the bone the arm hangs from below the chest.
        private void CapturePaw(ref Limb l, AdvancedTwoBoneIK ik)
        {
            var blade = ik.root.bone.parent;
            if (blade != null && blade != l.girdle)
            {
                l.blade = blade;
                l.bladeRest = blade.localRotation;
                l.bladeHome = blade.localPosition;
            }
            var paw = ik.end.bone;
            if (paw.childCount == 0 || !OtterRig.TryFootPlane(paw, out var normal, out _, out _, out _)) return;
            Vector3 n = paw.TransformDirection(normal);
            Vector3 medial = l.girdle.position - ik.root.bone.position;
            if (Vector3.Dot(n, Vector3.Project(medial, transform.right)) < 0f) n = -n;
            Vector3 fingers = Vector3.ProjectOnPlane(paw.GetChild(0).position - paw.position, n).normalized;
            l.fingerAxis = paw.InverseTransformDirection(paw.GetChild(0).position - paw.position).normalized;
            l.paw = paw;
            l.pawRest = paw.localRotation;
            l.palmLocal = paw.InverseTransformDirection(n);
            l.fingersLocal = paw.InverseTransformDirection(fingers);
            l.padReach = .9f * Vector3.Distance(paw.position, paw.GetChild(0).position);
            if (paw.GetChild(0).name.StartsWith("toes_01_dupli_001."))
            {
                l.digits = paw.GetChild(0);
                l.digitsRest = l.digits.localRotation;
            }
        }

        // Grip limits are pose budgets for this rig, not measured animal joint ranges.
        // Keep elbow flexion at both ends of the reach and restrict wrist swing
        // independently of forearm roll. Distances are fractions of the two links.
        const float MinGripReach = .40f, MaxGripReach = .98f, MaxWristBend = 65f;
        // Medial surface of the distal pad, measured on this rig relative to its reach.
        const float PadDepth = .32f;
        const float ShoulderGlide = .16f;
        // At the mouth trade arm extension for scapular travel along the ribs.
        const float MealGlide = .14f;

        // Test both upper arm chains in the prospective yaw frame. A reachable
        // wrist still has to pass the real two-pad contact test after IK.
        internal bool CanReachFromStand(Vector3 centre, float radius)
        {
            bool Fits(in Limb l)
            {
                if (!l.valid) return false;
                var joint = l.girdle.TransformPoint(l.jointLocal);
                float shell = radius + PadDepth * l.padReach;
                float reach = (MaxGripReach + ShoulderGlide) * l.length + Mathf.Sqrt(shell * shell + l.padReach * l.padReach);
                return (joint - centre).sqrMagnitude <= reach * reach;
            }
            return Fits(limbs[(int)LimbId.FL]) && Fits(limbs[(int)LimbId.FR]);
        }

        // Place the front of each pad on the sphere. The wrist is one pad length
        // back along the tangent, outside the ball, with the fingers turning in.
        private static Vector3 Grasp(ref Limb l, OtterControls controls, float reach)
        {
            KickAxes(l, out var joint, out var back, out var outward, out var belly);
            bool eating = controls.Eating;
            Vector3 ball = controls.PawGrip;
            float radius = controls.GripRadius;
            // Only the near paw scoops from the tail side.
            float side = Vector3.Dot(ball - joint, outward) / l.length;
            l.scoop = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-.6f, .48f, side));
            Vector3 edge = Vector3.Slerp(outward, back, l.scoop);
            Vector3 across = Vector3.Slerp(-.28f * back + .96f * belly, .45f * outward + .89f * belly, l.scoop);
            across = Vector3.ProjectOnPlane(across, edge).normalized;
            Vector3 radial = .8f * edge + .6f * across;
            Vector3 fingers = .8f * across - .6f * edge;
            // As the elbows fold, cup the ball against the sternum. The paw
            // that scooped it supports it slightly lower than its partner.
            float support = controls.SupportSide * Mathf.Sign(Vector3.Dot(l.girdle.right, outward));
            float load = .85f * support + .55f * Vector3.Dot(Vector3.down, outward);
            // As the folded bib raises the ball, let the pads settle nearer its sides.
            float wrap = Mathf.Lerp(.56f, .42f, controls.GripLift);
            // Turn the pads under the morsel as it rises. The same grip
            // solver can then follow the second bite with shorter reach.
            float lift = controls.OfferLift;
            Vector3 normal = (.82f * outward + wrap * belly + (.055f + .075f * load) * back).normalized;
            normal = Vector3.Slerp(normal, (.90f * outward + .19f * belly + .21f * back).normalized, lift);
            Vector3 curl = Vector3.ProjectOnPlane(belly - (.58f - .135f * lift) * back, normal).normalized;
            float cup = controls.Cradle;
            radial = Vector3.Slerp(radial, normal, cup);
            fingers = Vector3.ProjectOnPlane(Vector3.Slerp(fingers, curl, cup), radial).normalized;
            // The rising shoulder changes which points on a floating sphere
            // the wrist can reach. Pivot the grip about the item to the nearest
            // feasible tangent before solving the arm. Keep both pad tests.
            float room = l.scoop * radius * 1.5f * Mathf.Pow(reach, 6f) * (1f - reach);
            float shell = radius + PadDepth * l.padReach + room;
            Vector3 offset = radial * shell - fingers * l.padReach;
            if (eating || lift > 0f || reach > .5f && (controls.SwimmingToBall || controls.Pickup && controls.Pickup.StandingReach))
            {
                Vector3 shoulder = joint - ball;
                // Search from the resting joint, before the shoulder slides.
                // The final solve still clamps reach from the actual shoulder.
                float length = (.985f + (ShoulderGlide + MealGlide) * lift) * l.length;
                if ((offset - shoulder).sqrMagnitude > length * length && shoulder.sqrMagnitude > 1e-8f)
                {
                    // Intersect the wrist orbit with the arm's reach sphere.
                    Vector3 axis = shoulder.normalized;
                    float cos = Mathf.Clamp((shoulder.sqrMagnitude + offset.sqrMagnitude - length * length)
                        / (2f * shoulder.magnitude * offset.magnitude), -1f, 1f);
                    Vector3 tangent = Vector3.ProjectOnPlane(offset, axis).normalized;
                    Vector3 nearest = cos * axis + Mathf.Sqrt(1f - cos * cos) * tangent;
                    Quaternion pivot = Quaternion.RotateTowards(Quaternion.identity,
                        Quaternion.FromToRotation(offset, nearest), 55f);
                    // At the bib the prop is already held still. Approach the
                    // reachable tangent from the start, without a second sweep.
                    float tangentWeight = eating ? controls.Pickup.MealTangent : Mathf.SmoothStep(0f, 1f, 2f * reach - 1f);
                    pivot = Quaternion.Slerp(Quaternion.identity, pivot, tangentWeight);
                    radial = pivot * radial;
                    fingers = pivot * fingers;
                    offset = pivot * offset;
                }
            }
            Quaternion pose = Quaternion.LookRotation(fingers, -radial)
                * Quaternion.Inverse(Quaternion.LookRotation(l.fingersLocal, l.palmLocal));
            // Advance along the remaining arc. Restarting from a changing paddle
            // every frame can reverse the chosen arc as the chest turns over.
            float follow = reach >= 1f ? 1f : Mathf.InverseLerp(l.grasp, 1f, reach);
            l.graspRotation = Quaternion.Slerp(l.paw.rotation, pose, follow);
            Vector3 wrist = ball + offset;
            Vector3 from = l.girdle.TransformVector(l.reachFrom);
            // A paw still trailing on the dorsal side during a roll must pass
            // under the ball before turning palm-in. Peak clearance at 2/3 reach.
            float trailing = Mathf.Clamp01(-Vector3.Dot(from, belly) / (.4f * l.length));
            float under = 6.75f * reach * reach * (1f - reach) * trailing * l.scoop;
            return joint + Vector3.Slerp(from, wrist - joint, reach) + back * (.56f * radius * under);
        }

        public Vector3 ForePadPosition(LimbId limb)
        {
            var l = limbs[(int)limb];
            return l.valid && l.paw && OtterRig.IsFore(limb) ? PadPoint(l) : Vector3.zero;
        }

        private static Vector3 PadPoint(in Limb l) =>
            l.paw.position + l.paw.TransformDirection(l.fingersLocal + PadDepth * l.palmLocal) * l.padReach;

        // Paddling, the paws are square on the sweep and edge-on on recovery.
        // Guide each prone paw aft along its own side of the chest. Let the
        // elbow set the available bend before turning the pad toward the ribs.
        private void PosePaws()
        {
            if (!isActiveAndEnabled || brain == null || !brain.HasLimbGeometry) return;
            float inward = chestRest.inward * Mathf.Deg2Rad;
            bool surfaceRibbon = track != null && track.RibbonSteering;
            bool onArc = periscope != null && (periscope.FollowingArc || periscope.Unwinding);
            for (int i = 0; i < OtterRig.LimbCount; i++)
            {
                ref var l = ref limbs[i];
                if (!l.valid || l.paw == null) continue;
                if (!l.ik.alignEndRotation) l.paw.localRotation = l.pawRest;
                float curving = l.curving, engaged = Mathf.Max(Mathf.Max(PaddleEngagement(l.size), l.brace), Mathf.Max(curving, l.rolling));
                if (engaged > 1e-3f && l.sweep.sqrMagnitude > 1e-12f)
                    l.paw.rotation = Quaternion.Slerp(l.paw.rotation, Feathered(l, (LimbId)i, l.sweep, l.square), engaged);
                float bellyRest = BellyRest(l) * (1f - engaged);
                if (bellyRest > 1e-3f)
                    l.paw.rotation = Quaternion.Slerp(l.paw.rotation, StreamPalm(l), bellyRest);
                // A sweeping paw is no longer tucked; keep its sweep's feathering.
                float supine = OnChest(l, 1f - Mathf.Max(PaddleEngagement(l.size), l.brace)) * (1f - l.rolling) * (1f - curving);
                supine = Mathf.Max(supine, l.chestFold);
                if (supine > 1e-3f)
                {
                    Vector3 fwd = l.girdle.TransformDirection(l.forwardLocal).normalized;
                    Vector3 dorsal = Vector3.ProjectOnPlane(l.girdle.TransformDirection(l.upLocal), fwd).normalized;
                    Vector3 side = Vector3.Cross(dorsal, fwd);
                    Vector3 medial = Vector3.Dot(l.girdle.position - l.girdle.TransformPoint(l.jointLocal), side) > 0f ? side : -side;
                    float folded = Mathf.Lerp(39f, chestRest.uprightInward, Upright);
                    float angle = Mathf.Lerp(inward, folded * Mathf.Deg2Rad, l.chestFold);
                    Vector3 fingers = -fwd * Mathf.Cos(angle) + medial * Mathf.Sin(angle) - dorsal * (.045f * l.chestFold);
                    dorsal = Vector3.Slerp(dorsal, dorsal + medial * .45f, l.chestFold);
                    Quaternion flat = Quaternion.LookRotation(fingers, dorsal) * Quaternion.Inverse(Quaternion.LookRotation(l.fingersLocal, l.palmLocal));
                    if (l.forearmSkin != null) flat = l.forearmSkin.Fold(flat, l.girdle, l.chestFold);
                    l.paw.rotation = Quaternion.Slerp(l.paw.rotation, flat, supine);
                }
                if (l.fin > 1e-3f)
                {
                    KickAxes(l, out _, out var back, out var outward, out _);
                    // Lead with the edge of the paw along the flow; do not square it as if pushing water.
                    l.paw.rotation = Quaternion.Slerp(l.paw.rotation, Feathered(l, (LimbId)i, -back + 0.2f * outward, 0f), l.fin);
                }
                if (l.gripping) l.paw.rotation = l.graspRotation;
                else if (l.hasCarryPose && brain.controls && brain.controls.Pickup)
                    l.paw.rotation = Quaternion.Slerp(l.paw.rotation, l.girdle.rotation * l.lastCarryPalm,
                        brain.controls.Pickup.CarryRelease);
                if (l.digits != null)
                {
                    float cup = l.gripping ? brain.controls.Cradle : 0f;
                    if (l.gripping && brain.controls.Eating) cup *= l.grasp;
                    l.digits.localRotation = Quaternion.AngleAxis(19f * cup,
                        Vector3.Cross(l.fingersLocal, l.palmLocal)) * l.digitsRest;
                }
                float paddle = l.gripping ? 0f : Mathf.Max(engaged, l.fin) * (1f - supine);
                bool limitTurn = surfaceRibbon || (onArc && !l.gripping) || paddle > 1e-3f;
                // The stroke can finish before the pad reaches its resting angle.
                // Finish that last turn in chest space unless a grip takes over.
                if (limitTurn || (l.previousPalmReady && !l.gripping))
                {
                    Quaternion target = Quaternion.Inverse(l.girdle.rotation) * l.paw.rotation;
                    l.previousPalm = l.previousPalmReady ? FollowPalm(l, target, paddle, Time.deltaTime) : target;
                    l.paw.rotation = l.girdle.rotation * l.previousPalm;
                    limitTurn |= Quaternion.Angle(l.previousPalm, target) > .1f;
                }
                l.previousPalmReady = limitTurn;
                if (l.gripping)
                {
                    Vector3 arm = (l.paw.position - l.ik.mid.bone.position).normalized;
                    Vector3 tip = l.paw.TransformDirection(l.fingerAxis);
                    Vector3 allowed = Vector3.RotateTowards(arm, tip, MaxWristBend * Mathf.Deg2Rad, 0f);
                    l.paw.rotation = Quaternion.FromToRotation(tip, allowed) * l.paw.rotation;
                    // Retain the last actual grip through the first free frame.
                    // FollowPalm then unwinds the wrist as the paws leave the chin.
                    if (surfaceRibbon || l.hasCarryPose)
                    {
                        l.previousPalm = Quaternion.Inverse(l.girdle.rotation) * l.paw.rotation;
                        l.previousPalmReady = true;
                        if (l.hasCarryPose) l.lastCarryPalm = l.previousPalm;
                    }
                }
            }
            if (brain.controls != null && brain.controls.PawsBusy && !brain.controls.HoldingBall)
            {
                ref var left = ref limbs[(int)LimbId.FL];
                ref var right = ref limbs[(int)LimbId.FR];
                if (left.paw && right.paw && left.ik.isActiveAndEnabled && right.ik.isActiveAndEnabled)
                    brain.controls.CheckBallContact(PadPoint(left), PadPoint(right));
            }
        }

        // Approximate the skinned belly at the pad with two spine anchors and
        // the remaining weight on the chest. No mesh sampling during playback.
        private void FollowRibs(ref Limb l, bool holding)
        {
            l.ribRise = l.ribWrap = 0f;
            if (holding || !HasBellyRest(l) || !midRibs || !rearRibs || l.length < 1e-5f) return;
            Vector3 rest = l.girdle.TransformPoint(l.ribAnchor);
            Vector3 delta = .69f * (midRibs.TransformPoint(l.midAnchor) - rest)
                          + .19f * (rearRibs.TransformPoint(l.rearAnchor) - rest);
            KickAxes(l, out _, out var back, out var outward, out var belly);
            l.ribRise = Mathf.Clamp(-Vector3.Dot(delta, belly) / l.length, -.18f, .18f);
            // Banking brings the wider side of the ribs under the resting paw.
            // Give that arm space without displacing the one on the opposite side.
            float push = Mathf.Max(0f, Vector3.Dot(delta, outward) / l.length);
            float bank = Mathf.SmoothStep(0f, 1f, 4f * Mathf.Abs(turn) + 30f * push);
            // On a tight dive the abdomen also moves toward the shoulder.
            // Allow a little longitudinal slide before opening the elbow.
            float shortening = -Vector3.Dot(delta, back) / l.length;
            float compression = Mathf.Max(0f, shortening - .06f - 1.06f * Mathf.Max(0f, l.ribRise));
            l.ribWrap = Mathf.Min(.34f, push + .055f * bank + 1.6f * compression);
        }

        private static Quaternion StreamPalm(in Limb l)
        {
            float inward = Mathf.Lerp(.19f, .27f, l.foreTuck);
            float slope = Mathf.Lerp(.155f, .086f, l.foreTuck);
            float roll = Mathf.Lerp(.84f, .50f, l.foreTuck);
            KickAxes(l, out _, out var back, out var outward, out var belly);
            Vector3 arm = (l.paw.position - l.ik.mid.bone.position).normalized;
            Quaternion neutral = l.paw.parent.rotation * l.pawRest;
            if (arm == Vector3.zero || l.fingerAxis == Vector3.zero) return neutral;
            // The wrist follows the near edge. Tip the fingers for the remaining travel.
            slope += .45f * l.ribWrap - 1.23f * (l.ribRise - l.WristRise);
            Vector3 direction = Vector3.RotateTowards(arm, (back - inward * outward + slope * belly).normalized, 31f * Mathf.Deg2Rad, 0f);
            Quaternion aligned = Quaternion.FromToRotation(neutral * l.fingerAxis, direction) * neutral;
            Vector3 normal = Vector3.ProjectOnPlane(-belly - roll * outward, direction);
            float rotation = Vector3.SignedAngle(Vector3.ProjectOnPlane(aligned * l.palmLocal, direction), normal, direction);
            return Quaternion.AngleAxis(Mathf.Clamp(rotation, -58f, 58f), direction) * aligned;
        }

        // Limit swivel in chest space so a bank carries the whole paw. When
        // the elbow opens quickly, carry the fingers with it before rolling
        // the pad. Otherwise the smoothing itself folds the wrist backwards.
        private static Quaternion FollowPalm(in Limb l, Quaternion target, float paddle, float dt)
        {
            const float swivelRate = 640f, carriedRate = 840f;
            Quaternion previous = l.previousPalm;
            if (paddle < 1e-3f) return Quaternion.RotateTowards(previous, target, swivelRate * dt);

            Vector3 arm = l.girdle.InverseTransformDirection(l.paw.position - l.ik.mid.bone.position).normalized;
            Vector3 tip = previous * l.fingerAxis;
            float slack = Mathf.Lerp(15f, 45f, l.square);
            Vector3 allowed = Vector3.RotateTowards(arm, tip, slack * Mathf.Deg2Rad, 0f);
            Quaternion carried = Quaternion.Slerp(previous, Quaternion.FromToRotation(tip, allowed) * previous, paddle);
            Quaternion rolled = Quaternion.RotateTowards(carried, target, swivelRate * dt);
            return Quaternion.RotateTowards(previous, rolled, carriedRate * dt);
        }

        // The wrist travels back around the arc on recovery. Its velocity
        // reverses, but the fingers stay on the extension of the forearm.
        private Quaternion Feathered(in Limb l, LimbId id, Vector3 sweep, float press)
        {
            // the sweep is as long as the paddle is taken up: fading in and out, shorter than normalized keeps (1e-5)
            sweep /= sweep.magnitude;
            Vector3 arm = (l.paw.position - l.ik.mid.bone.position).normalized;
            Vector3 along = Vector3.ProjectOnPlane(arm, sweep);
            if (along.sqrMagnitude < 1e-8f) return l.paw.rotation;
            Quaternion fromPaw = Quaternion.Inverse(Quaternion.LookRotation(l.fingersLocal, l.palmLocal));
            Quaternion square = Quaternion.LookRotation(along, sweep) * fromPaw;
            // Roll around the solved forearm to show the narrow edge to the flow.
            Vector3 edge = OtterRig.Side(id) * Vector3.Cross(sweep, arm);
            Quaternion edgeOn = Quaternion.LookRotation(arm, edge) * fromPaw;
            return Quaternion.RotateTowards(l.paw.rotation, Quaternion.Slerp(edgeOn, square, press), forePaddle.wristRange);
        }

        // The fluke is set before the spine's pass, which takes its beat from here
        private void Update()
        {
            if (brain == null || !brain.HasLimbGeometry) return;
            float goal = fluke.enabled && brain.Intent.gait == Gait.Dolphin ? 1f - brain.Posture.SupineFraction : 0f;
            var controls = brain.controls;
            Fluke = fluke.enabled && controls != null && controls.RibbonSteering && track?.HasJumpWave != true
                ? controls.RibbonDolphinDriveShown * (1f - brain.Posture.SupineFraction)
                : Mathf.Lerp(Fluke, goal, 1f - Mathf.Exp(-Time.deltaTime / Mathf.Max(1e-3f, fluke.blendTime)));
            // the hind feet keep one beat when they kick together; the left one's unless it is resting
            var a = brain.Rhythm.limbs[(int)LimbId.HL];
            var b = brain.Rhythm.limbs[(int)LimbId.HR];
            float drive = Mathf.Max(a.active && !a.parking ? (1f - Tuck(limbs[(int)LimbId.HL])) * a.drive : 0f,
                b.active && !b.parking ? (1f - Tuck(limbs[(int)LimbId.HR])) * b.drive : 0f);
            FlukeDrive = Mathf.Lerp(FlukeDrive, drive, 1f - Mathf.Exp(-Time.deltaTime / Mathf.Max(1e-3f, sizeTime)));
            FlukePhase = FlukePhaseAt(Time.time);
        }

        /// <summary>The fluke's beat at a time from this physics step on to the next (cycles): the hind rhythm's phase,
        /// stepped with physics, run on to it; where it stopped while the hind feet rest.</summary>
        public float FlukePhaseAt(float time)
        {
            if (track != null && track.HasJumpWave) return track.JumpFlukePhaseAt(time);
            if (brain == null) return FlukePhase;
            var a = brain.Rhythm.limbs[(int)LimbId.HL];
            var lead = a.active ? a : brain.Rhythm.limbs[(int)LimbId.HR];
            return lead.active ? Mathf.Repeat(lead.phase + lead.rate * (time - Time.fixedTime), 1f) : FlukePhase;
        }

        private void LateUpdate()
        {
            if (brain == null || !brain.HasLimbGeometry) return;
            // the rhythm steps with physics; run its phase on to this frame
            float ahead = Time.time - Time.fixedTime;
            float grow = 1f - Mathf.Exp(-Time.deltaTime / Mathf.Max(1e-3f, sizeTime));
            var demand = brain.Demand;
            float turnGoal = Mathf.Clamp(demand.yawRateTarget / Mathf.Max(1f, hindTurn.fullTurnRate), -1f, 1f);
            if (track != null && track.BackstrokeWeight > 0f && track.TryHipSweep(0f, out var hipStation, out _))
            {
                // On the back the kick opens with the bend already between hips and chest.
                // A reversal at the pointer must travel down that arc before the feet switch sides.
                float bend = Vector3.SignedAngle(Horizontal(hipStation.Ahead), Horizontal(track.Path.Present.Ahead), Vector3.up);
                float sweep = Mathf.Clamp(bend / Mathf.Max(1f, hindTurn.innerYaw), -1f, 1f);
                turnGoal = Mathf.Lerp(turnGoal, sweep, track.BackstrokeWeight);
            }
            turn = Mathf.Lerp(turn, turnGoal, 1f - Mathf.Exp(-Time.deltaTime / Mathf.Max(1e-3f, hindTurn.response)));
            float travel = Mathf.Clamp01(demand.speedTarget / Mathf.Max(1e-3f, hindTurn.travelSpeedBL * brain.Parameters.bodyLength));
            float lift = periscope != null ? Mathf.Clamp01(periscope.Lift / Mathf.Max(1e-3f, tread.fullLift)) : 0f;
            treadLift = Mathf.Lerp(treadLift, lift, grow);
            // Arrive at the crest on a turnover. The first press then
            // starts as the trunk settles, independent of time spent idle.
            treadPhase = Mathf.Repeat(periscope && periscope.TimeToStand > 0f
                ? -periscope.TimeToStand * tread.lightRate
                : treadPhase + TreadRate * Time.deltaTime, 1f);
            Roll();
            float turning = CurveStroke(Time.deltaTime);
            float ribbonPaddle = brain.controls != null ? brain.controls.RibbonTurnPaddle : 0f;
            float steeringFin = brain.controls != null ? brain.controls.SteeringFin : 0f;
            bool holding = brain.controls != null && brain.controls.isActiveAndEnabled && brain.controls.PawsBusy;
            bool onRibbon = track != null && track.RibbonSteering;
            float aim = onRibbon ? brain.controls.RibbonSteeringError : demand.headingErrorDeg;
            float proneFollow = onRibbon ? track.RibbonPronePose : 0f;
            bool waterTurn = water != null && !holding && Upright < 0.25f && brain.Posture.Current == Posture.Prone
                && !brain.Posture.IsFlipping && (brain.Intent.gait == Gait.ProneTogether || brain.Intent.gait == Gait.Dolphin)
                && (track == null || !track.OnPostureManeuver && !track.HasJumpWave)
                && (onRibbon || dive == null || !dive.DivingOrSurfacing);
            if (holding) brain.controls.DrawFloatBall();
            for (int i = 0; i < OtterRig.LimbCount; i++)
            {
                ref var l = ref limbs[i];
                if (!l.valid) continue;
                bool fore = OtterRig.IsFore((LimbId)i);
                bool busy = fore && holding && l.paw != null;
                if (busy && !l.gripping)
                    l.reachFrom = l.girdle.InverseTransformPoint(l.paw.position) - l.jointLocal;
                if (l.gripping && !busy) l.sendFrom = l.currentLocal;
                l.gripping = busy;
                if (l.blade != null) l.blade.localPosition = l.bladeHome;
                float tuck = Tuck(l);
                var st = brain.Rhythm.limbs[i];
                l.size = Mathf.Lerp(l.size, (1f - tuck) * TargetSize(i, st), grow);
                if (!fore) l.yaw = KickYaw(l, travel);
                else
                {
                    RollOver(i, ref l);
                    FollowRibs(ref l, holding);
                    // Lead the hind kick on the same reversible drive as the spine.
                    // A fourth-power ease-out finishes most of the fold at half drive.
                    float left = 1f - Mathf.Max(Fluke, tuck);
                    l.foreTuck = chestRest.sprintTuck * (1f - left * left * left * left);
                    float follow = st.active && !st.parking ? Mathf.Clamp01(OtterRig.Side((LimbId)i) * ribbonPaddle) : 0f;
                    l.surfaceFollow = Mathf.Lerp(l.surfaceFollow, Mathf.Max(follow, proneFollow), grow);
                    l.curve = Mathf.Lerp(l.curve, CurveSize(i, turning), grow);
                    // taken up as the paw reaches from rest for the catch through a recovery, and let go as it folds
                    // back in through one
                    l.curving = Mathf.MoveTowards(l.curving, PaddleEngagement(l.curve), Time.deltaTime * curve.rate / Mathf.Max(1e-3f, 1f - curve.powerFraction));
                }
                float phase = st.active ? Mathf.Repeat(st.phase + st.rate * ahead, 1f) : 0f;
                Vector3 offset = StrokeOffset(i, l, st, phase, out Quaternion dolphinTurn, out float dolphinBend);
                l.dolphinBend = dolphinBend;
                Vector3 goal = RestLocal(i, l) + l.girdle.InverseTransformVector(offset);
                if (fore)
                {
                    float fin = waterTurn ? Mathf.Clamp01(OtterRig.Side((LimbId)i) * steeringFin) : 0f;
                    l.fin = Mathf.Lerp(l.fin, fin, 1f - Mathf.Exp(-Time.deltaTime / 0.07f));
                    l.fin = Mathf.Min(l.fin, (1f - Mathf.Max(PaddleEngagement(l.size), Mathf.Max(l.curving, l.rolling))) * (1f - tuck));
                    if (l.fin > 1e-3f && waterTurn)
                    {
                        KickAxes(l, out var joint, out var back, out var outward, out var belly);
                        Vector3 finWrist = joint + l.length * (0.38f * back + 0.74f * outward + 0.22f * belly);
                        if (proneFollow > 0f)
                            finWrist = Vector3.Lerp(finWrist, FollowSurfacePaddle(l, joint, finWrist, out _), proneFollow);
                        goal = Vector3.Lerp(goal, l.girdle.InverseTransformPoint(finWrist), l.fin);
                    }
                    else if (!waterTurn) l.fin = 0f;
                }
                else
                {
                    Vector3 bend = FollowHipSweep(l, l.girdle.TransformPoint(goal), 1f - tuck);
                    l.hindBend = bend.magnitude;
                    goal += l.girdle.InverseTransformVector(bend);
                }
                float curving = fore ? l.curving : 0f;
                if (curving > 0f)
                {
                    // A straight chord between opposite wrist positions collapses
                    // the elbow on release. Sweep around the moving shoulder and
                    // interpolate reach separately, passing outside the ribs.
                    Vector3 wrist = PaddleWrist(l, curve, curve.phase, l.curve, CurveTurnAt(curve.phase), out var blade);
                    KickAxes(l, out var pivot, out _, out var outside, out _);
                    Vector3 from = l.girdle.TransformPoint(goal) - pivot, to = wrist - blade;
                    float radius = Mathf.Lerp(from.magnitude, to.magnitude, curving);
                    float bow = 2f * curving * (1f - curving) * (1f - Vector3.Dot(from.normalized, to.normalized));
                    Vector3 ray = Vector3.Lerp(from.normalized, to.normalized, curving) + bow * outside;
                    goal = l.girdle.InverseTransformPoint(Vector3.Lerp(pivot, blade, curving) + radius * ray.normalized);
                }
                // rolling over, the roll takes the forepaws from any paddle: the leading one into its stroke, the other to
                // its rest unless it paddles round the coil
                if (fore && rolling > 0f)
                    goal = Vector3.Lerp(goal, l.rolling > 0f ? l.girdle.InverseTransformPoint(RollWrist(l, rollProgress, out _, out _)) : RestLocal(i, l), Rolled(l));
                if (tuck > 0f)
                    goal = Vector3.Lerp(goal, fore ? HasBellyRest(l) ? RestLocal(i, l) : l.chestLocal : l.restLocal, tuck);
                if (fore)
                {
                    if (holding)
                    {
                        l.brace = 0f;
                        l.waterSlip = Vector3.zero;
                        l.hasFreeWrist = false;
                    }
                    else goal = l.girdle.InverseTransformPoint(ForeWaterGoal(i, ref l, st, phase, ahead, aim,
                        waterTurn, l.girdle.TransformPoint(goal)));
                }
                // Keep the resting paws against the ribs through a drift, back kick
                // or upright tread. Release each paw independently as it leads the roll.
                float fold = fore && chestRest.enabled
                    ? Mathf.Max(l.supine, Upright) * (1f - Mathf.Max(Mathf.Max(l.rolling, l.curving), Coiling)) : 0f;
                float reach = busy ? brain.controls.BallReach((LimbId)i) : 0f;
                l.chestFold = Mathf.MoveTowards(l.chestFold, fold * (1f - reach), Time.deltaTime * 8f);
                if (l.chestFold > 0f)
                {
                    KickAxes(l, out var pivot, out var caudal, out var lateral, out var ventral);
                    float breath = floatingIdle ? .006f * FloatRest * floatingIdle.PawBreath : 0f;
                    // Treading puts the palms slightly higher on the narrower part
                    // of the chest. Let the elbows hang outside the wrists.
                    Vector3 along = Vector3.Lerp(new Vector3(1.055f, -.044f, .570f),
                        chestRest.uprightWrist, Upright);
                    Vector3 wrist = pivot + l.length * (along.x * caudal + along.y * lateral + (along.z + breath) * ventral);
                    goal = Vector3.Lerp(goal, l.girdle.InverseTransformPoint(wrist), l.chestFold);
                }
                else if (!fore && FloatRest > 0f)
                {
                    KickAxes(l, out var hip, out var caudal, out var lateral, out var ventral);
                    Vector3 heel = hip + l.length * (.81f * caudal + .31f * lateral + .37f * ventral);
                    goal = Vector3.Lerp(goal, l.girdle.InverseTransformPoint(heel), .43f * FloatRest);
                }
                l.flowBend = Vector3.zero;
                if (busy) goal = l.girdle.InverseTransformPoint(Grasp(ref l, brain.controls, reach));
                else if (water && water.Current != null && !(track && track.JumpActive))
                {
                    // The route already carries the whole animal downstream. Only the
                    // difference across the arc loads a planted paw or an extended web.
                    float engagement = fore ? ForeEngagement(l) * (1f - l.chestFold)
                        : Mathf.Max(KickEngagement(l.size), Fluke);
                    float load = Mathf.Lerp(.28f, 1f, Mathf.Max(PowerPulse(st, phase), fore ? l.brace : Fluke));
                    Vector3 tip = l.girdle.TransformPoint(goal);
                    Vector3 joint = l.girdle.TransformPoint(l.jointLocal);
                    Vector3 shear = water.CurrentAt(tip) - water.CurrentAt(transform.position);
                    if (shear.sqrMagnitude > 1e-10f && engagement > 0f)
                    {
                        float exposure = PressWet(tip) * engagement * load * (1 - tuck);
                        l.flowBend = LimitPlanarSweep(tip - joint, shear * (.22f * exposure), l.length, .12f);
                        goal += l.girdle.InverseTransformVector(l.flowBend);
                    }
                }
                if (fore && !busy && brain.controls != null && brain.controls.Pickup)
                    goal = brain.controls.Pickup.FollowThrough(l.sendFrom, goal, l.girdle, l.length);
                l.grasp = reach;
                Vector3 before = l.currentLocal;
                // The reach and gather already ease the target. Further lag lets the
                // sphere slide through one paw and away from the other on a roll.
                float smoothing = targetSmoothing;
                if (!fore && st.active && st.rate > 0f)
                {
                    // A rapid paired push lasts only a few physics steps. The
                    // ankle must reach the end of its sweep before the web folds.
                    float kick = KickEngagement(l.size) * (1f - Mathf.Max(Fluke, Mathf.Max(tuck, Tread)));
                    float pushTime = st.powerFraction / st.rate;
                    // The inside foot sweeps across the heading. Ease the
                    // reversal longer so its web stays loaded through the bend.
                    float response = Mathf.Lerp(.15f, .26f, InnerSweep(l));
                    smoothing = Mathf.Lerp(smoothing, Mathf.Min(smoothing, response * pushTime), kick);
                }
                l.currentLocal = busy ? goal : Ease(before, before, goal, l.goalLocal, smoothing, Time.deltaTime);
                l.goalLocal = goal;
                l.target.position = l.girdle.TransformPoint(l.currentLocal);
                if (fore)
                {
                    float rest = holding ? 0f : BellyRest(l);
                    if (rest > 0f)
                    {
                        // Follow the skin after smoothing the stroke. Lift the pad clear
                        // through the middle of the arc as this arm leaves or returns.
                        float active = ForeEngagement(l);
                        float rise = (l.WristRise - .43f * l.ribWrap - .24f * active) * (1f - active);
                        l.target.position += l.girdle.TransformDirection(l.upLocal) * (l.length * rise * rest);
                    }
                    Paddle(i, ref l, st, phase, l.girdle.TransformVector(l.currentLocal - before), dolphinTurn, busy);
                    if (busy)
                    {
                        Vector3 origin = l.ik.root.bone.position;
                        Vector3 toWrist = l.target.position - origin;
                        float distance = Mathf.Clamp(toWrist.magnitude, MinGripReach * l.length, MaxGripReach * l.length);
                        l.target.position = origin + distance * (toWrist.sqrMagnitude > 1e-10f ? toWrist.normalized : l.girdle.forward);
                    }
                    if (!holding)
                    {
                        // The shoulder has now slid back on its blade. Carry the free
                        // wrist aft along the ribs relative to that moving shoulder.
                        float glide = rest * (1f - ForeEngagement(l)) * (1f - l.chestFold);
                        if (glide > 0f)
                        {
                            Vector3 shoulder = l.ik.root.bone.position;
                            Vector3 arm = l.target.position - shoulder;
                            KickAxes(l, out _, out var aft, out var outside, out _);
                            Vector3 trailing = Vector3.ClampMagnitude(arm + l.length * (.086f * aft - .065f * outside), .978f * l.length);
                            l.target.position = shoulder + Vector3.Lerp(arm, trailing, glide);
                        }
                        Trail(ref l);
                    }
                    else
                    {
                        l.square = l.lag = 0f;
                        l.hasCarried = false;
                    }
                    GuideElbow(ref l, busy);
                    if (l.forearmSkin != null && l.ik.isActiveAndEnabled && l.ik.globalWeight > 0f && l.length > 1e-5f)
                        l.forearmSkin.Reach(busy ? 0f : Vector3.Distance(l.ik.root.bone.position, l.target.position) / l.length, Time.deltaTime);
                }
                else if (l.pole != null)
                {
                    KickAxes(l, out var joint, out var back, out var outward, out var belly);
                    Underwater(ref back, ref belly);
                    float supine = brain.Posture.SupineFraction;
                    Vector3 knee = joint + l.length * (-back * Mathf.Lerp(hindKick.kneeForward, backKick.kneeForward, supine)
                        + belly * Mathf.Lerp(hindKick.kneeBelly, backKick.kneeBelly, supine) + outward * Mathf.Lerp(hindKick.kneeOut, backKick.kneeOut, supine));
                    if (Tread > 0f)
                    {
                        TreadAxes(i, out var facing, out var side, out _);
                        knee = Vector3.Lerp(knee, joint + l.length * (facing * tread.kneeAhead + side * tread.kneeOut), Tread);
                    }
                    l.pole.position = knee;
                }
                if (l.end != null)
                {
                    l.kicks = st.active && l.size > 1e-4f && tuck < 0.999f;
                    l.phase = phase;
                    l.rate = st.rate;
                    l.powerFraction = st.powerFraction;
                    l.push = PushBefore(i, l, 0f);
                }
            }
        }

        // Interpolating pole positions can swing a bent elbow very quickly
        // as the pole passes close to the shoulder-wrist line. Transport the
        // previous bend with the arm first, then turn about the new axis.
        // The grip retains its authored contacts and the wrist is untouched.
        private static void GuideElbow(ref Limb l, bool gripping)
        {
            if (!l.pole || !l.ik || !l.ik.root.bone) return;
            Vector3 shoulder = l.ik.root.bone.position;
            Vector3 axis = (l.target.position - shoulder).normalized;
            if (axis == Vector3.zero) return;
            Vector3 cue = l.pole.position - shoulder;
            Vector3 radial = Vector3.ProjectOnPlane(cue, axis);
            Vector3 bend = radial.normalized;
            if (!gripping && l.elbowLocal != Vector3.zero)
            {
                Vector3 previous = Quaternion.FromToRotation(l.girdle.TransformDirection(l.armAxisLocal), axis)
                    * l.girdle.TransformDirection(l.elbowLocal);
                float angle = Vector3.SignedAngle(previous, bend, axis);
                // A quarter turn in 0.1 s, comparable to the chest fold.
                float step = 900f * Time.deltaTime;
                if (Mathf.Abs(angle) > step || radial.magnitude < .05f * l.length)
                {
                    bend = Quaternion.AngleAxis(Mathf.Clamp(angle, -step, step), axis) * previous;
                    l.pole.position = shoulder + Vector3.Project(cue, axis) + Mathf.Max(.05f * l.length, radial.magnitude) * bend;
                }
            }
            l.armAxisLocal = l.girdle.InverseTransformDirection(axis);
            l.elbowLocal = l.girdle.InverseTransformDirection(bend);
        }

        // A value easing toward its goal with a time constant over a step (dt), carried off it (to carried) and the goal
        // moving on from where it was, both evenly through the step: the exact ease, so a stroke runs the same at any
        // frame rate. Taking the whole frame's carry and move at its start instead, a time constant about a frame long
        // keeps the value far closer to its goal at 60 frames a second than it would be, squaring a web to its sweep early
        // and pushing the body harder.
        private static float Ease(float value, float carried, float goal, float goalBefore, float time, float dt)
        {
            float held = Mathf.Exp(-dt / Mathf.Max(1e-3f, time));
            float through = dt > 1e-6f ? Mathf.Max(1e-3f, time) * (1f - held) / dt : 1f;
            return goal + (value - goalBefore) * held + (carried - value - (goal - goalBefore)) * through;
        }

        private static Vector3 Ease(Vector3 value, Vector3 carried, Vector3 goal, Vector3 goalBefore, float time, float dt) => new Vector3(
            Ease(value.x, carried.x, goal.x, goalBefore.x, time, dt), Ease(value.y, carried.y, goal.y, goalBefore.y, time, dt),
            Ease(value.z, carried.z, goal.z, goalBefore.z, time, dt));

        // how far a hind foot's ankle is set for the push at a phase of its stroke: all through the push until the whip
        // points the foot over its last share, none through the draw
        private float Set(float phase, float powerFraction)
        {
            float whipFrom = powerFraction * (1f - flipper.whip);
            return phase >= powerFraction ? 0f
                : phase <= whipFrom ? 1f
                : 1f - Mathf.SmoothStep(0f, 1f, (phase - whipFrom) / Mathf.Max(1e-4f, powerFraction - whipFrom));
        }

        // how far a hind foot is set for the push a while (s) before this frame's pose, kicking or treading water
        private float PushBefore(int i, in Limb l, float before)
        {
            float phase = Mathf.Repeat(l.phase - l.rate * before, 1f);
            float push = l.kicks ? Set(phase, l.powerFraction) : 0f;
            if (l.kicks && track != null && track.BackstrokeWeight > 0f)
            {
                // Open before the heel drives back. Keep pressure through the
                // fastest portion, then let the web trail through recovery.
                float catchUp = phase > 0.8f ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.90f, 1f, phase))
                    : Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(.54f * l.powerFraction, 1.18f * l.powerFraction, phase));
                push = Mathf.Lerp(push, catchUp, track.BackstrokeWeight);
            }
            return Tread > 0f ? Mathf.Lerp(push, tread.Square(Mathf.Repeat(TreadPhase(i) - TreadRate * before, 1f)), Tread) : push;
        }

        // Set the sole before the fast sweep, hold it square through the push,
        // then feather through the slow turnover into recovery.
        internal static float SurfaceWebCatch(float phase, float powerFraction)
        {
            phase = Mathf.Repeat(phase, 1f);
            float lead = SurfaceWebLead(powerFraction);
            if (phase >= 1f - lead) return Mathf.SmoothStep(0f, 1f, (phase - 1f + lead) / lead);
            return Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(0.85f * powerFraction, 1.49f * powerFraction, phase));
        }

        private static float SurfaceWebLead(float powerFraction) => Mathf.Clamp(0.92f * powerFraction, 0.06f, 0.16f);

        // The chest's roll over, measured on the chest bone about its own length with its bank into the turn taken out,
        // and how far it has gone toward the posture asked for, short of what the bank leaves (ForeRoll.settled). A roll
        // runs from the posture changing until the chest gets there: the spine eases into a bank after the bank asked
        // for, so in a turn the measure strays by more than that, though nothing rolls over. The side lowest half way
        // over leads: the one the body rolls down onto, whichever way the spine rolls it.
        private void Roll()
        {
            var c = limbs[(int)LimbId.FL].valid ? limbs[(int)LimbId.FL] : limbs[(int)LimbId.FR];
            if (!c.valid) return;
            var r = foreRoll;
            Vector3 axis = c.girdle.TransformDirection(c.forwardLocal);
            Vector3 dorsal = Vector3.ProjectOnPlane(c.girdle.TransformDirection(c.upLocal), axis);
            Vector3 up = Vector3.ProjectOnPlane(transform.up, axis);
            ChestRoll = Mathf.DeltaAngle(brain.Demand.bankTargetDeg, Vector3.SignedAngle(dorsal, up, axis));
            float over = Mathf.Abs(ChestRoll);
            if (brain.Posture.Current != rollTo)
            {
                rollTo = brain.Posture.Current;
                rollingOver = true;
                rollLead = 0;
            }
            float progress = Mathf.Clamp01((rollTo == Posture.Supine ? over : 180f - over) / Mathf.Max(1f, 180f - r.settled));
            if (rollingOver && (progress >= 1f || !brain.Posture.IsFlipping && progress > r.finishAt)) rollingOver = false;
            rollProgress = rollingOver ? progress : 1f;
            if (rollingOver && over > 2f * r.settled && over < 180f - 2f * r.settled) rollLead = ChestRoll > 0f ? 1 : -1;
            float hold = r.enabled && rollingOver && rollLead != 0 ? r.Hold(rollProgress) * (1f - Coiling) * (1f - Upright) : 0f;
            rolling = Mathf.Lerp(rolling, hold, 1f - Mathf.Exp(-Time.deltaTime / Mathf.Max(1e-3f, r.holdTime)));
        }

        // A forepaw's part in the roll over (ForeRoll), and how far over to its rest on the chest it is: the leading paw
        // goes over with the chest, the other gets to its new rest early.
        private void RollOver(int i, ref Limb l)
        {
            bool lead = OtterRig.Side((LimbId)i) == rollLead;
            float over = lead || !foreRoll.enabled ? rollProgress : Mathf.SmoothStep(0f, 1f, rollProgress / foreRoll.settleBy);
            l.supine = rollTo == Posture.Supine ? over : 1f - over;
            l.rolling = lead ? rolling : 0f;
        }

        // how far the roll over takes a forepaw from its paddle: the leading paw into the roll's stroke, the other to its
        // rest as far as it is not paddling round the coil
        private float Rolled(in Limb l) => Mathf.Max(l.rolling, rolling * (1f - l.curving));

        // how far a roll's coil takes the forepaws' paddling over from the rhythm and from the roll's own stroke (foreCurve)
        private float Coiling => foreCurve && track != null && track.isActiveAndEnabled ? track.Coiling : 0f;

        // The forepaws' paddle round a roll's coil (foreCurve), from how the way the coil and any turn under it make
        // together turns the body just ahead (CurveSpin), its roll about the spine first (CurveAxis), as one turn: each
        // paw's arc turned so the fan it sweeps round the shoulder goes round against that turn (CurveTurn), the paw
        // whose fan does so best (CurveFan) paddles, once for so many degrees the body turns (the rhythm's
        // foreTurnPerStroke, at its paddling rates). A turn still to go through half a stroke's worth once the paw has
        // reached for its catch starts it, and all through each reach and recovery the paw's next sweep is aimed afresh
        // at the turn still to come, as the way is laid anew with the controls, its arc swinging round through
        // maxCurveTurn twice at most in a recovery. The stroke finishes under way once the turn has eased to
        // foreSteerFrom or the paw's fan could no longer go round against it, and the other paw may take over once the
        // first has let go; none starts that would press against the turn. Returns how fast the body turns (deg/s).
        private float CurveStroke(float dt)
        {
            var a = brain.actuatorSettings;
            var r = brain.rhythmSettings;
            var p = r.forePaddle;
            float turning = Coiling > 0f ? CurveSpin(0f, curveAhead).magnitude * Mathf.Rad2Deg : 0f;
            float rate = Mathf.Clamp(turning / Mathf.Max(1f, r.foreTurnPerStroke), p.minHz, p.maxHz), reachCycles = 1f - p.powerFraction;
            if (Coiling > 0f && (!curve.active || limbs[(int)(curveSide < 0 ? LimbId.FL : LimbId.FR)].curving < 0.1f))
            {
                float reach = reachCycles / rate;
                float coming = CurveSpin(reach, reach + p.powerFraction / rate).magnitude * Mathf.Rad2Deg;
                float fan = BestCurve(rate, reach, turning, 0, out int side, out Quaternion turn);
                if (coming * curveAhead > 0.5f * r.foreTurnPerStroke && side != 0 && side != curveSide)
                {
                    curveSide = side;
                    curveTurn = curveTurnWas = ToChest(turn);
                    curveFan = fan;
                    curveGoesOn = true;
                    curve = new LimbStroke { active = true, direction = Vector2.up, powerFraction = p.powerFraction, phase = 1f - reachCycles };
                }
            }
            if (!curve.active) return turning;
            curve.rate = rate;
            float was = curve.phase;
            curve.phase += curve.rate * dt;
            if (was < curve.powerFraction && curve.phase >= curve.powerFraction) curveTurnWas = curveTurn;
            if (curveGoesOn && curve.phase >= curve.powerFraction && curve.phase < 1f)
            {
                float fan = BestCurve(rate, (1f - curve.phase) / rate, turning, curveSide, out int side, out Quaternion turn);
                curveGoesOn = side == curveSide && turning > a.foreSteerFrom;
                if (curveGoesOn)
                {
                    curveTurn = Quaternion.RotateTowards(curveTurn, ToChest(turn), 2f * maxCurveTurn * rate / (1f - curve.powerFraction) * dt);
                    curveFan = fan;
                }
            }
            if (curve.phase >= 1f)
            {
                curve.active = curveGoesOn;
                curve.phase = curve.active ? curve.phase - 1f : 0f;
                if (!curve.active) curveSide = 0;
            }
            return turning;
        }

        // How the way round a roll's coil turns the body between two whiles from now (PathRider.TurnAhead), laid on the
        // chest as it lies (rad/s, world)
        private Vector3 CurveSpin(float from, float to)
        {
            var l = limbs[(int)(limbs[(int)LimbId.FL].valid ? LimbId.FL : LimbId.FR)];
            if (!l.valid) return Vector3.zero;
            KickAxes(l, out _, out var back, out _, out var belly);
            return Quaternion.LookRotation(-back, -belly) * track.TurnAhead(from, to);
        }

        // Of the strokes round the coil a forepaw could take (only: its side, or 0 for either), catching the water a
        // while from now (s): each paw's arc turned so its fan goes round against the body's turn through the sweep
        // (CurveTurn), the side of the one whose fan does so best, its turn (world) and how far (CurveFan); side 0 if
        // neither's would.
        private float BestCurve(float rate, float start, float turning, int only, out int side, out Quaternion turn)
        {
            side = 0;
            turn = Quaternion.identity;
            float best = 0f, amplitude = CurveAmplitude(turning);
            float pf = brain.rhythmSettings.forePaddle.powerFraction, half = 0.5f * pf / (CurvePoints * rate);
            Vector3 against = Vector3.zero;
            for (int k = 0; k < CurvePoints; k++)
            {
                float then = start + (k + 0.5f) / CurvePoints * pf / rate;
                Vector3 spin = CurveSpin(then - half, then + half);
                curveAxes[k] = CurveAxis(spin);
                against -= curveAxes[k] * spin.magnitude;
                curveCarries[k] = track.CarryAhead(then);
            }
            if (against.sqrMagnitude < 1e-12f) return 0f;
            for (int f = 0; f < 2; f++)
            {
                var id = f == 0 ? LimbId.FL : LimbId.FR;
                var l = limbs[(int)id];
                if (!l.valid || (only != 0 && OtterRig.Side(id) != only)) continue;
                Quaternion t = CurveTurn(l, amplitude, against.normalized);
                float fan = CurveFan(l, t, amplitude, rate);
                if (fan <= best) continue;
                best = fan;
                side = OtterRig.Side(id);
                turn = t;
            }
            return best;
        }

        // How a forepaw's arc round the coil is turned from the paddle's own (world, about the shoulder) so the fan it
        // sweeps round the shoulder (the arm crossed with its sweep) faces a way (unit): as little as does it, at most
        // maxCurveTurn, and no further than leaves the middle of the sweep level with the shoulder, the paw not reaching
        // up over the back
        private Quaternion CurveTurn(in Limb l, float amplitude, Vector3 facing)
        {
            KickAxes(l, out var joint, out _, out _, out var belly);
            float pf = brain.rhythmSettings.forePaddle.powerFraction;
            Vector3 fan = Vector3.zero;
            for (int k = 0; k < CurvePoints; k++)
            {
                float phase = (k + 0.5f) / CurvePoints * pf;
                Vector3 at = CurveWrist(l, phase, pf, amplitude, Quaternion.identity) - joint;
                fan += Vector3.Cross(at, CurveWrist(l, phase + 0.01f, pf, amplitude, Quaternion.identity) - joint - at);
            }
            Quaternion turn = Quaternion.FromToRotation(fan, facing);
            float angle = Quaternion.Angle(Quaternion.identity, turn);
            if (angle > maxCurveTurn) turn = Quaternion.Slerp(Quaternion.identity, turn, maxCurveTurn / angle);
            Vector3 middle = CurveWrist(l, 0.5f * pf, pf, amplitude, Quaternion.identity) - joint;
            if (Vector3.Dot(turn * middle, belly) >= 0f) return turn;
            float lo = 0f, hi = 1f;
            for (int i = 0; i < 6; i++)
            {
                float mid = 0.5f * (lo + hi);
                if (Vector3.Dot(Quaternion.Slerp(Quaternion.identity, turn, mid) * middle, belly) >= 0f) lo = mid;
                else hi = mid;
            }
            return Quaternion.Slerp(Quaternion.identity, turn, lo);
        }

        // How far a forepaw's stroke round the coil, its arc turned so (world), catching the water as BestCurve looks
        // ahead to, would sweep round the shoulder against the body's turn: at points through its sweep across the
        // body, the fan it sweeps (the arm from the shoulder crossed with its sweep) against the way the body turns as
        // the paw gets there (CurveAxis; a turn under a roll comes round the body as it rolls), pressing the water the
        // way that turns the body, as far as the point is in the water where the way will have carried it by then
        // (m²/s). The body's own turn carrying the paw through the water is left out: no paw keeps up with a roll at a
        // paddle's pace, and the stroke is to press the water the way that turns the body, not to dodge it.
        private float CurveFan(in Limb l, Quaternion turn, float amplitude, float rate)
        {
            KickAxes(l, out var joint, out _, out _, out _);
            float pf = brain.rhythmSettings.forePaddle.powerFraction, fan = 0f;
            for (int k = 0; k < CurvePoints; k++)
            {
                float phase = (k + 0.5f) / CurvePoints * pf;
                Vector3 at = CurveWrist(l, phase, pf, amplitude, turn);
                Vector3 sweep = (CurveWrist(l, phase + 0.01f, pf, amplitude, turn) - at) * (rate / 0.01f);
                fan += Wet(curveCarries[k].MultiplyPoint3x4(at)) * Vector3.Dot(Vector3.Cross(at - joint, -sweep), curveAxes[k]);
            }
            return fan / CurvePoints;
        }

        // a forepaw's wrist on its paddle round the coil at a phase (ForePaddle.Point), round the shoulder at rest, the
        // arc turned so (world)
        private Vector3 CurveWrist(in Limb l, float phase, float powerFraction, float amplitude, Quaternion turn)
        {
            KickAxes(l, out var joint, out var back, out var outward, out var belly);
            Vector3 at = forePaddle.Point(phase, powerFraction, amplitude, 0f);
            return joint + turn * (l.length * (-back * at.x + outward * at.y + belly * at.z));
        }

        // the forepaws' chest bone, which their arcs round the coil turn with
        private Transform ForeGirdle => limbs[(int)(limbs[(int)LimbId.FL].valid ? LimbId.FL : LimbId.FR)].girdle;

        // a turn in the world as the chest bone has it, so it turns with the chest, and back
        private Quaternion ToChest(Quaternion turn)
        {
            Quaternion chest = ForeGirdle.rotation;
            return Quaternion.Inverse(chest) * turn * chest;
        }

        private Quaternion FromChest(Quaternion turn)
        {
            Quaternion chest = ForeGirdle.rotation;
            return chest * turn * Quaternion.Inverse(chest);
        }

        // how much of a forepaw at a point is in the water (0..1)
        private float Wet(Vector3 point) => water != null ? Mathf.Clamp01(0.5f + water.Depth(point) / Mathf.Max(1e-4f, foreFollow.wetDepth)) : 1f;

        // a forepaw's arc round the coil, from the lightest to the full as the body turns from ActuatorSettings'
        // foreSteerFrom to foreSteerFull (deg/s)
        private float CurveAmplitude(float turning)
        {
            var a = brain.actuatorSettings;
            return forePaddle.Amplitude(Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a.foreSteerFrom, a.foreSteerFull, turning)));
        }

        // the turn of a forepaw's arc round the coil at a phase (world): the sweep's own through the sweep, and through
        // the recovery from the last sweep's round to the next's
        private Quaternion CurveTurnAt(float phase)
        {
            float pf = Mathf.Clamp(curve.powerFraction, 0.05f, 0.95f);
            return FromChest(phase < pf ? curveTurn : Quaternion.Slerp(curveTurnWas, curveTurn, Mathf.SmoothStep(0f, 1f, (phase - pf) / (1f - pf))));
        }

        // How big a forepaw's paddle round the coil is: none but for the paw taking the stroke, its arc (CurveAmplitude)
        // as far as the body lies along the way; taken up from the start, as the paw reaches for its catch, the stroke
        // having been chosen for where its sweep will be in the water, and let go from the end of a last sweep, the paw
        // folding back in through what would have been its recovery.
        private float CurveSize(int i, float turning)
        {
            if (!curve.active || OtterRig.Side((LimbId)i) != curveSide || turning <= brain.actuatorSettings.foreSteerFrom) return 0f;
            if (!curveGoesOn && curve.phase >= curve.powerFraction) return 0f;
            return CurveAmplitude(turning) * Coiling;
        }

        // The leading forepaw's wrist in the roll's stroke at a share of the roll (ForeRoll.Point), round its shoulder as
        // the shoulder blade carries it, in the chest's own frame
        private Vector3 RollWrist(in Limb l, float progress, out float along, out float fold)
        {
            KickAxes(l, out var joint, out var back, out var outward, out var belly);
            Vector3 at = foreRoll.Point(progress, rollTo == Posture.Supine, out along, out fold);
            Vector3 shoulder = Shoulder(l, joint, back, belly, forePaddle.Shoulder(along) * rolling);
            return shoulder + l.length * (-back * at.x + outward * at.y + belly * at.z);
        }

        private float PressWet(Vector3 p) => water == null ? 0f :
            Mathf.Clamp01(water.Depth(p) / Mathf.Max(1e-4f, 0.5f * foreFollow.wetDepth));

        private static float PowerPulse(in LimbStroke stroke, float phase) =>
            !stroke.active || stroke.parking || phase >= stroke.powerFraction ? 0f :
                Mathf.Sin(Mathf.PI * phase / Mathf.Max(1e-4f, stroke.powerFraction));

        private Vector3 ForeWaterGoal(int i, ref Limb l, in LimbStroke st, float phase, float ahead, float aim, bool allowed, Vector3 free)
        {
            float dt = Time.deltaTime;
            int side = OtterRig.Side((LimbId)i);
            bool inside = side * aim > 0f;
            float desiredBrace = 0f;
            if (allowed && inside && insideBraceStrength > 0f && Mathf.Abs(aim) > 60f)
            {
                var outer = brain.Rhythm.limbs[1 - i];
                if (outer.active && !outer.parking)
                {
                    float beat = Mathf.Repeat(outer.phase + outer.rate * ahead, 1f);
                    // Reach during the outside paw's late recovery, then release as it finishes pressing.
                    float window = beat < outer.powerFraction
                        ? 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.25f * outer.powerFraction, outer.powerFraction, beat))
                        : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(Mathf.Lerp(outer.powerFraction, 1f, 0.6f), 1f, beat));
                    desiredBrace = insideBraceStrength * window * outer.drive
                        * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(60f, 105f, Mathf.Abs(aim)));
                }
            }
            l.brace = Mathf.Lerp(l.brace, desiredBrace, 1f - Mathf.Exp(-dt / 0.055f));
            if (l.brace < 1e-4f && desiredBrace == 0f) l.brace = 0f;
            KickAxes(l, out Vector3 joint, out Vector3 back, out Vector3 outward, out Vector3 belly);
            // Leave room for the trailing fingers to feather around the flank
            // before the wrist starts its forward recovery. Keep the catch intact.
            float stroke = allowed ? PaddleEngagement(l.size) * BellyRest(l) : 0f;
            if (stroke > 0f && l.length > 1e-5f)
            {
                float aft = Vector3.Dot(free - joint, back) / l.length;
                float clearance = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.16f, .72f, aft));
                free += l.length * stroke * clearance * (.095f * outward + .115f * belly);
            }
            if (l.brace > 0f)
            {
                Vector3 support = joint + l.length * (-0.18f * back + 0.74f * outward + 0.40f * belly);
                free = Vector3.Lerp(free, support, l.brace);
            }

            Vector3 travel = Horizontal(free - l.freeWrist) - (water ? water.CurrentAt(free) * dt : Vector3.zero);
            bool continuous = l.hasFreeWrist && travel.sqrMagnitude < 0.36f * l.length * l.length;
            l.freeWrist = free;
            l.hasFreeWrist = true;
            if (!continuous) l.waterSlip = Vector3.zero;
            float wet = allowed ? PressWet(l.ik.end.bone.position) : 0f;
            float outerPress = side * aim < -3f ? PowerPulse(st, phase) * st.drive * PaddleEngagement(l.size) : 0f;
            float grip = wet * Mathf.Clamp01(foreWaterGrip);
            float supportGrip = inside ? l.brace : 0f;
            Vector3 forward = Horizontal(-back).normalized;
            Vector3 slip = forward * Mathf.Max(0f, Vector3.Dot(travel, forward));
            // Resist only forward carry on a working oar. A short inside brace also resists lateral drift.
            // Start from the dry trajectory on contact and release continuously, even across a reversal.
            l.waterSlip *= Mathf.Exp(-dt / Mathf.Lerp(0.04f, 0.16f, grip * Mathf.Max(outerPress, supportGrip)));
            if (continuous) l.waterSlip -= grip * (outerPress * slip + supportGrip * travel);
            if (l.waterSlip.sqrMagnitude < 1e-10f) l.waterSlip = Vector3.zero;
            l.waterSlip = LimitPlanarSweep(free - joint, l.waterSlip, l.length, 0.15f);
            return free + l.waterSlip;
        }

        // The shoulder blade and the elbow set for a forepaw's paddle (ForePaddle), round a roll's coil too (foreCurve), or
        // its part in a roll over (ForeRoll), as far as the paw has taken them up, and which way the wrist is going round
        // its arc, for the paw's set after the IK. Round the coil that is the way the wrist moved on the chest this frame
        // (moved, world), its reach from rest and its folding back in as well as its arc, so the paw goes edge-on through
        // all of them and presses square only through the sweep.
        private void Paddle(int i, ref Limb l, in LimbStroke st, float phase, Vector3 moved, Quaternion dolphinTurn, bool holding)
        {
            float engaged = PaddleEngagement(l.size), curving = l.curving;
            KickAxes(l, out var joint, out var back, out var outward, out var belly);
            // rolling over, the leading paw's shoulder blade reaches it out for the catch and draws it back through the
            // sweep; the other's draws the shoulder back and in, as far as it is not paddling round the coil
            Vector3 rollSweep = Vector3.zero;
            float rollSquare = 0f;
            Vector2 rollBlade = new Vector2(-forePaddle.retract, 0f);
            if (l.rolling > 0f)
            {
                Vector3 at = RollWrist(l, rollProgress, out float along, out float fold);
                rollSweep = RollWrist(l, Mathf.Min(1f, rollProgress + 0.01f), out _, out _) - at;
                rollSquare = 1f - fold;
                rollBlade = forePaddle.Shoulder(along);
            }
            Vector2 o = Vector2.Lerp(forePaddle.Shoulder(ForePaddle.Along(phase, st.powerFraction)) * engaged,
                forePaddle.Shoulder(ForePaddle.Along(curve.phase, curve.powerFraction)) * curving, curving);
            o = Vector2.Lerp(o, rollBlade, Rolled(l));
            if (chestRest.enabled)
                o = Vector2.Lerp(o, new Vector2(-.36f * l.length, 0),
                    l.chestFold);
            float use = ForeEngagement(l);
            float restWeight = BellyRest(l) * (1f - use);
            if (restWeight > 0f)
                o = Vector2.Lerp(o, new Vector2(-Mathf.Lerp(.138f, .202f, l.foreTuck) * l.length, 0f), restWeight);
            Vector3 shoulder = Shoulder(l, joint, back, belly, o);
            float scoop = l.scoop;
            float cradle = holding ? brain.controls.Cradle : 0f;
            bool eating = holding && brain.controls.Eating;
            float offer = holding ? brain.controls.OfferLift : 0f;
            if (eating) cradle *= l.grasp;
            if (l.blade != null)
            {
                Vector3 pivot = l.blade.position;
                if (holding)
                {
                    Vector3 extra = l.target.position - shoulder;
                    extra -= Vector3.ClampMagnitude(extra, .86f * l.length);
                    // Keep the near elbow behind the ball until the pad has
                    // rotated from underneath to the side of the sphere.
                    Vector3 slide = Vector3.Lerp(Vector3.ClampMagnitude(extra, .35f * l.length),
                        .58f * l.length * back, scoop * (2f - scoop));
                    shoulder = pivot + (shoulder + slide * l.grasp - pivot).normalized
                        * (joint - pivot).magnitude;
                    float travel = Vector3.Dot(l.target.position - joint, back) - .10f * l.length;
                    float seatDistance = Mathf.Lerp(Mathf.Clamp(travel, 0f, .65f * l.length), .49f * l.length, offer);
                    Vector3 seat = joint + seatDistance * back;
                    shoulder = pivot + Vector3.Slerp(shoulder - pivot, seat - pivot, cradle).normalized
                        * (joint - pivot).magnitude;
                }
                l.blade.rotation = Quaternion.FromToRotation(joint - pivot, shoulder - pivot) * l.blade.parent.rotation * l.bladeRest;
                if (holding)
                {
                    // Glide around the ribs so the elbow keeps a bend without lengthening either bone.
                    Vector3 glide = l.length * (l.grasp * (.08f + .042f * cradle) * belly + .05f * cradle * outward);
                    Vector3 gap = l.target.position - shoulder - glide;
                    glide += l.grasp * (gap - Vector3.ClampMagnitude(gap, (MaxGripReach - MealGlide * offer) * l.length));
                    glide = Vector3.ClampMagnitude(glide, (ShoulderGlide + MealGlide * offer) * l.length);
                    l.blade.position += glide;
                    shoulder += glide;
                }
            }
            if (l.pole != null)
            {
                var p = forePaddle;
                l.pole.localPosition = l.poleRestLocal;
                float bellyRest = BellyRest(l);
                if (bellyRest > 0f)
                {
                    Vector3 besideRibs = shoulder + l.length * (outward + Mathf.Lerp(.22f, .25f, l.foreTuck) * belly
                        + Mathf.Lerp(.56f, .47f, l.foreTuck) * back);
                    l.pole.position = Vector3.Lerp(l.pole.position, besideRibs, bellyRest);
                }
                Vector3 bend = dolphinTurn * (l.length * (back * p.elbowBack - belly * p.elbowUp + outward * p.elbowOut));
                if (curving > 0f) bend = Vector3.Lerp(bend, CurveTurnAt(curve.phase) * bend, curving);
                l.pole.position = Vector3.Lerp(l.pole.position, shoulder + bend, use);
                if (l.chestFold > 0f)
                    l.pole.position = Vector3.Lerp(l.pole.position,
                        shoulder + l.length * (.90f * outward + .04f * back - .14f * belly),
                        l.chestFold);
                if (holding)
                    l.pole.position = Vector3.Lerp(l.pole.position,
                        shoulder + l.length * Vector3.Lerp(outward + (.8f + 2f * scoop) * back + .15f * belly,
                            (.64f + .75f * offer) * outward + back, cradle), l.grasp);
            }
            // The wrist already follows the release curve. Keep its moving
            // shoulder and bend plane on the same clock, in chest space.
            if (l.blade && brain.controls && brain.controls.Pickup)
            {
                var bag = brain.controls.Pickup;
                if (holding && (eating || bag.Action == PocketMove.Stow))
                {
                    l.hasCarryPose = true;
                    l.lastCarryTurn = l.blade.localRotation;
                    l.lastCarrySlide = l.blade.localPosition;
                    if (l.pole) l.lastCarryPole = l.girdle.InverseTransformPoint(l.pole.position);
                }
                else if (!holding && l.hasCarryPose && bag.CarryRelease > 0f)
                {
                    float keep = bag.CarryRelease;
                    l.blade.localRotation = Quaternion.Slerp(l.blade.localRotation, l.lastCarryTurn, keep);
                    l.blade.localPosition = Vector3.Lerp(l.blade.localPosition, l.lastCarrySlide, keep);
                    if (l.pole) l.pole.position = Vector3.Lerp(l.pole.position, l.girdle.TransformPoint(l.lastCarryPole), keep);
                }
                else l.hasCarryPose = false;
            }
            Vector3 sweep = Vector3.zero;
            if (engaged > 0f)
            {
                // Sample within one half of the stroke, always in the power
                // direction. Straddling the turnaround can reverse the pad.
                float power = Mathf.Clamp(st.powerFraction, .05f, .95f);
                bool pressing = phase < power;
                float start = Mathf.Clamp(phase - .005f, pressing ? 0f : power, (pressing ? power : 1f) - .01f);
                sweep = StrokeOffset(i, l, st, start + .01f) - StrokeOffset(i, l, st, start);
                if (!pressing) sweep = -sweep;
            }
            if (curving > 0f)
            {
                float next = Mathf.Repeat(curve.phase + 0.01f, 1f);
                Vector3 arc = PaddleWrist(l, curve, next, l.curve, CurveTurnAt(next)) - PaddleWrist(l, curve, curve.phase, l.curve, CurveTurnAt(curve.phase));
                if (moved.sqrMagnitude > 1e-12f) arc = moved.normalized * arc.magnitude;
                sweep = Vector3.Lerp(sweep, curve.phase < curve.powerFraction ? arc : -arc, curving);
            }
            l.sweep = Vector3.Lerp(sweep, rollSweep, l.rolling);
            float square = Mathf.Lerp(forePaddle.Square(phase, st.powerFraction), forePaddle.Square(curve.phase, curve.powerFraction), curving);
            l.square = Mathf.Lerp(square, rollSquare, l.rolling);
            if (l.brace > 0f)
            {
                Vector3 braceSweep = (outward + 0.35f * back + 0.25f * belly).normalized;
                l.sweep = Vector3.Lerp(l.sweep, braceSweep * Mathf.Max(l.sweep.magnitude, 0.01f * l.length), l.brace);
                l.square = Mathf.Lerp(l.square, 1f, l.brace);
            }
        }

        // The shoulder as the shoulder blade carries it (ForePaddle.Shoulder: m forward, and up toward the back), e.g.
        // reached forward and up for a catch, drawn back at the finish. It swings on the blade, keeping its distance from
        // where the blade hangs off the chest.
        private static Vector3 Shoulder(in Limb l, Vector3 joint, Vector3 back, Vector3 belly, Vector2 o)
        {
            if (l.blade == null || o == Vector2.zero) return joint;
            Vector3 pivot = l.blade.position, blade = joint - pivot;
            return pivot + (blade - back * o.x - belly * o.y).normalized * blade.magnitude;
        }

        // A forepaw in the water trails the chest's turning (ForeFollow), about the shoulder joint so it keeps its reach:
        // the water holds it where it was while the chest turns, and it eases back to rest. A stroking paw drives itself,
        // as both do through a roll over (ForeRoll); one out of the water or tucked on the chest rides with the chest,
        // keeping how far it trails, so neither going in nor coming out jumps.
        private void Trail(ref Limb l)
        {
            var f = foreFollow;
            Quaternion chest = l.girdle.rotation;
            if (!l.hasCarried) l.carried = l.chestBefore = chest;
            l.hasCarried = true;
            float depth = water != null ? water.Depth(l.target.position) : (0.5f - brain.Posture.SupineFraction) * f.wetDepth;
            l.wet = Mathf.Clamp01(0.5f + depth / Mathf.Max(1e-4f, f.wetDepth));
            float use = Mathf.Max(Mathf.Max(PaddleEngagement(l.size), l.curving), Mathf.Max(l.brace, l.fin));
            float heldToChest = Mathf.Max(Mathf.Max(BellyRest(l), l.chestFold), Mathf.Max(Fluke * chestRest.sprintTuck, Upright));
            float drag = l.wet * (1f - use) * (1f - rolling) * (1f - heldToChest);
            Quaternion ride = chest * Quaternion.Inverse(l.chestBefore) * l.carried;
            Quaternion held = Quaternion.Slerp(ride, l.carried, drag);
            l.carried = Quaternion.Slerp(held, chest, 1f - Mathf.Exp(-Time.deltaTime / Mathf.Max(1e-3f, f.lagTime)));
            if (!f.enabled) l.carried = chest;
            if (Quaternion.Angle(l.carried, chest) > f.maxLag) l.carried = Quaternion.RotateTowards(chest, l.carried, f.maxLag);
            l.chestBefore = chest;
            Quaternion lag = l.carried * Quaternion.Inverse(chest);
            l.lag = Quaternion.Angle(Quaternion.identity, lag);
            Vector3 joint = l.ik.root.bone.position;
            l.target.position = joint + lag * (l.target.position - joint);
        }

        // Let the thigh contour follow the solved knee. A bent recovery
        // keeps the pelvis support. Neither shape drives the IK or thrust.
        private static void SetHindReach(ref Limb l, float weight, float fold = 0f)
        {
            var mesh = l.hindSkin.sharedMesh;
            if (!mesh) return;
            if (mesh != l.hindMesh)
            {
                l.hindMesh = mesh;
                string side = l.ik.root.bone.name.EndsWith(".l", System.StringComparison.Ordinal) ? "L" : "R";
                l.hindShape = mesh.GetBlendShapeIndex("HindReach" + side);
                l.hindFold = mesh.GetBlendShapeIndex("HindFold" + side);
            }
            if (l.hindShape >= 0) l.hindSkin.SetBlendShapeWeight(l.hindShape, weight * 100f);
            if (l.hindFold >= 0) l.hindSkin.SetBlendShapeWeight(l.hindFold, fold * 100f);
        }

        private void PoseFlippers()
        {
            if (!isActiveAndEnabled || brain == null || !brain.HasLimbGeometry) return;
            var f = flipper;
            float followTime = Mathf.Lerp(f.turnTime, fluke.pitchTime, Fluke);
            float standing = 1f - Mathf.Exp(-Time.deltaTime / Mathf.Max(1e-3f, f.standTime));
            float turnOut = Mathf.Lerp(f.turnOut, f.backTurnOut, brain.Posture.SupineFraction) * Mathf.Deg2Rad;
            Quaternion hipFrame = Quaternion.identity;
            bool onPath = f.enabled && track != null && track.TrySurfaceHipFrame(out hipFrame);
            // The chest can begin a prone stroke while the hips are still on the
            // turnover. Use the displayed pelvis until its path sample is valid.
            bool joining = !onPath && f.enabled && track != null && track.CanJoinProneRibbon
                && brain.Intent.gait == Gait.ProneTogether && !track.HasJumpWave;
            float cruise = onPath ? track.RibbonPronePose : joining ? 1f - brain.Posture.SupineFraction : 0f;
            float proneWeb = cruise * (1f - Tread);
            // Leave the entering/exiting shape's kick on its existing setup
            // while the handoff still owns body pace. Take up the stronger
            // drive only in settled cruise, before it can feed an extra impulse.
            var controls = brain.controls;
            bool settled = cruise > 0.995f && controls != null && controls.SurfaceProneCruise
                && !controls.GoHeld && !track.Maneuvering;
            surfaceKickAlignment = Mathf.MoveTowards(surfaceKickAlignment, settled ? 1f : 0f,
                Time.deltaTime / (settled ? 0.30f : 0.065f));
            float aim = Mathf.Lerp(Mathf.Min(14f, f.surfaceSweepAim), f.surfaceSweepAim, surfaceKickAlignment);
            for (int i = 0; i < OtterRig.LimbCount; i++)
            {
                ref var l = ref limbs[i];
                if (!l.valid || l.web == null) continue;
                // IK still runs on paused review frames. Freeze the corrective with the coat.
                if (Time.deltaTime > 0f && l.hindSkin && l.ik && l.length > 1e-5f)
                {
                    float reach = Vector3.Distance(l.end.position, l.ik.root.bone.position) / l.length;
                    float extension = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.70f, .986f, reach));
                    float compression = Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(.56f, .94f, reach));
                    SetHindReach(ref l, extension * (1f - Tread), compression);
                }
                // The IK carries the foot on the shin unless it aligns the end bone itself.
                bool ankle = l.ik != null && !l.ik.alignEndRotation;
                if (ankle) l.end.localRotation = l.endRest;
                l.web.localRotation = l.webRest;
                // how much of a kick the foot is making: none at rest, full from the lightest kick up and treading water
                float kicking = f.enabled ? Mathf.Lerp(KickEngagement(l.size), 1f, Tread) : 0f;
                l.stand = Mathf.Lerp(l.stand, kicking, standing);
                // the web as the shin bone carries it, and the joints' frame: its rest in the plane the leg bends in
                Quaternion webAtRest = l.web.rotation;
                var carriedPose = Quaternion.LookRotation(l.web.TransformDirection(l.toesLocal), l.web.TransformDirection(l.normalLocal));
                Quaternion rest = LegFrame(l) * l.onLeg;
                // the web's path relative to local water as the leg carries it, before its own turn: the turn swings the web
                // about the ankle the way it is already going, so pitching it by its posed path would run away
                Vector3 carried = l.web.TransformPoint(l.centerLocal);
                float tuck = TuckAt(carried);
                Vector3 carriedVelocity = l.hasLastCarried ? (carried - l.lastCarried) / Mathf.Max(1e-4f, Time.deltaTime)
                    - (water ? water.CurrentAt(carried) : Vector3.zero) : Vector3.zero;
                l.lastCarried = carried;
                l.hasLastCarried = true;
                l.carriedFlow = FlipperPose.FilterFlow(l.carriedFlow, carriedVelocity, f.flowFilterTime, Time.deltaTime);
                FlukePitch(ref l, l.carriedFlow);
                Vector3 ankleAt = l.end.position;
                Vector3 flow = l.hasLastAnkle ? (ankleAt - l.lastAnkle) / Mathf.Max(1e-4f, Time.deltaTime)
                    - (water ? water.CurrentAt(ankleAt) : Vector3.zero) : Vector3.zero;
                l.lastAnkle = ankleAt;
                l.hasLastAnkle = true;
                l.ankleFlow = FlipperPose.FilterFlow(l.ankleFlow, flow, f.flowFilterTime, Time.deltaTime);
                Vector3 beforePowerFlow = l.surfaceAnkleFlow;
                l.surfaceAnkleFlow = FlipperPose.FilterFlow(beforePowerFlow, flow, 0.012f, Time.deltaTime);
                Hinge(i, ref l, l.ankleFlow, turnOut, out var sole, out var toes);
                Quaternion hinge = Quaternion.LookRotation(toes, sole);
                Vector3 goal = l.stand * Limit(Angles(rest, hinge, l.side), l.ankle);
                float surface = l.kicks ? proneWeb * (1f - tuck) * Mathf.Clamp01(kicking) : 0f;
                float jointTime = followTime;
                if (surface > 1e-3f)
                {
                    if (joining)
                    {
                        KickAxes(l, out _, out var back, out _, out var belly);
                        hipFrame = Quaternion.LookRotation(-back, -belly);
                    }
                    float set = surface * f.surfaceSet;
                    float catchShare = SurfaceWebCatch(l.phase, l.powerFraction);
                    float powerTime = l.powerFraction / Mathf.Max(1e-3f, l.rate);
                    Vector3 sweep = set > 0f && catchShare > 0f && f.surfaceSweepAim > 0f
                        ? SurfaceKickSweep(l, hipFrame, cruise, 1f - tuck, powerTime, beforePowerFlow) : Vector3.zero;
                    // On the inside of a tight turn the ankle starts moving back
                    // across the water before the toe fan has finished its press.
                    // Limit how far the sole can follow that brief reversal.
                    float maxAim = Mathf.Lerp(aim, Mathf.Min(aim, 48f), InnerSweep(l));
                    Quaternion web = SurfaceWebFrame(i, hipFrame, sweep, catchShare, maxAim);
                    Vector3 authored = Limit(Angles(rest, Quaternion.Slerp(hinge, web, set), l.side), l.ankle);
                    goal = Vector3.Lerp(l.stand * authored, authored, set);
                    // The short partnered kick needs to settle within its catch,
                    // not borrow the slower joint response of gliding or fluking.
                    // Keep the catch soft in straight swimming. A tight bend turns
                    // the water-relative sweep faster, especially on the inside.
                    float bank = Mathf.InverseLerp(4f, 20f, Mathf.Abs(controls?.DolphinBank ?? 0f));
                    float response = Mathf.Lerp(0.16f, Mathf.Lerp(0.23f, 0.07f, catchShare), bank) * powerTime;
                    jointTime = Mathf.Lerp(followTime, Mathf.Min(followTime, response), set * (1f - Fluke));
                }
                // Let the web open slightly in a prone glide and trail on recovery.
                // A powered catch, float, dolphin wave or jump retains its own angle.
                float recovery = surface > 0f ? surface * (1f - SurfaceWebCatch(l.phase, l.powerFraction)) : 0f;
                float trailing = ProneTrail(kicking, tuck, recovery);
                if (trailing > 0f)
                {
                    var relaxed = Limit(new Vector3(32f, 5f, 12f), l.ankle);
                    goal = Vector3.Lerp(goal, relaxed, trailing);
                }
                Quaternion held = l.girdle.rotation * l.poseLocal;
                if (Fluke > 1e-3f) goal = Vector3.Lerp(goal, FlukeAngles(ref l, rest, held * Vector3.up), Fluke);
                else l.flukeFace = 0f;
                goal = Vector3.Lerp(goal, Vector3.zero, tuck);
                // Float with the soles slightly forward and the toes fanned away
                // from the tail. Keep the kick's own ankle limits and easing.
                if (f.enabled && floatingIdle != null && floatingIdle.isActiveAndEnabled && floatingIdle.PoseWeight > 0f)
                {
                    Vector3 relaxed = Limit(new Vector3(74f + 1.4f * floatingIdle.PawBreath, 0f, 12f), l.ankle);
                    goal = Vector3.Lerp(goal, relaxed, floatingIdle.PoseWeight * (1f - kicking));
                }
                // the web held where it was in the hip's space, as the shin now carries the ankle, comes round toward its
                // goal: it keeps its line while the shin swings under it, and nearing the end of a joint's range is carried along
                Vector3 eased = Ease(l.ankle, Cushion(Angles(rest, held, l.side), l.ankle), goal, l.ankleGoal, jointTime, Time.deltaTime);
                // The first paired catch can arrive before the hinge has set.
                // Keep the final, sweep-adjusted pose within the same angular
                // travel budget as the hinge. Preserve the power stroke timing.
                l.ankle = surface > 0f ? Vector3.MoveTowards(l.ankle, eased, f.maxHingeSpeed * Time.deltaTime) : eased;
                l.ankleGoal = goal;
                Quaternion pose = Pose(rest, l.ankle, l.side);
                l.poseLocal = Quaternion.Inverse(l.girdle.rotation) * pose;
                l.turned = Vector3.Angle(rest * Vector3.up, pose * Vector3.up);
                // the ankle hinges its share of the flex, parallel to the knee, and the toe fan takes the rest, so neither
                // joint folds over alone
                if (ankle) l.end.rotation = Quaternion.AngleAxis(f.ankleShare * l.ankle.x, rest * Vector3.right) * l.end.rotation;
                l.web.rotation = pose * Quaternion.Inverse(carriedPose) * webAtRest;

                // the spread follows the set for the push through the frame, as the hinge does (Hinge)
                int steps = WebSteps;
                float dt = Time.deltaTime / steps;
                float widthFrom = WidthAt(Time.deltaTime, i, l, kicking, tuck, surface);
                for (int k = 1; k <= steps; k++)
                {
                    float widthTo = WidthAt(Time.deltaTime - k * dt, i, l, kicking, tuck, surface);
                    l.width = Ease(l.width, l.width, widthTo, widthFrom, followTime, dt);
                    widthFrom = widthTo;
                }
                var scale = l.webScale;
                scale[l.widthAxis] *= l.width;
                l.web.localScale = scale;
            }
        }

        // The web's swing on its ankle hinge (FlipperPose), from trailing straight back along the heading (0) to square to
        // it (90 deg, toes toward the belly): set square for the push, then folded back through the whip; relaxed, it
        // trails, the way the water streams past the swimming body, so whatever the water does to it there is across the
        // heading. Either way it is a flap the water holds: its sole turns into the water only as fast as the ankle's own
        // motion presses it up (flexing faster, it would sweep its face forward through the water and brake the body), and
        // it gives way when the water presses on its top. As a push begins the ankle catches the water, flexing the web on
        // its own while its sole still faces across the heading, where the water it sweeps pushes the body up or down
        // rather than back; turned square, only the water flexes it further. Its toes turn out only as far as it is
        // flexed. All of it in the kick's frame: swung out with the loop for a turn, square is square to the leg's sweep;
        // treading water, back is the push down.
        // Out: the sole's normal (the face dorsal at rest) and where the toes point.
        private void Hinge(int i, ref Limb l, Vector3 flow, float turnOut, out Vector3 sole, out Vector3 toes)
        {
            var f = flipper;
            KickAxes(l, out _, out var hipBack, out var outward, out var belly);
            LevelAxes(l, out var back, out _);
            if (track != null) back = Vector3.Slerp(back, hipBack, track.BackstrokeWeight * .80f);
            var swung = Quaternion.AngleAxis(l.yaw * (1f - Tread), Vector3.Cross(back, outward));
            back = swung * back;
            outward = swung * outward;
            if (Tread > 0f)
            {
                TreadAxes(i, out _, out _, out var push);
                back = Vector3.Slerp(back, push, Tread);
            }
            float lever = Mathf.Max(0.01f, Vector3.Distance(l.web.TransformPoint(l.centerLocal), l.end.position));
            // in steps short beside the hinge's time constant, each toward the set for the push at its own moment: how far
            // the water lets the web swing hangs on where it has swung to, and the whip takes the set off in less than a
            // frame, so taken a frame at a time the swing would hang on the frame rate and on where a stroke falls among
            // the frames
            int steps = WebSteps;
            float dt = Time.deltaTime / steps, most = f.maxHingeSpeed * dt;
            float from = 90f * PushBefore(i, l, Time.deltaTime);
            Vector3 flex = back;
            for (int k = 1; k <= steps; k++)
            {
                float to = 90f * PushBefore(i, l, Time.deltaTime - k * dt);
                float outAngle = turnOut * Mathf.Clamp01(l.hinge / 90f);
                flex = Vector3.ProjectOnPlane(belly * Mathf.Cos(outAngle) + outward * Mathf.Sin(outAngle), back).normalized;
                float step = Mathf.Clamp(Ease(l.hinge, l.hinge, to, from, f.hingeTime, dt) - l.hinge, -most, most);
                float a = l.hinge * Mathf.Deg2Rad;
                Vector3 face = back * Mathf.Sin(a) - flex * Mathf.Cos(a);
                float pressed = Vector3.Dot(flow, face) / lever * Mathf.Rad2Deg;
                float caught = f.catchSpeed * to / 90f * (1f - Mathf.Clamp01(Vector3.Dot(face, back)));
                // treading, the ankle turns the web over on its own (HindTread)
                step = Mathf.Lerp(Mathf.Min(step, (pressed + caught) * dt), step, Tread);
                l.hinge = Mathf.Clamp(l.hinge + step, 0f, 90f);
                from = to;
            }
            float hinged = l.hinge * Mathf.Deg2Rad;
            toes = back * Mathf.Cos(hinged) + flex * Mathf.Sin(hinged);
            sole = back * Mathf.Sin(hinged) - flex * Mathf.Cos(hinged);
        }

        // the steps the web's swing and spread are taken in through a frame
        private static int WebSteps => Mathf.Clamp(Mathf.CeilToInt(Time.deltaTime / 0.0025f), 1, 16);

        private static float InnerSweep(in Limb l) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(9f, 24f, Mathf.Abs(l.yaw)));

        private static Quaternion SurfaceWebFrame(int limb, Quaternion hipFrame, Vector3 sweep, float catchShare, float maxAim)
        {
            Vector3 back = hipFrame * Vector3.back, belly = hipFrame * Vector3.down;
            Vector3 outward = hipFrame * (OtterRig.Side((LimbId)limb) * Vector3.right);
            float pitch = 90f * catchShare * Mathf.Deg2Rad;
            Vector3 downOut = Vector3.Slerp(belly, outward, 0.22f * catchShare);
            Vector3 toes = Mathf.Cos(pitch) * back + Mathf.Sin(pitch) * downOut;
            Vector3 normal = Mathf.Sin(pitch) * back - Mathf.Cos(pitch) * downOut;
            // Like TreadAxes, the open sole shares the direction of its own
            // power sweep. Fade this turn away as the toes feather for recovery.
            Quaternion web = Quaternion.LookRotation(toes, normal);
            if (catchShare <= 0f || maxAim <= 0f || Vector3.Dot(sweep, back) <= 1e-4f) return web;
            Vector3 aimed = Vector3.RotateTowards(back, sweep.normalized, maxAim * Mathf.Deg2Rad, 0f);
            return Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(back, aimed), catchShare) * web;
        }

        private float ProneTrail(float kicking, float tuck, float recovery)
        {
            if (!flipper.enabled) return 0f;
            float free = (1f - Mathf.Max(brain.Posture.SupineFraction, Upright)) * (1f - Fluke) * (1f - tuck);
            // Keep the web closer to edge-on as the fuller calf draws forward.
            return free * Mathf.Clamp01(1f - kicking + 0.25f * recovery);
        }

        private float WidthAt(float before, int i, in Limb l, float kicking, float tuck, float surface)
        {
            float push = PushBefore(i, l, before);
            float width = WidthGoal(push, kicking, tuck);
            float recovery = 0f;
            if (l.kicks && surface > 1e-3f)
            {
                float spread = SurfaceWebCatch(l.phase - l.rate * before, l.powerFraction);
                recovery = surface * (1f - spread);
                width = Mathf.Lerp(width, Mathf.Lerp(flipper.fold, flipper.spread + flipper.surfaceSpread, spread), surface);
            }
            float trail = ProneTrail(kicking, tuck, recovery);
            return Mathf.Lerp(width, Mathf.Max(width, Mathf.Min(flipper.spread, 1.12f)), trail);
        }

        private float WidthGoal(float push, float kicking, float tuck) =>
            Mathf.Lerp(Mathf.Lerp(Mathf.Lerp(1f, Mathf.Lerp(flipper.fold, flipper.spread, push), kicking), fluke.width, Fluke),
                flipper.fold, tuck);

        // A web's pose (toes forward, normal up) against its rest on the shin as the ankle's angles (deg), taken in turn:
        // flex about the axis across the foot (+ = the toes toward the belly side, the normal toward where they pointed:
        // 0 = trailing as at rest, 90 = square), then evert about the foot's length and splay of the toes in the web's
        // own plane, both + toward the leg's side (side: +1 where the axis across the foot points out). Where the web's
        // normal points depends on the flex and evert alone. Pose is the inverse.
        private static Vector3 Angles(Quaternion rest, Quaternion pose, float side)
        {
            Quaternion q = Quaternion.Inverse(rest) * pose;
            Vector3 normal = q * Vector3.up, toes = q * Vector3.forward, across = q * Vector3.right;
            float flex = Mathf.Atan2(normal.z, normal.y) * Mathf.Rad2Deg;
            float evert = Mathf.Asin(Mathf.Clamp(-normal.x, -1f, 1f)) * Mathf.Rad2Deg;
            float splay = Mathf.Atan2(toes.x, across.x) * Mathf.Rad2Deg;
            return new Vector3(flex, -side * evert, side * splay);
        }

        // The leg's own frame at the ankle: forward along the shin, right along the knee's hinge axis, across the plane
        // where the leg bends. The IK may roll the shin bone about its length as it likes; the joints bend from this
        // plane. The IK bends the knee toward its pole, so the plane runs through hip, ankle and pole: still clear as the
        // leg straightens, when the knee's own bend gives no axis.
        private static Quaternion LegFrame(in Limb l)
        {
            Vector3 hip = l.ik.root.bone.position, knee = l.ik.mid.bone.position, ankle = l.end.position;
            Vector3 shin = ankle - knee;
            Vector3 across = l.pole != null ? Vector3.Cross(l.pole.position - hip, ankle - hip) : Vector3.Cross(knee - hip, shin);
            return Quaternion.LookRotation(shin, Vector3.Cross(shin, across));
        }

        private static Quaternion Pose(Quaternion rest, Vector3 angles, float side) =>
            rest * Quaternion.AngleAxis(angles.x, Vector3.right) * Quaternion.AngleAxis(-side * angles.y, Vector3.forward) * Quaternion.AngleAxis(side * angles.z, Vector3.up);

        // The ankle's angles within their ranges (FlipperPose). An angle beyond its range stops at the end it last came
        // from, so a goal swinging round through the far side holds the web there rather than throwing it to the other end.
        private Vector3 Limit(Vector3 angles, Vector3 last)
        {
            var f = flipper;
            return new Vector3(Limit(angles.x, last.x, f.flex), Limit(angles.y, last.y, f.evert), Limit(angles.z, last.z, f.splay));
        }

        private static float Limit(float angle, float last, Vector2 range) =>
            angle >= range.x && angle <= range.y ? angle : Mathf.Clamp(last + Mathf.DeltaAngle(last, angle), range.x, range.y);

        // The web's angles held as the leg swings under it, from where they last were: the closer a joint comes to the end
        // of its range the more of the leg's swing toward that end its stop takes, all of it at the end itself.
        private Vector3 Cushion(Vector3 angles, Vector3 last)
        {
            var f = flipper;
            return new Vector3(Cushion(angles.x, last.x, f.flex, f.cushion), Cushion(angles.y, last.y, f.evert, f.cushion), Cushion(angles.z, last.z, f.splay, f.cushion));
        }

        private static float Cushion(float angle, float last, Vector2 range, float margin)
        {
            float swing = Mathf.DeltaAngle(last, angle);
            float room = Mathf.Abs((swing > 0f ? range.y : range.x) - last);
            float taken = Mathf.SmoothStep(1f, 0f, room / Mathf.Max(1e-3f, margin));
            return Mathf.Clamp(last + swing * (1f - taken), range.x, range.y);
        }

        // How far beyond the ankle's ranges a pose's angles lie, all told (deg).
        private float Beyond(Vector3 angles)
        {
            var f = flipper;
            return Beyond(angles.x, f.flex) + Beyond(angles.y, f.evert) + Beyond(angles.z, f.splay);
        }

        private static float Beyond(float angle, Vector2 range) =>
            angle >= range.x && angle <= range.y ? 0f : Mathf.Min(Mathf.Abs(Mathf.DeltaAngle(angle, range.x)), Mathf.Abs(Mathf.DeltaAngle(angle, range.y)));

        private void RestoreFlippers()
        {
            surfaceKickAlignment = 0f;
            for (int i = 0; i < OtterRig.LimbCount; i++)
            {
                ref var l = ref limbs[i];
                if (!l.valid || l.web == null) continue;
                if (l.ik != null && !l.ik.alignEndRotation) l.end.localRotation = l.endRest;
                l.web.localRotation = l.webRest;
                l.web.localScale = l.webScale;
                l.poseLocal = Quaternion.Inverse(l.girdle.rotation) * Quaternion.LookRotation(l.web.TransformDirection(l.toesLocal), l.web.TransformDirection(l.normalLocal));
                l.ankle = l.ankleGoal = Vector3.zero;
                l.turned = 0f;
                l.width = 1f;
                l.hinge = 0f;
                l.stand = 0f;
                l.hasLastAnkle = false;
                l.ankleFlow = Vector3.zero;
                l.surfaceAnkleFlow = Vector3.zero;
                l.flukeFace = 0f;
                l.hasLastCarried = false;
                l.carriedFlow = Vector3.zero;
                l.flukePitch = 0f;
            }
        }

        private float TargetSize(int i, in LimbStroke st)
        {
            // a limb with nothing left to do shrinks back to rest while its cycle runs out, e.g. forepaws folding as the otter rolls onto its back
            if (!st.active || st.parking) return 0f;
            if (!OtterRig.IsFore((LimbId)i))
                return Mathf.Lerp(hindKick.Amplitude(st.drive), backKick.Amplitude(st.drive), brain.Posture.SupineFraction);
            // Only a stationary pivot at depth uses a single oar. Let the previous paw fold
            // before the opposite one opens. Swimming strokes belong to the path.
            if (brain.Intent.gait == Gait.Rest && dive?.Under == true && !dive.DivingOrSurfacing
                && track?.FollowingCurve != true)
            {
                bool left = i == (int)LimbId.FL;
                int other = (int)(left ? LimbId.FR : LimbId.FL);
                float opposite = brain.Rhythm.limbs[other].targetDrive;
                if (st.targetDrive < brain.rhythmSettings.engageDrive || limbs[other].size > 0.05f
                    || (left ? st.targetDrive < opposite : st.targetDrive <= opposite)) return 0f;
            }
            return forePaddle.Amplitude(st.drive) * (1f - Upright) * (1f - Coiling);
        }

        // Share of the forelimb already in use by a stroke, brace, roll or steering fin.
        private float ForeEngagement(in Limb l) =>
            Mathf.Max(Mathf.Max(PaddleEngagement(l.size), l.brace), Mathf.Max(l.rolling, Mathf.Max(l.curving, l.fin)));

        /// <summary>How far a paddle growing in from rest (size 0) or fading out to it has moved onto its arc.</summary>
        private float PaddleEngagement(float size) => Mathf.Clamp01(size / forePaddle.lightAmplitude);

        // the lightest kick's loop size, on the belly or the back or rolling between
        private float LightKick => Mathf.Lerp(hindKick.lightAmplitude, backKick.lightAmplitude, brain.Posture.SupineFraction);

        /// <summary>How far a kick growing in from rest (size 0) or fading out to it has moved onto its loop.</summary>
        private float KickEngagement(float size) => Mathf.Clamp01(size / LightKick);

        /// <summary>World-space paw offset from rest for limb i at a phase of its stroke, at the limb's current size.</summary>
        private Vector3 StrokeOffset(int i, in Limb l, in LimbStroke st, float phase) => StrokeOffset(i, l, st, phase, out _, out _);

        private Vector3 StrokeOffset(int i, in Limb l, in LimbStroke st, float phase, out Quaternion dolphinTurn, out float dolphinBend)
        {
            dolphinTurn = Quaternion.identity;
            dolphinBend = 0f;
            bool fore = OtterRig.IsFore((LimbId)i);
            if (l.size < 1e-5f && (fore || Fluke < 1e-3f && Tread < 1e-3f)) return Vector3.zero;
            Vector3 rest = l.girdle.TransformPoint(l.restLocal);
            if (fore)
            {
                // In Dolphin the pose starts tucked on the chest. Reach from that rest to
                // the normal paddle arc; adding the tuck offset to the arc would hide the catch.
                if (HasBellyRest(l) || track?.RibbonSteering == true || brain.Intent.gait == Gait.Dolphin)
                    rest = l.girdle.TransformPoint(RestLocal(i, l));
                Vector3 wrist = PaddleWrist(l, st, phase, l.size, Quaternion.identity, out Vector3 shoulder);
                Vector3 bent = FollowSurfacePaddle(l, shoulder, wrist, out dolphinTurn);
                float engaged = PaddleEngagement(l.size);
                dolphinBend = Vector3.Distance(bent, wrist) * engaged;
                return (bent - rest) * engaged;
            }
            KickAxes(l, out var joint, out var back, out var outward, out var belly);

            Vector3 offset = Vector3.zero;
            if (l.size >= 1e-5f)
            {
                float cruise = track != null && track.isActiveAndEnabled ? track.RibbonPronePose : 0f;
                Vector3 ankle = HindKickAnkle(l, joint, back, outward, belly, phase, st.powerFraction, cruise);
                offset = (ankle - rest) * KickEngagement(l.size);
            }
            // the kick's loop runs up ahead of the hip, far from the fluke's line behind it, so it gives way early
            if (Fluke > 1e-3f) offset = Vector3.Lerp(offset, FlukeAnkle(l, joint, back, outward, belly) - rest, 1f - (1f - Fluke) * (1f - Fluke));
            if (Tread > 1e-3f) offset = Vector3.Lerp(offset, TreadAnkle(i, l) - rest, Tread);
            // kicking, the feet are held off the midline; as a fluke FlukeStroke places them
            float reach = Mathf.Abs(Vector3.Dot(rest - l.girdle.position, outward)) * hindKick.midlineReach;
            float inward = -Vector3.Dot(offset, outward);
            if (inward > 0f && reach > 1e-4f) offset += outward * ((1f - Fluke) * (inward - reach * (1f - Mathf.Exp(-inward / reach))));
            return offset;
        }

        private Vector3 HindKickAnkle(in Limb l, Vector3 joint, Vector3 back, Vector3 outward, Vector3 belly,
            float phase, float powerFraction, float cruise)
        {
            float amplitude = Mathf.Max(l.size, LightKick), supine = brain.Posture.SupineFraction;
            // Underwater() rotates the kick axes at depth. Fade only the surface
            // tilt here, keeping the same catch, heel timing and toe opening.
            float surface = cruise * (1f - (dive?.Weight ?? 0f));
            float tailward = surfaceCruiseKickTilt * surface, opening = surfaceCruiseKickOpening * cruise;
            // Finish the heel's travel just after the web unloads, before
            // drawing it forward. Preserve the shared clock for both feet.
            float heelPower = powerFraction * (1f + 0.08f * cruise);
            Vector3 p = Vector3.Lerp(hindKick.Point(hindKick.LoopAt(phase, heelPower), amplitude, tailward, opening),
                                     backKick.Point(backKick.LoopAt(phase, powerFraction), amplitude), supine);
            Vector3 tuck = Vector3.Lerp(hindKick.Along(amplitude, 0f, tailward, opening), backKick.Along(amplitude, 0f), supine);
            Vector3 push = Vector3.Lerp(hindKick.Along(amplitude, 1f, tailward, opening), backKick.Along(amplitude, 1f), supine) - tuck;
            // The hips reach the slope after the chest. Let the recovering leg trail
            // a little longer there, then reopen its full loop as the hips level.
            if (dive != null && dive.Weight > 0f)
            {
                float steep = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.18f, .80f, Mathf.Abs(back.y)));
                p = Vector3.Slerp(p, tuck + push, .32f * steep * dive.Weight * (1f - supine));
            }
            // The turn opens the leg out at the hip as it stretches (HindTurn).
            float opened = Mathf.SmoothStep(0f, 1f, Vector3.Dot(p - tuck, push) / Mathf.Max(1e-6f, push.sqrMagnitude));
            // Let the heel finish below the rump rather than stacking it on the
            // tail. Rotate the same reach vector for the ankle and sweep samples.
            float fall = Mathf.Min(16f, surfaceCruiseKickTilt) * surface * (1f - supine) * opened * Mathf.Deg2Rad;
            float c = Mathf.Cos(fall), s = Mathf.Sin(fall);
            p = new Vector3(c * p.x - s * p.z, p.y, s * p.x + c * p.z);
            float yaw = l.yaw * opened * Mathf.Deg2Rad, cos = Mathf.Cos(yaw), sin = Mathf.Sin(yaw);
            Underwater(ref back, ref belly);
            Vector3 swungBack = back * cos + outward * sin, swungOut = outward * cos - back * sin;
            float openedWeb = flipper.enabled ? cruise * flipper.surfaceOpen
                * SurfaceWebCatch(phase, powerFraction) * (1f - supine) : 0f;
            // Lateral spread and web opening use the same reach budget as the
            // sagittal sweep. Leave some knee bend even on the outside of a turn.
            Vector3 reach = swungBack * p.x + swungOut * (p.y + openedWeb) + belly * p.z;
            // Round out the last part of the push. Interpolating a straight
            // chord here shortens the leg just as the ankle changes direction.
            float finish = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.655f, .935f, opened)) * amplitude;
            float extension = Mathf.Min(.996f, (tuck + push).magnitude);
            reach = Vector3.Lerp(reach, reach.normalized * extension, finish);
            return joint + l.length * Vector3.ClampMagnitude(reach, .996f);
        }

        private Vector3 SurfaceKickSweep(in Limb l, Quaternion hipFrame, float cruise, float free,
            float powerTime, Vector3 beforePowerFlow)
        {
            KickAxes(l, out var joint, out var back, out var outward, out var belly);
            // Set the foot on the authored path through the catch, before there
            // is a useful solved velocity. Both samples use the IK's hip bend.
            float progress = l.phase >= 1f - SurfaceWebLead(l.powerFraction) ? 0f : l.phase / Mathf.Max(1e-3f, l.powerFraction);
            float at = Mathf.Lerp(0.5f, Mathf.Clamp(progress, 0.24f, 0.76f), surfaceKickAlignment);
            float window = Mathf.Lerp(0.30f, 0.12f, surfaceKickAlignment);
            Vector3 early = HindKickAnkle(l, joint, back, outward, belly, (at - window) * l.powerFraction, l.powerFraction, cruise);
            Vector3 late = HindKickAnkle(l, joint, back, outward, belly, (at + window) * l.powerFraction, l.powerFraction, cruise);
            early += FollowHipSweep(l, early, free);
            late += FollowHipSweep(l, late, free);
            Vector3 pathSweep = (late - early).normalized;
            if (surfaceKickAlignment <= 0f) return pathSweep;
            // Once the foot is sweeping back, follow its solved motion through
            // the water (including swimming forward). Never steer by the motion
            // of the toe fan itself: turning it would then feed back into its aim.
            float bodyLength = Mathf.Max(0.1f, brain.Parameters.bodyLength);
            // Compensate for the half-frame velocity sample and its filter so
            // aim is already set through the short acceleration at the catch.
            float dt = Mathf.Max(1e-4f, Time.deltaTime);
            float lead = Mathf.Min(0.0145f + 0.5f * dt, 0.29f * powerTime) / dt;
            Vector3 predicted = l.surfaceAnkleFlow
                + Vector3.ClampMagnitude((l.surfaceAnkleFlow - beforePowerFlow) * lead, 0.9f * bodyLength);
            Vector3 ribbonBack = hipFrame * Vector3.back;
            float rearward = Vector3.Dot(predicted, ribbonBack);
            float follow = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.04f, 0.32f, rearward / bodyLength));
            // The inside kick can be predominantly outward/down while the body
            // rounds a hard turn. A weak backward component alone doesn't make
            // it a recovery. Still ease out as the whole foot starts to draw forward.
            Vector3 cross = predicted - rearward * ribbonBack;
            float intoStroke = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.18f, 0.36f, progress));
            float crossing = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.33f, 0.85f, cross.magnitude / bodyLength));
            float notDrawing = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.46f, 0.05f, rearward / bodyLength));
            float insideTurn = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(16f, 34f, Mathf.Abs(l.yaw)));
            follow = Mathf.Max(follow, intoStroke * crossing * notDrawing * insideTurn);
            predicted = cross + Mathf.Max(0.04f * bodyLength, rearward) * ribbonBack;
            return Vector3.Slerp(pathSweep, predicted.normalized, follow * surfaceKickAlignment);
        }

        private Vector3 FollowSurfacePaddle(in Limb l, Vector3 shoulder, Vector3 wrist, out Quaternion turn)
        {
            turn = Quaternion.identity;
            if (l.surfaceFollow < 1e-3f || track == null || !track.TryRibbonPose(0f, out var chest)) return wrist;
            KickAxes(l, out _, out var back, out _, out _);
            // The catch reaches into the route ahead; the back half of the sweep rides
            // the already swum route. Apply its bend relative to straight ahead, not the
            // chest's full displacement, so the IK still works within the arm's reach.
            Vector3 offset = wrist - l.girdle.position;
            float along = Mathf.Clamp(Vector3.Dot(offset, -back), -l.length, l.length);
            if (!track.TryRibbonPose(along, out var sample)) return wrist;
            float share = 0.72f * l.surfaceFollow;
            Quaternion change = sample.frame * Quaternion.Inverse(chest.frame);
            turn = Quaternion.Slerp(Quaternion.identity, Quaternion.RotateTowards(Quaternion.identity, change, 28f), share);
            Vector3 crossSection = Vector3.ProjectOnPlane(offset, -back);
            Vector3 bend = (sample.position - chest.position - along * chest.Ahead) * share + turn * crossSection - crossSection;
            Vector3 reach = wrist - shoulder;
            return shoulder + Vector3.ClampMagnitude(reach + Vector3.ClampMagnitude(bend, 0.25f * l.length),
                Mathf.Max(reach.magnitude, l.length * 0.98f));
        }

        private Vector3 FollowHipSweep(in Limb l, Vector3 ankle, float free)
        {
            if (track == null || !track.isActiveAndEnabled || hindPathFollow <= 0f || free <= 0f || Tread > 0.05f)
                return Vector3.zero;
            KickAxes(l, out Vector3 hipJoint, out Vector3 back, out var outward, out _);
            Vector3 reach = ankle - hipJoint;
            float along = Mathf.Clamp(Vector3.Dot(reach, -back), -l.length, l.length);
            if (Mathf.Abs(along) < 1e-4f || !track.TryHipSweep(along, out var hip, out var at)) return Vector3.zero;
            float share = hindPathFollow * track.SweepPathWeight * free * Mathf.Max(Fluke, KickEngagement(l.size));
            Vector3 from = Horizontal(hip.Ahead).normalized, to = Horizontal(at.Ahead).normalized;
            Vector3 forward = Horizontal(-back).normalized;
            if (share <= 0f || from == Vector3.zero || to == Vector3.zero || forward == Vector3.zero) return Vector3.zero;
            Vector3 side = Vector3.Cross(Vector3.up, forward);
            float bend = Vector3.Dot(at.position - hip.position, Vector3.Cross(Vector3.up, from));
            // Keep the original vertical fluke beat. Read the *local* bend for a small fore/aft
            // bias: outside foot finishes slightly farther behind, inside foot slightly closer.
            float yaw = Mathf.Sign(along) * Vector3.SignedAngle(from, to, Vector3.up);
            // The anatomical left foot is on the right when supine.
            float localYaw = Mathf.Sign(Vector3.Dot(outward, side)) * yaw;
            float bias = Mathf.Clamp(localYaw / 35f, -1f, 1f) * 0.05f * Mathf.Abs(along);
            return LimitPlanarSweep(reach, share * (bend * side + bias * forward), l.length, 0.18f);
        }

        private static Vector3 Horizontal(Vector3 vector) => new Vector3(vector.x, 0f, vector.z);

        // Limit the added correction on the current horizontal slice of the reach sphere.
        // Unmodified targets (including old out-of-reach targets) keep their authored motion.
        private static Vector3 LimitPlanarSweep(Vector3 reach, Vector3 correction, float length, float maxShare)
        {
            Vector3 planar = Horizontal(reach);
            float maxPlanar = Mathf.Sqrt(Mathf.Max(planar.sqrMagnitude, Mathf.Pow(0.98f * length, 2f) - reach.y * reach.y));
            Vector3 clamped = Vector3.ClampMagnitude(planar + Vector3.ClampMagnitude(correction, maxShare * length), maxPlanar);
            return clamped - planar;
        }

        // A forepaw's wrist on its paddle at a phase and size (ForePaddle): round the shoulder as its blade carries it, in
        // the chest's own frame, so the paddle turns, banks and pitches with the chest; sculling out, the push is straight
        // out from the paw's side, whichever side that is; its arc turned so (world) as round a roll's coil (CurveTurn)
        private Vector3 PaddleWrist(in Limb l, in LimbStroke st, float phase, float size, Quaternion turn) =>
            PaddleWrist(l, st, phase, size, turn, out _);

        private Vector3 PaddleWrist(in Limb l, in LimbStroke st, float phase, float size, Quaternion turn, out Vector3 shoulder)
        {
            var p = forePaddle;
            KickAxes(l, out var joint, out var back, out var outward, out var belly);
            float round = Mathf.Clamp(Mathf.Atan2(-st.direction.x, Mathf.Abs(st.direction.y)) * Mathf.Rad2Deg, -p.maxTurnForward, p.maxTurnBack);
            Vector3 at = p.Point(phase, st.powerFraction, Mathf.Max(size, p.lightAmplitude), round);
            shoulder = Shoulder(l, joint, back, belly, p.Shoulder(ForePaddle.Along(phase, st.powerFraction)) * PaddleEngagement(size));
            return shoulder + turn * (l.length * (-back * at.x + outward * at.y + belly * at.z));
        }

        // Sprinting prone: the leg held out behind along the hips, swinging up and down behind the hips' own pitch, the
        // foot beside the other
        private Vector3 FlukeAnkle(in Limb l, Vector3 joint, Vector3 back, Vector3 outward, Vector3 belly)
        {
            var f = fluke;
            float a = (f.angle - f.sweep * FlukeDrive * Mathf.Cos(2f * Mathf.PI * (FlukePhase - f.lag))) * Mathf.Deg2Rad;
            float side = (l.webHalfWidth * f.width + 0.5f * f.apart - Vector3.Dot(joint - l.girdle.position, outward)) / Mathf.Max(1e-4f, l.length);
            float along = Mathf.Sqrt(Mathf.Max(0f, f.reach * f.reach - side * side));
            return joint + l.length * (along * (back * Mathf.Cos(a) + belly * Mathf.Sin(a)) + outward * side);
        }

        // A hind foot treading water (HindTread): round its ellipse from the top, down the front side through the push
        // and up the back side through the recovery
        private Vector3 TreadAnkle(int i, in Limb l)
        {
            var t = tread;
            TreadAxes(i, out var ahead, out var outward, out var push);
            Vector3 across = Vector3.ProjectOnPlane(ahead, push).normalized;
            Vector3 middle = l.girdle.TransformPoint(l.jointLocal) + l.length * (Vector3.down * t.down + ahead * t.ahead + outward * t.outward);
            float amount = Mathf.Abs(turn), grown = OuterInTurn(i) ? 1f + t.outerGrow * amount : 1f - t.innerShrink * amount;
            float size = Mathf.Lerp(t.lightAmplitude, 1f, treadLift) * grown * l.length, a = 2f * Mathf.PI * TreadPhase(i);
            return middle + size * (-push * (t.depth * Mathf.Cos(a)) + across * (t.width * Mathf.Sin(a)));
        }

        // the treading's beat at a hind foot: the right foot half a cycle on from the left
        private float TreadPhase(int i) => Mathf.Repeat(treadPhase + (OtterRig.Side((LimbId)i) > 0 ? 0.5f : 0f), 1f);

        // whether a hind foot is on the outside of the turn the kicks follow
        private bool OuterInTurn(int i) => OtterRig.Side((LimbId)i) != Math.Sign(turn);

        /// <summary>The treading's frame at a hind foot (world): ahead, level toward where the belly faces; out, level
        /// toward the leg's side; and the push, down and leaning back from ahead, tilted in a turn toward the foot's sweep.</summary>
        private void TreadAxes(int i, out Vector3 ahead, out Vector3 outward, out Vector3 push)
        {
            var t = tread;
            ahead = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            outward = Vector3.Cross(Vector3.up, ahead) * OtterRig.Side((LimbId)i);
            float lean = t.lean * Mathf.Deg2Rad;
            push = Vector3.down * Mathf.Cos(lean) - ahead * Mathf.Sin(lean);
            float amount = Mathf.Abs(turn);
            if (amount < 1e-3f) return;
            bool outer = OuterInTurn(i);
            float swing = (outer ? t.outerSwing : t.innerSwing) * Mathf.Deg2Rad, tilt = t.sweep * amount * Mathf.Deg2Rad;
            Vector3 sweep = outer ? -ahead * Mathf.Cos(swing) + outward * Mathf.Sin(swing) : ahead * Mathf.Cos(swing) - outward * Mathf.Sin(swing);
            push = (push * Mathf.Cos(tilt) + sweep * Mathf.Sin(tilt)).normalized;
        }

        // The fluke pitches the web into the water it meets, from the way it actually moves through it: the hips' own
        // heave and pitch carry the foot as much as the leg's sweep does, and the web whips behind the ankle, so a beat
        // timed from the rhythm alone would pitch it out of step with its path and push as much back as on. Whipped back
        // through the water the web goes by how steeply it moves as well, so as the beat turns over it pitches through
        // level, not over from one stop to the other the moment its slight heave changes sign
        private void FlukePitch(ref Limb l, Vector3 water)
        {
            LevelAxes(l, out var back, out var belly);
            float ahead = -Vector3.Dot(water, back), down = Vector3.Dot(water, belly);
            float path = Mathf.Atan2(down, Mathf.Max(Mathf.Abs(ahead), 0.02f)) * Mathf.Rad2Deg;
            l.flukePitch = Mathf.Clamp(fluke.feather * path, -fluke.attack, fluke.attack);
        }

        // The fluke's web as the ankle's angles: level, pitched into its path, toes trailing straight back along the
        // hips. Sweeping toward the belly its trailing edge rises, so the dorsal face tips forward.
        // Both faces of the web push alike, so it keeps the face it shows as it lies down into the fluke (normal: where
        // it points then): turning over would sweep it face-on through the water ahead. It takes the other only once the
        // shin has carried its face well out of the joints' reach and the other is clearly within it; not as the fluke
        // gives way to the kick again and the web stands back up away from it.
        private Vector3 FlukeAngles(ref Limb l, Quaternion rest, Vector3 normal)
        {
            LevelAxes(l, out var back, out var belly);
            float pitch = l.flukePitch * Mathf.Deg2Rad;
            Vector3 n = -belly * Mathf.Cos(pitch) - back * Mathf.Sin(pitch);
            if (l.flukeFace == 0f) l.flukeFace = Vector3.Dot(normal, n) >= 0f ? 1f : -1f;
            Vector3 toes = Vector3.ProjectOnPlane(-l.girdle.TransformDirection(l.forwardLocal), n);
            if (toes.sqrMagnitude < 1e-6f) toes = Vector3.ProjectOnPlane(rest * Vector3.forward, n);
            // Pitch with the water within the trailing cone of the solved shin.
            // Otherwise a steep beat leaves the web level and folds the ankle.
            Vector3 shin = (l.end.position - l.ik.mid.bone.position).normalized;
            Vector3 trail = Vector3.RotateTowards(shin, toes.normalized, 32f * Mathf.Deg2Rad, 0f);
            n = Quaternion.FromToRotation(toes, trail) * n;
            toes = trail;
            Vector3 kept = Angles(rest, Quaternion.LookRotation(toes, n * l.flukeFace), l.side);
            Vector3 other = Angles(rest, Quaternion.LookRotation(toes, -n * l.flukeFace), l.side);
            if (Beyond(other) + 15f < Beyond(kept))
            {
                l.flukeFace = -l.flukeFace;
                kept = other;
            }
            return Limit(kept, l.ankle);
        }

        // How far out a hind foot's kick loop swings for the turn (HindTurn), from the side of the turn the leg is on now
        // (on the back the left leg is on the right), and whether the otter is swimming through the turn or turning on the spot.
        private float KickYaw(in Limb l, float travel)
        {
            var t = hindTurn;
            float amount = Mathf.Abs(turn);
            if (amount < 1e-3f) return 0f;
            float side = Vector3.Dot(l.girdle.TransformPoint(l.jointLocal) - l.girdle.position, brain.State.right) >= 0f ? 1f : -1f;
            return side != Mathf.Sign(turn)
                ? t.outerYaw * amount
                : Mathf.Lerp(t.innerYaw * amount, 90f, amount * (1f - travel) * t.innerSteer);
        }

        /// <summary>A hind kick's frame on the hip (world): the hip joint, back along the body, out toward the leg's side, and toward the belly.</summary>
        private static void KickAxes(in Limb l, out Vector3 joint, out Vector3 back, out Vector3 outward, out Vector3 belly)
        {
            Vector3 forward = l.girdle.TransformDirection(l.forwardLocal).normalized;
            Vector3 dorsal = Vector3.ProjectOnPlane(l.girdle.TransformDirection(l.upLocal), forward).normalized;
            Vector3 right = Vector3.Cross(dorsal, forward);
            joint = l.girdle.TransformPoint(l.jointLocal);
            back = -forward;
            belly = -dorsal;
            outward = Vector3.Dot(joint - l.girdle.position, right) >= 0f ? right : -right;
        }

        // Back along the body's heading through the water and the hips' belly side square to it: the hips' own pitch
        // left out, since the push that drives the body on is along the heading; their roll kept, for the roll-over.
        // Under water the heading goes up or down the dive's way at the hips, as the body swims along it.
        // The heading is taken in the hips' up-and-down plane: rolling over, the hips come round after the chest, and
        // their pitch in the world then lies across them, which would turn the webs aside into the tail.
        private void LevelAxes(in Limb l, out Vector3 back, out Vector3 belly)
        {
            KickAxes(l, out _, out var hipBack, out var outward, out var hipBelly);
            Vector3 heading = Vector3.ProjectOnPlane(SwimWay(), outward);
            back = heading.sqrMagnitude > 0.25f * brain.State.forward.sqrMagnitude && heading.sqrMagnitude > 1e-6f ? -heading.normalized : hipBack;
            Vector3 level = Vector3.ProjectOnPlane(hipBelly, back);
            belly = level.sqrMagnitude > 1e-6f ? level.normalized : hipBelly;
        }

        // a belly kick's back and belly axes tilted round toward the tail by underwaterTilt, as far as the body is on
        // the dive's way
        private void Underwater(ref Vector3 back, ref Vector3 belly)
        {
            float t = dive != null ? dive.Weight * (1f - brain.Posture.SupineFraction) * underwaterTilt * Mathf.Deg2Rad : 0f;
            if (t <= 0f) return;
            float c = Mathf.Cos(t), s = Mathf.Sin(t);
            Vector3 b = back;
            back = b * c - belly * s;
            belly = belly * c + b * s;
        }

        private Vector3 SwimWay()
        {
            Vector3 forward = brain.State.forward;
            return dive != null && dive.Weight > 0f && track != null && track.TryHipSweep(0f, out var hip, out _)
                ? Vector3.Slerp(forward, hip.Ahead * forward.magnitude, dive.Weight) : forward;
        }

#if UNITY_EDITOR
        private void OnDrawGizmos()
        {
            if (!Application.isPlaying || brain == null || !brain.HasLimbGeometry) return;
            if (drawForelimbBones) DrawForelimbBones();
            if (drawSolvedPawPaths && pawTrace != null) DrawSolvedPawPaths();
            if (!drawGizmos) return;
            if (chestArea != null && chestBone != null && chestRest.enabled)
            {
                Gizmos.color = new Color(1f, 0.9f, 0.4f, 0.4f + 0.4f * brain.Posture.SupineFraction);
                for (int k = 0; k < chestArea.Length; k++)
                    Gizmos.DrawLine(chestBone.TransformPoint(chestArea[k]), chestBone.TransformPoint(chestArea[(k + 1) % chestArea.Length]));
            }
            for (int i = 0; i < OtterRig.LimbCount; i++)
            {
                var l = limbs[i];
                if (!l.valid) continue;
                var st = brain.Rhythm.limbs[i];
                Color c = OtterRig.IsFore((LimbId)i) ? new Color(0.3f, 0.8f, 1f) : new Color(1f, 0.6f, 0.2f);
                Vector3 rest = l.girdle.TransformPoint(RestLocal(i, l));
                Gizmos.color = new Color(c.r, c.g, c.b, 0.5f);
                Gizmos.DrawWireSphere(rest, 0.006f);
                if (l.size < 1e-5f) continue;
                const int n = 32;
                Vector3 prev = rest + StrokeOffset(i, l, st, 0f);
                for (int k = 1; k <= n; k++)
                {
                    float ph = k / (float)n;
                    Vector3 p = rest + StrokeOffset(i, l, st, ph);
                    Gizmos.color = ph <= st.powerFraction ? c : new Color(c.r, c.g, c.b, 0.35f);
                    Gizmos.DrawLine(prev, p);
                    prev = p;
                }
                Gizmos.color = st.InPower ? Color.white : c;
                Gizmos.DrawSphere(l.target.position, st.InPower ? 0.009f : 0.006f);
            }
        }

        private void DrawForelimbBones()
        {
            var previous = UnityEditor.Handles.zTest;
            try
            {
                UnityEditor.Handles.zTest = UnityEngine.Rendering.CompareFunction.Always;
                foreach (var l in limbs)
                {
                    if (!l.valid || !l.paw || !l.digits || !l.ik.isActiveAndEnabled) continue;
                    Vector3 shoulder = l.ik.root.bone.position;
                    bool far = Camera.current && Vector3.Dot(Camera.current.transform.forward,
                        shoulder - l.girdle.position) > .02f;
                    using (new UnityEditor.Handles.DrawingScope(new Color(1f, .18f, .09f, far ? .35f : 1f)))
                        UnityEditor.Handles.DrawAAPolyLine(4f, shoulder, l.ik.mid.bone.position, l.paw.position, l.digits.position);
                }
            }
            finally { UnityEditor.Handles.zTest = previous; }
        }

        private void DrawSolvedPawPaths()
        {
            for (int i = 0; i < limbs.Length; i++)
            {
                int count = pawTraceCount[i];
                if (count < 2) continue;
                Color c = i == 0 ? new Color(0.27f, 0.86f, 1f) : i == 1 ? new Color(0.39f, 1f, 0.62f)
                    : i == 2 ? new Color(1f, 0.78f, 0.35f) : new Color(1f, 0.49f, 0.31f);
                int start = (pawTraceNext[i] + PawTraceCapacity - count) % PawTraceCapacity;
                Vector3 from = pawTrace[i, start].position;
                for (int j = 1; j < count; j++)
                {
                    var at = pawTrace[i, (start + j) % PawTraceCapacity];
                    c.a = Mathf.Lerp(0.06f, at.wetPower ? 1f : 0.42f, (float)j / (count - 1));
                    Gizmos.color = c;
                    Gizmos.DrawLine(from, at.position);
                    from = at.position;
                }
                c.a = 1f;
                Gizmos.color = c;
                Gizmos.DrawWireSphere(from, 0.012f * brain.Parameters.bodyLength);
            }
        }
#endif
    }
}
