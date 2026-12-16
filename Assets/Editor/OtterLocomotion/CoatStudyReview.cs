using System;
using System.IO;
using System.Linq;
using System.Globalization;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace OtterLocomotion.EditorTools
{
    public static class CoatStudyReview
    {
        const string Folder = "Assets/ArtResource/Otter/CoatStudy/";
        const string MaterialFile = Folder + "PaperCoat.mat";
        static SkinnedMeshRenderer Model => AssetDatabase.LoadAssetAtPath<GameObject>(Folder+"CoatStudy.fbx")
            .GetComponentInChildren<SkinnedMeshRenderer>(true);

        // A one-session preview, discarded on leaving play mode.
        [MenuItem("Tools/Otter/Try Paper Coat (Play Mode)", true)]
        static bool CanTry() => EditorApplication.isPlaying && !Object.FindFirstObjectByType<CoatMotion>();

        [MenuItem("Tools/Otter/Try Paper Coat (Play Mode)")]
        static void Try()
        {
            var brain = Object.FindFirstObjectByType<OtterLocomotionBrain>();
            if (!brain) throw new InvalidOperationException("Enter play mode in OtterDemo first.");
            var target = brain.GetComponentsInChildren<SkinnedMeshRenderer>().First(x => x.enabled);
            var model = Model;
            var ordered = Remap(target, model);
            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialFile);
            if (!material) throw new InvalidOperationException("Missing PaperCoat material.");
            var weights = Enumerable.Range(0,target.sharedMesh.blendShapeCount)
                .Select(target.GetBlendShapeWeight).ToArray();
            target.sharedMesh = model.sharedMesh;
            for (int k=0;k<weights.Length;k++) target.SetBlendShapeWeight(k,weights[k]);
            target.bones = ordered;
            target.sharedMaterial = material;
            target.gameObject.AddComponent<CoatMotion>().Bind(target,brain);
        }

        static Transform[] Remap(SkinnedMeshRenderer target, SkinnedMeshRenderer model)
        {
            var bones = target.bones.ToDictionary(b => b.name);
            if (target.sharedMesh.blendShapeCount+2 != model.sharedMesh.blendShapeCount
                || model.sharedMesh.GetBlendShapeIndex(CoatMotion.Bib)<0
                || model.sharedMesh.GetBlendShapeIndex(CoatMotion.Mantle)<0)
                throw new InvalidOperationException("Expected the smooth SeaOtter skin.");
            for (int k=0; k<target.sharedMesh.blendShapeCount; k++)
                if (target.sharedMesh.GetBlendShapeName(k)!=model.sharedMesh.GetBlendShapeName(k))
                    throw new InvalidOperationException("Chest fold order changed.");
            return model.bones.Select(b => bones[b.name]).ToArray();
        }

        // CPU replay for static study cards only. Runtime uses the original skinned renderer.
        static Mesh Pose(SkinnedMeshRenderer model, string clip, Vector2 lift)
        {
            string path = "ArtSource/SeaOtter/coat-study/"+clip+".txt";
            var matrices = File.ReadLines(path).Select(line=>line.Split(' ')).ToDictionary(cols=>cols[0],cols=>{
                Matrix4x4 matrix = default;
                for (int i=0; i<16; i++) matrix[i]=float.Parse(cols[i+1],CultureInfo.InvariantCulture);
                return matrix;
            });
            var source = model.sharedMesh;
            Vector3[] v=source.vertices, n=source.normals;
            var w=source.boneWeights;
            var m=model.bones.Select(b=>matrices[b.name]).ToArray();
            for (int k=0; k<source.blendShapeCount; k++)
            {
                var dv=new Vector3[v.Length];
                var dn=new Vector3[v.Length];
                var name=source.GetBlendShapeName(k);
                float amount=name==CoatMotion.Bib ? lift.x : name==CoatMotion.Mantle ? lift.y
                    : matrices["shape_"+name][0];
                source.GetBlendShapeFrameVertices(k,0,dv,dn,null);
                for(int j=0;j<v.Length;j++) {
                    v[j]+=amount*dv[j];
                    n[j]+=amount*dn[j];
                }
            }
            for(int j=0;j<v.Length;j++)
            {
                Vector3 p=Vector3.zero, a=Vector3.zero;
                void Add(int b,float t) {
                    if (t<=0) return;
                    p+=t*m[b].MultiplyPoint3x4(v[j]);
                    a+=t*m[b].MultiplyVector(n[j]);
                }
                Add(w[j].boneIndex0,w[j].weight0); Add(w[j].boneIndex1,w[j].weight1);
                Add(w[j].boneIndex2,w[j].weight2); Add(w[j].boneIndex3,w[j].weight3);
                v[j]=p; n[j]=a.normalized;
            }
            var mesh = new Mesh {vertices=v,normals=n,uv=source.uv,uv2=source.uv2,uv3=source.uv3,triangles=source.triangles};
            mesh.RecalculateBounds();
            return mesh;
        }

        static void CheckRelief(Mesh mesh)
        {
            var bib=new Vector3[mesh.vertexCount];
            var mantle=new Vector3[mesh.vertexCount];
            mesh.GetBlendShapeFrameVertices(mesh.GetBlendShapeIndex(CoatMotion.Bib),0,bib,null,null);
            mesh.GetBlendShapeFrameVertices(mesh.GetBlendShapeIndex(CoatMotion.Mantle),0,mantle,null,null);
            float peak=0;
            for(int i=0;i<mesh.vertexCount;i++)
                peak=Mathf.Max(peak,(bib[i]+mantle[i]).magnitude);
            if (!(peak>0) || CoatMotion.Lift(new Vector4(0,0,0,1))!=Vector2.one
                || CoatMotion.Lift(new Vector4(1,1,1,-1))!=Vector2.zero)
                throw new InvalidDataException("Check the imported coat keys and pressure range.");
            Debug.Log($"[Coat] Max combined delta in mesh units {peak:G6}");
        }

        // Batch-only. No scene writes, live animation or frame scans.
        public static void Render()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("Use Unity -batchmode.");
            const string output="ArtSource/SeaOtter/coat-study/";
            Directory.CreateDirectory(output);
            var shader=AssetDatabase.LoadAssetAtPath<Shader>(Folder+"PaperCoat.shader");
            if (!shader || ShaderUtil.ShaderHasError(shader)) throw new InvalidOperationException("PaperCoat shader failed to compile");
            var mat=AssetDatabase.LoadAssetAtPath<Material>(MaterialFile);
            if (!mat)
            {
                mat=new Material(shader);
                mat.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/ArtResource/Otter/SeaOtter/sea_otter_basecolor.jpg"));
                mat.SetTexture("_FurBasis",AssetDatabase.LoadAssetAtPath<Texture2D>(Folder+"CoatBasis.png"));
                AssetDatabase.CreateAsset(mat,MaterialFile);
            }
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var model=Model;
            var baseSkin=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/ArtResource/Otter/SeaOtter/sea_otter.fbx")
                .GetComponentInChildren<SkinnedMeshRenderer>(true);
            Remap(baseSkin, model);
            var src=model.sharedMesh;
            CheckRelief(src);
            Debug.Log($"[Coat] {src.vertexCount} vertices, {src.triangles.Length/3} tris, {src.uv2.Length} coat UVs, {src.uv3.Length} masks, {model.bones.Length} bones, {src.blendShapeCount} shapes");
            if (src.uv2.Length!=src.vertexCount || src.uv3.Length!=src.vertexCount || src.triangles.Length!=7996*3) throw new InvalidDataException();
            var cam=new GameObject("Camera").AddComponent<Camera>();
            cam.clearFlags=CameraClearFlags.SolidColor;
            cam.backgroundColor=new Color(.73f,.855f,.867f);
            cam.orthographic=true;
            cam.nearClipPlane=.01f;
            var sun=new GameObject("Key").AddComponent<Light>();
            sun.type=LightType.Directional;
            sun.intensity=1;
            var mesh=new GameObject("Study").AddComponent<MeshFilter>();
            var mr=mesh.gameObject.AddComponent<MeshRenderer>();
            var material=new Material(mat);
            mr.sharedMaterial=material;
            var target=RenderTexture.GetTemporary(1200,760,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Default,4);
            var tex=new Texture2D(1200,760,TextureFormat.RGB24,false);
            cam.targetTexture=target;
            Vector3 centre=default;
            void Shot(string name,string pose,Vector3 from,Vector4 flow,float roll=0,bool bare=false,
                float sweep=1,bool flat=false,bool reframe=false)
            {
                var lift=flat || bare ? Vector2.zero : CoatMotion.Lift(flow);
                mesh.sharedMesh=Pose(model,pose,lift);
                if (reframe) centre=mesh.sharedMesh.bounds.center;
                cam.orthographicSize=.219f;
                cam.transform.SetPositionAndRotation(centre+from.normalized,Quaternion.LookRotation(-from,Vector3.up));
                sun.transform.rotation=cam.transform.rotation*Quaternion.Euler(37,-29,0);
                material.SetVector("_Flow",flow);
                material.SetVector("_Drift",new Vector4(roll,roll*.85f,roll*.52f,sweep));
                material.SetFloat("_Mark",bare ? 0 : mat.GetFloat("_Mark"));
                material.SetFloat("_Sheen",bare ? 0 : mat.GetFloat("_Sheen"));
                cam.Render();
                RenderTexture.active=target;
                tex.ReadPixels(new Rect(0,0,1200,760),0,0);
                tex.Apply();
                File.WriteAllBytes(output+name+".png",tex.EncodeToPNG());
                RenderTexture.active=null;
                Object.DestroyImmediate(mesh.sharedMesh);
            }
            var front=new Vector3(-.97f,.72f,-.87f);
            var dry=new Vector4(.04f,.05f,.08f,.96f);
            Shot("plain","rest",front,dry,bare:true,reframe:true);
            Shot("painted","rest",front,dry,flat:true);
            Shot("quiet","rest",front,dry);
            var side=new Vector3(-1,.53f,.45f);
            var cruise=new Vector4(.31f,.26f,.20f,.35f);
            Shot("painted-cruise","prone",side,cruise,-.53f,flat:true,reframe:true);
            Shot("cruise","prone",side,cruise,-.53f);
            Shot("sleek","prone",side,new Vector4(1,.95f,.73f,-.85f),sweep:.55f);
            cam.targetTexture=null;
            RenderTexture.ReleaseTemporary(target);
            if (ShaderUtil.ShaderHasError(shader)) throw new InvalidOperationException("Shader error");
            Debug.Log("[Coat] Static study complete");
        }
    }
}
