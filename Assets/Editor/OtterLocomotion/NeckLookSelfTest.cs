using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace OtterLocomotion.EditorTools
{
    /// <summary>Checks the handoff from pointer look to the continuously replanned three-dimensional swim path.</summary>
    static class NeckLookSelfTest
    {
        [MenuItem("Tools/Otter Locomotion/Self-Test Neck Look")]
        public static void Run()
        {
            var lines = new List<string>();
            int failed = 0;
            void Check(string name, bool ok, string detail)
            {
                lines.Add($"{(ok ? "PASS" : "FAIL")}  {name}: {detail}");
                if (!ok) failed++;
            }

            MethodInfo blend = typeof(NeckLook).GetMethod("BlendPathLook", BindingFlags.Public | BindingFlags.Static);
            Check("潜水观察使用姿态切换管线", blend != null, blend == null ? "BlendPathLook is missing" : "blend is available");
            if (blend != null)
            {
                Vector3 pointer = new Vector3(1f, 0f, 1f).normalized;
                Vector3 way = new Vector3(0f, -1f, 1f).normalized;
                Vector3 from = Call(blend, pointer, way, 0f);
                Vector3 midway = Call(blend, pointer, way, 0.5f);
                Vector3 to = Call(blend, pointer, way, 1f);
                Check("切换起点保持潜水前观察方向", Vector3.Angle(from, pointer) < 0.01f,
                    $"error {Vector3.Angle(from, pointer):F3}°");
                Check("切换中同时响应输入与三维下潜路径", midway.x > 0.2f && midway.y < -0.2f,
                    $"direction ({midway.x:F3}, {midway.y:F3}, {midway.z:F3})");
                Check("切换终点沿水下路径姿态", Vector3.Angle(to, way) < 0.01f,
                    $"error {Vector3.Angle(to, way):F3}°");
            }

            lines.Insert(0, $"# neck look self-test {System.DateTime.Now:yyyy-MM-dd HH:mm:ss}: {lines.Count - failed}/{lines.Count} pass");
            Directory.CreateDirectory("Logs");
            File.WriteAllLines(Path.Combine("Logs", "NeckLook_SelfTest.txt"), lines);
            Debug.Log($"[NeckLookSelfTest] {lines.Count - 1 - failed}/{lines.Count - 1} pass, see Logs/NeckLook_SelfTest.txt");
            if (Application.isBatchMode) EditorApplication.Exit(failed == 0 ? 0 : 1);
        }

        static Vector3 Call(MethodInfo blend, Vector3 pointer, Vector3 way, float weight) =>
            (Vector3)blend.Invoke(null, new object[] { pointer, way, weight });
    }
}
