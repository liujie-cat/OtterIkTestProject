using System.Collections.Generic;
using System.IO;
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

            lines.Insert(0, $"# flipper flow self-test {System.DateTime.Now:yyyy-MM-dd HH:mm:ss}: {lines.Count - failed}/{lines.Count} pass");
            Directory.CreateDirectory("Logs");
            File.WriteAllLines(Path.Combine("Logs", "FlipperFlow_SelfTest.txt"), lines);
            Debug.Log($"[FlipperFlowSelfTest] {lines.Count - 1 - failed}/{lines.Count - 1} pass, see Logs/FlipperFlow_SelfTest.txt");
            if (Application.isBatchMode) EditorApplication.Exit(failed == 0 ? 0 : 1);
        }
    }
}
