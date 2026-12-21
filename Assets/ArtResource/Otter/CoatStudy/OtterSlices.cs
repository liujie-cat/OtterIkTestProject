using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Experimental.Rendering;

namespace OtterLocomotion
{
    public enum CoatStyle { Paper, PixelStack, PixelMantle }

    // A camera-local stack of horizontal pixel sheets. Both the live rig and
    // the review double feed their already skinned paper mesh to this pass.
    public sealed class OtterSlices : IDisposable
    {
        const int Columns = 10, Rows = 11, Width = 144, Height = 88;
        static readonly int Plane = Shader.PropertyToID("_OtterPlane");
        static readonly int Grid = Shader.PropertyToID("_OtterGrid");
        static readonly int Origin = Shader.PropertyToID("_SliceOrigin");
        static readonly int Layout = Shader.PropertyToID("_SliceLayout");
        static readonly int Tile = Shader.PropertyToID("_SliceTile");

        readonly Camera camera;
        readonly SkinnedMeshRenderer skin;
        readonly Material[] paper;
        readonly Transform[] bones;
        readonly Material stack;
        readonly SheetPass sheets;
        readonly StackPass composite;
        ShadowCastingMode previous;
        bool hidden;
        Vector3 root;
        float length, pitch, step, cell, spacing;
        int first;
        public CoatStyle Style { get; private set; }
        public int Count { get; private set; }

        public OtterSlices(Camera camera, SkinnedMeshRenderer skin, Shader shader)
        {
            this.camera = camera;
            this.skin = skin;
            bones = skin.bones;
            paper = skin.sharedMaterials;
            stack = CoreUtils.CreateEngineMaterial(shader);
            stack.SetVector(Layout, new Vector4(Columns, Rows, 0, 0));
            sheets = new SheetPass(this);
            composite = new StackPass(this);
            RenderPipelineManager.beginCameraRendering += Begin;
            RenderPipelineManager.endCameraRendering += End;
        }

        public void Set(CoatStyle style, Vector3 anchor, float bodyLength, float pixels, float separation)
        {
            Style = style;
            root = anchor;
            length = bodyLength;
            spacing = style == CoatStyle.PixelStack ? Mathf.Clamp(separation, 1f, 3f) : 1f;
            // Two pixels at the demo's nominal 720p framing. Keep the grid in
            // body units, so zooming the camera magnifies the same pixels.
            cell = length * (.00855f * Mathf.Clamp(pixels, 2f, 4f));
        }

        void Begin(ScriptableRenderContext context, Camera view)
        {
            if (view != camera) return;
            Count = 0;
            if (Style == CoatStyle.Paper || !skin || !skin.gameObject.activeInHierarchy ||
                !skin.enabled || skin.forceRenderingOff || !view.orthographic || cell <= 0f ||
                (view.cullingMask & (1 << skin.gameObject.layer)) == 0) return;
            pitch = -view.transform.forward.y;
            if (pitch < .18f || pitch > .62f || Mathf.Abs(view.transform.right.y) > .001f ||
                !view.TryGetComponent(out UniversalAdditionalCameraData data) || data.scriptableRenderer == null) return;

            // Pad the joint range for fur, the muzzle and toe tips. Quantize
            // relative to the moving root, never to a changing bounds centre.
            float lo = root.y, hi = root.y;
            foreach (var bone in bones)
            {
                if (!bone) continue;
                float y = bone.position.y;
                lo = Mathf.Min(lo, y);
                hi = Mathf.Max(hi, y);
            }
            step = cell / view.transform.up.y;
            first = Mathf.FloorToInt((lo - root.y - .39f * length) / step);
            Count = Mathf.CeilToInt((hi - root.y + .39f * length) / step) - first + 1;
            if (Count > Columns * Rows) { Count = 0; return; }

            if (Style == CoatStyle.PixelStack)
            {
                previous = skin.shadowCastingMode;
                skin.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
                hidden = true;
            }
            data.scriptableRenderer.EnqueuePass(sheets);
            data.scriptableRenderer.EnqueuePass(composite);
        }

        void End(ScriptableRenderContext context, Camera view)
        {
            if (view != camera || !hidden) return;
            if (skin) skin.shadowCastingMode = previous;
            hidden = false;
        }

        public void Dispose()
        {
            RenderPipelineManager.beginCameraRendering -= Begin;
            RenderPipelineManager.endCameraRendering -= End;
            End(default, camera);
            sheets.Release();
            CoreUtils.Destroy(stack);
        }

        sealed class SheetPass : ScriptableRenderPass
        {
            readonly OtterSlices owner;
            RTHandle atlas, depth;
            public SheetPass(OtterSlices owner)
            {
                this.owner = owner;
                renderPassEvent = RenderPassEvent.BeforeRenderingOpaques - 1;
            }

            public override void OnCameraSetup(CommandBuffer cmd, ref RenderingData data)
            {
                if (atlas == null)
                {
                    atlas = RTHandles.Alloc(Columns * Width, Rows * Height, colorFormat: GraphicsFormat.R8G8B8A8_SRGB,
                        filterMode: FilterMode.Point, name: "Otter slice atlas");
                    depth = RTHandles.Alloc(Columns * Width, Rows * Height, depthBufferBits: DepthBits.Depth24,
                        colorFormat: GraphicsFormat.None, name: "Otter slice depth");
                }
                ConfigureTarget(atlas, depth);
                ConfigureClear(ClearFlag.All, Color.clear);
            }

            public override void Execute(ScriptableRenderContext context, ref RenderingData data)
            {
                var s = owner;
                var cmd = CommandBufferPool.Get("Otter • cut horizontal layers");
                cmd.SetGlobalVector(Grid, new Vector4(2f / (Width * s.cell), 2f / (Height * s.cell), 0, 0));
                for (int layer = 0; layer < s.Count; layer++)
                {
                    float y = s.root.y + (layer + s.first) * s.step;
                    cmd.SetViewport(new Rect(layer % Columns * Width, layer / Columns * Height, Width, Height));
                    cmd.SetGlobalVector(Plane, new Vector4(s.root.x, y, s.root.z, 1f / (1.4f * s.step)));
                    cmd.DrawRenderer(s.skin, s.paper[0], 0, 0);
                    if (s.Style == CoatStyle.PixelStack) cmd.DrawRenderer(s.skin, s.paper[1], 1, 0);
                }
                cmd.SetGlobalVector(Plane, Vector4.zero);
                cmd.SetGlobalVector(Grid, Vector4.zero);
                cmd.SetViewport(new Rect(0, 0, Columns * Width, Rows * Height));
                context.ExecuteCommandBuffer(cmd);
                CommandBufferPool.Release(cmd);
                s.stack.mainTexture = atlas.rt;
            }

            public void Release()
            {
                atlas?.Release();
                depth?.Release();
            }
        }

        sealed class StackPass : ScriptableRenderPass
        {
            readonly OtterSlices owner;
            public StackPass(OtterSlices owner)
            {
                this.owner = owner;
                renderPassEvent = RenderPassEvent.AfterRenderingOpaques;
            }

            public override void Execute(ScriptableRenderContext context, ref RenderingData data)
            {
                var s = owner;
                // Separation is a diagnostic view. Never move the rig or change the sampled slabs.
                float gap = s.step * s.spacing;
                Vector3 origin = s.root + Vector3.up * (s.first * gap);
                s.stack.SetVector(Origin, new Vector4(origin.x, origin.y, origin.z, gap));
                s.stack.SetVector(Tile, new Vector4(Width * s.cell, Height * s.cell / s.pitch,
                    0f, s.Style == CoatStyle.PixelMantle ? 1f : 0f));
                var cmd = CommandBufferPool.Get("Otter • stack pixel layers");
                cmd.DrawProcedural(Matrix4x4.identity, s.stack, 0, MeshTopology.Triangles, s.Count * 6);
                context.ExecuteCommandBuffer(cmd);
                CommandBufferPool.Release(cmd);
            }
        }
    }
}
