using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace OtterLocomotion.EditorTools
{
    /// <summary>Checks that the flow used to pose a hind flipper rejects frame-to-frame IK noise without hiding sustained motion.</summary>
    static class FlipperFlowSelfTest
    {
        const float Frame = 1f / 60f;

        [MenuItem("Tools/Otter Locomotion/Self-Test Flipper Flow")]
        public static void Run()
        {
            var lines = new List<string>();
            int failed = 0;
            void Check(string name, bool ok, string detail)
            {
                lines.Add($"{(ok ? "PASS" : "FAIL")}  {name}: {detail}");
                if (!ok) failed++;
            }

            Vector3 flow = Vector3.zero;
            float noisyPeak = 0f;
            for (int frame = 0; frame < 120; frame++)
            {
                Vector3 raw = Vector3.right * (frame % 2 == 0 ? 1f : -1f);
                flow = FlipperPose.FilterFlow(flow, raw, 0.05f, Frame);
                if (frame >= 30) noisyPeak = Mathf.Max(noisyPeak, Mathf.Abs(flow.x));
            }
            Check("逐帧反向的 IK 噪声被压低", noisyPeak < 0.2f, $"peak after settling {noisyPeak:F3} m/s");

            flow = Vector3.zero;
            for (int frame = 0; frame < 30; frame++)
                flow = FlipperPose.FilterFlow(flow, Vector3.forward, 0.05f, Frame);
            Check("持续运动仍能跟上", flow.z > 0.99f, $"after 0.5 s {flow.z:F3} m/s");

            var surfaceWeb = typeof(LimbStrokeAnimator).GetMethod("SurfaceWebFrame", BindingFlags.NonPublic | BindingFlags.Static);
            Quaternion hip = Quaternion.Euler(8f, 64f, 33f);
            Vector3 back = hip * Vector3.back, side = hip * Vector3.right;
            const float maxAim = 14f;
            Quaternion Web(LimbId limb, Vector3 sweep, float catchShare, float limit = maxAim) =>
                (Quaternion)surfaceWeb.Invoke(null, new object[] { (int)limb, hip, sweep, catchShare, limit });
            Vector3 squareRight = Web(LimbId.HR, back + side, 1f) * Vector3.up;
            Vector3 squareLeft = Web(LimbId.HL, back - side, 1f) * Vector3.up;
            float right = Vector3.Angle(squareRight, back), left = Vector3.Angle(squareLeft, back);
            Check("发力时两个蹼面沿各自扫掠转动，保留前推方向",
                Mathf.Abs(right - maxAim) < 0.05f && Mathf.Abs(left - maxAim) < 0.05f
                && Vector3.Dot(squareRight, side) > 0f && Vector3.Dot(squareLeft, side) < 0f,
                $"sweep aim L/R {left:F1}°/{right:F1}°");
            float recovery = Vector3.Angle(back, Web(LimbId.HR, back + side, 0f) * Vector3.forward);
            float wrongWay = Vector3.Angle(back, Web(LimbId.HR, -back, 1f) * Vector3.up);
            float ribbonOnly = Vector3.Angle(back, Web(LimbId.HR, back + side, 1f, 0f) * Vector3.up);
            Check("回收顺流；反向扫掠和关闭辅助均回到路线基准",
                recovery < 0.05f && wrongWay < 0.05f && ribbonOnly < 0.05f,
                $"deviation {recovery:F2}°/{wrongWay:F2}°/{ribbonOnly:F2}°");

            lines.Insert(0, $"# flipper flow self-test {System.DateTime.Now:yyyy-MM-dd HH:mm:ss}: {lines.Count - failed}/{lines.Count} pass");
            Directory.CreateDirectory("Logs");
            File.WriteAllLines(Path.Combine("Logs", "FlipperFlow_SelfTest.txt"), lines);
            Debug.Log($"[FlipperFlowSelfTest] {lines.Count - 1 - failed}/{lines.Count - 1} pass, see Logs/FlipperFlow_SelfTest.txt");
            if (Application.isBatchMode) EditorApplication.Exit(failed == 0 ? 0 : 1);
        }
    }
}
