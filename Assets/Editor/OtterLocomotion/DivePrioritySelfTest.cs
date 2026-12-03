using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace OtterLocomotion.EditorTools
{
    /// <summary>Checks that steering replans a dive without stopping it, and that underwater steering changes oars without overlapping them.</summary>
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

            MethodInfo travel = typeof(OtterControls).GetMethod("DiveTravelDistance", BindingFlags.Public | BindingFlags.Static);
            Check("转弯位移继续推进潜水曲线", travel != null, travel == null ? "DiveTravelDistance is missing" : "distance rule is available");
            if (travel != null)
            {
                float curved = (float)travel.Invoke(null, new object[] { Vector3.right * 0.1f, Vector3.forward, true });
                float surface = (float)travel.Invoke(null, new object[] { Vector3.right * 0.1f, Vector3.forward, false });
                Check("潜水优先时侧向弧线路程有效", Mathf.Abs(curved - 0.1f) < 1e-4f && surface < 1e-4f,
                    $"dive {curved:F3} m, surface {surface:F3} m");
            }

            MethodInfo handoff = typeof(LimbStrokeAnimator).GetMethod("NextUnderwaterPaddleSide", BindingFlags.Public | BindingFlags.Static);
            Check("水下转向前掌使用互斥换边", handoff != null, handoff == null ? "NextUnderwaterPaddleSide is missing" : "handoff rule is available");
            if (handoff != null)
            {
                int release = Call(handoff, -1, 1, 0.8f, 0f);
                int wait = Call(handoff, 0, 1, 0.2f, 0f);
                int noOverlap = Call(handoff, 1, 1, 0.2f, 0f);
                int take = Call(handoff, 0, 1, 0.04f, 0f);
                Check("旧桨收回后新桨才启动", release == 0 && wait == 0 && noOverlap == 0 && take == 1,
                    $"release {release}, wait {wait}, no-overlap {noOverlap}, take {take}");
            }

            lines.Insert(0, $"# dive priority self-test {System.DateTime.Now:yyyy-MM-dd HH:mm:ss}: {lines.Count - failed}/{lines.Count} pass");
            Directory.CreateDirectory("Logs");
            File.WriteAllLines(Path.Combine("Logs", "DivePriority_SelfTest.txt"), lines);
            Debug.Log($"[DivePrioritySelfTest] {lines.Count - 1 - failed}/{lines.Count - 1} pass, see Logs/DivePriority_SelfTest.txt");
            if (Application.isBatchMode) EditorApplication.Exit(failed == 0 ? 0 : 1);
        }

        static int Call(MethodInfo method, int active, int wanted, float left, float right) =>
            (int)method.Invoke(null, new object[] { active, wanted, left, right });
    }
}
