using UnityEditor;
using UnityEngine;

namespace OtterLocomotion.EditorTools
{
    // The haunch is bound partly to the pelvis so it stays round when folded.
    // Sculpt the missing extension on the two shared skins at import, leaving
    // the FBX bind pose, vertex order, coat channels and joint lengths intact.
    sealed class HindReachImporter : AssetPostprocessor
    {
        void OnPostprocessModel(GameObject model)
        {
            if (assetPath != "Assets/ArtResource/Otter/SeaOtter/sea_otter.fbx" &&
                assetPath != "Assets/ArtResource/Otter/CoatStudy/CoatStudy.fbx") return;
            foreach (var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                AddReach(skin, ".l", "HindReachL");
                AddReach(skin, ".r", "HindReachR");
            }
        }

        // Stations along the haunch, shin and hock in the swimming skin.
        // Each row gives the mean joint index (pelvis excluded), then the
        // outward, dorsal and tailward correction in millimetres.
        static readonly Vector4[] Profile =
        {
            new Vector4(.25f, 0f, 0f, 0f),
            new Vector4(.33f, 0f, 1.5f, 3f),
            new Vector4(.47f, 1f, 5f, 6f),
            new Vector4(.74f, 2f, 12f, 10f),
            new Vector4(1.03f, 3f, 18f, 10f),
            new Vector4(1.70f, 2f, 11f, 6f),
            new Vector4(2.03f, 1f, 4f, 3f),
            new Vector4(2.62f, 0f, 0f, 0f)
        };

        static void AddReach(SkinnedMeshRenderer skin, string suffix, string name)
        {
            var mesh = skin.sharedMesh;
            var bones = skin.bones;
            if (!mesh || mesh.GetBlendShapeIndex(name) >= 0) return;
            string[] chain = { "c_thigh_b", "thigh_stretch", "leg_stretch", "foot", "toes_01" };
            var index = new int[bones.Length];
            for (int j = 0; j < chain.Length; j++)
            {
                int id = System.Array.FindIndex(bones, b => b && b.name == chain[j] + suffix);
                if (id < 0) return;
                index[id] = j + 1;
            }
            var vertices = mesh.vertices;
            var weights = mesh.boneWeights;
            var delta = new Vector3[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                float sum = 0f, station = 0f;
                void Include(int bone, float weight)
                {
                    if (index[bone] == 0) return;
                    sum += weight;
                    station += (index[bone] - 1) * weight;
                }
                var w = weights[i];
                Include(w.boneIndex0, w.weight0);
                Include(w.boneIndex1, w.weight1);
                Include(w.boneIndex2, w.weight2);
                Include(w.boneIndex3, w.weight3);
                if (sum <= .30f) continue;
                station /= sum;
                for (int j = 1; j < Profile.Length; j++)
                {
                    Vector4 a = Profile[j - 1], b = Profile[j];
                    if (station > b.x) continue;
                    Vector4 offset = Vector4.Lerp(a, b, Mathf.InverseLerp(a.x, b.x, station));
                    delta[i] = .001f * new Vector3(Mathf.Sign(vertices[i].x) * offset.y, offset.z, -offset.w);
                    break;
                }
            }
            // Rotate the custom smoothed normals by the local change of surface.
            var triangles = mesh.triangles;
            var before = FaceNormals(vertices, triangles);
            for (int i = 0; i < vertices.Length; i++) vertices[i] += delta[i];
            var after = FaceNormals(vertices, triangles);
            var normals = mesh.normals;
            var dn = new Vector3[vertices.Length];
            for (int i = 0; i < normals.Length; i++)
                if (before[i].sqrMagnitude > 0f && after[i].sqrMagnitude > 0f)
                    dn[i] = Quaternion.FromToRotation(before[i].normalized, after[i].normalized) * normals[i] - normals[i];
            mesh.AddBlendShapeFrame(name, 100f, delta, dn, null);
        }

        static Vector3[] FaceNormals(Vector3[] points, int[] indices)
        {
            var result = new Vector3[points.Length];
            for (int i = 0; i < indices.Length; i += 3)
            {
                int a = indices[i], b = indices[i + 1], c = indices[i + 2];
                Vector3 face = Vector3.Cross(points[b] - points[a], points[c] - points[a]);
                result[a] += face;
                result[b] += face;
                result[c] += face;
            }
            return result;
        }
    }
}
