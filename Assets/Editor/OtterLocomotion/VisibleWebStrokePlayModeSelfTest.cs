using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using OtterLocomotion.Testing;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace OtterLocomotion.EditorTools
{
    /// <summary>Measures the distal skinned paddle after IK, not the ankle or a body heading used as its proxy.</summary>
    [InitializeOnLoad]
    static class VisibleWebStrokePlayModeSelfTest
    {
        const string Key = nameof(VisibleWebStrokePlayModeSelfTest);
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        static readonly MethodInfo TreadPhase = typeof(LimbStrokeAnimator).GetMethod("TreadPhase", Hidden);
        static readonly PropertyInfo Tread = typeof(LimbStrokeAnimator).GetProperty("Tread", Hidden);
        static readonly string[] Labels = { "tread", "straight", "left", "right" };
        static readonly List<float>[,] power = new List<float>[4, 2];
        static readonly List<float>[,] recovery = new List<float>[4, 2];
        static Foot[] feet;
        static OtterInputPlayback playback;
        static OtterControls controls;
        static OtterLocomotionBrain brain;
        static LimbStrokeAnimator animator;
        static PathRider path;
        static Water water;
        static int lastFrame;
        static double deadline;

        static VisibleWebStrokePlayModeSelfTest() => EditorApplication.update += Tick;

        [MenuItem("Tools/Otter Locomotion/Self-Test Visible Web Stroke")]
        public static void Run()
        {
            EditorSceneManager.OpenScene(OtterTestSceneSetup.ScenePath);
            SessionState.SetBool(Key, true);
            EditorApplication.isPlaying = true;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Begin()
        {
            if (!SessionState.GetBool(Key, false)) return;
            var body = OtterTestSceneSetup.FindBody();
            controls = body.GetComponent<OtterControls>();
            brain = body.GetComponent<OtterLocomotionBrain>();
            animator = body.GetComponent<LimbStrokeAnimator>();
            path = body.GetComponent<PathRider>();
            water = UnityEngine.Object.FindFirstObjectByType<Water>();
            Application.runInBackground = true;
            playback = new GameObject("Visible web stroke replay").AddComponent<OtterInputPlayback>();
            playback.controls = controls;
            playback.captureFramerate = 144;
            playback.segments = new List<OtterInputPlayback.Segment>
            {
                new OtterInputPlayback.Segment("idle", 0.8f, OtterInputPlayback.Action.Idle),
                // Sample six complete cycles after settling, even at the light tread rate.
                new OtterInputPlayback.Segment("tread", 1.15f + 6f / Mathf.Max(0.1f, animator.tread.lightRate), OtterInputPlayback.Action.Lookout),
                new OtterInputPlayback.Segment("slow", 1.8f, OtterInputPlayback.Action.Go),
                new OtterInputPlayback.Segment("enter cruise", 1.8f, OtterInputPlayback.Action.Go),
                new OtterInputPlayback.Segment("straight prone", 5.7f, OtterInputPlayback.Action.Steer),
                new OtterInputPlayback.Segment("left prone", 6.2f, OtterInputPlayback.Action.Steer, -34f, 0f, -80f),
                new OtterInputPlayback.Segment("right prone", 6.2f, OtterInputPlayback.Action.Steer, 34f, 0f, 80f),
            };
            for (int stage = 0; stage < Labels.Length; stage++)
                for (int side = 0; side < 2; side++)
                {
                    power[stage, side] = new List<float>();
                    recovery[stage, side] = new List<float>();
                }
            feet = null;
            lastFrame = -1;
            deadline = EditorApplication.timeSinceStartup + 120.0;
        }

        static void Tick()
        {
            if (!SessionState.GetBool(Key, false) || !EditorApplication.isPlaying || playback == null) return;
            try
            {
                if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Visible web replay timed out.");
                if (playback.Finished) { Finish(Report()); return; }
                if (Time.frameCount == lastFrame) return;
                lastFrame = Time.frameCount;
                if (feet == null && playback.SegmentIndex == 0 && Time.time > 0.2f)
                {
                    var chains = OtterRig.FindLimbChains(controls.transform);
                    feet = new[] { new Foot(chains[(int)LimbId.HL]), new Foot(chains[(int)LimbId.HR]) };
                }
                if (feet == null || Time.time - playback.SegmentStartTime < 1.15f) return;
                int segment = playback.SegmentIndex;
                int stage = segment == 1 && (float)Tread.GetValue(animator) > 0.985f ? 0
                    : segment >= 4 && controls.Gears.Gait == Gait.ProneTogether && !path.Maneuvering ? segment - 3 : -1;
                if (stage < 0) return;
                for (int side = 0; side < feet.Length; side++)
                {
                    int i = (int)LimbId.HL + side;
                    var stroke = brain.Rhythm.limbs[i];
                    if (stage > 0 && (!stroke.active || stroke.parking)) continue;
                    float beat = stage == 0 ? (float)TreadPhase.Invoke(animator, new object[] { i })
                        : Mathf.Repeat(stroke.phase + stroke.rate * (Time.time - Time.fixedTime), 1f);
                    feet[side].Sample(stage, side, beat, stage == 0 ? 0.5f : stroke.powerFraction);
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Finish(false);
            }
        }

        static bool Report()
        {
            bool pass = true;
            for (int stage = 0; stage < Labels.Length; stage++)
                for (int side = 0; side < 2; side++)
                {
                    var push = power[stage, side];
                    var fold = recovery[stage, side];
                    bool inner = stage == 2 && side == 0 || stage == 3 && side == 1;
                    float mid = Percentile(push, 0.5f), upper = Percentile(push, 0.9f), rec = Percentile(fold, 0.5f);
                    // On a hard inside sweep even the tail of the error
                    // distribution should still move more into the face than
                    // along it (45°); the bulk of the power is much squarer.
                    bool ok = push.Count >= 18 && fold.Count >= 20 && rec < (stage == 0 ? 22f : 24f)
                        && mid < (stage == 0 ? 14f : inner ? 22f : 20f) && upper < (stage == 0 ? 30f : inner ? 45f : 37f);
                    pass &= ok;
                    Debug.Log($"[{Key}] {(ok ? "GREEN" : "RED")} {Labels[stage]} {(side == 0 ? "L" : "R")}"
                        + $": wet power n={push.Count}, error p50/p90={mid:F1}°/{upper:F1}°; recovery n={fold.Count}, edge error p50={rec:F1}°");
                }
            return pass;
        }

        static float Percentile(List<float> values, float p)
        {
            values.Sort();
            return values.Count == 0 ? float.PositiveInfinity : values[Mathf.FloorToInt(p * (values.Count - 1))];
        }

        static void Finish(bool pass)
        {
            SessionState.EraseBool(Key);
            if (feet != null) foreach (var foot in feet) UnityEngine.Object.Destroy(foot.baked);
            Debug.Log($"[{Key}] {(pass ? "GREEN" : "RED")}");
            EditorApplication.isPlaying = false;
            if (Application.isBatchMode) EditorApplication.delayCall += () => EditorApplication.Exit(pass ? 0 : 1);
        }

        sealed class Foot
        {
            public readonly Mesh baked = new Mesh();
            readonly SkinnedMeshRenderer skin;
            readonly (int a, int b, int c, float area)[] patch;
            readonly Transform hip;
            Vector3 lastCenter, lastBefore, lastNormal, lastLocal, localBefore;
            float timeBefore, lastBeat;
            bool lastWet;
            int lastStage = -1, frame = -100, frameBefore = -100;

            public Foot(AdvancedTwoBoneIK chain)
            {
                hip = OtterRig.Girdle(chain.root.bone);
                var ankle = chain.end.bone;
                var bone = OtterRig.Flipper(ankle);
                var cloud = OtterRig.FollowingVertices(bone) ?? throw new InvalidOperationException($"No skin on {bone.name}");
                // Select the distal broad blade from the live mesh and exclude the ankle seam.
                var distal = (cloud.Aggregate(Vector3.zero, (sum, p) => sum + p) / cloud.Count - ankle.position).normalized;
                float cut = Mathf.Lerp(cloud.Min(p => Vector3.Dot(p, distal)), cloud.Max(p => Vector3.Dot(p, distal)), 0.45f);
                var moved = new HashSet<Vector3Int>(cloud.Select(KeyFor));
                skin = controls.GetComponentsInChildren<SkinnedMeshRenderer>().First(s => s.enabled && s.bones.Contains(bone));
                skin.BakeMesh(baked, true);
                var points = baked.vertices.Select(skin.transform.TransformPoint).ToArray();
                var match = points.Select(p => moved.Contains(KeyFor(p))).ToArray();
                int[] triangles = baked.triangles;
                var selected = new List<(int, int, int, float)>();
                for (int i = 0; i < triangles.Length; i += 3)
                {
                    int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                    if (!match[a] || !match[b] || !match[c] || Vector3.Dot((points[a] + points[b] + points[c]) / 3f, distal) < cut) continue;
                    float area = Vector3.Cross(points[b] - points[a], points[c] - points[a]).magnitude;
                    if (area > 1e-8f) selected.Add((a, b, c, area));
                }
                patch = selected.ToArray();
                if (patch.Length < 12) throw new InvalidOperationException($"Too few distal paddle triangles on {bone.name}: {patch.Length}");
            }

            static Vector3Int KeyFor(Vector3 p) => Vector3Int.RoundToInt(p * 100000f);

            public void Sample(int stage, int side, float beat, float pf)
            {
                skin.BakeMesh(baked, true);
                var v = baked.vertices;
                Vector3 center = Vector3.zero;
                float area = 0f, wet = 0f;
                var moment = new float[3, 3];
                foreach (var tri in patch)
                {
                    Vector3 a = skin.transform.TransformPoint(v[tri.a]), b = skin.transform.TransformPoint(v[tri.b]), c = skin.transform.TransformPoint(v[tri.c]);
                    Vector3 mid = (a + b + c) / 3f;
                    Vector3 cross = Vector3.Cross(b - a, c - a);
                    float posedArea = cross.magnitude;
                    if (posedArea > 1e-9f)
                        for (int x = 0; x < 3; x++)
                            for (int y = 0; y < 3; y++)
                                moment[x, y] += cross[x] * cross[y] / posedArea;
                    center += tri.area * mid;
                    area += tri.area;
                    if (water == null || mid.y < water.SurfaceY) wet += tri.area;
                }
                center /= area;
                OtterRig.SymmetricEigen(moment, out var values, out var vectors);
                Vector3 n = vectors[values[0] > values[1] ? values[0] > values[2] ? 0 : 2 : values[1] > values[2] ? 1 : 2];
                Vector3 local = Quaternion.Inverse(hip.rotation) * (center - hip.position);
                int f = Time.frameCount;
                if (lastStage == stage && f == frame + 1 && f == frameBefore + 2 && lastWet)
                {
                    float dt = Time.time - timeBefore;
                    Vector3 sweep = (center - lastBefore) / dt;
                    Vector3 own = hip.rotation * (local - localBefore) / dt;
                    float e = Mathf.Acos(Mathf.Clamp01(Mathf.Abs(Vector3.Dot(sweep.normalized, lastNormal)))) * Mathf.Rad2Deg;
                    bool working = stage == 0 ? lastBeat > 0.24f && lastBeat < 0.4f
                        : lastBeat > 0.30f * pf && lastBeat < 0.83f * pf
                        && Vector3.Dot(own, -controls.transform.forward) > 0.6f * controls.BodyLength;
                    if (working && sweep.magnitude > 0.13f * controls.BodyLength) power[stage, side].Add(e);
                    if (lastBeat > pf + 0.18f * (1f - pf) && lastBeat < pf + 0.63f * (1f - pf)
                        && sweep.magnitude > 0.13f * controls.BodyLength) recovery[stage, side].Add(90f - e);
                }
                timeBefore = Time.time - Time.deltaTime;
                lastBefore = lastCenter;
                lastCenter = center;
                localBefore = lastLocal;
                lastLocal = local;
                lastNormal = n;
                lastWet = wet >= .6f * area;
                lastBeat = beat;
                frameBefore = frame;
                frame = f;
                lastStage = stage;
            }
        }
    }
}
