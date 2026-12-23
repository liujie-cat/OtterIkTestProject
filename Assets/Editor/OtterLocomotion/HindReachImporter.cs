using UnityEditor;
using UnityEngine;

namespace OtterLocomotion.EditorTools
{
    // The base mesh and paper coat share a skeleton and bind-space axes.
    // Bake pose correctives once here, without editing the FBX or its vertex order.
    sealed class HindReachImporter : AssetPostprocessor
    {
        public override uint GetVersion() => 3;

        void OnPostprocessModel(GameObject model)
        {
            if (assetPath != "Assets/ArtResource/Otter/SeaOtter/sea_otter.fbx" &&
                assetPath != "Assets/ArtResource/Otter/CoatStudy/CoatStudy.fbx") return;
            foreach (var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!skin.sharedMesh) continue;
                AddHindLeg(skin, ".l", "L");
                AddHindLeg(skin, ".r", "R");
                AddThroat(skin);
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

        // Mirrored ring centres (mm) and fractional expansion when the knee folds.
        // Same stations as Profile. Keep the pelvis, ankle and web pinned.
        static readonly Vector4[] Rings =
        {
            new Vector4(68f, 108f, -84f, 0f),
            new Vector4(74f, 100f, -81f, .02f),
            new Vector4(78f, 88f, -79f, .07f),
            new Vector4(81f, 72f, -87f, .14f),
            new Vector4(81f, 63f, -103f, .20f),
            new Vector4(78f, 61f, -123f, .24f),
            new Vector4(74f, 65f, -140f, .15f),
            new Vector4(70f, 68f, -156f, 0f)
        };

        static void AddHindLeg(SkinnedMeshRenderer skin, string suffix, string side)
        {
            var mesh = skin.sharedMesh;
            var bones = skin.bones;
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
            var reach = new Vector3[vertices.Length];
            var fold = new Vector3[vertices.Length];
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
                    float t = Mathf.InverseLerp(a.x, b.x, station);
                    float sign = Mathf.Sign(vertices[i].x);
                    Vector4 offset = Vector4.Lerp(a, b, t);
                    reach[i] = .001f * new Vector3(sign * offset.y, offset.z, -offset.w);
                    Vector4 ring = Vector4.Lerp(Rings[j - 1], Rings[j], t);
                    Vector3 centre = .001f * new Vector3(sign * ring.x, ring.y, ring.z);
                    fold[i] = (vertices[i] - centre) * ring.w;
                    break;
                }
            }
            AddFrame(mesh, "HindReach" + side, reach);
            AddFrame(mesh, "HindFold" + side, fold);
        }

        // Underside profile sculpted for the closed neck. Each row gives the
        // noseward station, ventral surface height and two bind-space offsets
        // (height, noseward) in mm. Slide skin along the arc as it fills out.
        // The paper coat has extra chest loops and different shoulder weights.
        // Match the same curve in pose space on both meshes at the root.
        static readonly Vector4[] PaperRoot =
        {
            new Vector4(83f, 66f, 0f, 0f),
            new Vector4(104f, 70f, -4f, -9f),
            new Vector4(124f, 74f, -11f, -17f),
            new Vector4(136f, 78f, -19f, -9f),
            new Vector4(146f, 81f, -27f, 2f),
            new Vector4(154f, 87f, -27f, 20f),
            new Vector4(165f, 95f, -25f, 32f),
            new Vector4(178f, 103f, -22f, 34f),
            new Vector4(188f, 111f, -24f, 33f)
        };

        static readonly Vector4[] BodyRoot =
        {
            new Vector4(83f, 65f, 0f, 0f),
            new Vector4(104f, 68f, -3f, -7f),
            new Vector4(124f, 73f, -7f, -24f),
            new Vector4(148f, 81f, -21f, -1f),
            new Vector4(152f, 80f, -14f, -1f),
            new Vector4(154f, 88f, -12f, 32f),
            new Vector4(162f, 91f, -22f, 23f),
            new Vector4(180f, 104f, -16f, 34f),
            new Vector4(188f, 111f, -24f, 33f)
        };

        static readonly Vector4[] Throat =
        {
            new Vector4(188f, 111f, -24f, 33f),
            new Vector4(197f, 117f, -30f, 33f),
            new Vector4(211f, 122f, -33f, 32f),
            new Vector4(223f, 122f, -28f, 32f),
            new Vector4(238f, 122f, -17f, 29f),
            new Vector4(245f, 122f, -11f, 26f),
            new Vector4(253f, 122f, -5f, 22f),
            new Vector4(263f, 122f, -3f, 14f),
            new Vector4(273f, 122f, -1f, 6f),
            new Vector4(286f, 123f, 0f, 0f)
        };

        static void AddThroat(SkinnedMeshRenderer skin)
        {
            var mesh = skin.sharedMesh;
            var vertices = mesh.vertices;
            var weights = mesh.boneWeights;
            var bones = skin.bones;
            var delta = new Vector3[vertices.Length];
            var root = mesh.GetBlendShapeIndex(CoatMotion.Bib) >= 0 ? PaperRoot : BodyRoot;
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 p = vertices[i] * 1000f;
                var profile = p.z < Throat[0].x ? root : Throat;
                if (p.z < profile[0].x || p.z > profile[profile.Length - 1].x) continue;
                var bone = bones[weights[i].boneIndex0];
                if (!bone || !(bone.name == "head.x" || bone.name == "neck.x" ||
                    bone.name == "c_subneck_1.x" || bone.name == "spine_03.x" || bone.name == "spine_02.x")) continue;
                for (int j = 1; j < profile.Length; j++)
                {
                    Vector4 a = profile[j - 1], b = profile[j];
                    if (p.z > b.x) continue;
                    Vector4 row = Vector4.Lerp(a, b, Mathf.InverseLerp(a.x, b.x, p.z));
                    float ventral = Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(1f, 47f, p.y - row.y));
                    float width = Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(12f, 67f, Mathf.Abs(p.x)));
                    delta[i] = .001f * width * ventral * new Vector3(-p.x * row.z * .006f, row.z, row.w);
                    break;
                }
            }
            AddFrame(mesh, "ThroatFold", delta);
        }

        static void AddFrame(Mesh mesh, string name, Vector3[] delta)
        {
            if (mesh.GetBlendShapeIndex(name) >= 0) return;
            var vertices = mesh.vertices;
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
