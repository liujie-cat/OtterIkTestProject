using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using System.IO;
using System.Linq;
using BeaverLook;

public static class PippinStudio
{
    const string Source = "Assets/Beaver/Prefabs/Beaver.prefab";
    const string Out = "Assets/BeaverLook/Generated/";
    const string Shots = "Library/CoatPreview/";
    static T Read<T>(string file)
        where T : Object => AssetDatabase.LoadAssetAtPath<T>(Out + file);
    internal static T Save<T>(T data, string file)
        where T : Object
    {
        data.name = Path.GetFileNameWithoutExtension(file);
        var old = Read<T>(file);
        if (!old)
        {
            AssetDatabase.CreateAsset(data, Out + file);
            return data;
        }

        EditorUtility.CopySerialized(data, old);
        if (old is Mesh m)
            m.UploadMeshData(false);
        EditorUtility.SetDirty(old);
        Object.DestroyImmediate(data);
        return old;
    }

    static void Record(Object item) => PrefabUtility.RecordPrefabInstancePropertyModifications(item);
    static AnimationClip Clip(string action) => AssetDatabase.LoadAllAssetsAtPath($"Assets/Beaver/Animations/beaver@{action}.FBX").OfType<AnimationClip>().First(c => !c.name.StartsWith("__"));
    // The source uses independent islands for head, ears, mouth and eyes.
    // Only exclude those triangles from the draw list of the new skin.
    static Mesh Body(Mesh source)
    {
        var copy = Object.Instantiate(source);
        copy.name = "PippinBody";
        var table = Read<Texture2D>("CoatChart.asset").GetPixels();
        var indices = source.triangles.Where(i =>
        {
            int part = Mathf.RoundToInt(table[i].a);
            return part == 2 || part == 3 || part == 6 || part == 7;
        }).ToArray();
        copy.triangles = indices;
        return Save(copy, "PippinBody.asset");
    }

    static void Collar(Vector3[] rest, int[] region, System.Collections.Generic.List<int> faces)
    {
        // Share the existing seam vertices to close the open base of the old jaw.
        var all = Enumerable.Range(0, rest.Length);
        var seam = all.Where(i => region[i] == 1 && rest[i].z < .296f).Select(i => rest[i]).ToArray();
        var rim = all.Where(i => region[i] == 2 && seam.Any(p => (p - rest[i]).sqrMagnitude < 1e-8f)).ToArray();
        int[] Side(int s) => rim.Where(i => rest[i].x * s > -.0001f).GroupBy(i => Mathf.RoundToInt(rest[i].y * 10000)).OrderBy(g => g.Key).Select(g => g.First()).ToArray();
        var l = Side(-1);
        var r = Side(1);
        if (l.Length != r.Length || l.Length < 8)
            throw new System.Exception("Unexpected collar topology");
        for (int i = 0; i < l.Length - 1; i++)
        {
            if (l[i] != r[i])
                faces.AddRange(new[] { l[i], r[i], l[i + 1] });
            if (l[i + 1] != r[i + 1])
                faces.AddRange(new[] { r[i], r[i + 1], l[i + 1] });
        }
    }

    static float Ease(float a, float b, float t) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, t));
    // Shape key for the seated pose. Author in the sampled pose, transform each
    // displacement back to bind space. Base skin and every moving clip stay intact.
    static void Sitting(WillowCharacter ch)
    {
        var skin = ch.body;
        var mesh = skin.sharedMesh;
        var data = Read<Texture2D>("CoatChart.asset").GetPixels().Take(mesh.vertexCount).ToArray();
        var rest = data.Select(c => new Vector3(c.r, c.g, c.b)).ToArray();
        var region = data.Select(c => Mathf.RoundToInt(c.a)).ToArray();
        var faces = mesh.triangles.ToList();
        Collar(rest, region, faces);
        mesh.triangles = faces.ToArray();
        var clip = Clip("idle2");
        clip.SampleAnimation(ch.gameObject, clip.length * .08f);
        ch.Pose(0);
        var sample = new Mesh();
        skin.BakeMesh(sample);
        var pos = sample.vertices.Select(v => ch.transform.InverseTransformPoint(skin.transform.TransformPoint(v))).ToArray();
        var offset = new Vector3[pos.Length];
        var bind = mesh.bindposes;
        var bones = skin.bones.Select((b, i) => ch.transform.worldToLocalMatrix * b.localToWorldMatrix * bind[i]).ToArray();
        var bw = mesh.boneWeights;
        var target = new Vector3[pos.Length];
        for (int i = 0; i < pos.Length; i++)
        {
            var q = pos[i];
            int id = region[i];
            float sign = Mathf.Sign(q.x);
            float a = Mathf.Abs(q.x);
            float hip = Ease(.055f, .159f, q.y) * Ease(.428f, .276f, q.y) * Ease(-.505f, -.365f, q.z);
            q.x *= 1 + .162f * hip;
            q.y -= .054f * hip;
            if (id == 2)
            {
                q.x *= 1 + .106f * Ease(.22f, .301f, q.y) * Ease(.478f, .386f, q.y);
                q.z += .022f * Ease(-.22f, -.128f, q.z) * Ease(.454f, .343f, q.y);
            }

            float low = Ease(.26f, .08f, pos[i].y) * Ease(-.52f, -.29f, pos[i].z) * Ease(.146f, .093f, a);
            if (id == 2)
                q.y = Mathf.Lerp(q.y, .012f + .645f * (q.y - .049f), low);
            if (id == 3 && rest[i].z > 0)
            {
                float cuff = Ease(.388f, .336f, q.y);
                q.x += sign * .02f * cuff * Ease(.09f, .136f, a);
            }

            if (id == 7 && rest[i].z > 0)
            {
                // Fold the splayed swimming digits into two relaxed paws.
                sign = Mathf.Sign(rest[i].x);
                var wrist = ch.transform.InverseTransformPoint(ch.forelegs[sign < 0 ? 2 : 6].position);
                float u = Mathf.Abs(rest[i].x) - .116f;
                float z = rest[i].z;
                float t = Mathf.InverseLerp(.18f, .319f, z);
                float curl = Ease(.175f, .217f, z);
                float lane = Mathf.Clamp(Mathf.Floor(u / .029f) + .5f, -1.5f, 1.5f);
                float spread = .020f + .013f * Ease(.243f, .284f, z);
                float lateral = Mathf.Lerp(u * .86f, lane * .014f + Mathf.Clamp((u - lane * spread) * 1.15f, -.008f, .008f), Ease(.231f, .261f, z));
                float thumb = Ease(-.034f, -.056f, u) * Ease(.257f, .237f, z);
                lateral = Mathf.Clamp(lateral, -.033f, .032f);
                lateral = Mathf.Lerp(lateral, -.021f + (u + .055f) * .51f, thumb);
                float along = .077f * Mathf.Sin(t * 1.32f);
                float mound = .027f * Mathf.Sin(t * 2.56f);
                var close = wrist + new Vector3(sign * (-.884f * along + .46f * lateral), -.46f * along - .884f * lateral - .024f, mound - .008f * thumb + (rest[i].y - .01f) * 1.47f);
                q = Vector3.Lerp(q, close, curl);
            }

            target[i] = q;
        }

        // Round the silhouette where the tucked pose compresses the skin.
        var weld = new int[rest.Length];
        foreach (var group in Enumerable.Range(0, rest.Length).GroupBy(i => rest[i]))
            foreach (int i in group)
                weld[i] = group.First();
        var neighbours = Enumerable.Range(0, pos.Length).Select(i => new System.Collections.Generic.HashSet<int>()).ToArray();
        for (int i = 0; i < faces.Count; i++)
        {
            int a = weld[faces[i]], b = weld[faces[i % 3 == 2 ? i - 2 : i + 1]];
            neighbours[a].Add(b);
            neighbours[b].Add(a);
        }

        for (int n = 0; n < 3; n++)
        {
            var previous = (Vector3[])target.Clone();
            for (int i = 0; i < target.Length; i++)
            {
                var adjacent = neighbours[weld[i]];
                if (adjacent.Count == 0)
                    continue;
                float weight = region[i] == 7 ? .13f : region[i] == 3 ? .33f : region[i] == 2 ? .33f : 0;
                var avg = Vector3.zero;
                foreach (int j in adjacent)
                    avg += previous[j];
                target[i] = Vector3.Lerp(previous[i], avg / adjacent.Count, weight);
            }
        }

        for (int i = 0; i < pos.Length; i++)
        {
            var delta = target[i] - pos[i];
            if (delta.sqrMagnitude < 1e-14f)
                continue;
            var w = bw[i];
            var toPose = Matrix4x4.identity;
            for (int j = 0; j < 3; j++)
                toPose.SetColumn(j, bones[w.boneIndex0].GetColumn(j) * w.weight0 + bones[w.boneIndex1].GetColumn(j) * w.weight1 + bones[w.boneIndex2].GetColumn(j) * w.weight2 + bones[w.boneIndex3].GetColumn(j) * w.weight3);
            offset[i] = toPose.inverse.MultiplyVector(delta);
        }

        // Every duplicate on a UV seam receives the same delta.
        foreach (var group in Enumerable.Range(0, rest.Length).GroupBy(i => rest[i]))
        {
            int n = group.Count();
            if (n < 2)
                continue;
            Vector3 d = Vector3.zero;
            foreach (int i in group)
                d += offset[i] / n;
            foreach (int i in group)
                offset[i] = d;
        }

        Object.DestroyImmediate(sample);
        mesh.AddBlendShapeFrame("Resting tuck", 100, offset, null, null);
        mesh.UploadMeshData(false);
        EditorUtility.SetDirty(mesh);
    }

    [MenuItem("Tools/Beaver/Build Pippin")]
    public static void Build()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new System.InvalidOperationException("Exit Play mode to build Pippin.");
        var original = AssetDatabase.LoadAssetAtPath<GameObject>(Source);
        if (!original || !AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Beaver/Textures/beaver_D.png") || !AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Beaver/Textures/beaver_N.png") || !AssetDatabase.LoadAllAssetsAtPath("Assets/Beaver/Animations/beaver@idle2.FBX").OfType<AnimationClip>().Any(c => !c.name.StartsWith("__")))
        {
            const string missing = "Import Beaver Animated under Assets/Beaver before building Pippin. See ArtSource/BeaverLook/README.md.";
            if (Application.isBatchMode)
                throw new System.InvalidOperationException(missing);
            EditorUtility.DisplayDialog("Pippin", missing, "OK");
            return;
        }

        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;
        if (!AssetDatabase.IsValidFolder(Out.TrimEnd('/')))
            AssetDatabase.CreateFolder("Assets/BeaverLook", "Generated");
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var animal = (GameObject)PrefabUtility.InstantiatePrefab(original);
        var view = WillowStudio.Create(animal);
        var ch = animal.AddComponent<WillowCharacter>();
        var parts = animal.GetComponentsInChildren<SkinnedMeshRenderer>();
        ch.body = parts.Single(s => s.name == "beaver");
        ch.teeth = parts.Single(s => s.name == "Teeth");
        ch.tongue = parts.Single(s => s.name == "Tongue");
        var bones = ch.body.bones;
        Transform Bone(string name) => bones.First(t => t.name == "beaver_" + name + "_bone");
        ch.head = Bone("Head");
        ch.spine = Bone("Spine2");
        ch.chest = Bone("Spine3");
        ch.forelegs = new[]
        {
            "l_",
            "r_"
        }.SelectMany(s => new[] { "Humerus", "Radius", "Metacarpus", "Paw" }.Select(n => Bone(s + n))).ToArray();
        ch.fullSkin = ch.body.sharedMesh;
        ch.trunk = Body(ch.fullSkin);
        var head = new GameObject("Portrait", typeof(MeshFilter), typeof(MeshRenderer));
        head.transform.SetParent(animal.transform, false);
        head.transform.localScale = Vector3.one * .16f;
        head.transform.localPosition = new Vector3(0, .30f, .32f);
        head.GetComponent<MeshFilter>().sharedMesh = Save(new WillowFace().Make(), "Portrait.asset");
        ch.portrait = head.GetComponent<MeshRenderer>();
        ch.portrait.sharedMaterial = Save(new Material(Shader.Find("Beaver Animated/Portrait")) { name = "Portrait" }, "Portrait.mat");
        ch.ShowOriginal(false);
        var model = Object.Instantiate(animal);
        Sitting(model.GetComponent<WillowCharacter>());
        Object.DestroyImmediate(model);
        foreach (var s in parts)
            Record(s);
        var nut = animal.GetComponentsInChildren<Transform>(true).First(t => t.name == "acorn").gameObject;
        nut.SetActive(false);
        Record(nut);
        PrefabUtility.SaveAsPrefabAssetAndConnect(animal, Out + "Pippin.prefab", InteractionMode.AutomatedAction);
        view.character = ch;
        view.yaw = -24;
        view.zoom = 1.137f;
        view.Follow();
        EditorUtility.SetDirty(view);
        if (!EditorSceneManager.SaveScene(scene, Out + "Pippin.unity"))
            throw new System.IO.IOException("Could not save Pippin.unity");
        AssetDatabase.SaveAssets();
        Debug.Log("Pippin generated in " + Out);
    }

    public static void BuildAndReview()
    {
        Build();
        Review();
    }

    public static void Review() => Render(false);
    public static void Film() => Render(true);
    static void Render(bool film)
    {
        Directory.CreateDirectory(Shots);
        EditorSceneManager.OpenScene(Out + "Pippin.unity");
        ShaderUtil.allowAsyncCompilation = false;
        var view = Object.FindObjectOfType<BeaverLookView>();
        var ch = view.character;
        var animal = view.subject.gameObject;
        if (ch.body.sharedMesh != ch.trunk || ch.teeth.enabled || ch.tongue.enabled || !ch.portrait.enabled)
            throw new System.Exception("Unresolved portrait overrides");
        if (ch.trunk.vertexCount != ch.fullSkin.vertexCount || !ch.trunk.vertices.SequenceEqual(ch.fullSkin.vertices) || !ch.trunk.boneWeights.SequenceEqual(ch.fullSkin.boneWeights) || !ch.trunk.bindposes.SequenceEqual(ch.fullSkin.bindposes))
            throw new System.Exception("Body differs from original skin");
        if (animal.GetComponentsInChildren<Transform>(true).Any(t => t.name == "acorn" && t.gameObject.activeInHierarchy))
            throw new System.Exception("Acorn should be hidden");
        if (PrefabUtility.GetPrefabAssetType(Read<GameObject>("Pippin.prefab")) != PrefabAssetType.Variant)
            throw new System.Exception("Expected a variant of the imported beaver");
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(Source);
        if (asset.GetComponent<Animator>().runtimeAnimatorController != animal.GetComponent<Animator>().runtimeAnimatorController)
            throw new System.Exception("Animator changed");
        Debug.Log($"Pippin body verified {ch.trunk.vertexCount} vertices, {ch.body.bones.Length} bones, {ch.trunk.triangles.Length / 3} triangles, head {ch.portrait.GetComponent<MeshFilter>().sharedMesh.vertexCount} vertices");
        const int W = 1280, H = 720;
        var target = new RenderTexture(W, H, 24)
        {
            antiAliasing = 4
        };
        var image = new Texture2D(W, H, TextureFormat.RGB24, false);
        var temp = new GameObject("Timed sample", typeof(MeshFilter), typeof(MeshRenderer));
        temp.transform.SetParent(ch.body.transform, false);
        var sample = temp.GetComponent<MeshRenderer>();
        sample.sharedMaterial = ch.body.sharedMaterial;
        var mesh = new Mesh();
        temp.GetComponent<MeshFilter>().sharedMesh = mesh;
        ch.body.enabled = false;
        view.source.aspect = 16f / 9;
        void Pose(AnimationClip clip, float t, float time)
        {
            clip.SampleAnimation(animal, t);
            ch.Pose(time);
            float expected = clip.name == "idle2" ? 100 : 0;
            if (Mathf.Abs(ch.body.GetBlendShapeWeight(0) - expected) > .1f)
                throw new System.Exception("Unexpected tuck weight for " + clip.name);
            ch.body.BakeMesh(mesh);
        }

        void Draw(string file, bool pixels)
        {
            view.look = pixels ? BeaverLookView.Look.PixelCoat : BeaverLookView.Look.Coat;
            view.Apply(W, H);
            if (!pixels)
                view.source.targetTexture = target;
            view.source.Render();
            if (pixels)
            {
                view.display.targetTexture = target;
                view.display.Render();
            }

            RenderTexture.active = target;
            image.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            image.Apply();
            File.WriteAllBytes(Shots + file + ".png", image.EncodeToPNG());
        }

        var sit = Clip("idle2");
        for (int i = 0; i < 8; i++)
        {
            var clip = i == 5 ? Clip("swim") : i == 6 ? Clip("idle") : sit;
            Pose(clip, clip.length * (i == 7 ? .45f : .08f), 0);
            var pivot = new Vector3(0, .326f, -.205f);
            float yaw = new[]
            {
                -28f,
                -24,
                0,
                -72,
                -164,
                -63,
                -52,
                28
            }[i];
            var vec = Quaternion.Euler(0, yaw, 0) * new Vector3(0, .146f, 1.671f);
            if (i == 1)
            {
                pivot = ch.portrait.transform.position + new Vector3(0, -.012f, .062f);
                vec = new Vector3(-.27f, .03f, .81f);
            }

            bool sheet = i >= 2 && i <= 4;
            view.source.fieldOfView = sheet ? 19.3f : 28;
            if (sheet)
            {
                if (i == 3)
                    pivot.z = -.442f;
                if (i == 4)
                    pivot = new Vector3(0, .266f, -.395f);
                vec = Quaternion.Euler(0, yaw, 0) * new Vector3(0, i == 4 ? .204f : .165f, 2.47f);
            }

            if (i == 5 || i == 6)
            {
                pivot.y = .235f;
                pivot.z = -.174f;
                vec *= 1.19f;
            }

            view.SetView(pivot + view.subject.position, vec);
            Debug.Log($"Pippin {i} head at {ch.portrait.transform.position} facing {ch.portrait.transform.forward}, paws {ch.forelegs[3].position} {ch.forelegs[7].position}");
            Draw($"Pip{i}_1", false);
            Draw($"Pip{i}_2", true);
        }

        if (film)
            for (int i = 0; i < 192; i++)
            {
                float t = i / 30f;
                Pose(sit, Mathf.Repeat(t, sit.length), t);
                var pivot = view.subject.position + new Vector3(0, .335f, -.197f);
                view.SetView(pivot, Quaternion.Euler(0, Mathf.Lerp(-33, 26, Mathf.SmoothStep(0, 1, i / 191f)), 0) * new Vector3(0, .21f, 1.83f));
                Draw($"PipSoft{i:D3}", false);
                Draw($"PipPixel{i:D3}", true);
            }

        RenderTexture.active = null;
        view.display.targetTexture = null;
        view.source.targetTexture = null;
        target.Release();
    }
}
