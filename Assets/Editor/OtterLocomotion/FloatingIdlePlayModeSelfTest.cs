using System;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace OtterLocomotion.EditorTools
{
    [InitializeOnLoad]
    static class FloatingIdlePlayModeSelfTest
    {
        const string Key = nameof(FloatingIdlePlayModeSelfTest);
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        static readonly PropertyInfo Weight = typeof(FloatingIdle).GetProperty("PoseWeight", Hidden);
        static readonly PropertyInfo Notice = typeof(FloatingIdle).GetProperty("NoticeWeight", Hidden);
        const float FarLeftAt = 2f, FarRightAt = 5.5f, LeaveAt = 6.6f, ReturnAt = 7.55f, GoAt = 8.35f;

        sealed class InputState : OtterControls.IInput
        {
            public bool Go { get; set; }
            public bool Back { get; set; }
            public bool Dive => false;
            public Vector2 ScreenPosition { get; set; }
        }

        static OtterControls controls;
        static FloatingIdle idle;
        static Periscope periscope;
        static OtterLocomotionBrain brain;
        static Rigidbody body;
        static Transform chest, head;
        static InputState input;
        static int frame;
        static bool seeded, selectedAtRest, becameSelected, stood, aimedBeforeStanding, guidedAfterStanding;
        static float? pointerSide;
        static double deadline;
        static float started, parkedAt, breathMin, breathMax, rollMin, rollMax;
        static float nearNotice, farLeftNotice, farRightNotice, goneNotice, returnNotice;
        static float maxDrift, maxRootTurn, activeWeight, activeNotice;
        static float risingAimError, risingRootTurn, uprightRootTurn;
        static Quaternion restChest, farLeftHead, farRightHead, relaxedHead;
        static Vector3 restRoot, restForward;

        static FloatingIdlePlayModeSelfTest() => EditorApplication.update += Tick;

        [MenuItem("Tools/Otter Locomotion/Self-Test Floating Idle")]
        public static void Run()
        {
            EditorSceneManager.OpenScene(OtterTestSceneSetup.ScenePath);
            SessionState.SetBool(Key, true);
            EditorApplication.isPlaying = true;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Begin()
        {
            if (!SessionState.GetBool(Key, false)) return;
            body = OtterTestSceneSetup.FindBody();
            controls = body.GetComponent<OtterControls>();
            idle = body.GetComponent<FloatingIdle>();
            periscope = body.GetComponent<Periscope>();
            brain = body.GetComponent<OtterLocomotionBrain>();
            chest = OtterRig.FindActiveBone(body.transform, OtterRig.Chest);
            head = OtterRig.FindActiveBone(body.transform, OtterRig.Head);
            controls.InputOverride = input = new InputState();
            Application.runInBackground = true;
            Time.captureFramerate = 60;
            frame = -1;
            started = Time.time;
            deadline = EditorApplication.timeSinceStartup + 110.0;
            parkedAt = -1f;
            seeded = selectedAtRest = becameSelected = false;
            stood = aimedBeforeStanding = guidedAfterStanding = false;
            pointerSide = float.NaN;
            breathMin = breathMax = rollMin = rollMax = 0f;
            nearNotice = farLeftNotice = farRightNotice = goneNotice = returnNotice = 0f;
            maxDrift = maxRootTurn = activeWeight = activeNotice = 0f;
            risingAimError = risingRootTurn = uprightRootTurn = 0f;
            farLeftHead = farRightHead = relaxedHead = Quaternion.identity;
        }

        static void Tick()
        {
            if (!SessionState.GetBool(Key, false) || !EditorApplication.isPlaying || controls == null) return;
            try
            {
                if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Idle replay timed out.");
                if (frame == Time.frameCount) return;
                frame = Time.frameCount;
                float time = Time.time - started;
                if (time < GoAt)
                {
                    Point(time switch
                    {
                        < 1.12f => null,
                        < FarLeftAt => -0.34f,
                        < FarRightAt => -1.4f,
                        < LeaveAt => 1.4f,
                        < ReturnAt => null,
                        _ => 0.34f
                    });
                    SampleIdle(time);
                    return;
                }
                // Select with a large off-axis aim. Change sides mid-rise to
                // verify the first upright look uses the live pointer.
                float after = time - GoAt;
                if (after < 1.75f) Point(after < 0.55f ? -1.4f : 1.4f);
                input.Go = after < 0.88f;
                input.Back = after is >= 1.75f and < 2.5f;
                if (after < 1.75f && controls.Gears.Selected) SampleStand();
                if (after is >= 0.32f and < 1.25f)
                {
                    becameSelected |= controls.Gears.Selected;
                    activeWeight = Mathf.Max(activeWeight, (float)Weight.GetValue(idle));
                    activeNotice = Mathf.Max(activeNotice, (float)Notice.GetValue(idle));
                }
                if (after > 2.5f && parkedAt < 0f && (float)Weight.GetValue(idle) > 0.95f)
                    parkedAt = time;
                if (after > 8f) Finish(true);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Finish(false);
            }
        }

        static void SampleStand()
        {
            var gears = controls.Gears;
            float rootTurn = Vector3.SignedAngle(restForward, body.transform.forward, Vector3.up);
            stood |= periscope.Weight >= 1f && brain.Posture.Current == Posture.Prone && !brain.Posture.IsFlipping;
            if (!stood)
            {
                aimedBeforeStanding |= gears.Guided;
                risingAimError = Mathf.Max(risingAimError, Vector3.Angle(restForward, gears.Heading));
                risingRootTurn = Mathf.Max(risingRootTurn, Mathf.Abs(rootTurn));
            }
            else
            {
                Vector3 restRight = Vector3.Cross(Vector3.up, restForward).normalized;
                guidedAfterStanding |= gears.Guided && Vector3.Dot(restRight, gears.Heading) > 0.5f;
                uprightRootTurn = Mathf.Max(uprightRootTurn, rootTurn);
            }
        }

        static void SampleIdle(float time)
        {
            if (idle == null) throw new InvalidOperationException("No FloatingIdle on the active otter prefab.");
            selectedAtRest |= controls.Gears.Selected || controls.Gears.Gear != Gear.Park;
            if (time < 1.05f) return;
            Quaternion chestLocal = Quaternion.Inverse(body.transform.rotation) * chest.rotation;
            if (!seeded)
            {
                restRoot = body.position;
                restForward = Vector3.ProjectOnPlane(body.transform.forward, Vector3.up);
                restChest = chestLocal;
                seeded = true;
            }
            Quaternion moving = chestLocal * Quaternion.Inverse(restChest);
            float pitch = Mathf.DeltaAngle(0f, moving.eulerAngles.x), roll = Mathf.DeltaAngle(0f, moving.eulerAngles.z);
            breathMin = Mathf.Min(breathMin, pitch);
            breathMax = Mathf.Max(breathMax, pitch);
            rollMin = Mathf.Min(rollMin, roll);
            rollMax = Mathf.Max(rollMax, roll);
            maxDrift = Mathf.Max(maxDrift, Vector3.ProjectOnPlane(body.position - restRoot, Vector3.up).magnitude / controls.BodyLength);
            maxRootTurn = Mathf.Max(maxRootTurn, Vector3.Angle(restForward, Vector3.ProjectOnPlane(body.transform.forward, Vector3.up)));

            float noticing = (float)Notice.GetValue(idle);
            Quaternion headLocal = Quaternion.Inverse(chest.rotation) * head.rotation;
            if (time is >= 1.77f and < FarLeftAt) nearNotice = noticing;
            // Hold the same screen position for several seconds to cover both
            // an inactivity time-out and a distance cutoff.
            if (time is >= 5.25f and < FarRightAt)
            {
                farLeftNotice = noticing;
                farLeftHead = headLocal;
            }
            if (time is >= 6.33f and < LeaveAt)
            {
                farRightNotice = noticing;
                farRightHead = headLocal;
            }
            if (time is >= 7.3f and < ReturnAt)
            {
                goneNotice = noticing;
                relaxedHead = headLocal;
            }
            if (time >= 8.1f) returnNotice = noticing;
        }

        static void Point(float? side)
        {
            if (pointerSide == side) return;
            pointerSide = side;
            var camera = controls.PointerCamera;
            if (camera == null) throw new InvalidOperationException("No pointer camera for idle replay.");
            if (!side.HasValue)
            {
                input.ScreenPosition = camera.pixelRect.min - Vector2.one * 16f;
                return;
            }
            input.ScreenPosition = camera.WorldToScreenPoint(controls.GrabPoint
                + controls.transform.right * (side.Value * controls.BodyLength));
            if (Mathf.Abs(side.Value) > 1f && !camera.pixelRect.Contains(input.ScreenPosition))
                throw new InvalidOperationException($"Far pointer at {side.Value:F1} BL is outside the test camera.");
        }

        static void Finish(bool ended)
        {
            float headTurn = Quaternion.Angle(farLeftHead, farRightHead);
            float headRelease = Quaternion.Angle(farRightHead, relaxedHead);
            float pitch = breathMax - breathMin, roll = rollMax - rollMin;
            bool pass = ended && !selectedAtRest && maxDrift < 0.025f && maxRootTurn < 1f
                && pitch is > 4f and < 20f && roll is > 2f and < 12f
                && nearNotice > 0.9f && farLeftNotice is > 0.55f and < 0.75f && farRightNotice is > 0.55f and < 0.75f
                && headTurn is > 10f and < 26f && headRelease is > 5f and < 15f && goneNotice < 0.02f && returnNotice > 0.9f
                && becameSelected && activeWeight < 0.02f && activeNotice < 0.02f && parkedAt > 0f
                && stood && !aimedBeforeStanding && risingAimError < 2f && risingRootTurn < 2f && guidedAfterStanding && uprightRootTurn > 10f;
            Debug.Log($"[{Key}] {(pass ? "GREEN" : "RED")}: pitch/roll={pitch:F1}°/{roll:F1}°, drift={maxDrift:F4} BL, root turn={maxRootTurn:F2}°, "
                + $"selected at rest={selectedAtRest}, notice near/far L/far R/off/return={nearNotice:F2}/{farLeftNotice:F2}/{farRightNotice:F2}/{goneNotice:F2}/{returnNotice:F2}, "
                + $"head turn/release={headTurn:F1}°/{headRelease:F1}°, active pose/notice={activeWeight:F3}/{activeNotice:F3}, back at idle={parkedAt:F2}s, "
                + $"stood={stood}, early guide={aimedBeforeStanding}, rise aim/root turn={risingAimError:F1}°/{risingRootTurn:F1}°, "
                + $"upright guide={guidedAfterStanding}, upright turn={uprightRootTurn:F1}°");
            SessionState.EraseBool(Key);
            EditorApplication.isPlaying = false;
            if (Application.isBatchMode) EditorApplication.delayCall += () => EditorApplication.Exit(pass ? 0 : 1);
        }
    }
}
