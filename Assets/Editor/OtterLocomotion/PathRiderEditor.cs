using UnityEditor;
using UnityEngine;

namespace OtterLocomotion.EditorTools
{
    [CustomEditor(typeof(PathRider))]
    [CanEditMultipleObjects]
    sealed class PathRiderEditor : Editor
    {
        public override bool RequiresConstantRepaint() => Application.isPlaying;

        public override void OnInspectorGUI()
        {
            var rider = (PathRider)target;
            if (Application.isPlaying && targets.Length == 1 && rider.isActiveAndEnabled
                && rider.rigTurn != null && rider.rigTurn.mode != RigTurnMode.Off)
            {
                EditorGUILayout.LabelField("Rig curvature  ·  " + rider.rigTurn.mode, EditorStyles.boldLabel);
                var bend = rider.SuggestedBend;
                var nodes = rider.composer?.decoupler?.shadowNodes;
                if (bend.Valid && nodes != null && nodes.Count > Mathf.Max(bend.leftJoint, bend.rightJoint))
                {
                    DrawLimit("Left", bend.limit.x, bend.leftJoint);
                    DrawLimit("Right", bend.limit.y, bend.rightJoint);
                    if (bend.diveLimit > 0f && bend.rollLimit > 0f)
                        EditorGUILayout.LabelField("Dive / roll", $"{1f / bend.diveLimit:F3} m    /    {1f / bend.rollLimit:F3} m");
                    for (int i = 1; i < nodes.Count - 1; i++)
                    {
                        // Resolve lateral swing in the local rest frame. Exclude pure axial roll.
                        float sine = nodes[i].InverseTransformDirection(nodes[i + 1].forward).x;
                        float yaw = Mathf.Asin(Mathf.Clamp(sine, -1f, 1f)) * Mathf.Rad2Deg;
                        EditorGUILayout.LabelField($"J{i}  {nodes[i].name}", $"Lateral swing  {yaw:+0.0;-0.0;0}°");
                    }
                    EditorGUILayout.Space();
                }
                else EditorGUILayout.HelpBox("Using original steering. Check the joint count, angles and rig lengths.", MessageType.Info);
            }
            DrawDefaultInspector();
        }

        static void DrawLimit(string side, float k, int joint)
        {
            string radius = k > 0f ? $"{1f / k:F3} m" : "straight";
            EditorGUILayout.LabelField($"{side}  ·  J{joint}", $"{k:F2} /m    R ≥ {radius}");
        }
    }
}
