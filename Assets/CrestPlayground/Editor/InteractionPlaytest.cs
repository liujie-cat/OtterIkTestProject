using OtterBasin;
using OtterLocomotion.Testing;
using UnityEditor;
using UnityEngine;

namespace OtterLocomotion.Playground
{
    // Exercise the same ribbon input path as live steering, including a held
    // pointer over open water. The ordinary pickup cases use screen pixels only.
    sealed class InteractionPlaytest : OtterControls.IInput, OtterControls.IRibbonInput, OtterControls.IPickupInput
    {
        int frame;
        public bool Go => frame is >= 40 and < 45 or >= 155 and < 160;
        public bool Back => false;
        public bool Dive => frame is >= 260 and < 265;
        public bool GrabHeld => frame is >= 16 and < 30 or >= 420 and < 455;
        public bool ClickDown => false;
        public Vector2 ScreenPosition => new Vector2(530, 310);

        public bool Project(Vector2 screen, Vector3 origin, out Vector3 target, out bool idle)
        {
            idle = false;
            target = origin + Quaternion.Euler(0, frame < 402 ? 0 : -65, 0) * Vector3.forward * 1.3f;
            return true;
        }

        public static void Start(OtterControls controls, CrestRiver river, bool requireCrest)
        {
            var keys = new InteractionPlaytest();
            controls.InputOverride = keys;
            var pickup = controls.GetComponent<SurfacePickup>();
            var surface = river.GetComponent<Renderer>().sharedMaterial;
            int steering = 0, reads = 0, draws = 0;
            float startYaw = 0, endYaw = 0, peak = 0;
            bool preview = false;
            new GameObject("Basin interaction test").AddComponent<MotionLabTick>().tick = () =>
            {
                int f = keys.frame;
                if (f == 25) preview = pickup.Preview && controls.PointerOverOtter;
                if (f == 419) startYaw = controls.transform.eulerAngles.y;
                if (f == 454) endYaw = controls.transform.eulerAngles.y;
                if (f >= 420 && keys.GrabHeld && controls.Gears.Underwater && !pickup.Preview && !pickup.Busy
                    && (controls.PointerPoint - controls.SurfaceAimOrigin).sqrMagnitude > 1f)
                    steering++;

                // Both samples and the material must be live. Having an adapter
                // in the scene alone does not prove the GPU renderer is enabled.
                if (f >= 180)
                {
                    var basin = river.GetComponent<IBasin>();
                    Vector3 point = controls.transform.position;
                    if (basin != null && basin.Sample(point, false, out float full) && basin.Sample(point, true, out _))
                    {
                        reads++;
                        peak = Mathf.Max(peak, Mathf.Abs(full));
                    }
                    if (surface.GetFloat("_CrestOn") > .5f) draws++;
                }
                if (++keys.frame < 480) return;

                float yaw = Mathf.DeltaAngle(startYaw, endYaw);
                bool crest = requireCrest || BasinAssets.Create != null;
                bool waterOk = crest ? reads >= 270 && draws >= 270 && peak > .00001f : reads == 0 && draws == 0;
                bool ok = preview && steering == 35 && yaw < -15f && waterOk;
                Debug.Log($"[Interaction] {(ok ? "PASS" : "FAIL")} preview={preview} steering={steering}/35 yaw={yaw:F1} " +
                    $"crest={crest} reads={reads}/300 material={draws}/300 peak={peak:F5}");
                EditorApplication.Exit(ok ? 0 : 1);
            };
        }
    }
}
