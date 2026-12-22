using System;
using System.IO;
using System.Text;
using OtterLocomotion.Testing;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace OtterLocomotion.EditorTools
{
    // Run each entry point from a fresh OtterDemo. Same gear presses and world aim,
    // with separate simulations so the second run never consumes the first run's poses.
    public static class RigTurnPlayModeSelfTest
    {
        const string State = "Otter.RigTurn.Test";
        sealed class Input : OtterControls.IInput
        {
            public int frame;
            public bool Go => frame is >= 10 and < 14 or >= 38 and < 42 or >= 480 and < 484 or >= 980;
            public bool Dive => false;
            public bool Back => false;
            public Vector2 ScreenPosition { get; set; }
        }

        static Input keys;
        static OtterControls controls;
        static PathRider rider;
        static LimbStrokeAnimator strokes;
        static WebThrust webs;
        static float earlySwing, leftSwing, rightSwing;
        static AdvancedTwoBoneIK[] chains;
        static Vector3 forward, origin;
        static StringBuilder csv;
        static float minLimit, maxLimit;
        static float backDistance, peakCourseError, peakBend, headingAdvance;
        static float leftHipBank, rightHipBank;
        static Vector2 sweepLeftTurn, sweepRightTurn;
        static Vector3 lastPosition;

        public static void Run() => Enter(RigTurnMode.Apply);
        public static void RunObserve() => Enter(RigTurnMode.Observe);

        static void Enter(RigTurnMode mode)
        {
            EditorSceneManager.OpenScene(OtterTestSceneSetup.ScenePath);
            SessionState.SetInt(State, (int)mode);
            EditorApplication.EnterPlaymode();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Start()
        {
            int mode = SessionState.GetInt(State, -1);
            if (mode < 0) return;
            SessionState.EraseInt(State);
            Time.captureFramerate = 50;
            controls = UnityEngine.Object.FindFirstObjectByType<OtterControls>();
            controls.InputOverride = keys = new Input();
            rider = controls.GetComponent<PathRider>();
            strokes = controls.GetComponent<LimbStrokeAnimator>();
            webs = controls.GetComponent<WebThrust>();
            earlySwing = leftSwing = rightSwing = 0f;
            rider.rigTurn.mode = (RigTurnMode)mode;
            chains = OtterRig.FindLimbChains(controls.transform);
            forward = controls.transform.forward;
            origin = controls.transform.position;
            minLimit = float.PositiveInfinity;
            maxLimit = 0f;
            sweepLeftTurn = sweepRightTurn = Vector2.zero;
            backDistance = peakCourseError = peakBend = headingAdvance = 0f;
            leftHipBank = rightHipBank = 0f;
            csv = new StringBuilder("frame,gait,aim,yaw,x,z,left,right,ribbonK,kneeL,kneeR,lumbar,chest,ankleSweepL_BL,ankleSweepR_BL,pushL_N,pushR_N\n");
            new GameObject("Rig turn test").AddComponent<MotionLabTick>().tick = Step;
        }

        static float Knee(LimbId limb)
        {
            var ik = chains[(int)limb];
            Vector3 mid = ik.mid.bone.position;
            return Vector3.Angle(ik.root.bone.position - mid, ik.end.bone.position - mid);
        }

        static void Step()
        {
            if (Time.frameCount < 4) return;
            try
            {
                int f = keys.frame;
                float angle = f < 155 ? 0 : f < 305 ? 90 : f < 460 ? -72 : f < 650 ? 0 :
                    f < 805 ? -94 : f < 964 ? 72 : f < 1140 ? 0 : f < 1280 ? 130 : -32;
                Vector3 aim = Quaternion.AngleAxis(angle, Vector3.up) * forward;
                keys.ScreenPosition = controls.PointerCamera.WorldToScreenPoint(controls.SurfaceAimOrigin + 2.5f * controls.BodyLength * aim);
                var bend = rider.SuggestedBend;
                Vector3 pos = Quaternion.Inverse(Quaternion.LookRotation(forward)) * (controls.transform.position - origin);
                float yaw = Vector3.SignedAngle(forward, controls.transform.forward, Vector3.up);
                var nodes = rider.composer.decoupler.shadowNodes;
                float Swing(int i) => Mathf.Asin(Mathf.Clamp(nodes[i].InverseTransformDirection(nodes[i + 1].forward).x, -1f, 1f)) * Mathf.Rad2Deg;
                float k = 1f / (controls.DolphinTurnRadiusBL * controls.RibbonLength);
                var gait = controls.Gears.Gait;
                var sweep = new Vector2(strokes.HindSweepBend(LimbId.HL), strokes.HindSweepBend(LimbId.HR)) / controls.BodyLength;
                if (f >= 155 && f < 460)
                {
                    if (!controls.BackstrokeSteering || gait != Gait.SupineAlternate)
                        throw new Exception($"The backstroke lost its path at frame {f}.");
                    // Supine, HL is on the right. Allow the bend to reach the hips before the
                    // inside leg opens, even when the pointer reverses in a single tick.
                    bool right = f < 305;
                    if (right) sweepRightTurn = Vector2.Max(sweepRightTurn, sweep);
                    else sweepLeftTurn = Vector2.Max(sweepLeftTurn, sweep);
                    float swing = strokes.KickYaw(right ? LimbId.HL : LimbId.HR);
                    if (f - (right ? 155 : 305) < 10) earlySwing = Mathf.Max(earlySwing, Mathf.Abs(swing));
                    if (right) rightSwing = Mathf.Max(rightSwing, swing);
                    else leftSwing = Mathf.Max(leftSwing, swing);
                    Vector3 step = Vector3.ProjectOnPlane(pos - lastPosition, Vector3.up);
                    backDistance += step.magnitude / controls.BodyLength;
                    if (step.sqrMagnitude > 1e-9f)
                        peakCourseError = Mathf.Max(peakCourseError, Vector3.Angle(Quaternion.Euler(0f, yaw, 0f) * Vector3.forward, step));
                    peakBend = Mathf.Max(peakBend, k);
                    float bank = Mathf.Asin(Mathf.Clamp(nodes[0].right.y, -1f, 1f)) * Mathf.Rad2Deg;
                    if (f < 305) rightHipBank = Mathf.Max(rightHipBank, bank);
                    else leftHipBank = Mathf.Max(leftHipBank, -bank);
                    if (f < 305 && headingAdvance == 0f && Mathf.Abs(Mathf.DeltaAngle(yaw, 90f)) < 15f)
                        headingAdvance = backDistance;
                }
                lastPosition = pos;
                csv.AppendLine(FormattableString.Invariant($"{f},{gait},{angle},{yaw},{pos.x},{pos.z},{bend.limit.x},{bend.limit.y},{k},{Knee(LimbId.HL)},{Knee(LimbId.HR)},{Swing(1)},{Swing(2)},{sweep.x},{sweep.y},{webs.Push(LimbId.HL)},{webs.Push(LimbId.HR)}"));
                if (f >= 90)
                {
                    if (!bend.Valid || !(bend.limit.x > 0f && bend.limit.y > 0f) || !float.IsFinite(yaw))
                        throw new Exception($"Invalid bend or heading at frame {f}.");
                    minLimit = Mathf.Min(minLimit, bend.limit.x);
                    maxLimit = Mathf.Max(maxLimit, bend.limit.x);
                }
                if (f is 304 or 459 or 804 or 963 or 1279 or 1439)
                {
                    var expected = f < 480 ? Gait.SupineAlternate : f < 980 ? Gait.ProneTogether : Gait.Dolphin;
                    if (gait != expected || Mathf.Abs(Mathf.DeltaAngle(yaw, angle)) > 15f)
                        throw new Exception($"Frame {f} reached {yaw:F1}° in {gait}, expected {angle}° in {expected}.");
                }
                if (++keys.frame < 1440) return;
                float pace = backDistance / ((460 - 155) / 50f);
                if (leftHipBank < 12f || rightHipBank < 12f)
                    throw new Exception($"Backstroke hip bank L/R {leftHipBank:F1}°/{rightHipBank:F1}°.");
                Debug.Log($"[Backstroke] hip bank L/R {leftHipBank:F1}°/{rightHipBank:F1}°.");
                if (earlySwing > .1f * strokes.hindTurn.innerYaw || Mathf.Min(leftSwing, rightSwing) <= strokes.hindTurn.outerYaw)
                    throw new Exception($"Backstroke kick started too early or stayed flat. First 0.2s {earlySwing:F1}°, L/R {leftSwing:F1}°/{rightSwing:F1}°.");
                Debug.Log($"[Backstroke] initial swing {earlySwing:F1}°, peak L/R {leftSwing:F1}°/{rightSwing:F1}°.");
                // A turning body and a rotated foot can still hide a straight ankle path.
                Debug.Log($"[Backstroke] ankle sweep HL/HR in BL, left turn {sweepLeftTurn:F4}, right turn {sweepRightTurn:F4}.");
                var both = Vector2.Min(sweepLeftTurn, sweepRightTurn);
                if (!(both.x > .001f && both.y > .001f))
                    throw new Exception("A backstroke ankle lost its hip-path correction during a turn.");
                if (!(sweepLeftTurn.x > sweepLeftTurn.y && sweepRightTurn.y > sweepRightTurn.x))
                    throw new Exception("The outside ankle did not switch sides with the bend.");
                if (peakCourseError > 6f || pace < 0.95f || headingAdvance < 0.9f || peakBend < 0.5f)
                    throw new Exception($"Backstroke course error {peakCourseError:F1}°, pace {pace:F2} BL/s, reach {headingAdvance:F2} BL, peak {peakBend:F2}/m.");
                Debug.Log($"[Backstroke] course error {peakCourseError:F1}°, pace {pace:F2} BL/s, reach {headingAdvance:F2} BL, peak {peakBend:F2}/m.");
                if (maxLimit - minLimit < 0.25f) throw new Exception("No appreciable change in the rig limit across gaits.");
                Directory.CreateDirectory("Logs");
                File.WriteAllText($"Logs/RigTurn-{rider.rigTurn.mode}.csv", csv.ToString());
                Debug.Log($"[RigTurn] GREEN {rider.rigTurn.mode}  {minLimit:F2}..{maxLimit:F2}/m");
                Finish(0);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                Finish(1);
            }
        }

        static void Finish(int code)
        {
            controls.InputOverride = null;
            Time.captureFramerate = 0;
            if (Application.isBatchMode) EditorApplication.Exit(code);
            else EditorApplication.ExitPlaymode();
        }
    }
}
