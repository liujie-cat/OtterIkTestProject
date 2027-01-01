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
    // Work in metres in the source rest frame. Retain the heel and the sole.
    static Vector3 LandDelta(Vector3 p)
    {
        float x = Mathf.Abs(p.x);
        if (p.z > 0)
        {
            float f = Ease(.211f, .259f, p.z);
            return new Vector3(Mathf.Sign(p.x) * (.115f - x) * .14f,
                .32f * Mathf.Max(0, p.y), -.24f * (p.z - .211f)) * f;
        }

        float pad = Ease(-.252f, -.165f, p.z);
        float fan = Ease(-.225f, -.108f, p.z);
        float u = x - .135f;
        float end = Ease(-.135f, -.089f, p.z + 3.9f * u * u);
        // Bring the underside forward to meet the claw in one rounded tip.
        float tip = .010f * Ease(.016f, .004f, p.y) * end;
        float spacing = Mathf.Lerp(.040f, .050f, fan);
        float lane = Mathf.Clamp(Mathf.Round(u / spacing), -2, 2);
        float edge = (u - lane * spacing) / spacing;
        float round = Mathf.Lerp(u * .71f, lane * .032f + .0144f * (float)System.Math.Tanh(edge * 4.7f), end);
        return new Vector3(Mathf.Sign(p.x) * (round - u) * fan,
            (.50f - .23f * end) * Mathf.Max(0, p.y) * pad, tip - .252f * (p.z + .252f) * pad);
    }

    // Unroll the bend between the forearm and palm. Both UV islands share
    // one continuous frame, so the top of the wrist cannot fold over the palm.
    static Vector3 RestingPaw(Vector3 p, Vector3 wrist, Vector3 current)
    {
        const float bend = .050f;
        float s = Mathf.Sign(p.x);
        float u = Mathf.Abs(p.x) - .116f;
        float y = .060f - p.y, z = .220f - p.z;
        float along = -bend * Mathf.Atan2(Mathf.Max(0, z), Mathf.Max(0, y))
            + Mathf.Min(0, y) - Mathf.Min(0, z);
        float r = bend - new Vector2(Mathf.Max(y, 0), Mathf.Max(z, 0)).magnitude;
        float roll = Ease(-.104f, -.011f, along) * 1.47f;
        float palm = Ease(-.034f, .028f, along);
        float fingers = Ease(.010f, .076f, along);
        // Narrow the gaps without scaling the thickness of each digit away.
        float spread = Mathf.Clamp(.022f + .265f * (p.z - .25f), .018f, .036f);
        float lane = Mathf.Clamp(Mathf.Floor(u / spread) + .5f, -1.5f, 1.5f);
        float local = u - lane * spread;
        float foldedWidth = .014f * lane + .0079f * (float)System.Math.Tanh(local / .0045f);
        float thumb = Ease(-.037f, -.055f, u) * Ease(.266f, .243f, p.z);
        foldedWidth = Mathf.Lerp(foldedWidth, -.033f + .85f * (u + .058f), thumb);
        u = Mathf.Lerp(u * Mathf.Lerp(1.45f, .67f, palm), foldedWidth, Ease(.216f, .253f, p.z));
        r *= Mathf.Lerp(1.12f, 1.80f, palm);
        float side = u * Mathf.Cos(roll) + r * Mathf.Sin(roll);
        float height = r * Mathf.Cos(roll) - u * Mathf.Sin(roll);
        float arm = Mathf.Min(0, along);
        float hand = Mathf.Max(0, along);
        float x = .057f - .82f * arm - .39f * hand;
        float depth = .042f + .86f * arm + .18f * hand - .024f * fingers;
        var folded = new Vector3(s * (x + side * .12f + .145f * height),
            wrist.y - .041f + height + .105f * hand, wrist.z + depth + side * .94f);
        return Vector3.Lerp(current, folded, Ease(.139f, .073f, p.y));
    }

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
        var toSkin = skin.transform.worldToLocalMatrix * ch.transform.localToWorldMatrix;
        var land = new Vector3[mesh.vertexCount];
        for (int i = 0; i < land.Length; i++)
        {
            var p = rest[i];
            if (region[i] == 7)
                land[i] = toSkin.MultiplyVector(LandDelta(p));
            else if (region[i] == 3 && p.z > 0)
            {
                // Leave room on the inner elbow as the foreleg folds.
                float crease = Ease(.085f, .068f, Mathf.Abs(p.x)) * Ease(.102f, .135f, p.y) * Ease(.18f, .14f, p.y);
                land[i] = toSkin.MultiplyVector(Vector3.up * (.016f * crease));
            }
        }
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
            // Keep the inside of the bent hock clear of the heel.
            float hock = id == 3 && rest[i].z < 0
                ? Ease(.09f, .146f, rest[i].y) * Ease(.198f, .149f, rest[i].y) * Ease(.145f, .115f, a)
                : 0;
            q.y -= .054f * hip * (1 - hock);
            if ((id == 3 || id == 7) && rest[i].z < 0)
                q.x += sign * .020f * Ease(.18f, .104f, a) * Ease(.03f, .053f, rest[i].y) * Ease(.155f, .070f, rest[i].y);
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

            if ((id == 3 || id == 7) && rest[i].z > 0 && rest[i].y < .139f)
            {
                var wrist = ch.transform.InverseTransformPoint(ch.forelegs[rest[i].x < 0 ? 2 : 6].position);
                q = RestingPaw(rest[i], wrist, q);
            }
            if (id == 7 && rest[i].z < 0)
                q += LandDelta(rest[i]);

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
                if (region[i] == 7 && rest[i].z < 0)
                    weight += .45f * Ease(-.182f, -.109f, rest[i].z);
                if (region[i] == 7 && rest[i].z > 0)
                    weight += .30f * Ease(.230f, .296f, rest[i].z);
                var avg = Vector3.zero;
                foreach (int j in adjacent)
                    avg += previous[j];
                target[i] = Vector3.Lerp(previous[i], avg / adjacent.Count, weight);
            }
        }

        // Rebuild highlights across the welded wrist and toe seams in the
        // final pose, then take them back to bind space with the shape key.
        var normals = mesh.normals;
        var normalDelta = new Vector3[pos.Length];
        var surface = new Vector3[pos.Length];
        for (int i = 0; i < faces.Count; i += 3)
        {
            int a = faces[i], b = faces[i + 1], c = faces[i + 2];
            var normal = Vector3.Cross(target[b] - target[a], target[c] - target[a]);
            surface[weld[a]] += normal;
            surface[weld[b]] += normal;
            surface[weld[c]] += normal;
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
            var inverse = toPose.inverse;
            offset[i] = inverse.MultiplyVector(delta);
            float influence = region[i] == 7 ? 1 : region[i] == 3 ? Ease(.145f, .078f, rest[i].y) : 0;
            if (influence > 0)
                normalDelta[i] = (inverse.MultiplyVector(surface[weld[i]].normalized).normalized - normals[i]) * influence;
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
        mesh.AddBlendShapeFrame("Resting tuck", 100, offset, normalDelta, null);
        mesh.AddBlendShapeFrame("Land paws", 100, land, null, null);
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
        ch.relaxedPaws = new[] { ch.forelegs[3].localRotation, ch.forelegs[7].localRotation };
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
            bool swim = clip.name.StartsWith("swim");
            ch.Pose(time, swim ? 0 : 1);
            float seated = clip.name == "idle2" ? 100 : 0;
            if (Mathf.Abs(ch.body.GetBlendShapeWeight(0) - seated) > .1f ||
                Mathf.Abs(ch.body.GetBlendShapeWeight(1) - (swim ? 0 : 100 - seated)) > .1f)
                throw new System.Exception("Unexpected paw shape for " + clip.name);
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
        // Sample both extremes of the head turn as well as the neutral pose.
        // Check both hands independently against the midline and both soles
        // against the ground in character space, not in the camera image.
        var chart = Read<Texture2D>("CoatChart.asset").GetPixels();
        for (int frame = 0; frame < 25; frame++)
        {
            float time = sit.length * frame / 25;
            Pose(sit, time, time);
            float left = float.PositiveInfinity, right = float.PositiveInfinity;
            var toRoot = ch.transform.worldToLocalMatrix * ch.body.transform.localToWorldMatrix;
            var points = mesh.vertices;
            for (int j = 0; j < points.Length; j++)
            {
                var rest = chart[j];
                if (rest.a != 7)
                    continue;
                var q = toRoot.MultiplyPoint3x4(points[j]);
                if (rest.b > 0 && Mathf.Sign(rest.r) * q.x <= 0)
                    throw new System.Exception($"Crossed front paws at {time:F3}s");
                if (rest.b < 0 && rest.r < 0) left = Mathf.Min(left, q.y);
                if (rest.b < 0 && rest.r > 0) right = Mathf.Min(right, q.y);
            }
            if (Mathf.Max(Mathf.Abs(left), Mathf.Abs(right)) > .003f)
                throw new System.Exception($"Lost hind paw contact at {time:F3}s");
        }
        Debug.Log("Pippin verified rear paw contact and front paw separation in 25 seated samples");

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

        // Detail frames keep the paws readable independently of camera zoom.
        foreach (var action in new[] { "idle2", "walk", "swim", "swimleft", "swimright" })
        {
            var clip = Clip(action);
            Pose(clip, clip.length * .08f, 0);
            bool seated = action == "idle2";
            var pivot = new Vector3(0, seated ? .184f : .195f, seated ? -.164f : -.152f);
            view.SetView(view.subject.position + pivot, seated
                ? new Vector3(-.22f, .285f, .938f) : new Vector3(-1.73f, .50f, .64f));
            Draw("Paws_" + action, false);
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
