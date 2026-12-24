using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace OtterLocomotion.EditorTools
{
    // Optional skinning matrix snapshots for Blender pose reviews during play mode tests.
    [InitializeOnLoad]
    static class OtterSkinReview
    {
        static readonly string destination;
        static readonly bool pictures;
        static readonly int frameInterval;
        static int previous = -1;
        static Mesh counted;
        static void RecordMesh(SkinnedMeshRenderer skin)
        {
            var mesh = skin.sharedMesh;
            if (counted == mesh) return;
            counted = mesh;
            long indices = 0;
            for (int i = 0; i < mesh.subMeshCount; i++) indices += mesh.GetIndexCount(i);
            int stride = 0;
            for (int i = 0; i < mesh.vertexBufferCount; i++) stride += mesh.GetVertexBufferStride(i);
            // Raw imported streams only. Excludes blend shape data and skinned output.
            var row = $"{mesh.name},{mesh.vertexCount},{indices / 3},{stride},{(long)mesh.vertexCount * stride},"
                + $"{indices * (mesh.indexFormat == UnityEngine.Rendering.IndexFormat.UInt16 ? 2 : 4)},"
                + $"{mesh.subMeshCount},{skin.sharedMaterials.Length},{skin.bones.Length},{mesh.blendShapeCount}";
            File.WriteAllText(Path.Combine(destination, "mesh.csv"),
                "name,vertices,triangles,stride,vertexBytes,indexBytes,submeshes,materials,bones,blendShapes\n" + row + "\n");
            Debug.Log("[OtterSkinReview] " + row);
        }
        static OtterSkinReview()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-otterPoseDir");
            if (i < 0 || i + 1 >= args.Length) return;
            destination = Path.Combine("Library", "OtterSkinReview", Path.GetFileName(args[i + 1]));
            pictures = args.Contains("-otterPictures");
            frameInterval = args.Contains("-otterEveryFrame") ? 1 : 5;
            Directory.CreateDirectory(destination);
            EditorApplication.update += Capture;
        }
        static void Capture()
        {
            if (!EditorApplication.isPlaying || Time.frameCount == previous || Time.frameCount % frameInterval != 0) return;
            var controls = UnityEngine.Object.FindFirstObjectByType<OtterControls>();
            if (controls == null || controls.Gears == null) return;
            var skin = controls.GetComponentsInChildren<SkinnedMeshRenderer>().FirstOrDefault(m => m.enabled);
            if (!skin || !skin.sharedMesh) return;
            RecordMesh(skin);
            previous = Time.frameCount;
            if (pictures && (previous == 75 || previous == 100 || previous == 180 ||
                previous == 220 || previous == 300 || previous == 345 || previous == 425))
                Picture(skin, controls.transform, previous);
            SavePose(controls, skin, Path.Combine(destination, $"{previous:0000}-{controls.Gears.Gait}.txt"));
        }

        public static void SavePose(OtterControls controls, SkinnedMeshRenderer skin, string path)
        {
            var bones = skin.bones;
            var bind = skin.sharedMesh.bindposes;
            using var file = new StreamWriter(path);
            var root = controls.transform.worldToLocalMatrix;
            void Write(string label, Matrix4x4 value)
            {
                file.Write(label);
                for (int j = 0; j < 16; j++) file.Write(" " + value[j].ToString("R", System.Globalization.CultureInfo.InvariantCulture));
                file.WriteLine();
            }
            Write("skin", root * skin.transform.localToWorldMatrix);
            for (int k = 0; k < skin.sharedMesh.blendShapeCount; k++)
            {
                string name = skin.sharedMesh.GetBlendShapeName(k);
                var shape = Matrix4x4.identity;
                shape.m00 = skin.GetBlendShapeWeight(k) * .01f;
                Write("shape_" + name.Substring(name.LastIndexOf('.') + 1), shape);
            }
            for (int i = 0; i < bones.Length; i++)
            {
                if (bones[i] == null) continue;
                Write(bones[i].name, root * bones[i].localToWorldMatrix * bind[i]);
                Write("bind_" + bones[i].name, bind[i].inverse);
            }
        }

        static void Picture(SkinnedMeshRenderer skin, Transform body, int frame)
        {
            int layer = skin.gameObject.layer;
            var go = new GameObject("Skin review") { hideFlags = HideFlags.HideAndDontSave };
            var cam = go.AddComponent<Camera>();
            var baked = new Mesh();
            var target = RenderTexture.GetTemporary(880, 1024, 24);
            var before = RenderTexture.active;
            var tex = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            var key = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None)
                .FirstOrDefault(l => l.enabled && l.type == LightType.Directional);
            Quaternion rotation = key ? key.transform.rotation : Quaternion.identity;
            float intensity = key ? key.intensity : 0;
            var probe = RenderSettings.ambientProbe;
            try
            {
                skin.BakeMesh(baked);
                var center = skin.transform.TransformPoint(baked.bounds.center);
                skin.gameObject.layer = 31;
                cam.cullingMask = 1 << 31;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(.69f,.83f,.84f);
                cam.orthographic = true;
                cam.orthographicSize = .34f;
                cam.nearClipPlane = .01f;
                cam.targetTexture = target;
                var up = body.forward;
                var chest = skin.bones.First(b => b.name == "spine_03.x");
                var from = chest.forward;
                if (destination.EndsWith("Idle") || destination.EndsWith("DolphinBack")) from = Vector3.up;
                else up = chest.up;
                if (frame == 180 || frame == 300) from += .55f * body.right - .25f * up;
                cam.transform.SetPositionAndRotation(center + from.normalized, Quaternion.LookRotation(-from, up));
                if (key)
                {
                    key.transform.rotation = cam.transform.rotation * Quaternion.Euler(24f, 28f, 0f);
                    key.intensity = 1.05f;
                }
                var ambient = new UnityEngine.Rendering.SphericalHarmonicsL2();
                ambient.AddAmbientLight(new Color(.4f,.39f,.38f));
                RenderSettings.ambientProbe = ambient;
                cam.Render();
                RenderTexture.active = target;
                tex.ReadPixels(new Rect(0,0,target.width,target.height),0,0);
                tex.Apply();
                File.WriteAllBytes(Path.Combine(destination, $"unity-{frame}.png"),tex.EncodeToPNG());
                from = (destination.EndsWith("Idle") || destination.EndsWith("DolphinBack"))
                    ? body.right - .82f * body.forward + .62f * Vector3.up : body.right;
                cam.orthographicSize = .41f;
                cam.transform.SetPositionAndRotation(center + from.normalized, Quaternion.LookRotation(-from, Vector3.up));
                if (key) key.transform.rotation = cam.transform.rotation * Quaternion.Euler(30f, 27f, 0f);
                cam.Render();
                RenderTexture.active = target;
                tex.ReadPixels(new Rect(0,0,target.width,target.height),0,0);
                tex.Apply();
                File.WriteAllBytes(Path.Combine(destination, $"side-{frame}.png"),tex.EncodeToPNG());
                if (frame == 100 && destination.EndsWith("Idle"))
                {
                    // The presentation camera in pearl_review.py uses the
                    // same body-local axis and framing, in Blender coordinates.
                    var face = body.TransformPoint(new Vector3(-.004f, .249f, .156f));
                    from = body.TransformDirection(new Vector3(-.94f, .62f, -.88f));
                    cam.orthographicSize = .126f;
                    cam.transform.SetPositionAndRotation(face + from.normalized, Quaternion.LookRotation(-from, body.up));
                    if (key) key.transform.rotation = cam.transform.rotation * Quaternion.Euler(34f, -24f, 0f);
                    cam.Render();
                    RenderTexture.active = target;
                    tex.ReadPixels(new Rect(0,0,target.width,target.height),0,0);
                    tex.Apply();
                    File.WriteAllBytes(Path.Combine(destination, $"portrait-{frame}.png"),tex.EncodeToPNG());
                }
            }
            finally
            {
                if (key)
                {
                    key.transform.rotation = rotation;
                    key.intensity = intensity;
                }
                RenderSettings.ambientProbe = probe;
                skin.gameObject.layer = layer;
                RenderTexture.active = before;
                cam.targetTexture = null;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.DestroyImmediate(tex);
                UnityEngine.Object.DestroyImmediate(baked);
                UnityEngine.Object.DestroyImmediate(go);
            }
        }
    }
}
