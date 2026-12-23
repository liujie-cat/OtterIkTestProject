using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace OtterLocomotion.Testing
{
    /// <summary>
    /// A bench for the swim path alone, without the otter: a green cube swims along the way the planner lays toward
    /// the pointer (ManeuverPlanner), as the chest does, drawn as a ribbon lying across the body, its back's side and
    /// its belly's in their own colours, arrows along it the way the belly faces, the way swum (locked) dimmer than the
    /// way ahead (planned afresh every step), and the dolphin wave laid over it, the way under the wave a grey line.
    /// The pointer on the water outside the ring round the cube is where it heads; W rolls it onto the belly, S onto
    /// the back at the surface, Space dives and comes back up, E starts and stops the wave, 1/2/3 swim slow, cruise and sprint, P
    /// holds it where it is (the way ahead still planned), R starts again. Measured as it goes: how far anything
    /// already swum has moved since (nothing, the past being locked), the sharpest bend behind and ahead, and where
    /// each way planned afresh takes over from the one before at the cube, how far apart their frames, turns and
    /// turns' changes are there.
    /// </summary>
    [DisallowMultipleComponent]
    public class PathLab : MonoBehaviour
    {
        /// <summary>One step's controls: presses, and where the pointer is.</summary>
        public struct Controls
        {
            /// <summary>Where the pointer is on the water, if it is on it.</summary>
            public Vector3? pointer;
            public bool belly, back, dive, wave, restart;
            /// <summary>1 slow, 2 cruise, 3 sprint; 0 as it was.</summary>
            public int gear;
        }

        [Header("Swimming")]
        public float bodyLength = 0.438f;
        [Tooltip("How fast the cube swims (body lengths/s), and what 1, 2 and 3 set it to.")]
        public float speedBL = 1.2f;
        public float slowBL = 1.15f, cruiseBL = 1.2f, sprintBL = 2f;
        public bool startSupine = true;
        [Tooltip("The pointer guides from outside this ring round the cube (body lengths); inside it the cube keeps its heading.")]
        public float ringBL = 0.6f;
        [Tooltip("How steeply the way to the depth asked pitches at most (deg).")]
        public float maxPitch = 45f;
        [Tooltip("How deep Space sends it (m).")]
        public float diveDepth = 0.5f;
        [Tooltip("The bench tries the bulge (coilShape) unless told otherwise; the game swims round the circle.")]
        public ManeuverSettings maneuver = new ManeuverSettings { coilShape = CoilShape.Bulge };
        [Header("Rig preview (the cube has no skeleton)")]
        public RigTurnSettings rigTurn = new RigTurnSettings { mode = RigTurnMode.Observe };
        [Tooltip("Rest chord lengths in body lengths, hips to chest. Defaults measured on OtterDemo.")]
        public float[] chordsBL = { 0.0933f, 0.1815f, 0.1799f };
        [Range(0f, 1f)] public float legExtension = 0.5f;
        private float[] chords;
        public RigCurvature SuggestedBend { get; private set; }
        [Tooltip("Seeds the maneuvers' sides and sizes.")]
        public int seed = 1;

        [Header("Dolphin wave (E)")]
        [Tooltip("The wave's middle height above the water (m) and how far it rises and falls about it (m).")]
        public float waveMiddle = -0.035f;
        public float waveRise = 0.05f;
        [Tooltip("Crest to crest (body lengths), and over how many strides it comes on or dies away.")]
        public float waveStrideBL = 2.5f;
        public float waveRamp = 0.5f;

        [Header("Drawing")]
        public float ribbonWidth = 0.05f;
        [Tooltip("A belly arrow every so far along (m), so long (m).")]
        public float arrowEvery = 0.05f;
        public float arrowLength = 0.05f;
        [Tooltip("How much of the way swum is kept (body lengths), and how far on past the screw's end the way is planned (body lengths).")]
        public float pastBL = 16f;
        public float aheadBL = 1f;
        [Tooltip("The camera that follows the cube from viewOffset (m) and the pointer is read through; the main camera when empty. The wheel zooms.")]
        public Camera view;
        public Vector3 viewOffset = new Vector3(0f, 2.6f, -2.2f);
        public float viewSharpness = 4f;

        private static readonly Color BackAhead = new Color(0.2f, 0.85f, 1f), BackPast = new Color(0.15f, 0.42f, 0.5f);
        private static readonly Color BellyAhead = new Color(1f, 0.55f, 0.15f), BellyPast = new Color(0.5f, 0.3f, 0.12f);
        private static readonly Color Arrow = new Color(1f, 0.92f, 0.1f), ArrowPast = new Color(0.55f, 0.5f, 0.1f);
        // the way's turns are measured over chords this long (m)
        private const float Span = 0.01f;

        private SwimPath path;
        private ManeuverPlanner planner;
        private bool supine, diving, rising, waving, guided, paused;
        private Vector3 heading, aim;
        private Quaternion target;
        // the wave's share from each change on: (Travelled, share)
        private readonly List<Vector2> waveChanges = new List<Vector2>();
        // the way swum as it was when passed, under the wave and as the wave lifted it then, a point for each of the past's;
        // the trail's points along the whole way from where it started (s, m) rather than from the present
        private readonly List<PathPoint> under = new List<PathPoint>(), trail = new List<PathPoint>();
        private readonly List<PathPoint> shown = new List<PathPoint>();
        private readonly List<Vector3> shownUnder = new List<Vector3>();
        private readonly List<Vector3> verts = new List<Vector3>(), lineVerts = new List<Vector3>();
        private readonly List<Color> colors = new List<Color>(), lineColors = new List<Color>();
        private readonly List<int> tris = new List<int>(), lineIndices = new List<int>();
        private Mesh ribbon, lines;
        private Material solid, sea;
        private GameObject cube, water;

        public SwimPath Path => path;
        public ManeuverPlanner Planner => planner;
        public bool Supine => supine;
        public Quaternion Target => target;
        /// <summary>The depth asked (m, below the surface negative).</summary>
        public float Depth => diving ? -diveDepth : 0f;
        /// <summary>The point the way is aimed at this step.</summary>
        public Vector3 Aim => aim;
        /// <summary>The cube: the present as the wave lifts it.</summary>
        public PathPoint Cube => Waved(path.Present);
        /// <summary>The furthest any point already swum has moved since it was passed (m), and turned (deg).</summary>
        public float Drift { get; private set; }
        public float DriftTurn { get; private set; }
        /// <summary>The sharpest the way bends within a body length behind and ahead of the cube (1/m).</summary>
        public float BendBehind { get; private set; }
        public float BendAhead { get; private set; }
        /// <summary>Frame and turn differences on the swept path at a replan (degrees and rad/m),
        /// turn derivative difference on the base screw (rad/m²), and the predicted change in
        /// pose one simulation step ahead (degrees).</summary>
        public float SeamTurn { get; private set; }
        public float SeamBend { get; private set; }
        public float BaseChange { get; private set; }
        public float NextStepDegrees { get; private set; }
        /// <summary>How far the screw's end is from the aim (m).</summary>
        public float Miss { get; private set; }
        public float WorstDrift { get; private set; }
        public float WorstDriftTurn { get; private set; }
        public float WorstSeamTurn { get; private set; }
        public float WorstSeamBend { get; private set; }
        public float WorstBaseChange { get; private set; }
        public float WorstBend { get; private set; }
        /// <summary>Everything drawn.</summary>
        public Bounds Drawn => ribbon != null ? ribbon.bounds : default;
        public float Stride => waveStrideBL * bodyLength;

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.P)) paused = !paused;
            Step(new Controls
            {
                pointer = Pointer(),
                belly = Input.GetKeyDown(KeyCode.W),
                back = Input.GetKeyDown(KeyCode.S),
                dive = Input.GetKeyDown(KeyCode.Space),
                wave = Input.GetKeyDown(KeyCode.E),
                restart = Input.GetKeyDown(KeyCode.R),
                gear = Input.GetKeyDown(KeyCode.Alpha1) ? 1 : Input.GetKeyDown(KeyCode.Alpha2) ? 2 : Input.GetKeyDown(KeyCode.Alpha3) ? 3 : 0,
            }, paused ? 0f : Time.deltaTime);
        }

        private void LateUpdate()
        {
            if (path == null) return;
            if (view == null) view = Camera.main;
            if (view == null) return;
            float scroll = Input.mouseScrollDelta.y;
            if (scroll != 0f) viewOffset *= Mathf.Pow(0.9f, scroll);
            Vector3 at = Cube.position;
            at.y = 0f;
            view.transform.rotation = Quaternion.LookRotation(-viewOffset);
            view.transform.position = Vector3.Lerp(view.transform.position, at + viewOffset, 1f - Mathf.Exp(-viewSharpness * Time.deltaTime));
        }

        /// <summary>Starts afresh at the water's surface where the bench is, facing the way it faces.</summary>
        public void Restart()
        {
            Prepare();
            path = new SwimPath(pastBL * bodyLength);
            planner = new ManeuverPlanner(seed) { settings = maneuver };
            supine = startSupine;
            diving = rising = waving = guided = false;
            heading = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            heading = heading.sqrMagnitude > 1e-6f ? heading.normalized : Vector3.forward;
            target = PathPoint.Facing(heading, supine, Quaternion.LookRotation(heading));
            path.Reset(new Vector3(transform.position.x, 0f, transform.position.z), target, 0f, supine ? 180f : 0f);
            aim = path.Present.position + heading * (2f * bodyLength);
            waveChanges.Clear();
            under.Clear();
            trail.Clear();
            Drift = DriftTurn = SeamTurn = SeamBend = BaseChange = NextStepDegrees = BendBehind = BendAhead = Miss = 0f;
            WorstDrift = WorstDriftTurn = WorstSeamTurn = WorstSeamBend = WorstBaseChange = WorstBend = 0f;
        }

        /// <summary>Swims a step on (s) with these controls, plans the way ahead afresh, measures and draws it.</summary>
        public void Step(Controls c, float dt)
        {
            if (path == null || c.restart) Restart();
            if (c.gear == 1) speedBL = slowBL;
            else if (c.gear == 2) speedBL = cruiseBL;
            else if (c.gear == 3) speedBL = sprintBL;
            if (c.dive)
            {
                diving = !diving;
                rising = !diving;
            }
            // The geometry lab has no GearMachine. Respect the same surface-only
            // backstroke boundary, including the ascent to the surface.
            if (rising && !c.dive && planner.Base(path).position.y >= -0.01f) rising = false;
            bool submerged = diving || rising;
            if (submerged) speedBL = Mathf.Max(speedBL, cruiseBL);
            if (submerged || c.belly) supine = false;
            else if (c.back) supine = true;
            if (c.wave)
            {
                waving = !waving;
                waveChanges.Add(new Vector2(path.Travelled, waving ? 1f : 0f));
            }

            float swum = speedBL * bodyLength * dt;
            path.Advance(swum);
            PathPoint present = planner.Base(path);
            guided = false;
            if (c.pointer.HasValue)
            {
                Vector3 off = Vector3.ProjectOnPlane(c.pointer.Value - present.position, Vector3.up);
                if (off.magnitude > ringBL * bodyLength)
                {
                    heading = off.normalized;
                    guided = true;
                }
            }
            float depth = Depth, rise = depth - present.position.y;
            float far = guided ? Vector3.ProjectOnPlane(c.pointer.Value - present.position, Vector3.up).magnitude : 2f * bodyLength;
            // going up or down, aimed no further on than a couple of body lengths, so it pitches over promptly
            if (Mathf.Abs(rise) > 0.05f) far = Mathf.Min(far, 2f * bodyLength);
            Vector3 toward = present.position + heading * far;
            aim = new Vector3(toward.x, depth, toward.z);
            // pitched to reach the depth a body length past the screw's end, what the screw climbs on the way reckoned
            // in: half its length at the pitch there is now, half at the pitch it turns to
            float half = 0.5f * planner.Screw.Length;
            float pitch = Mathf.Clamp(Mathf.Atan2(rise - half * present.Ahead.y, bodyLength + half), -maxPitch * Mathf.Deg2Rad, maxPitch * Mathf.Deg2Rad);
            target = PathPoint.Facing(heading * Mathf.Cos(pitch) + Vector3.up * Mathf.Sin(pitch), supine, target);
            bool had = planner.Way(path, out Quaternion wasFrame, out Vector3 wasTurn, out Vector3 wasChange);
            // Compare the two predictions at equal travelled distance. A re-aim may
            // change the future, but should not snap the pose on the next frame.
            float step = Mathf.Min(swum, path.FutureLength);
            Quaternion predicted = path.Sample(step).frame;
            planner.settings = maneuver;
            SuggestedBend = default;
            if (rigTurn != null && rigTurn.mode != RigTurnMode.Off && chordsBL != null)
            {
                if (chords == null || chords.Length != chordsBL.Length) chords = new float[chordsBL.Length];
                for (int i = 0; i < chords.Length; i++) chords[i] = bodyLength * chordsBL[i];
                SuggestedBend = RigCurvature.Solve(rigTurn, chords, null, Vector2.one * legExtension, speedBL, supine ? 1f : 0f);
            }
            planner.Plan(path, target, aim, bodyLength, aheadBL * bodyLength, 0f,
                rig: rigTurn?.mode == RigTurnMode.Apply ? SuggestedBend : default);
            if (had)
            {
                planner.Way(path, out Quaternion nowFrame, out Vector3 nowTurn, out Vector3 nowChange);
                SeamTurn = Quaternion.Angle(wasFrame, nowFrame);
                SeamBend = (wasTurn - nowTurn).magnitude;
                BaseChange = (wasChange - nowChange).magnitude;
                // Quaternion.Angle rounds small differences to zero.
                Quaternion delta = path.Sample(step).frame * Quaternion.Inverse(predicted);
                NextStepDegrees = 2f * Mathf.Rad2Deg * Mathf.Atan2(new Vector3(delta.x, delta.y, delta.z).magnitude, Mathf.Abs(delta.w));
            }
            Measure();
            Draw();
        }

        // the path's point as the wave lifts it, turned up or down as far as the wave's slope
        private PathPoint Waved(PathPoint p)
        {
            float at = path.Travelled + p.s, lift = Lift(at);
            if (Mathf.Abs(lift) < 1e-7f && Share(at) <= 0f) return p;
            const float h = 1e-3f;
            Vector3 ahead = p.Ahead + Vector3.up * ((Lift(at + h) - Lift(at - h)) / (2f * h));
            p.position += Vector3.up * lift;
            p.frame = Quaternion.FromToRotation(p.Ahead, ahead) * p.frame;
            return p;
        }

        // how far the wave lifts the way a distance along it from its start (m)
        private float Lift(float at) => Share(at) * (waveMiddle + waveRise * Mathf.Cos(2f * Mathf.PI * at / Mathf.Max(1e-3f, Stride)));

        // how much of the wave there is a distance along the way: eased from each change to the next
        private float Share(float at)
        {
            float from = 0f, to = 0f, since = float.NegativeInfinity;
            foreach (Vector2 change in waveChanges)
            {
                if (change.x > at) break;
                from = Ramp(from, to, since, change.x);
                to = change.y;
                since = change.x;
            }
            return Ramp(from, to, since, at);
        }

        private float Ramp(float from, float to, float since, float at) =>
            float.IsNegativeInfinity(since) ? from : Mathf.Lerp(from, to, Screw.Ease(Mathf.Clamp01((at - since) / Mathf.Max(1e-3f, waveRamp * Stride))));

        // what the past let go of goes from the trail too, and what it took on comes into it, the wave laid on now
        private void Keep()
        {
            var past = path.Past;
            int gone = 0;
            while (gone < under.Count && (past.Count == 0 || under[gone].position != past[0].position)) gone++;
            under.RemoveRange(0, gone);
            trail.RemoveRange(0, gone);
            float drift = 0f, turned = 0f;
            for (int i = 0; i < under.Count && i < past.Count; i++)
            {
                drift = Mathf.Max(drift, (under[i].position - past[i].position).magnitude);
                turned = Mathf.Max(turned, Quaternion.Angle(under[i].frame, past[i].frame));
            }
            Drift = drift;
            DriftTurn = turned;
            for (int i = under.Count; i < past.Count; i++)
            {
                under.Add(past[i]);
                PathPoint waved = Waved(past[i]);
                waved.s += path.Travelled;
                trail.Add(waved);
            }
        }

        private void Measure()
        {
            Keep();
            float behind = 0f, ahead = 0f;
            for (float s = Span; s <= bodyLength; s += Span)
            {
                behind = Mathf.Max(behind, Turn(-s));
                ahead = Mathf.Max(ahead, Turn(s));
            }
            BendBehind = behind * Mathf.Deg2Rad / Span;
            BendAhead = ahead * Mathf.Deg2Rad / Span;
            Miss = Vector3.Distance(planner.End, aim);
            WorstDrift = Mathf.Max(WorstDrift, Drift);
            WorstDriftTurn = Mathf.Max(WorstDriftTurn, DriftTurn);
            WorstSeamTurn = Mathf.Max(WorstSeamTurn, SeamTurn);
            WorstSeamBend = Mathf.Max(WorstSeamBend, SeamBend);
            WorstBaseChange = Mathf.Max(WorstBaseChange, BaseChange);
            WorstBend = Mathf.Max(WorstBend, BendBehind);
        }

        // the turn from the chord before a point to the one after it, the wave laid on (deg)
        private float Turn(float s)
        {
            Vector3 a = Waved(path.Sample(s - Span)).position, b = Waved(path.Sample(s)).position, c = Waved(path.Sample(s + Span)).position;
            return Vector3.Angle(b - a, c - b);
        }

        private void Draw()
        {
            shown.Clear();
            shownUnder.Clear();
            for (int i = trail.Count % 2; i < trail.Count; i += 2)
            {
                shown.Add(trail[i]);
                shownUnder.Add(under[i].position);
            }
            int now = shown.Count;
            shown.Add(Waved(path.Present));
            shownUnder.Add(path.Present.position);
            var future = path.Future;
            for (int i = 1; i < future.Count; i += 2)
            {
                shown.Add(Waved(future[i]));
                shownUnder.Add(future[i].position);
            }

            verts.Clear();
            colors.Clear();
            tris.Clear();
            float half = 0.5f * ribbonWidth, apart = 0.0008f;
            // the back's side, then the belly's, a hair apart so each shows from its own side
            for (int side = 0; side < 2; side++)
            {
                int first = verts.Count;
                for (int i = 0; i < shown.Count; i++)
                {
                    PathPoint p = shown[i];
                    Vector3 across = p.frame * Vector3.right * half, off = p.Belly * (side == 0 ? -apart : apart);
                    Color colour = side == 0 ? (i < now ? BackPast : BackAhead) : (i < now ? BellyPast : BellyAhead);
                    verts.Add(p.position - across + off);
                    verts.Add(p.position + across + off);
                    colors.Add(colour);
                    colors.Add(colour);
                    if (i == 0) continue;
                    int a = first + 2 * (i - 1);
                    tris.Add(a); tris.Add(a + 1); tris.Add(a + 2);
                    tris.Add(a + 1); tris.Add(a + 3); tris.Add(a + 2);
                }
            }
            ribbon.Clear();
            ribbon.SetVertices(verts);
            ribbon.SetColors(colors);
            ribbon.SetTriangles(tris, 0);
            ribbon.RecalculateBounds();

            lineVerts.Clear();
            lineColors.Clear();
            lineIndices.Clear();
            float travelled = path.Travelled;
            int lastArrow = int.MinValue;
            for (int i = 0; i < shown.Count; i++)
            {
                PathPoint p = shown[i];
                int n = Mathf.FloorToInt((i < now ? p.s : travelled + p.s) / Mathf.Max(0.005f, arrowEvery));
                if (n == lastArrow) continue;
                lastArrow = n;
                Vector3 tip = p.position + p.Belly * arrowLength, back = -p.Belly * (0.3f * arrowLength), aside = p.frame * Vector3.right * (0.2f * arrowLength);
                Color colour = i < now ? ArrowPast : Arrow;
                Line(p.position, tip, colour);
                Line(tip, tip + back + aside, colour);
                Line(tip, tip + back - aside, colour);
            }
            // the way's middle, which shows edge on too
            for (int i = 1; i < shown.Count; i++) Line(shown[i - 1].position, shown[i].position, i <= now ? ArrowPast : Arrow);
            // the way under the wave, where the wave lifts it off
            for (int i = 1; i < shown.Count; i++)
                if (Mathf.Abs(shown[i].position.y - shownUnder[i].y) > 1e-3f) Line(shownUnder[i - 1], shownUnder[i], new Color(0.55f, 0.55f, 0.55f));
            PathPoint cubeAt = shown[now];
            Vector3 middle = new Vector3(cubeAt.position.x, 0f, cubeAt.position.z);
            Color ring = guided ? new Color(1f, 1f, 1f, 0.9f) : new Color(1f, 1f, 1f, 0.35f);
            const int Segments = 48;
            float radius = ringBL * bodyLength;
            for (int k = 0; k < Segments; k++)
            {
                float a0 = k * (2f * Mathf.PI / Segments), a1 = (k + 1) * (2f * Mathf.PI / Segments);
                Line(middle + new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)) * radius, middle + new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1)) * radius, ring);
            }
            Color aimed = new Color(1f, 1f, 1f, 0.8f);
            Line(aim - Vector3.right * 0.05f, aim + Vector3.right * 0.05f, aimed);
            Line(aim - Vector3.forward * 0.05f, aim + Vector3.forward * 0.05f, aimed);
            Line(cubeAt.position, aim, new Color(1f, 1f, 1f, 0.25f));
            // where the screw ends, facing the target
            Vector3 end = planner.End, endAhead = target * Vector3.forward, endAcross = target * Vector3.right;
            Color magenta = new Color(1f, 0.2f, 0.9f);
            Line(end - endAhead * 0.04f, end + endAhead * 0.07f, magenta);
            Line(end - endAcross * 0.04f, end + endAcross * 0.04f, magenta);
            Line(end, end + (target * Vector3.down) * 0.06f, Arrow);
            lines.Clear();
            lines.SetVertices(lineVerts);
            lines.SetColors(lineColors);
            lines.SetIndices(lineIndices, MeshTopology.Lines, 0);
            lines.RecalculateBounds();

            cube.transform.SetPositionAndRotation(cubeAt.position, cubeAt.frame);
            water.transform.position = middle;
        }

        private void Line(Vector3 a, Vector3 b, Color colour)
        {
            lineIndices.Add(lineVerts.Count);
            lineVerts.Add(a);
            lineIndices.Add(lineVerts.Count);
            lineVerts.Add(b);
            lineColors.Add(colour);
            lineColors.Add(colour);
        }

        private Vector3? Pointer()
        {
            Camera through = view != null ? view : Camera.main;
            if (through == null) return null;
            Ray ray = through.ScreenPointToRay(Input.mousePosition);
            return new Plane(Vector3.up, Vector3.zero).Raycast(ray, out float distance) ? ray.GetPoint(distance) : (Vector3?)null;
        }

        private void Prepare()
        {
            if (ribbon != null) return;
            solid = new Material(Shader.Find("Hidden/Internal-Colored")) { hideFlags = HideFlags.DontSave, renderQueue = 2000 };
            solid.SetInt("_Cull", (int)CullMode.Off);
            solid.SetInt("_ZWrite", 1);
            sea = new Material(solid) { hideFlags = HideFlags.DontSave, renderQueue = 3000, color = new Color(0.25f, 0.5f, 0.75f, 0.3f) };
            sea.SetInt("_ZWrite", 0);
            ribbon = Part("Ribbon", solid);
            lines = Part("Lines", solid);
            cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            DestroyNow(cube.GetComponent<Collider>());
            cube.GetComponent<MeshRenderer>().sharedMaterial = new Material(solid) { hideFlags = HideFlags.DontSave, color = new Color(0.1f, 0.9f, 0.2f) };
            Adopt(cube, "Cube");
            cube.transform.localScale = Vector3.one * 0.035f;
            water = GameObject.CreatePrimitive(PrimitiveType.Quad);
            DestroyNow(water.GetComponent<Collider>());
            water.GetComponent<MeshRenderer>().sharedMaterial = sea;
            Adopt(water, "Water");
            water.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            water.transform.localScale = Vector3.one * 60f;
        }

        private Mesh Part(string name, Material material)
        {
            var go = new GameObject(name);
            Adopt(go, name);
            var mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
            mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return mesh;
        }

        // drawn in the world as it is, kept with the bench and never saved
        private void Adopt(GameObject go, string name)
        {
            go.name = name;
            go.hideFlags = HideFlags.DontSave;
            go.layer = gameObject.layer;
            go.transform.SetParent(transform, false);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var renderer = go.GetComponent<Renderer>();
            if (renderer != null) renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        private static void DestroyNow(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o);
            else DestroyImmediate(o);
        }

        private void OnDestroy()
        {
            if (cube != null) DestroyNow(cube.GetComponent<MeshRenderer>().sharedMaterial);
            DestroyNow(ribbon);
            DestroyNow(lines);
            DestroyNow(solid);
            DestroyNow(sea);
            for (int i = transform.childCount - 1; i >= 0; i--)
                if (transform.GetChild(i).hideFlags == HideFlags.DontSave) DestroyNow(transform.GetChild(i).gameObject);
        }

        private void OnGUI()
        {
            if (path == null) return;
            Coil coil = planner.Coil;
            var m = planner.Maneuvering ? $"机动中  边 {planner.Side:+0;-0}  大小 {planner.Size:F2}"
                + (coil.On ? $"  弹簧圈 宽 {2f * coil.radius:F2} m，转了 {coil.round.Now / (2f * Mathf.PI):F2}/{coil.round.total / (2f * Mathf.PI):F0} 圈，翻了 {coil.roll.Now * Mathf.Rad2Deg:F0}/{coil.roll.total * Mathf.Rad2Deg:F0}°，还剩 {coil.end:F2} m" : "") : "—";
            string text =
                "W 趴着   S 水面仰泳   空格 下潜/上浮   E 海豚波   1/2/3 慢/巡航/冲刺   P 暂停   R 重来   滚轮 缩放\n" +
                $"{(supine ? "仰泳" : "俯泳")}   {speedBL:F1} 身长/秒   {(diving ? "下潜" : rising ? "上浮" : "水面")}   {(waving ? "海豚波" : "")}{(paused ? "   暂停" : "")}\n" +
                $"机动：{m}\n" +
                $"螺旋：长 {planner.Screw.Length:F2} m  转 {Mathf.Abs(planner.Screw.Angle) * Mathf.Rad2Deg:F0}°  终点离瞄准点 {Miss:F2} m\n" +
                $"走过的点移动：{Drift * 1000f:F3} mm、转动 {DriftTurn:F3}°（最多 {WorstDrift * 1000f:F3} mm、{WorstDriftTurn:F3}°）\n" +
                $"接头：朝向差 {SeamTurn:F3}°（最多 {WorstSeamTurn:F3}）  转速差 {SeamBend:F3}/m（最多 {WorstSeamBend:F3}）  基线转速变化差 {BaseChange:F2}/m²（最多 {WorstBaseChange:F2}）\n" +
                $"最急的弯：身后 {BendBehind:F1}/m（最多 {WorstBend:F1}）  身前 {BendAhead:F1}/m  上限 {1f / Mathf.Max(1e-3f, maneuver.minRadiusBL * bodyLength):F1}/m";
            var bend = SuggestedBend;
            if (bend.Valid)
                text += $"\n模拟骨架 {rigTurn.mode}   左转 ≤ {bend.limit.x:F2}/m（关节 {bend.leftJoint}）   右转 ≤ {bend.limit.y:F2}/m（关节 {bend.rightJoint}）";
            GUI.Box(new Rect(10f, 10f, 640f, 164f), GUIContent.none);
            GUI.Label(new Rect(18f, 14f, 630f, 158f), text);
        }
    }
}
