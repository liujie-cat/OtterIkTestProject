using System.Collections.Generic;
using System.IO;
using OtterLocomotion.Testing;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace OtterLocomotion.EditorTools
{
    /// <summary>
    /// Swims the path bench (PathLab) through a script of controls without playing, a step every sixtieth of a second:
    /// straight on, rolling onto the belly going straight, turning, rolling back over in a turn, turning round,
    /// rolling over turning round, the dolphin wave on and off, a dive and back up. Checks each stretch: nothing swum
    /// moves after, replanning preserves frame and turn at the seam and carries the base turn derivative,
    /// the bend no sharper than the planner allows, never out of the water, round a roll's coil never facing back
    /// against the way under it, each maneuver come out facing its target,
    /// and a dive or coming up level out at the depth asked; and draws it from above, the side and at a slant at the
    /// end of each stretch, and the whole way at the end. The script is swum twice, rolling round each CoilShape.
    /// Writes Logs/PathLab.txt and Logs/PathLab/circle|bulge/*.png. Make Path Lab Scene
    /// makes the bench's scene (Assets/Scenes/PathLab.unity) to swim it by hand.
    /// </summary>
    static class PathLabRun
    {
        const int Layer = 31;
        const float Dt = 1f / 60f;
        internal const string ScenePath = "Assets/Scenes/PathLab.unity";
        internal static readonly string LogPath = Path.Combine("Logs", "PathLab.txt"), PicturesPath = Path.Combine("Logs", "PathLab");
        static readonly Color Sky = new Color(0.62f, 0.70f, 0.64f);

        // a stretch of the script: what is pressed as it starts, and where the pointer is put then and held, turned
        // from the cube's heading (deg, + to the right) and so far from it (m); dive pressed so far into it (s), which
        // turns the body onto its belly as the game's does; level, it should end at the depth asked
        struct Stretch
        {
            public string name;
            public float seconds, turn, far, diveAt;
            public bool belly, back, dive, wave, level;
        }

        static readonly Stretch[] Script =
        {
            new Stretch { name = "1_straight_back", seconds = 1.5f, far = 3f },
            new Stretch { name = "2_roll_to_belly_straight", seconds = 3f, far = 3f, belly = true },
            new Stretch { name = "3_turn_right_90", seconds = 2.5f, turn = 90f, far = 1.5f },
            new Stretch { name = "4_roll_to_back_turning_60", seconds = 3f, turn = 60f, far = 1.5f, back = true },
            new Stretch { name = "5_turn_round_on_back", seconds = 3f, turn = 180f, far = 1.5f },
            new Stretch { name = "6_roll_to_belly_turning_round", seconds = 3f, turn = 180f, far = 1.5f, belly = true },
            new Stretch { name = "7_dolphin_wave_on", seconds = 4f, far = 4f, wave = true },
            new Stretch { name = "8_dolphin_wave_off", seconds = 2f, far = 4f, wave = true },
            new Stretch { name = "9_dive", seconds = 4f, far = 4f, dive = true, level = true },
            new Stretch { name = "10_surface", seconds = 6f, far = 4f, dive = true, level = true },
            new Stretch { name = "11_roll_to_back_dive_midway", seconds = 6f, turn = 30f, far = 4f, back = true, diveAt = 0.5f, level = true },
        };

        [MenuItem("Tools/Otter Locomotion/Run Path Lab")]
        internal static void Run()
        {
            Directory.CreateDirectory(PicturesPath);
            foreach (var old in Directory.GetFiles(PicturesPath, "*.png", SearchOption.AllDirectories)) File.Delete(old);
            var lines = new List<string>();
            int failed = 0, checks = 0;
            void Check(string name, bool ok, string detail)
            {
                checks++;
                if (!ok) failed++;
                lines.Add($"  {(ok ? "PASS" : "FAIL")}  {name}: {detail}");
            }

            if (Application.isBatchMode) EditorSceneManager.OpenScene(ScenePath);
            Scene active = SceneManager.GetActiveScene();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            var camGo = new GameObject("Path Lab Camera");
            var cam = camGo.AddComponent<Camera>();
            cam.enabled = false;
            cam.cullingMask = 1 << Layer;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Sky;
            cam.nearClipPlane = 0.01f;
            cam.farClipPlane = 100f;
            var surface = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(surface.GetComponent<Collider>());
            surface.layer = Layer;
            var surfaceMaterial = new Material(Shader.Find("Hidden/Internal-Colored")) { color = new Color(0.2f, 0.35f, 0.55f) };
            surface.GetComponent<MeshRenderer>().sharedMaterial = surfaceMaterial;
            surface.SetActive(false);
            try
            {
                foreach (CoilShape shape in new[] { CoilShape.Circle, CoilShape.Bulge })
                    Swim(shape, cam, surface, lines, Check);
            }
            finally
            {
                Object.DestroyImmediate(surfaceMaterial);
                SceneManager.SetActiveScene(active);
                EditorSceneManager.CloseScene(scene, true);
            }
            lines.Insert(0, $"# path lab {System.DateTime.Now:yyyy-MM-dd HH:mm:ss}: {checks - failed}/{checks} pass");
            File.WriteAllLines(LogPath, lines);
            Debug.Log($"[PathLab] {checks - failed}/{checks} pass, see Logs/PathLab.txt");
            if (Application.isBatchMode && failed > 0) throw new System.InvalidOperationException("Path Lab checks failed.");
        }

        // the script swum rolling round a coil of a shape, its pictures in a folder of the shape's name
        static void Swim(CoilShape shape, Camera cam, GameObject surface, List<string> lines, System.Action<string, bool, string> check)
        {
            string dir = Path.Combine(PicturesPath, shape.ToString().ToLowerInvariant());
            Directory.CreateDirectory(dir);
            lines.Add($"## round the {shape.ToString().ToLowerInvariant()}");
            var go = new GameObject("Path Lab") { layer = Layer };
            var lab = go.AddComponent<PathLab>();
            lab.pastBL = 70f;
            lab.maneuver.coilShape = shape;
            try
            {
                lab.Step(default, 0f);
                float limit = 1f / (lab.maneuver.minRadiusBL * lab.bodyLength);
                // a maneuver turned big on its way: one that did not comes out wherever the target has got to meanwhile
                bool turned = false;
                foreach (var stretch in Script)
                {
                    PathPoint start = lab.Path.Present;
                    Vector3 heading = Vector3.ProjectOnPlane(start.Ahead, Vector3.up).normalized;
                    Vector3 pointer = start.position + Quaternion.AngleAxis(stretch.turn, Vector3.up) * heading * stretch.far;
                    pointer.y = 0f;
                    float drift = 0f, driftTurn = 0f, seamTurn = 0f, seamBend = 0f, baseChange = 0f, nextStep = 0f, bend = 0f, lowest = float.MaxValue, highest = float.MinValue, coil = 0f, onward = 1f;
                    float facing = -1f;
                    Coil drawn = default;
                    bool maneuvered = false, was = lab.Planner.Maneuvering;
                    var swept = new Bounds(lab.Cube.position, Vector3.zero);
                    int steps = Mathf.RoundToInt(stretch.seconds / Dt), diveStep = stretch.diveAt > 0f ? Mathf.RoundToInt(stretch.diveAt / Dt) : -1;
                    bool rolls = stretch.belly || stretch.back;
                    for (int k = 0; k < steps; k++)
                    {
                        var c = new PathLab.Controls { pointer = pointer };
                        if (k == 0)
                        {
                            c.belly = stretch.belly;
                            c.back = stretch.back;
                            c.dive = stretch.dive;
                            c.wave = stretch.wave;
                        }
                        if (k == diveStep) c.dive = true;
                        if (diveStep >= 0 && k == diveStep + 1)
                        {
                            c.back = true;
                            c.gear = 1;
                        }
                        lab.Step(c, Dt);
                        if (diveStep >= 0 && k == diveStep + 1)
                            check("dive rejects backstroke and slow speed", !lab.Supine && lab.speedBL >= lab.cruiseBL,
                                $"supine {lab.Supine}, speed {lab.speedBL:F2} BL/s");
                        if (was && !lab.Planner.Maneuvering)
                        {
                            if (rolls || turned) facing = Off(lab, rolls, diveStep < 0);
                            turned = false;
                        }
                        was = lab.Planner.Maneuvering;
                        turned |= lab.Planner.Turning;
                        drift = Mathf.Max(drift, lab.Drift);
                        driftTurn = Mathf.Max(driftTurn, lab.DriftTurn);
                        seamTurn = Mathf.Max(seamTurn, lab.SeamTurn);
                        seamBend = Mathf.Max(seamBend, lab.SeamBend);
                        baseChange = Mathf.Max(baseChange, lab.BaseChange);
                        nextStep = Mathf.Max(nextStep, lab.NextStepDegrees);
                        bend = Mathf.Max(bend, lab.BendBehind);
                        Vector3 at = lab.Cube.position;
                        lowest = Mathf.Min(lowest, at.y);
                        highest = Mathf.Max(highest, at.y);
                        swept.Encapsulate(at);
                        maneuvered |= lab.Planner.Maneuvering;
                        if (lab.Planner.Coil.On)
                        {
                            if (!drawn.On) drawn = lab.Planner.Coil;
                            coil = Mathf.Max(coil, 2f * lab.Planner.Coil.radius);
                            onward = Mathf.Min(onward, Vector3.Dot(lab.Path.Present.Ahead, lab.Planner.Base(lab.Path).Ahead));
                        }
                    }
                    foreach (var f in lab.Path.Future) swept.Encapsulate(f.position);
                    lines.Add($"[{stretch.name}] {(lab.Supine ? "on the back" : "on the belly")}, swum {lab.Path.Travelled:F2} m, height {lowest:F3} .. {highest:F3} m"
                        + (coil > 0f ? $", coil {coil:F2} m wide" : "")
                        + (drawn.bulge ? $" and {drawn.end:F2} m long facing {drawn.facing * Mathf.Rad2Deg:F0}° from down, sweeping {drawn.sweep * Mathf.Rad2Deg:F0}°, furthest {drawn.peakAt:F2} through" : "") + $", maneuver {(maneuvered ? "yes" : "no")} (still {lab.Planner.Maneuvering}), side {lab.Planner.Side:+0;-0}, size {lab.Planner.Size:F3}"
                        + $", now {Quaternion.Angle(lab.Path.Present.frame, lab.Target):F2}° off the target, screw {lab.Planner.Screw.Length:F2} m ending {lab.Miss:F2} m off the aim");
                    check("swum stays put", drift == 0f && driftTurn == 0f, $"moved at most {drift * 1000f:F3} mm, turned {driftTurn:F3}°");
                    check("joins without a corner", seamTurn < 0.01f, $"the screw planned afresh starts turned at most {seamTurn:F4}° from the one before");
                    check("joins without the bend jumping", seamBend < 0.01f, $"turning at most {seamBend:F4}/m apart");
                    check("carries the base screw turn derivative", baseChange < 1f, $"base change differs by {baseChange:F3}/m²");
                    check("replanning keeps the next pose close", nextStep < 0.25f, $"next frame differs by {nextStep:F4}°");
                    check("no sharper than allowed", bend < 1.1f * limit, $"sharpest swum {bend:F2}/m, limit {limit:F2}/m");
                    check("stays in the water", highest < 0.03f, $"highest {highest:F3} m");
                    if (coil > 0f) check("goes on round the coil, never back", onward > 0.1f, $"facing the base way's way on by at least {onward:F2} (cosine)");
                    if (facing >= 0f) check(!rolls ? "came out facing the target" : diveStep < 0 ? "came out lying and pitched as the target" : "came out lying as the target, on its way down",
                        facing < lab.maneuver.doneWithin, $"{facing:F2}° off as the maneuver ended");
                    if (diveStep >= 0) check("sent under midway, ends on the belly", !lab.Supine && facing >= 0f, $"{(lab.Supine ? "on the back" : "on the belly")}, maneuver {(facing >= 0f ? "over" : "not over")}");
                    if (stretch.level)
                    {
                        float y = lab.Path.Present.position.y, depth = lab.Depth;
                        check("levels out at the depth asked", Mathf.Abs(y - depth) < 0.05f && lowest > Mathf.Min(depth, start.position.y) - 0.05f - coil && highest < Mathf.Max(depth, start.position.y) + 0.03f,
                            $"ends at {y:F3} m, asked {depth:F2} m, swum {lowest:F3} .. {highest:F3} m" + (coil > 0f ? $", the coil {coil:F2} m wide below" : ""));
                    }
                    Shoot(lab, cam, surface, swept, heading, Path.Combine(dir, stretch.name));
                }
                var whole = lab.Drawn;
                Shoot(lab, cam, surface, whole, Vector3.forward, Path.Combine(dir, "0_whole"));
                lines.Add($"worst over the run: swum moved {lab.WorstDrift * 1000f:F3} mm and turned {lab.WorstDriftTurn:F3}°, screws taking over turned {lab.WorstSeamTurn:F4}°, turning {lab.WorstSeamBend:F4}/m and base turn derivatives {lab.WorstBaseChange:F3}/m² apart, sharpest swum {lab.WorstBend:F2}/m");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        // how far the cube is from the target (deg): rolled over, from lying about the way it goes and pitching as the
        // target does; else the whole way
        // sent under midway, the pitch is the dive's to settle from wherever the maneuver leaves it
        static float Off(PathLab lab, bool rolled, bool pitched = true)
        {
            PathPoint at = lab.Path.Present;
            if (!rolled) return Quaternion.Angle(at.frame, lab.Target);
            float roll = Vector3.Angle(at.frame * Vector3.up, PathPoint.Facing(at.Ahead, lab.Supine, at.frame) * Vector3.up);
            float pitch = Mathf.Abs(Mathf.Asin(Mathf.Clamp(at.Ahead.y, -1f, 1f)) - Mathf.Asin(Mathf.Clamp((lab.Target * Vector3.forward).y, -1f, 1f)));
            return pitched ? Mathf.Max(roll, pitch * Mathf.Rad2Deg) : roll;
        }

        // from above (the heading up the picture), from the left of the heading with the water's surface a line, and at
        // a slant from behind and above
        static void Shoot(PathLab lab, Camera cam, GameObject surface, Bounds around, Vector3 heading, string prefix)
        {
            Vector3 centre = around.center, left = Vector3.Cross(heading, Vector3.up).normalized;
            float extent = Mathf.Max(0.6f, around.extents.magnitude * 1.15f);
            const int W = 1000, H = 800;
            cam.orthographic = true;
            cam.orthographicSize = extent;
            Render(cam, centre + Vector3.up * 20f, Quaternion.LookRotation(Vector3.down, heading), W, H, prefix + "_top.png");
            surface.SetActive(true);
            surface.transform.SetPositionAndRotation(new Vector3(centre.x, -0.001f, centre.z), Quaternion.identity);
            surface.transform.localScale = new Vector3(200f, 0.002f, 200f);
            Render(cam, centre + left * 20f, Quaternion.LookRotation(-left, Vector3.up), W, H, prefix + "_side.png");
            surface.SetActive(false);
            cam.orthographic = false;
            cam.fieldOfView = 40f;
            Vector3 from = centre - heading * (extent * 1.6f) + left * (extent * 0.9f) + Vector3.up * (extent * 1.4f);
            Render(cam, from, Quaternion.LookRotation(centre - from, Vector3.up), W, H, prefix + "_slant.png");
        }

        static void Render(Camera cam, Vector3 position, Quaternion rotation, int width, int height, string file)
        {
            cam.transform.SetPositionAndRotation(position, rotation);
            var rt = new RenderTexture(width, height, 24);
            var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            cam.targetTexture = rt;
            try
            {
                cam.Render();
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                File.WriteAllBytes(file, tex.EncodeToPNG());
            }
            finally
            {
                cam.targetTexture = null;
                Object.DestroyImmediate(rt);
                Object.DestroyImmediate(tex);
            }
        }

        [MenuItem("Tools/Otter Locomotion/Make Path Lab Scene")]
        internal static void MakeScene()
        {
            if (File.Exists(ScenePath))
            {
                Debug.Log($"[PathLab] {ScenePath} is there already");
                return;
            }
            Scene active = SceneManager.GetActiveScene();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            try
            {
                var camGo = new GameObject("Camera") { tag = "MainCamera" };
                var cam = camGo.AddComponent<Camera>();
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = Sky;
                cam.nearClipPlane = 0.02f;
                var lab = new GameObject("Path Lab").AddComponent<PathLab>();
                lab.view = cam;
                camGo.transform.SetPositionAndRotation(lab.viewOffset, Quaternion.LookRotation(-lab.viewOffset));
                EditorSceneManager.SaveScene(scene, ScenePath);
                Debug.Log($"[PathLab] made {ScenePath}");
            }
            finally
            {
                SceneManager.SetActiveScene(active);
                EditorSceneManager.CloseScene(scene, true);
            }
        }
    }
}
