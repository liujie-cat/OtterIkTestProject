#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace OtterLocomotion.Testing
{
    // Read the rendered pose after IK. No writes to the rig, solver or mesh.
    internal sealed class MotionProbes : IDisposable
    {
        readonly AdvancedTwoBoneIK[] chains;
        readonly LimbStrokeAnimator strokes;
        readonly OtterLocomotionBrain brain;
        readonly Transform chest, hip;
        readonly SkinPatches skin;
        readonly Vector3[] lastNormal = new Vector3[4], lastToe = new Vector3[4];
        readonly StreamWriter trace;
        Quaternion lastTorso, lastHip;
        static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        public MotionProbes(Transform root, Transform chest, Transform hip, Transform head, StreamWriter trace)
        {
            this.chest = chest;
            this.hip = hip;
            this.trace = trace;
            chains = OtterRig.FindLimbChains(root);
            strokes = root.GetComponent<LimbStrokeAnimator>();
            brain = root.GetComponent<OtterLocomotionBrain>();
            var anchors = new List<Transform> { head, chest, hip };
            for (int i = 0; i < chains.Length; i++)
            {
                var ik = chains[i];
                if (!ik || !ik.pole) throw new InvalidOperationException($"Missing chain or pole for {(LimbId)i}");
                anchors.Add(ik.root.bone);
                anchors.Add(ik.mid.bone);
                anchors.Add(ik.end.bone);
            }
            skin = new SkinPatches(root, anchors);
        }

        public void Header()
        {
            foreach (LimbId id in Enum.GetValues(typeof(LimbId)))
            {
                foreach (var field in new[] { "Angle", "Bend", "Pole", "Reach", "Phase", "Active", "BX", "BY", "BZ", "AX", "AY", "AZ" })
                    trace.Write($",{id}{field}");
                if (!OtterRig.IsFore(id))
                    trace.Write($",{id}NX,{id}NY,{id}NZ,{id}WebStep,{id}ToeStep,{id}Push");
            }
            trace.WriteLine(",together,hipDeg,torsoDeg,skinRatio,skinVertex,skinZone,skinFaces,skinRefMM2");
        }

        void Write(float value)
        {
            trace.Write(',');
            trace.Write(value.ToString("G7", Invariant));
        }

        public void Measure()
        {
            for (int i = 0; i < chains.Length; i++)
            {
                var id = (LimbId)i;
                var ik = chains[i];
                Vector3 a = ik.root.bone.position, b = ik.mid.bone.position, c = ik.end.bone.position;
                Vector3 pole = ik.pole.position - a, axis = (c - a).normalized;
                Vector3 bend = Vector3.ProjectOnPlane(b - a, axis);
                Vector3 cue = Vector3.ProjectOnPlane(pole, axis);
                float length = Vector3.Distance(a, b) + Vector3.Distance(b, c);
                if (length < .001f) throw new InvalidOperationException($"Invalid chain {id}");
                Write(Vector3.Angle(a - b, c - b));
                Write(Vector3.Dot(bend.normalized, cue.normalized));
                Write(cue.magnitude / Mathf.Max(.0001f, pole.magnitude));
                Write((c - a).magnitude / length);
                var rhythm = brain.Rhythm.limbs[i];
                Write(rhythm.phase);
                Write(rhythm.active ? 1f : 0f);
                // Independently track the bend plane in its moving girdle.
                // A bad pole can drag the elbow through a reversal while the
                // angle between solver output and pole remains exactly zero.
                Transform girdle = OtterRig.IsFore(id) ? chest : hip;
                Vector3 bLocal = girdle.InverseTransformDirection(bend.normalized);
                Vector3 aLocal = girdle.InverseTransformDirection(axis);
                Write(bLocal.x); Write(bLocal.y); Write(bLocal.z);
                Write(aLocal.x); Write(aLocal.y); Write(aLocal.z);
                if (OtterRig.IsFore(id)) continue;

                // Sign is fixed by the rig at bind. A body roll rotates both
                // web and shin, so it cannot by itself trigger a local flip.
                var web = OtterRig.Flipper(ik.end.bone);
                var shin = ik.mid.bone;
                Vector3 n = shin.InverseTransformDirection(strokes.WebNormal(id)).normalized;
                Vector3 toe = shin.InverseTransformDirection(web.GetChild(0).position - web.position).normalized;
                if (n.sqrMagnitude < .5f || toe.sqrMagnitude < .5f)
                    throw new InvalidOperationException($"Invalid web basis {id}");
                Write(n.x); Write(n.y); Write(n.z);
                Write(Vector3.Angle(lastNormal[i], n));
                Write(Vector3.Angle(lastToe[i], toe));
                Write(strokes.FlipperState(id).y);
                lastNormal[i] = n;
                lastToe[i] = toe;
            }
            Write(brain.Rhythm.HindTogether ? 1f : 0f);
            Quaternion torso = Quaternion.Inverse(hip.rotation) * chest.rotation;
            Write(Quaternion.Angle(lastHip, hip.rotation));
            Write(Quaternion.Angle(lastTorso, torso));
            lastHip = hip.rotation;
            lastTorso = torso;
            skin.Sample(out float ratio, out int index);
            Write(ratio);
            Write(index);
            Write(skin.region[index]);
            Write(skin.faces[index]);
            Write(skin.reference[index] * 500000f); // double area m² → mm²
        }

        public void Dispose() => skin.Dispose();

        // A fan of connected faces is less sensitive to UV splits or one
        // tiny triangle than a worst-edge test. Compare with the same vertices
        // before the first simulated stroke, using the base skin only.
        sealed class SkinPatches : IDisposable
        {
            readonly SkinnedMeshRenderer source;
            readonly Mesh sample = new Mesh();
            readonly List<Vector3> vertices = new List<Vector3>();
            readonly int[] triangles;
            readonly float[] areas;
            public readonly int[] region, faces;
            public readonly float[] reference;

            public SkinPatches(Transform root, List<Transform> anchors)
            {
                source = Array.Find(root.GetComponentsInChildren<SkinnedMeshRenderer>(),
                    r => r.sharedMesh && r.sharedMesh.GetBlendShapeIndex("Savour") >= 0);
                if (!source) throw new InvalidOperationException("Missing otter base skin");
                source.BakeMesh(sample, false);
                triangles = sample.triangles;
                int count = sample.vertexCount;
                reference = new float[count];
                areas = new float[count];
                region = new int[count];
                faces = new int[count];
                Collect(reference, true);
                int patches = 0;
                for (int i = 0; i < count; i++)
                {
                    if (faces[i] < 4 || reference[i] < .000016f) continue;
                    patches++;
                    float closest = float.PositiveInfinity;
                    for (int j = 0; j < anchors.Count; j++)
                    {
                        float distance = (vertices[i] - anchors[j].position).sqrMagnitude;
                        if (distance < closest) { closest = distance; region[i] = j; }
                    }
                }
                if (patches == 0) throw new InvalidOperationException("No measurable skin patches");
                Debug.Log($"COACH base skin {source.sharedMesh.name}, {count} vertices, {patches} patches");
            }

            void Collect(float[] output, bool bind)
            {
                sample.GetVertices(vertices);
                if (vertices.Count != output.Length) throw new InvalidOperationException("Skin topology changed");
                var world = source.transform.localToWorldMatrix;
                for (int i = 0; i < vertices.Count; i++) vertices[i] = world.MultiplyPoint3x4(vertices[i]);
                for (int k = 0; k < triangles.Length; k += 3)
                {
                    int a = triangles[k], b = triangles[k + 1], c = triangles[k + 2];
                    float area = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]).magnitude;
                    if (float.IsNaN(area) || float.IsInfinity(area)) throw new InvalidOperationException("Invalid skin vertices");
                    output[a] += area;
                    output[b] += area;
                    output[c] += area;
                    if (bind && area > 1e-8f) { faces[a]++; faces[b]++; faces[c]++; }
                }
            }

            public void Sample(out float minRatio, out int vertex)
            {
                source.BakeMesh(sample, false);
                Array.Clear(areas, 0, areas.Length);
                Collect(areas, false);
                minRatio = float.PositiveInfinity;
                vertex = -1;
                for (int i = 0; i < areas.Length; i++)
                {
                    if (faces[i] < 4 || reference[i] < .000016f) continue;
                    float ratio = areas[i] / reference[i];
                    if (ratio < minRatio) { minRatio = ratio; vertex = i; }
                }
            }

            public void Dispose() => UnityEngine.Object.Destroy(sample);
        }
    }
}
#endif
