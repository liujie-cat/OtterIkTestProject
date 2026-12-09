using System;
using System.Collections.Generic;
using UnityEngine;

namespace OtterLocomotion.Testing
{
    /// <summary>
    /// Scripted mouse and key input for repeatable locomotion tests. Each segment does one thing, as the player would:
    /// a press or hold of the go key, steering the otter picked up (the go key, then the pointer as its guide), a
    /// press or hold of the back key or the dive key; pointing toward a yaw relative to the otter's facing when
    /// playback started (+ = clockwise seen from above, i.e. right), held there or swept round the otter from it.
    /// Between pointing segments the pointer stays where it last pointed from the otter, as a still mouse does under
    /// the following camera. Feeds OtterControls through its input override, so its gestures and gears apply exactly
    /// as with the mouse and keys. Locks the frame rate so runs repeat.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    [DisallowMultipleComponent]
    public class OtterInputPlayback : MonoBehaviour, OtterControls.IInput, OtterControls.IJumpInput
    {
        /// <summary>Go and Steer pick the otter up first with a press of the go key if it is not picked up yet.</summary>
        public enum Action { Idle, Go, GoHold, Steer, Back, BackHold, Dive, DiveHold, Jump }

        [Serializable]
        public struct Segment
        {
            public string name;
            public float duration;
            public Action action;
            [Tooltip("Where it points: yaw relative to the otter's facing at playback start (degrees, + = right).")]
            public float headingDeg;
            [Tooltip("How far from the otter it points (body lengths); 0 = the action's usual distance.")]
            public float distanceBL;
            [Tooltip("How fast the pointer sweeps round the otter from there (deg/s, + = right), as a mouse dragged round it; 0 = held still.")]
            public float sweepDegPerSec;

            public Segment(string name, float duration, Action action, float headingDeg = 0f, float distanceBL = 0f, float sweepDegPerSec = 0f)
            {
                this.name = name;
                this.duration = duration;
                this.action = action;
                this.headingDeg = headingDeg;
                this.distanceBL = distanceBL;
                this.sweepDegPerSec = sweepDegPerSec;
            }

            public bool Points => action == Action.Go || action == Action.GoHold || action == Action.Steer || action == Action.Jump;
        }

        public OtterControls controls;
        [Tooltip("Empty = the built-in baseline script.")]
        public List<Segment> segments = new List<Segment>();
        [Tooltip("Fixed frames per second while playing back (Time.captureFramerate); 0 leaves the frame rate free.")]
        public int captureFramerate = 60;
        [Tooltip("Keys up at the start of each segment (s), so its press is a new one; steering it while it is picked up already doesn't pick it up again.")]
        public float lead = 0.05f;
        [Tooltip("How long a key press holds it down, and the gap between picking the otter up and the press that shifts (s).")]
        public float tap = 0.08f;
        public float gap = 0.1f;
        [Tooltip("Usual distance from the otter (body lengths) of the pointer for a go press and at the start, and of the guide point while steering.")]
        public float pointDistanceBL = 2f;
        public float guideDistanceBL = 1.5f;

        public bool Go { get; private set; }
        public bool Back { get; private set; }
        public bool Dive { get; private set; }
        public bool JumpDown { get; private set; }
        public Vector2 ScreenPosition { get; private set; }
        public bool Finished { get; private set; }
        public int SegmentIndex { get; private set; } = -1;
        public float SegmentStartTime { get; private set; }
        public float StartYaw { get; private set; }
        public Segment CurrentSegment => SegmentIndex >= 0 && SegmentIndex < segments.Count ? segments[SegmentIndex] : default;
        public float TargetYaw(int index) => StartYaw + segments[index].headingDeg;

        private float startTime;
        private int previousCaptureFramerate;
        private Vector3 pointed;
        private bool pickUp, holdOn, jumpSent;

        /// <summary>
        /// Every gear and gesture of the controls once: picking it up and steering it, the go key up to slow and to
        /// cruising, a turn in each, the held go key's sprint into the wave, a jump, the glide out of it, the back key
        /// down, and held, the brake to a stop that lets it go.
        /// </summary>
        public static List<Segment> BaselineScript() => new List<Segment>
        {
            new Segment("parked: idle", 1.0f, Action.Idle),
            new Segment("parked: pick it up, steer left 90, small arc", 2.5f, Action.Steer, -90f),
            new Segment("parked: go, slow", 3.0f, Action.Go, -90f),
            new Segment("slow: straight on the back", 2.5f, Action.Idle),
            new Segment("slow: steer right 90", 3.0f, Action.Steer, 0f),
            new Segment("slow: go, cruise", 3.0f, Action.Go, 0f),
            new Segment("cruise: straight on the belly", 2.5f, Action.Idle),
            new Segment("cruise: steer left 90", 3.0f, Action.Steer, -90f),
            new Segment("cruise: hold go, sprint", 3.32f, Action.GoHold, -90f),
            new Segment("sprint: hold W and tap E, jump", 1.20f, Action.Jump, -90f),
            new Segment("sprint: glide out of the wave", 3.0f, Action.Idle),
            new Segment("cruise: back, slow", 3.0f, Action.Back),
            new Segment("slow: hold back, brake and let go of it", 2.0f, Action.BackHold),
            new Segment("parked: rest", 1.5f, Action.Idle),
        };

        /// <summary>Small (20°) and large (120° / 160°) turns each way in every gear, plus a gentle sweep in 15° steps cruising.</summary>
        public static List<Segment> TurnScript() => new List<Segment>
        {
            new Segment("parked: rest", 1.0f, Action.Idle),
            new Segment("parked: small left 20", 1.5f, Action.Steer, -20f),
            new Segment("parked: small right 20", 1.5f, Action.Steer, 0f),
            new Segment("parked: large right 120", 2.5f, Action.Steer, 120f),
            new Segment("parked: large left 160", 3.0f, Action.Steer, -40f),
            new Segment("parked: let go", 1.0f, Action.Back),
            new Segment("parked: pick it up, go, slow", 2.5f, Action.Go, -40f),
            new Segment("slow: small left 20", 2.0f, Action.Steer, -60f),
            new Segment("slow: small right 20", 2.0f, Action.Steer, -40f),
            new Segment("slow: large right 120", 3.0f, Action.Steer, 80f),
            new Segment("slow: large left 160", 3.5f, Action.Steer, -80f),
            new Segment("slow: hold the heading", 1.0f, Action.Idle),
            new Segment("slow: go, cruise", 3.0f, Action.Go, -80f),
            new Segment("cruise: small right 20", 2.0f, Action.Steer, -60f),
            new Segment("cruise: small left 20", 2.0f, Action.Steer, -80f),
            new Segment("cruise: large right 120", 3.0f, Action.Steer, 40f),
            new Segment("cruise: large left 160", 3.5f, Action.Steer, -120f),
            new Segment("cruise: sweep right 15 (1/4)", 0.7f, Action.Steer, -105f),
            new Segment("cruise: sweep right 15 (2/4)", 0.7f, Action.Steer, -90f),
            new Segment("cruise: sweep right 15 (3/4)", 0.7f, Action.Steer, -75f),
            new Segment("cruise: sweep right 15 (4/4)", 0.7f, Action.Steer, -60f),
            new Segment("cruise: hold the heading", 1.0f, Action.Idle),
            new Segment("cruise: hold go, sprint", 3.0f, Action.GoHold, -60f),
            new Segment("sprint: large right 120 in the wave", 2.0f, Action.Steer, 60f),
            new Segment("sprint: glide", 2.5f, Action.Idle),
        };

        /// <summary>Long straight runs in each gear: slow on the back, cruising, the sprint into the wave, the back key down out of it to cruising and on to slow on the back, the brake.</summary>
        public static List<Segment> SpeedScript() => new List<Segment>
        {
            new Segment("parked: idle", 1.0f, Action.Idle),
            new Segment("parked: pick it up, go, slow", 0.6f, Action.Go, 0f),
            new Segment("slow: on the back", 5.0f, Action.Idle),
            new Segment("slow: go, cruise", 0.6f, Action.Go, 0f),
            new Segment("cruise: on the belly", 5.0f, Action.Idle),
            new Segment("cruise: hold go, sprint into the wave", 6.0f, Action.GoHold, 0f),
            new Segment("sprint: back, cruise", 1.0f, Action.Back),
            new Segment("cruise: back, slow on the back", 5.0f, Action.Back),
            new Segment("slow: hold back, brake and let go of it", 2.0f, Action.BackHold),
            new Segment("parked: rest", 2.0f, Action.Idle),
        };

        /// <summary>
        /// Long turns with the pointer swept round the otter, as a mouse dragged round it, so the body keeps turning and
        /// leaning through many kicks: on the back, on the belly gently and tightly, and sprinting in the wave, each kind
        /// after a straight stretch to set it against.
        /// </summary>
        public static List<Segment> CircleScript() => new List<Segment>
        {
            new Segment("parked: idle", 1.0f, Action.Idle),
            new Segment("parked: pick it up, go, slow", 2.0f, Action.Go, 0f),
            new Segment("slow: straight on the back", 2.5f, Action.Idle),
            new Segment("slow: steer round to the right", 6.0f, Action.Steer, 20f, 0f, 60f),
            new Segment("slow: go, cruise", 2.5f, Action.Go, 20f),
            new Segment("cruise: straight on the belly", 2.5f, Action.Idle),
            new Segment("cruise: steer round to the left", 6.0f, Action.Steer, 0f, 0f, -60f),
            new Segment("cruise: steer round tight to the right", 4.0f, Action.Steer, 30f, 0f, 120f),
            new Segment("cruise: hold go, sprint", 3.5f, Action.GoHold, 150f),
            new Segment("sprint: sweep round to the left in the wave", 4.0f, Action.GoHold, 150f, 0f, -60f),
            new Segment("sprint: let go, glide", 2.0f, Action.Idle),
            new Segment("cruise: back, slow", 3.0f, Action.Back),
            new Segment("slow: hold back, brake and let go of it", 2.0f, Action.BackHold),
            new Segment("parked: rest", 1.5f, Action.Idle),
        };

        /// <summary>
        /// The dolphin wave alone: the held go key's sprint into it, a long straight run in it, a gentle sweep it keeps
        /// the wave through, a large turn it takes on its belly with all four limbs before going back into the wave on
        /// the new heading, and the glide out of it.
        /// </summary>
        public static List<Segment> DolphinScript() => new List<Segment>
        {
            new Segment("parked: idle", 1.0f, Action.Idle),
            new Segment("parked: pick it up, go, slow", 1.5f, Action.Go, 0f),
            new Segment("slow: go, cruise", 2.0f, Action.Go, 0f),
            new Segment("cruise: hold go, sprint into the wave", 3.5f, Action.GoHold, 0f),
            new Segment("sprint: straight in the wave", 4.0f, Action.GoHold, 0f),
            new Segment("sprint: sweep gently round to the right in the wave", 4.0f, Action.GoHold, 0f, 0f, 30f),
            new Segment("sprint: large left 140, on the belly", 4.0f, Action.GoHold, -20f),
            new Segment("sprint: straight on in the wave", 3.0f, Action.GoHold, -20f),
            new Segment("sprint: let go, glide", 2.5f, Action.Idle),
        };

        /// <summary>W held into Dolphin plus one E press, followed by pointer-only steering and an ordinary cruise after recovery.</summary>
        public static List<Segment> JumpScript() => new List<Segment>
        {
            new Segment("parked: idle", 1.0f, Action.Idle),
            new Segment("parked: pick it up, go, slow", 1.5f, Action.Go),
            new Segment("slow: go, cruise", 2.0f, Action.Go),
            new Segment("cruise: hold W into Dolphin", 3.5f, Action.GoHold),
            new Segment("Dolphin: keep W held and tap E, jump", 0.68f, Action.Jump),
            new Segment("jump: guide right", 0.70f, Action.Steer, 14f, 3f),
            new Segment("jump: guide left", 0.85f, Action.Steer, -14f, 3f),
            new Segment("jump: ease back toward straight for reentry", 4.4f, Action.Steer, -8f, 3f),
            new Segment("swim normally", 4.0f, Action.Idle),
        };

        /// <summary>
        /// Diving: a duck dive from cruising, on under water on the belly, the dive key held deeper and let go at that
        /// depth, a turn and the sprint into the wave down there, a tap back up to cruising at the surface; then down
        /// from slow on the back, rolling over round its coil on down to the depth and cruising on once under, and back
        /// up, cruising still; and sent under halfway over onto the back, on round onto the belly and down, and back up.
        /// </summary>
        public static List<Segment> DiveScript() => new List<Segment>
        {
            new Segment("parked: idle", 1.0f, Action.Idle),
            new Segment("parked: pick it up, go, slow", 1.5f, Action.Go, 0f),
            new Segment("slow: go, cruise", 5.0f, Action.Go, 0f),
            new Segment("cruise: dive, a duck dive", 3.0f, Action.Dive),
            new Segment("under: cruise on the belly", 2.5f, Action.Idle),
            new Segment("under: hold dive, deeper", 3.0f, Action.DiveHold),
            new Segment("under: let go at that depth, steer right 90", 3.0f, Action.Steer, 90f),
            new Segment("under: hold go, sprint into the wave", 4.0f, Action.GoHold, 90f),
            new Segment("under: let go, glide", 2.0f, Action.Idle),
            new Segment("under: dive, back up", 4.0f, Action.Dive),
            new Segment("cruise: on the belly at the surface", 2.0f, Action.Idle),
            new Segment("cruise: back, slow on the back", 4.0f, Action.Back),
            new Segment("slow: dive from the back, rolled over it cruises", 3.0f, Action.Dive),
            new Segment("under: cruise on the belly", 2.0f, Action.Idle),
            new Segment("under: dive, back up", 4.0f, Action.Dive),
            new Segment("cruise: on the belly at the surface", 1.5f, Action.Idle),
            new Segment("cruise: back, rolling onto the back", 0.5f, Action.Back),
            new Segment("slow: dive midway, on round onto the belly and down", 4.0f, Action.Dive),
            new Segment("under: cruise on the belly", 2.0f, Action.Idle),
            new Segment("under: dive, back up", 4.0f, Action.Dive),
            new Segment("cruise: on the belly at the surface", 1.5f, Action.Idle),
        };

        /// <summary>A turn already under way when the dive starts: steering keeps replanning its horizontal curve while
        /// the dive retains priority and continues down it.</summary>
        public static List<Segment> DiveTurnScript() => new List<Segment>
        {
            new Segment("parked: idle", 1.0f, Action.Idle),
            new Segment("parked: pick it up, go, slow", 1.5f, Action.Go, 0f),
            new Segment("slow: go, cruise", 2.0f, Action.Go, 0f),
            new Segment("cruise: begin a hard right turn", 0.6f, Action.Steer, 90f),
            new Segment("turning: dive while the pointer stays right", 4.0f, Action.Dive),
            new Segment("under: keep following the turn", 3.0f, Action.Idle),
        };

        /// <summary>
        /// Standing up in the water: picked up parked, it stands up and looks about, turning after the pointer a little
        /// and a long way round; the go key lays it back on its back to swim slowly and the back key stands it up again;
        /// it dives from there and back at the surface stands up again; let go, it lies back on its back.
        /// </summary>
        public static List<Segment> PeriscopeScript() => new List<Segment>
        {
            new Segment("parked: idle", 1.0f, Action.Idle),
            new Segment("parked: pick it up, it stands up", 3.0f, Action.Steer, 0f),
            new Segment("upright: look right 40", 2.0f, Action.Steer, 40f),
            new Segment("upright: turn left 150", 3.5f, Action.Steer, -110f),
            new Segment("upright: go, it lies back to swim slowly", 3.0f, Action.Go, -110f),
            new Segment("slow: back, it stands up again", 3.0f, Action.Back),
            new Segment("upright: dive", 3.0f, Action.Dive),
            new Segment("under: dive, back up", 4.0f, Action.Dive),
            new Segment("upright: at the surface again", 2.5f, Action.Idle),
            new Segment("upright: back, let go, it lies on its back", 2.5f, Action.Back),
        };

        /// <summary>
        /// Rolling over, each way going straight and each way in a turn to the right after a stretch turning, each after
        /// a stretch on its back or belly to set it against: onto the belly with the go key, onto the back with the back
        /// key, and the brake at the end.
        /// </summary>
        public static List<Segment> FlipScript() => new List<Segment>
        {
            new Segment("parked: idle", 1.0f, Action.Idle),
            new Segment("parked: pick it up, go, slow", 2.0f, Action.Go, 0f),
            new Segment("slow: straight on the back", 2.0f, Action.Idle),
            new Segment("slow: go, cruise, onto the belly", 2.5f, Action.Go, 0f),
            new Segment("cruise: straight on the belly", 2.0f, Action.Idle),
            new Segment("cruise: back, slow, onto the back", 2.5f, Action.Back),
            new Segment("slow: steer round to the right", 3.0f, Action.Steer, 20f, 0f, 60f),
            new Segment("slow: go, cruise in the turn, onto the belly", 2.5f, Action.Go, 200f, 0f, 60f),
            new Segment("cruise: steer round to the right", 2.5f, Action.Steer, 350f, 0f, 60f),
            new Segment("cruise: back, slow in the turn, onto the back", 2.5f, Action.Back),
            new Segment("slow: hold back, brake and let go of it", 2.0f, Action.BackHold),
            new Segment("parked: rest", 1.0f, Action.Idle),
        };

        /// <summary>
        /// Rolling over with the keys pressed again before a roll is through, each run after a stretch to settle: back
        /// and forth between the back and the belly cruising, every 0.4 s and then every 0.2 s; stopped partway over by
        /// the back key and by the brake; and back and forth while steering hard either way.
        /// </summary>
        public static List<Segment> FlipSpamScript() => new List<Segment>
        {
            new Segment("parked: idle", 1.0f, Action.Idle),
            new Segment("parked: pick it up, go, slow", 2.0f, Action.Go, 0f),
            new Segment("slow: go, cruise, onto the belly", 3.0f, Action.Go, 0f),
            new Segment("cruise: back, onto the back", 0.4f, Action.Back),
            new Segment("slow: go, back onto the belly", 0.4f, Action.Go, 0f),
            new Segment("cruise: back, onto the back again", 0.4f, Action.Back),
            new Segment("slow: go, back onto the belly again", 0.4f, Action.Go, 0f),
            new Segment("cruise: settle on the belly", 3.0f, Action.Idle),
            new Segment("cruise: back, onto the back", 0.4f, Action.Back),
            new Segment("slow: back, stopped partway over", 3.0f, Action.Back),
            new Segment("parked: go, slow on the back", 2.0f, Action.Go, 0f),
            new Segment("slow: go, cruise, onto the belly", 0.5f, Action.Go, 0f),
            new Segment("cruise: hold back, braked partway over", 3.0f, Action.BackHold),
            new Segment("parked: go, slow on the back", 2.0f, Action.Go, 0f),
            new Segment("slow: go, cruise, onto the belly", 2.5f, Action.Go, 0f),
            new Segment("cruise: back, onto the back", 0.2f, Action.Back),
            new Segment("slow: go, onto the belly", 0.2f, Action.Go, 0f),
            new Segment("cruise: back, onto the back", 0.2f, Action.Back),
            new Segment("slow: go, onto the belly", 0.2f, Action.Go, 0f),
            new Segment("cruise: back, onto the back", 0.2f, Action.Back),
            new Segment("slow: settle on the back", 3.0f, Action.Idle),
            new Segment("slow: go, cruise, onto the belly", 2.5f, Action.Go, 0f),
            new Segment("cruise: back, onto the back", 0.4f, Action.Back),
            new Segment("slow: steer hard right", 0.4f, Action.Steer, 120f),
            new Segment("slow: go, onto the belly, steer hard left", 0.4f, Action.Go, -60f),
            new Segment("cruise: back, onto the back", 0.4f, Action.Back),
            new Segment("slow: steer hard right", 0.4f, Action.Steer, 150f),
            new Segment("slow: go, onto the belly, steer hard left", 0.4f, Action.Go, -30f),
            new Segment("cruise: settle on the belly", 3.0f, Action.Idle),
            new Segment("cruise: back, onto the back", 0.8f, Action.Back),
            new Segment("slow: go, back onto the belly halfway over", 0.8f, Action.Go, -30f),
            new Segment("cruise: back, onto the back halfway over", 0.8f, Action.Back),
            new Segment("slow: back, stopped halfway over", 3.0f, Action.Back),
            new Segment("parked: go, slow on the back", 2.0f, Action.Go, -30f),
            new Segment("slow: go, cruise, onto the belly", 1.2f, Action.Go, -30f),
            new Segment("cruise: back, onto the back halfway over", 1.2f, Action.Back),
            new Segment("slow: go, back onto the belly halfway over", 1.2f, Action.Go, -30f),
            new Segment("cruise: back, onto the back halfway over", 1.2f, Action.Back),
            new Segment("slow: hold back, braked halfway over", 3.0f, Action.BackHold),
            new Segment("parked: go, slow on the back", 2.0f, Action.Go, -30f),
            new Segment("slow: go, cruise, onto the belly, swept round right", 1.0f, Action.Go, -30f, 0f, 240f),
            new Segment("cruise: swept back round left", 1.0f, Action.Steer, 210f, 0f, -240f),
            new Segment("cruise: back, onto the back", 0.3f, Action.Back),
            new Segment("slow: swept round right", 1.0f, Action.Steer, -30f, 0f, 240f),
            new Segment("slow: go, onto the belly, swept back round left", 1.0f, Action.Go, 210f, 0f, -240f),
            new Segment("cruise: settle on the belly", 3.0f, Action.Idle),
        };

        public static List<Segment> Script(string name) => name switch
        {
            "flips" => FlipScript(),
            "flipspam" => FlipSpamScript(),
            "turns" => TurnScript(),
            "speeds" => SpeedScript(),
            "circles" => CircleScript(),
            "dolphin" => DolphinScript(),
            "jump" => JumpScript(),
            "dive" => DiveScript(),
            "diveturn" => DiveTurnScript(),
            "periscope" => PeriscopeScript(),
            _ => BaselineScript(),
        };

        private void Start()
        {
            if (controls == null) controls = FindObjectOfType<OtterControls>();
            if (controls == null)
            {
                Debug.LogWarning("[OtterInputPlayback] No OtterControls found; playback disabled.", this);
                enabled = false;
                return;
            }
            if (segments.Count == 0) segments = BaselineScript();
            StartYaw = controls.transform.eulerAngles.y;
            pointed = Pointing(StartYaw, pointDistanceBL);
            previousCaptureFramerate = Time.captureFramerate;
            if (captureFramerate > 0) Time.captureFramerate = captureFramerate;
            controls.InputOverride = this;
            startTime = Time.time;
        }

        private void Update()
        {
            if (Finished || controls == null) return;
            float t = Time.time - startTime;
            int index = 0;
            float end = 0f;
            for (; index < segments.Count; index++)
            {
                end += segments[index].duration;
                if (t < end) break;
            }
            if (index >= segments.Count)
            {
                Go = Back = Dive = JumpDown = false;
                Finished = true;
                return;
            }
            if (index != SegmentIndex)
            {
                SegmentIndex = index;
                SegmentStartTime = Time.time;
                var action = segments[index].action;
                jumpSent = false;
                pickUp = (action == Action.Steer || action == Action.Go) && !controls.Gears.Selected;
                // A hold going on from the segment before is not let go between matching hold segments.
                holdOn = index > 0 && segments[index - 1].action == action && (action == Action.GoHold || action == Action.BackHold || action == Action.DiveHold);
            }

            var s = segments[index];
            float u = Time.time - SegmentStartTime;
            bool InTap(float from) => u >= from && u < from + tap;
            JumpDown = false;
            Go = s.action switch
            {
                Action.Go => InTap(lead) || pickUp && InTap(lead + tap + gap),
                Action.GoHold => holdOn || u >= lead,
                Action.Jump => true,
                Action.Steer => pickUp && InTap(lead),
                _ => false,
            };
            if (s.action == Action.Jump && u >= lead && !jumpSent)
            {
                JumpDown = true;
                jumpSent = true;
            }
            Back = s.action switch
            {
                Action.Back => InTap(lead),
                Action.BackHold => holdOn || u >= lead,
                _ => false,
            };
            Dive = s.action switch
            {
                Action.Dive => InTap(lead),
                Action.DiveHold => holdOn || u >= lead,
                _ => false,
            };

            if (s.Points) pointed = Pointing(TargetYaw(index) + s.sweepDegPerSec * u, s.distanceBL > 0f ? s.distanceBL : s.action == Action.Steer ? guideDistanceBL : pointDistanceBL);
            ScreenPosition = ToScreen(controls.transform.position + pointed);
        }

        private Vector3 Pointing(float yaw, float distanceBL)
        {
            var brain = controls.brain;
            float length = brain != null && brain.BodyLength > 0f ? brain.BodyLength : 0.4f;
            return Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * (distanceBL * length);
        }

        private void OnDisable()
        {
            if (controls != null && ReferenceEquals(controls.InputOverride, this)) controls.InputOverride = null;
            Time.captureFramerate = previousCaptureFramerate;
        }

        private Vector2 ToScreen(Vector3 world)
        {
            var cam = controls.PointerCamera;
            world.y = controls.PointerY;
            return cam != null ? (Vector2)cam.WorldToScreenPoint(world) : Vector2.zero;
        }
    }
}
