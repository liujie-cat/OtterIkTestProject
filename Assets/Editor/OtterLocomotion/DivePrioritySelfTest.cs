using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace OtterLocomotion.EditorTools
{
    /// <summary>Checks arc length, depth continuity, rudder and bank during path steering.</summary>
    static class DivePrioritySelfTest
    {
        [MenuItem("Tools/Otter Locomotion/Self-Test Dive Priority")]
        public static void Run()
        {
            var lines = new List<string>();
            int failed = 0;
            void Check(string name, bool ok, string detail)
            {
                lines.Add($"{(ok ? "PASS" : "FAIL")}  {name}: {detail}");
                if (!ok) failed++;
            }

            float curved = OtterControls.DiveTravelDistance(Vector3.right * 0.1f, Vector3.forward, true);
            float surface = OtterControls.DiveTravelDistance(Vector3.right * 0.1f, Vector3.forward, false);
            Check("潜水优先时侧向弧线路程有效", Mathf.Abs(curved - 0.1f) < 1e-4f && surface < 1e-4f,
                $"dive {curved:F3} m, surface {surface:F3} m");

            var settings = new DiveSettings();
            var guide = new DivePath();
            const float floor = 1.25f, ahead = 0.24f, dt = 0.02f;
            guide.Step(settings, true, false, 0.04f, 0f, floor, dt);
            float before = guide.Depth, weight = guide.Weight;
            float predicted = guide.Height(ahead);
            bool immutable = guide.Depth == before && guide.Weight == weight && guide.DivingOrSurfacing;
            guide.Step(settings, true, false, ahead, 0f, floor, dt);
            Check("穿过潜水波峰的预览与实走共用曲率规则", immutable && Mathf.Abs(guide.Height(0f) - predicted) < 1e-4f,
                $"preview {predicted:F4} m, travelled {guide.Height(0f):F4} m, immutable {immutable}");
            for (int i = 0; i < 160; i++) guide.Step(settings, true, true, 0.03f, 0f, floor, dt);
            float maxDepth = floor - settings.floorClearance;
            float future = -guide.Height(ahead);
            Check("持续下潜时预览在底部减平", guide.Depth > settings.depth && guide.Depth < maxDepth + 0.012f
                && Mathf.Abs(future - guide.Depth) < 0.005f, $"depth {guide.Depth:F3} m, future {future:F3} m, limit {maxDepth:F3} m");
            guide.Join(-0.62f, 0.15f);
            Check("水下接回深度曲线不等于重新入水", guide.Under && !guide.DivingOrSurfacing && guide.Depth == 0.62f
                && guide.Height(0.02f) > guide.Height(0f), $"exit depth {guide.Depth:F3} m, 2 cm ahead {guide.Height(0.02f):F3} m");

            // A guide that looks smooth in angle can still outrun the heave
            // controller on steep descents. Exercise both directions at pace.
            const float pace = .88f, bend = .34f;
            foreach (int release in new[] { 7, 180 })
            {
                var path = new DivePath();
                int kicks = 0;
                float lastRate = 0f, peakAccel = 0f, deepest = 0f;
                for (int i = 0; i < release + 180; ++i)
                {
                    if (path.Step(settings, i < release, false, pace * dt, 0f, floor, dt, minBend: bend)) kicks++;
                    peakAccel = Mathf.Max(peakAccel, Mathf.Abs(path.ClimbRate - lastRate) / dt);
                    lastRate = path.ClimbRate;
                    deepest = Mathf.Max(deepest, path.Depth);
                }
                bool cancelled = release == 7;
                Check(cancelled ? "过峰前取消潜水保持连续" : "冲刺下潜在目标深度收坡并平顺上浮",
                    !path.Under && Mathf.Abs(path.Depth) < 1e-4f && peakAccel <= pace * pace / bend + .02f
                    && Mathf.Abs(deepest - (cancelled ? 0f : settings.depth)) < .001f && kicks == (cancelled ? 0 : 1),
                    $"peak {peakAccel:F3} m/s², deepest {deepest:F4} m, kicks {kicks}, under {path.Under}");
            }

            float free = TailRudder.RudderRate(-120f, 35f, false);
            float tracked = TailRudder.RudderRate(-120f, 35f, true);
            Check("升潜转向纠偏反号不抽动尾巴", Mathf.Abs(free + 120f) < 1e-4f && Mathf.Abs(tracked - 35f) < 1e-4f,
                $"free {free:F1} deg/s, tracked {tracked:F1} deg/s");

            float right = PostureFlipSync.TurnBank(20f, 1.5f, 2f, true);
            float left = PostureFlipSync.TurnBank(20f, -1.5f, 2f, true);
            float ordinary = PostureFlipSync.TurnBank(20f, -1.5f, 2f, false);
            Check("大转弯roll随曲率换边且不叠加raw bank",
                right < -15f && left > 15f && Mathf.Abs(right + left) < 1e-4f && Mathf.Abs(ordinary + 20f) < 1e-4f,
                $"curve right/left {right:F1}/{left:F1}°, ordinary {ordinary:F1}°");

            lines.Insert(0, $"# dive priority self-test {System.DateTime.Now:yyyy-MM-dd HH:mm:ss}: {lines.Count - failed}/{lines.Count} pass");
            Directory.CreateDirectory("Logs");
            File.WriteAllLines(Path.Combine("Logs", "DivePriority_SelfTest.txt"), lines);
            Debug.Log($"[DivePrioritySelfTest] {lines.Count - 1 - failed}/{lines.Count - 1} pass, see Logs/DivePriority_SelfTest.txt");
            if (Application.isBatchMode) EditorApplication.Exit(failed == 0 ? 0 : 1);
        }
    }
}
