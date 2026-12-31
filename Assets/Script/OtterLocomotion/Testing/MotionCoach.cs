#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.IO;
using System.Globalization;
using UnityEngine;
using OtterLocomotion.Playground;

namespace OtterLocomotion.Testing
{
    // One process per trial. A trial changes player inputs and the test environment,
    // never the swimmer's position, velocity, bones, gear or animation clocks.
    [DefaultExecutionOrder(3100)]
    public sealed class MotionCoach : MonoBehaviour, OtterControls.IInput, OtterControls.IRibbonInput,
        OtterControls.IJumpInput, OtterControls.IFlipInput, OtterControls.IPickupInput
    {
        [Serializable] public sealed class Step
        {
            public int at;
            public float yaw;
            public string keys, water;
            public bool stone;
        }

        [Serializable] public sealed class Trial
        {
            public int frames, seed;
            public float wall;
            public bool pickup;
            public Step[] steps;
        }

        Trial trial;
        Step input;
        int frame, stepIndex;
        string events = "", output;
        OtterControls control;
        PathRider rider;
        SurfacePickup items;
        CrestRiver river;
        Transform chest, head, hip;
        Camera eye;
        Collider[] banks, hull;
        Rigidbody body;
        StreamWriter trace;
        MotionProbes probes;
        Quaternion lastHead, lastChest;
        Vector3 lastRoot, lastRelative;
        float lastStation;
        bool record;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            string[] args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-motionCoach");
            if (!Application.isBatchMode || i < 0) return;
            try
            {
                var trial = JsonUtility.FromJson<Trial>(File.ReadAllText(args[i + 1]));
                if (trial.frames <= 0 || trial.steps[0].at != 0)
                    throw new ArgumentException("Expected a nonempty trial starting at frame zero.");
                Time.captureFramerate = 60;
                new GameObject("Motion coach").AddComponent<MotionCoach>()
                    .Setup(trial, Array.IndexOf(args, "-coachFilm") >= 0);
            }
            catch (Exception e) { Debug.LogException(e); Application.Quit(12); }
        }

        void Setup(Trial plan, bool film)
        {
            trial = plan;
            record = film;
            output = Path.ChangeExtension(Application.consoleLogPath, null);
            if (record) Directory.CreateDirectory(output);
            control = FindFirstObjectByType<OtterControls>();
            body = control.GetComponent<Rigidbody>();
            rider = control.GetComponent<PathRider>();
            items = control.GetComponent<SurfacePickup>();
            river = FindFirstObjectByType<CrestRiver>();
            rider.seed = trial.seed;
            if (trial.pickup)
            {
                items.spawns[0] = new Vector2(.14f, .52f);
                items.spawnKinds[0] = CatchKind.Stone;
            }
            eye = control.inputCamera ? control.inputCamera : Camera.main;
            var root = control.transform;
            hip = OtterRig.FindActiveBone(root, OtterRig.Hip);
            chest = OtterRig.FindActiveBone(root, OtterRig.Chest);
            head = OtterRig.FindActiveBone(root, OtterRig.Head);
            banks = FindFirstObjectByType<RiverBanks>().GetComponents<Collider>();
            if (trial.wall > 0)
            {
                var slab = GameObject.CreatePrimitive(PrimitiveType.Cube);
                slab.name = "Coach obstacle";
                slab.transform.position = root.position + Vector3.forward * trial.wall;
                slab.transform.localScale = new Vector3(1.65f, 2.8f, .22f);
                Array.Resize(ref banks, banks.Length + 1);
                banks[banks.Length - 1] = slab.GetComponent<Collider>();
            }
            hull = root.GetComponentsInChildren<Collider>();
            control.InputOverride = this;
            control.Control += Event;
            trace = new StreamWriter(output + ".csv");
            probes = new MotionProbes(root, chest, hip, head, trace);
            trace.Write("frame,keys,yaw,water,event,gear,pose,gait,roll,lookout,dive,jump,hand,aim,ready,flight,x,y,z,heading,axis,spine,side,depth,step,headStep,headDeg,chestDeg,gap,overlap,flowX,flowZ,rollDeg,stroke,wallGap,blocked,postureBusy,trackPitch,pitch,twist,tilt,speedAlong,trackYaw,rootYaw,jumpWave,surfacePose");
            probes.Header();
            Apply(trial.steps[0]);
        }

        void Event(ControlEvent e) => events += e.kind + ":" + e.reason + "|";

        void Apply(Step s)
        {
            if (s.water != input?.water)
            {
                river.pauseCurrent = s.water == "still";
                river.current = s.water == "still" ? 0 : s.water == "up" ? .12f : .27f;
                river.currentAngle = s.water == "left" ? -90 : s.water == "right" ? 90 :
                    s.water == "down" ? 180 : 0;
                river.windSpeed = s.water == "still" ? 0 : s.water == "up" ? 2.4f : 4;
            }
            input = s;
        }

        public bool Go => input.keys.Contains("W");
        public bool Back => input.keys.Contains("S");
        public bool Dive => input.keys.Contains("D");
        public bool JumpDown => frame == input.at && input.keys.Contains("E");
        public bool FlipDown => frame == input.at && input.keys.Contains("F");
        public bool GrabHeld => input.keys.Contains("Q");
        public bool ClickDown => frame == input.at && input.keys.Contains("L");
        Vector3 Direction => Quaternion.Euler(0, input.yaw, 0) * Vector3.forward;
        public Vector2 ScreenPosition => eye.WorldToScreenPoint(input.stone
            ? items.Position(0) : control.SurfaceAimOrigin + Direction * .95f);

        public bool Project(Vector2 screen, Vector3 origin, out Vector3 point, out bool idle)
        {
            point = origin + Direction * 1.3f;
            idle = false;
            return true;
        }

        static float Pitch(Vector3 v) => Mathf.Asin(Mathf.Clamp(v.normalized.y, -1f, 1f)) * Mathf.Rad2Deg;
        static float Bearing(Vector3 v) => Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;

        void Measure()
        {
            var pos = control.transform.position;
            var gears = control.Gears;
            var forward = gears.BodyHeading;
            var right = Vector3.Cross(Vector3.up, forward).normalized;
            var relative = head.position - chest.position;
            float side = Vector3.Dot(relative, right);
            float gap = float.MaxValue, overlap = 0f;
            foreach (var bank in banks)
            {
                if (!bank.enabled || bank.isTrigger) continue;
                gap = Mathf.Min(gap, Vector3.Distance(bank.ClosestPoint(pos), pos));
                foreach (var part in hull)
                {
                    if (!part.enabled || part.isTrigger || part.attachedRigidbody != body) continue;
                    if (Physics.ComputePenetration(part, part.transform.position, part.transform.rotation,
                        bank, bank.transform.position, bank.transform.rotation, out _, out float depth))
                        overlap = Mathf.Max(overlap, depth);
                }
            }
            Vector3 flow = river.VelocityAt(pos);
            float draft = river.water.HeightAt(pos) - pos.y;
            string jump = rider.JumpActive ? (rider.JumpAirborne ? "air" : "active") : "-";
            var fields = new object[] {
                frame,input.keys,input.yaw,input.water,events,gears.Gear,gears.Posture,gears.Gait,
                rider.Maneuvering ? 1 : 0,control.LookoutWeight,control.DivePath.Depth,jump,
                items.HandItem,items.AimPose,items.ThrowReady ? 1 : 0,items.InFlight ? 1 : 0,
                pos.x,pos.y,pos.z,Bearing(forward),Bearing(chest.up),Bearing(chest.position - hip.position),
                side,draft,Vector3.Distance(pos,lastRoot),Vector3.Distance(relative,lastRelative),
                Quaternion.Angle(lastHead,head.rotation),Quaternion.Angle(lastChest,chest.rotation),
                gap,overlap,flow.x,flow.z,rider.Path.Present.roll,control.ShownStroke,
                trial.wall > 0f ? Vector3.Distance(banks[banks.Length - 1].ClosestPoint(pos), pos) : -1f,
                control.Blocked ? 1 : 0, rider.OnPostureManeuver ? 1 : 0,
                Pitch(rider.Path.Present.Ahead), Pitch(chest.up),
                Vector3.SignedAngle(Vector3.Cross(Vector3.up, chest.up), chest.right, chest.up),
                Pitch(chest.position - hip.position), (rider.Path.Travelled - lastStation) * 60f,
                Bearing(rider.Path.Present.Ahead), Bearing(control.transform.forward),
                rider.HasJumpWave ? 1 : 0, rider.Path.Present.surfacePose
            };
            for (int i = 0; i < fields.Length; i++)
            {
                if (i > 0) trace.Write(',');
                string value = Convert.ToString(fields[i], CultureInfo.InvariantCulture);
                if (fields[i] is string) trace.Write("\"" + value.Replace("\"", "\"\"") + "\"");
                else trace.Write(value);
            }
            probes.Measure();
            trace.WriteLine();
            lastStation = rider.Path.Travelled;
            lastRoot = pos;
            lastRelative = relative;
            lastHead = head.rotation;
            lastChest = chest.rotation;
            events = "";
        }

        void Snapshot()
        {
            var active = RenderTexture.active;
            var saved = eye.targetTexture;
            var rt = saved ? saved : RenderTexture.GetTemporary(960, 540, 24);
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            try
            {
                eye.targetTexture = rt;
                eye.Render();
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                File.WriteAllBytes(Path.Combine(output, $"{frame / 2:D4}.png"), tex.EncodeToPNG());
            }
            finally
            {
                Destroy(tex);
                eye.targetTexture = saved;
                RenderTexture.active = active;
                if (!saved) RenderTexture.ReleaseTemporary(rt);
            }
        }

        void LateUpdate()
        {
            try
            {
                Measure();
                if (record && frame % 2 == 0) Snapshot();
                if (++frame == trial.frames)
                {
                    enabled = false;
                    trace.Dispose();
                    Debug.Log($"COACH completed {frame} frames");
                    Application.Quit(0);
                    return;
                }
                if (stepIndex + 1 < trial.steps.Length && frame == trial.steps[stepIndex + 1].at)
                    Apply(trial.steps[++stepIndex]);
            }
            catch (Exception e)
            {
                enabled = false;
                Debug.LogException(e);
                Application.Quit(12);
            }
        }

        void OnDestroy()
        {
            if (control) control.Control -= Event;
            probes?.Dispose();
            trace?.Dispose();
        }
    }
}
#endif
