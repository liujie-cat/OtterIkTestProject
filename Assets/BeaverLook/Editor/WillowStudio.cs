using UnityEngine;
using UnityEditor;
using System.Linq;
using BeaverLook;

// Builds only local materials and a preview camera rig. The imported beaver
// remains the direct source of the final prefab variant.
internal static class WillowStudio
{
    static T Get<T>(string path)
        where T : Object => AssetDatabase.LoadAssetAtPath<T>(path);
    // Find connected UV islands on the imported body. The immutable per-vertex table
    // travels alongside the material, keeping the original FBX and skin untouched.
    static Texture2D Chart(SkinnedMeshRenderer body, Transform root)
    {
        var m = body.sharedMesh;
        var v = m.vertices.Select(p => root.InverseTransformPoint(body.transform.TransformPoint(p))).ToArray();
        var triangles = m.triangles;
        var ids = Enumerable.Range(0, v.Length).ToArray();
        int Find(int id)
        {
            while (id != ids[id])
                id = ids[id];
            return id;
        }

        for (int i = 0; i < triangles.Length; i += 3)
        {
            int a = Find(triangles[i]);
            ids[Find(triangles[i + 1])] = a;
            ids[Find(triangles[i + 2])] = a;
        }

        const int width = 128; // Matches the vertex lookup in WillowCoat.shader.
        var height = Mathf.NextPowerOfTwo((m.vertexCount + width - 1) / width);
        var pixels = new Color[width * height];
        foreach (var island in Enumerable.Range(0, v.Length).GroupBy(Find))
        {
            var box = new Bounds(v[island.First()], Vector3.zero);
            foreach (int i in island)
                box.Encapsulate(v[i]);
            var center = box.center;
            int part;
            if (center.z < -.51f)
                part = 6; // paddle
            else if (box.max.y < .09f)
                part = 7; // bare foot
            else if (box.size.z > .5f)
                part = 2; // back and chest
            else if (box.size.y > .24f)
                part = 3; // arms and legs
            else if (box.size.x > .15f)
                part = 1; // head
            else if (center.z < .33f)
                part = 4; // ear
            else if (center.y > .27f)
                part = 5; // eye
            else
                part = 8; // inner mouth
            foreach (int i in island)
                pixels[i] = new Color(v[i].x, v[i].y, v[i].z, part);
        }

        var table = new Texture2D(width, height, TextureFormat.RGBAHalf, false, true)
        {
            name = "Rest coat",
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp
        };
        table.SetPixels(pixels);
        table.Apply(false);
        return PippinStudio.Save(table, "CoatChart.asset");
    }

    static MeshRenderer Panel(string name, Camera cam, float distance, Vector3 size, Material mat)
    {
        var obj = GameObject.CreatePrimitive(PrimitiveType.Quad);
        obj.name = name;
        Object.DestroyImmediate(obj.GetComponent<Collider>());
        obj.transform.SetParent(cam.transform, false);
        obj.transform.localPosition = Vector3.forward * distance;
        obj.transform.localScale = size;
        var mr = obj.GetComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return mr;
    }

    public static BeaverLookView Create(GameObject obj)
    {
        var list = obj.GetComponentsInChildren<SkinnedMeshRenderer>();
        var body = list.Single(s => s.name == "beaver");
        var chart = Chart(body, obj.transform);
        var map = Get<Texture2D>("Assets/Beaver/Textures/beaver_D.png");
        var normal = Get<Texture2D>("Assets/Beaver/Textures/beaver_N.png");
        var raw = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        raw.SetTexture("_BaseMap", map);
        raw.SetTexture("_BumpMap", normal);
        raw.EnableKeyword("_NORMALMAP");
        raw.SetFloat("_Smoothness", .313f);
        var reference = PippinStudio.Save(raw, "AtlasReference.mat");
        var coat = new Material(Shader.Find("Beaver Animated/Willow Coat"));
        coat.SetTexture("_BaseMap", map);
        coat.SetTexture("_BumpMap", normal);
        coat.SetTexture("_Groom", chart);
        coat.SetTexture("_FurBasis", Get<Texture2D>("Assets/ArtResource/Otter/CoatStudy/CoatBasis.png"));
        coat.SetFloat("_Nap", .73f);
        coat.SetFloat("_Portrait", 1f);
        coat.SetFloat("_Locks", .84f);
        coat.SetFloat("_Sheen", 1.23f);
        coat.SetColor("_Honey", new Color(.759f, .473f, .254f));
        body.sharedMaterial = PippinStudio.Save(coat, "Cinnamon.mat");
        foreach (var renderer in list)
            if (renderer != body)
                renderer.sharedMaterial = reference;
        var cam = new GameObject("Coat studio").AddComponent<Camera>();
        cam.tag = "MainCamera";
        cam.fieldOfView = 28;
        cam.nearClipPlane = .03f;
        cam.farClipPlane = 65;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.allowMSAA = true;
        cam.allowHDR = false;
        var v = cam.gameObject.AddComponent<BeaverLookView>();
        v.subject = obj.transform;
        v.source = cam;
        v.head = body.bones.First(t => t.name == "beaver_Head_bone");
        v.left = body.bones.First(t => t.name == "beaver_l_Toe_bone");
        v.right = body.bones.First(t => t.name == "beaver_r_Toe_bone");
        v.skins = list;
        v.coats = list.Select(r => r.sharedMaterial).ToArray();
        v.reference = reference;
        var backdrop = PippinStudio.Save(new Material(Shader.Find("Beaver Animated/Clearing")), "Clearing.mat");
        v.backdrop = Panel("Clearing", cam, 40, new Vector3(76, 38, 1), backdrop);
        var screen = new GameObject("Point sample").AddComponent<Camera>();
        screen.transform.position = Vector3.down * 250;
        screen.orthographic = true;
        screen.orthographicSize = 1;
        screen.nearClipPlane = .05f;
        screen.farClipPlane = 2;
        screen.clearFlags = CameraClearFlags.SolidColor;
        screen.depth = cam.depth + 1;
        screen.allowHDR = false;
        screen.allowMSAA = false;
        screen.enabled = false;
        v.panel = Panel("Pixel grid", screen, 1, Vector3.one, PippinStudio.Save(new Material(Shader.Find("Universal Render Pipeline/Unlit")), "PointScreen.mat"));
        v.display = screen;
        var sun = new GameObject("Softbox").AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.intensity = 1.46f;
        sun.transform.rotation = Quaternion.Euler(42, 144, 0);
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(.80f, .8f, .8f);
        return v;
    }
}
