// Copy into Assets/Editor of an isolated checkout. Run with -batchmode -nographics
// -executeMethod SprintProbe.Run (without -quit). No scene changes are saved.
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using OtterLocomotion;

[InitializeOnLoad]
public static class SprintProbe
{
    const string Key = "Otter.SprintProbe";
    sealed class Keys : OtterControls.IInput
    {
        public bool Go { get; set; }
        public bool Back => false;
        public bool Dive => false;
        public Vector2 ScreenPosition { get; set; }
    }
    static SprintProbe()
    {
        EditorApplication.playModeStateChanged += state => {
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Key,false))
            {
                SessionState.SetBool(Key,false);
                Time.captureFramerate = 50;
                EditorApplication.update += Step;
            }
        };
    }
    public static void Run()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/OtterDemo.unity");
        SessionState.SetBool(Key,true);
        EditorApplication.EnterPlaymode();
    }

    static Keys keys;
    static OtterControls c;
    static SkinnedMeshRenderer skin;
    static Transform[] points;
    static int[] toeVerts, tailVerts;
    static int frame, last = -1;
    static float length;
    static WebThrust webs;
    static Mesh mesh;
    static StreamWriter file;
    static int[] Region(string name)
    {
        int i = Array.FindIndex(skin.bones,b => b.name == name);
        if (i < 0) throw new Exception("Missing " + name);
        return skin.sharedMesh.boneWeights.Select((w,n) => w.boneIndex0 == i ? n : -1).Where(n=>n>=0).ToArray();
    }

    static void Step()
    {
        if (!EditorApplication.isPlaying || last == Time.frameCount) return;
        last = Time.frameCount;
        try
        {
            if (keys == null)
            {
                c = UnityEngine.Object.FindFirstObjectByType<OtterControls>();
                if (!c || c.PointerCamera == null || c.Gears == null || Time.frameCount < 3) return;
                c.InputOverride = keys = new Keys();
                length = c.BodyLength;
                webs = c.GetComponent<WebThrust>();
                skin = c.GetComponentsInChildren<SkinnedMeshRenderer>().First(s => s.enabled);
                mesh = new Mesh();
                File.WriteAllLines("Library/sprint-bind.txt",skin.bones.Select((b,k)=> b.name+" "+
                    string.Join(" ",Enumerable.Range(0,16).Select(i=>skin.sharedMesh.bindposes[k][i]
                        .ToString("R",System.Globalization.CultureInfo.InvariantCulture)))));
                string[] names = {"head.x","spine_03.x","root.x","foot.l","toes_01.l","c_tail_04.x","foot_dupli_001.l"};
                points = names.Select(n=>skin.bones.First(b=>b.name==n)).ToArray();
                toeVerts = Region("toes_01.l");
                tailVerts = Region("c_tail_04.x");
                Debug.Log($"[SprintProbe] {skin.sharedMesh.name} vertices={skin.sharedMesh.vertexCount} toes={toeVerts.Length} tail={tailVerts.Length} length={length}");
                file = new StreamWriter("Library/sprint.csv");
                file.WriteLine("t,gait,gear,rootY,head,chest,hip,ankle,toe,tail,wrist,toeSkin,tailSkin,heading,rootX,rootZ,areaL,areaR,wetL,wetR,pushL,pushR");
            }
            float t = frame / 50f;
            keys.Go = frame >= 10 && frame < 14 || frame >= 38 && frame < 42 || frame >= 66 && frame < 70 || frame >= 125;
            keys.ScreenPosition = c.PointerCamera.WorldToScreenPoint(c.HeadPoint + c.transform.forward * (2 * length));
            skin.BakeMesh(mesh, false);
            var vertices = mesh.vertices;
            float Height(Vector3 pt) => (pt.y - c.transform.position.y) / length;
            float Avg(int[] indices) => indices.Length == 0 ? float.NaN :
                indices.Average(i => Height(skin.transform.TransformPoint(vertices[i])));
            string Val(float n) => n.ToString("G8", System.Globalization.CultureInfo.InvariantCulture);
            var root = c.transform.position / length;
            file.WriteLine(Val(t)+","+c.Gears.Gait+","+c.Gears.Gear+","+Val(root.y)+","+
                string.Join(",",points.Select(b=>Val(Height(b.position))))+","+Val(Avg(toeVerts))+","+Val(Avg(tailVerts))+","+
                Val(c.transform.eulerAngles.y)+","+Val(root.x)+","+Val(root.z)+","+
                Val(webs.Area(LimbId.HL))+","+Val(webs.Area(LimbId.HR))+","+Val(webs.Immersion(LimbId.HL))+","+
                Val(webs.Immersion(LimbId.HR))+","+Val(webs.Push(LimbId.HL))+","+Val(webs.Push(LimbId.HR)));
            if (++frame < 751) return;
            file.Dispose();
            bool good = c.Gears.Gait == Gait.Dolphin;
            Debug.Log($"[SprintProbe] frames={frame} final={c.Gears.Gait}");
            EditorApplication.update -= Step;
            EditorApplication.Exit(good ? 0 : 2);
        }
        catch(Exception e)
        {
            file?.Dispose();
            Debug.LogException(e);
            EditorApplication.update -= Step;
            EditorApplication.Exit(1);
        }
    }
}
