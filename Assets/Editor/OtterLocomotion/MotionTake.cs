using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace OtterLocomotion.EditorTools
{
    // An appearance reference: store solved samples, never re-simulate the keyboard.
    internal sealed class MotionTake
    {
        const string Magic = "OtterMotion/1";
        internal const int Limit = 36000;
        internal const string DirectoryName = "MotionTakes";

        [Serializable]
        internal sealed class Definition
        {
            public string[] paths, shapes;
            public float length, aspect;
            public bool scripted;
        }

        internal struct Joint
        {
            public Vector3 position, scale;
            public Quaternion rotation;
            public Joint(Transform t, bool world)
            {
                position = world ? t.position : t.localPosition;
                rotation = world ? t.rotation : t.localRotation;
                scale = world ? t.lossyScale : t.localScale;
            }
            public void Apply(Transform t)
            {
                t.SetLocalPositionAndRotation(position, rotation);
                t.localScale = scale;
            }
        }

        internal sealed class Frame
        {
            public float time, fov, size, waterY, fluke;
            public Gear gear;
            public Gait gait;
            public bool orthographic, hasBall, held, airborne;
            public Vector3 eye, ball;
            public Quaternion view;
            public Vector4 flow, drift;
            public Joint[] joints;
            public float[] weights;
        }

        internal readonly List<Frame> frames = new List<Frame>();
        internal readonly Definition rig;
        internal float Duration => frames.Count == 0 ? 0 : frames[frames.Count - 1].time;

        internal MotionTake(Definition rig) => this.rig = rig;

        // Preserve source timing, including uneven frame intervals. No pose interpolation.
        internal int At(float time)
        {
            int lo = 0, hi = frames.Count;
            while (lo + 1 < hi)
            {
                int mid = (lo + hi) / 2;
                if (frames[mid].time <= time) lo = mid;
                else hi = mid;
            }
            return lo;
        }

        internal string Save(string folder)
        {
            if (frames.Count == 0) throw new InvalidOperationException("没有录到有效帧。");
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") +
                (rig.scripted ? "-test" : "") + ".ottertake");
            string temp = path + ".part";
            using (var w = new BinaryWriter(File.Open(temp, FileMode.CreateNew, FileAccess.Write)))
            {
                w.Write(Magic);
                w.Write(JsonUtility.ToJson(rig));
                w.Write(frames.Count);
                foreach (var f in frames)
                {
                    w.Write(f.time); w.Write((int)f.gear); w.Write((int)f.gait);
                    w.Write(f.fluke); w.Write(f.airborne); w.Write(f.waterY);
                    Write3(w, f.eye); Write4(w, Q(f.view));
                    w.Write(f.orthographic); w.Write(f.fov); w.Write(f.size);
                    w.Write(f.hasBall); w.Write(f.held); Write3(w, f.ball);
                    Write4(w, f.flow); Write4(w, f.drift);
                    foreach (var j in f.joints)
                    {
                        Write3(w, j.position); Write4(w, Q(j.rotation)); Write3(w, j.scale);
                    }
                    foreach (float v in f.weights) w.Write(v);
                }
            }
            File.Move(temp, path);
            return path;
        }

        static Vector4 Q(Quaternion q) => new Vector4(q.x,q.y,q.z,q.w);
        static void Write3(BinaryWriter w, Vector3 v) { w.Write(v.x); w.Write(v.y); w.Write(v.z); }
        static void Write4(BinaryWriter w, Vector4 v) { w.Write(v.x); w.Write(v.y); w.Write(v.z); w.Write(v.w); }
        static Vector3 Read3(BinaryReader r) => new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
        static Vector4 Read4(BinaryReader r) => new Vector4(r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
        static Quaternion Rotation(BinaryReader r) => new Quaternion(r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),r.ReadSingle());

        internal static MotionTake Load(string path)
        {
            using var r = new BinaryReader(File.OpenRead(path));
            if (r.ReadString() != Magic) throw new InvalidDataException("录制格式不兼容。");
            var d = JsonUtility.FromJson<Definition>(r.ReadString());
            int count = r.ReadInt32();
            if (count < 1 || count > Limit || d?.paths == null || d.paths.Length < 1 ||
                d.paths.Length > 256 || d.paths[0] != "" || d.shapes == null || d.shapes.Length > 128 ||
                !(d.length > 0 && d.aspect > 0))
                throw new InvalidDataException("录制数据无效。");
            var take = new MotionTake(d);
            for (int i = 0; i < count; i++)
            {
                var f = new Frame {
                    time = r.ReadSingle(), gear = (Gear)r.ReadInt32(), gait = (Gait)r.ReadInt32(),
                    fluke = r.ReadSingle(), airborne = r.ReadBoolean(), waterY = r.ReadSingle(),
                    eye = Read3(r), view = Rotation(r),
                    orthographic = r.ReadBoolean(), fov = r.ReadSingle(), size = r.ReadSingle(),
                    hasBall = r.ReadBoolean(), held = r.ReadBoolean(), ball = Read3(r),
                    flow = Read4(r), drift = Read4(r),
                    joints = new Joint[d.paths.Length], weights = new float[d.shapes.Length]
                };
                if (!float.IsFinite(f.time) || (i == 0 ? f.time != 0 : f.time <= take.Duration))
                    throw new InvalidDataException("录制帧时间无效。");
                for (int j = 0; j < f.joints.Length; j++)
                    f.joints[j] = new Joint { position = Read3(r), rotation = Rotation(r), scale = Read3(r) };
                for (int j = 0; j < f.weights.Length; j++) f.weights[j] = r.ReadSingle();
                take.frames.Add(f);
            }
            return take;
        }
    }

    internal sealed class MotionCapture
    {
        internal readonly MotionTake take;
        readonly OtterControls controls;
        readonly SkinnedMeshRenderer skin;
        readonly Transform[] nodes;
        readonly Camera camera;
        readonly LimbStrokeAnimator limbs;
        readonly PathRider rider;
        readonly Water water;
        readonly CoatMotion.Sampler sampler = new CoatMotion.Sampler();
        readonly int[] shapeIds;
        readonly CoatMotion coat;
        double first;

        internal static SkinnedMeshRenderer Skin(OtterControls c) =>
            c.GetComponentsInChildren<SkinnedMeshRenderer>().First(s => s.enabled && s.sharedMesh);

        internal MotionCapture(OtterControls c)
        {
            controls = c;
            camera = c.PointerCamera;
            skin = Skin(c);
            limbs = c.GetComponent<LimbStrokeAnimator>();
            rider = c.GetComponent<PathRider>();
            water = UnityEngine.Object.FindFirstObjectByType<Water>();
            coat = skin.GetComponent<CoatMotion>();
            sampler.Bind(c.GetComponent<OtterLocomotionBrain>());
            // Include intermediate unweighted joints and the renderer transform as well.
            var all = new HashSet<Transform> { c.transform };
            foreach (var b in skin.bones.Append(skin.transform).Append(skin.rootBone))
                for (var n = b; n && n != c.transform; n = n.parent) all.Add(n);
            nodes = all.OrderBy(n => AnimationUtility.CalculateTransformPath(n, c.transform), StringComparer.Ordinal).ToArray();
            string[] paths = nodes.Select(n => AnimationUtility.CalculateTransformPath(n, c.transform)).ToArray();
            if (paths.Distinct().Count() != paths.Length || nodes.Any(n => !n.IsChildOf(c.transform)))
                throw new InvalidOperationException("骨骼路径不唯一或不属于当前海獭。");
            var mesh = skin.sharedMesh;
            shapeIds = Enumerable.Range(0, mesh.blendShapeCount).Where(i =>
                mesh.GetBlendShapeName(i) != CoatMotion.Bib && mesh.GetBlendShapeName(i) != CoatMotion.Mantle).ToArray();
            take = new MotionTake(new MotionTake.Definition {
                paths = paths, shapes = shapeIds.Select(mesh.GetBlendShapeName).ToArray(),
                length = c.BodyLength, aspect = camera.aspect, scripted = c.InputOverride != null
            });
        }

        internal void Sample()
        {
            if (take.frames.Count == 0) first = Time.timeAsDouble;
            float t = (float)(Time.timeAsDouble - first);
            if (take.frames.Count != 0 && t <= take.Duration) return;
            bool liveCoat = coat && coat.isActiveAndEnabled;
            if (!liveCoat) sampler.Step();
            var f = new MotionTake.Frame {
                time = t, gear = controls.Gears.Gear, gait = controls.Gears.Gait,
                fluke = limbs.Fluke, airborne = rider && rider.JumpAirborne, waterY = water ? water.SurfaceY : 0,
                eye = camera.transform.position, view = camera.transform.rotation,
                orthographic = camera.orthographic, fov = camera.fieldOfView, size = camera.orthographicSize,
                hasBall = controls.HasFloatBall, held = controls.HoldingBall, ball = controls.FloatBallPosition,
                flow = liveCoat ? coat.CurrentFlow : sampler.Flow, drift = liveCoat ? coat.CurrentDrift : sampler.Drift,
                joints = new MotionTake.Joint[nodes.Length], weights = new float[shapeIds.Length]
            };
            for (int i = 0; i < nodes.Length; i++) f.joints[i] = new MotionTake.Joint(nodes[i], i == 0);
            for (int i = 0; i < shapeIds.Length; i++) f.weights[i] = skin.GetBlendShapeWeight(shapeIds[i]);
            take.frames.Add(f);
        }
    }
}
