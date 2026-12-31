using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using OtterLocomotion.Testing;
using Object = UnityEngine.Object;

namespace OtterLocomotion.Playground
{
    // Batch Play Mode regression. Only the input is scripted. Leave the actual controller,
    // swim trajectory, IK, camera, contact sampling and render pipeline enabled.
    public static class RiverPlaytest
    {
        const string StartKey = "Otter.RiverPlaytest";
        const string Output = "Library/RiverPlaytest";

        public static void Run()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("Run in batch mode.");
            EditorSceneManager.OpenScene("Assets/Scenes/CrestPlayground.unity");
            SessionState.SetBool(StartKey,true);
            EditorApplication.EnterPlaymode();
        }

        sealed class Keys : OtterControls.IInput, OtterControls.IJumpInput
        {
            public int frame;
            public bool flowTest, interrupt, lookout;
            public string obstacle;
            public bool PaceTest => obstacle is "open" or "glide" or "graze" or "exit";
            public int Surface => flowTest ? 670 : 440;
            public int swimPress = 61;
            public bool Go => lookout ? frame is >= 153 and < 158 or >= 270 and < 275
                : frame >= swimPress && frame < swimPress + 5
                || obstacle is not ("back" or "roll") && frame is >= 164 and < 169
                || obstacle == "sprint" && frame >= 206
                || obstacle == null && !flowTest && frame is >= 536 and < 820;
            public bool Dive => !lookout && obstacle switch
            {
                "dive" => frame is >= 262 and < 267,
                "roll" => frame is >= 495 and < 500,
                null => frame is >= 301 and < 306 || frame >= Surface && frame < Surface + 5,
                _ => false
            };
            public float ContactYaw()
            {
                if (PaceTest) return frame >= 550 ? -60 : obstacle == "graze" && frame >= 400 ? 10 : 0;
                if (obstacle == "coast") return frame < 250 ? 0 : frame < 560 ? 35 : frame < 700 ? 10 : frame < 800 ? 0 : -70;
                if (obstacle == "rock") return frame < 700 ? 0 : 180;
                if (obstacle == "corner") return frame < 850 ? 22 : -150;
                if (obstacle == "reverse") return frame < 215 ? 0 : frame < 700 ? 90 : -90;
                // Press straight in, nudge in each direction, then pull away.
                float angle = frame < 215 ? 0 : frame < 550 ? 90 : frame < 625 ? 45 : frame < 700 ? 135 : -70;
                return obstacle == "back" ? -angle : angle;
            }
            public bool JumpDown => obstacle == null && !flowTest && !lookout && frame == 665;
            public bool Back => lookout ? DoubleTap(40) || DoubleTap(461) || frame is >= 575 and < 579
                : interrupt && DoubleTap(54);
            bool DoubleTap(int start) => frame - start is >= 0 and < 4 or >= 10 and < 14;
            public Vector2 ScreenPosition { get; set; }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Start()
        {
            if (!SessionState.GetBool(StartKey, false)) return;
            SessionState.EraseBool(StartKey);
            try
            {
                Time.captureFramerate = 50;
                var contacts = Object.FindFirstObjectByType<OtterWaterContacts>();
                var controls = contacts.GetComponent<OtterControls>();
                var rider = contacts.GetComponent<PathRider>();
                var particles = contacts.particles;
                var cam = controls.PointerCamera;
                var keys = new Keys();
                var limbs = contacts.GetComponent<LimbStrokeAnimator>();
                var coat = contacts.GetComponent<CoatMotion>();
                var river = contacts.river;
                var args = Environment.GetCommandLineArgs();
                if (Array.IndexOf(args, "-interactionCheck") >= 0)
                {
                    InteractionPlaytest.Start(controls, river, Array.IndexOf(args, "-requireCrest") >= 0);
                    return;
                }
                if (Array.IndexOf(args, "-pickup") >= 0)
                {
                    PickupPlaytest.Start(controls, river, cam, args);
                    return;
                }
                // Keep the first stroke aligned with the existing trace.
                bool midRoll = Array.IndexOf(args, "-interruptRoll") >= 0;
                bool interrupt = midRoll || Array.IndexOf(args, "-interruptRise") >= 0;
                keys.interrupt = interrupt;
                if (interrupt) keys.swimPress = midRoll ? 75 : 69;
                keys.lookout = Array.IndexOf(args, "-lookout") >= 0;
                bool wide = keys.lookout && Array.IndexOf(args, "-ultrawide") >= 0;
                float normalSize = 0, lastSize = 0, maxSizeStep = 0, anchorError = 0;
                Vector2 normalAnchor = default;
                var rise = controls.GetComponent<Periscope>();
                bool beganRise = false;
                Quaternion lastChest = default, lastLeft = default, lastRight = default;
                float peakWrist = 0;
                Vector3 lastNose = default, noseStep = default;
                float peakTurn = 0, peakJolt = 0, peakPitchStep = 0, lastPitch = 0;
                int index = Array.IndexOf(args, "-flowCase");
                keys.flowTest = index >= 0;
                string output = keys.lookout ? Path.Combine(Output, wide ? "lookout-wide" : "lookout") : Output, mode = null;
                if (keys.flowTest)
                {
                    mode = args[index+1];
                    switch (mode)
                    {
                        case "still": river.current = 0; break;
                        case "with": river.currentAngle = 180; river.shear = 0; break;
                        case "against": river.currentAngle = 0; river.shear = 0; break;
                        case "cross": river.currentAngle = 90; river.shear = 0; break;
                        case "river": break;
                        default: throw new ArgumentException("Unknown flow case");
                    }
                    output = Path.Combine(Output,mode);
                }
                int test = Array.IndexOf(args, "-obstacleCase");
                Collider rock = null;
                var banks = Object.FindFirstObjectByType<RiverBanks>().GetComponents<BoxCollider>();
                if (test >= 0)
                {
                    keys.obstacle = args[test+1];
                    switch (keys.obstacle)
                    {
                        case "bank": case "back": case "sprint": case "dive": case "contact": case "roll": break;
                        case "open": case "glide": case "graze": case "exit": case "reverse": case "coast":
                            river.current = 0;
                            break;
                        case "drift":
                            river.currentAngle = 90;
                            river.current = .18f;
                            river.shear = 0;
                            break;
                        case "corner":
                            controls.GetComponent<Rigidbody>().position += Vector3.forward * 13;
                            break;
                        case "rock":
                            var stone = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                            stone.transform.position = new Vector3(0, -.57f, 4);
                            stone.transform.localScale = new Vector3(.62f, .72f, .62f);
                            rock = stone.GetComponent<Collider>();
                            break;
                        default: throw new ArgumentException("Unknown obstacle case");
                    }
                    output = Path.Combine(Output, keys.obstacle);
                }
                float minGap = float.MaxValue, heldZ = 0, drift = 0, left = 0, right = 0, pullAway = 0, atWall = 0;
                float approach = 0, first = 0, along = 0, leaving = 0, flowZ = 0;
                float windowZ = 0, slowestWindow = float.PositiveInfinity;
                Vector3 departure = default;
                var csv = new StringBuilder("frame,x,y,z,depth,lines,segments,pawBendMM,webBendMM,coatPressure,coatDrift,loft,yaw,muzzleX,muzzleZ\n");
                int swept = 0, lineFrames = 0, earlyLines = 0;
                float pawBend = 0, webBend = 0;
                controls.InputOverride = keys;
                bool video = Array.Exists(Environment.GetCommandLineArgs(), arg => arg == "-riverFrames");
                bool nearBank = Array.Exists(Environment.GetCommandLineArgs(), arg => arg == "-nearBank");
                var target = wide ? new RenderTexture(1536,432,24) : new RenderTexture(1152,648,24);
                var image = new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
                cam.targetTexture = target;
                Directory.CreateDirectory(output);
                int deep = 0, maxAir = 0, maxSpray = 0, maxFoam = 0;
                int deepChanges = 0, prev = 0;
                bool jumped = false, surfaced = false, idle = false;
                int beforeDive = 0, beforeFlight = 0;
                bool diveEntry = false;
                new GameObject("River test").AddComponent<MotionLabTick>().tick = Step;

                void Step()
                {
                    if (Time.frameCount < 8) return;
                    try
                    {
                        int f = keys.frame;
                        float yaw = f < 193 ? 0 : f < 286 ? Mathf.Sin((f-193)*.0675f)*47 : 0;
                        if (keys.lookout) yaw = f is >= 105 and < 140 ? 35 : f is >= 519 and < 575 ? -40 : 0;
                        if (nearBank && f < 290) yaw = 50;
                        // Return to open water to leave room for the jump planner's clearance envelope.
                        if (nearBank && f >= 490 && f < 610) yaw = -48;
                        if (keys.flowTest)
                            yaw = f < 385 ? 0 : f < 450 ? -65 : f < 547 ? 69 : f < 607 ? -65 : 0;
                        if (keys.obstacle != null) yaw = keys.ContactYaw();
                        // Simulate inheriting a blocked position from a pose transition.
                        if (keys.obstacle == "contact" && f == 310)
                        {
                            var body = controls.GetComponent<Rigidbody>();
                            var blocked = body.position;
                            blocked.x = 1.71f;
                            body.position = blocked;
                            body.velocity = Vector3.zero;
                        }
                        var aim = Quaternion.Euler(0,yaw,0)*Vector3.forward;
                        keys.ScreenPosition = cam.WorldToScreenPoint(controls.SurfaceAimOrigin + aim * 2.5f * controls.BodyLength);
                        maxAir = Mathf.Max(maxAir,particles.AirCount);
                        maxSpray = Mathf.Max(maxSpray,particles.SprayCount);
                        maxFoam = Mathf.Max(maxFoam,particles.FoamCount);
                        jumped |= rider.JumpAirborne;
                        surfaced |= f > keys.Surface + 20 && f < keys.Surface + 145 && controls.DivePath.Depth < .04f;
                        float paw = 1000 * Mathf.Max(limbs.FlowBend(LimbId.FL).magnitude, limbs.FlowBend(LimbId.FR).magnitude);
                        float web = 1000 * Mathf.Max(limbs.FlowBend(LimbId.HL).magnitude, limbs.FlowBend(LimbId.HR).magnitude);
                        var pos = controls.transform.position;
                        if (keys.PaceTest)
                        {
                            // Same run-up and stroke phase. Introduce a flat bank beside or
                            // behind a steady swimmer without teleporting the rig or its path.
                            if (f == 300) approach = windowZ = pos.z;
                            if (f > 300 && f <= 400 && f % 10 == 0)
                            {
                                slowestWindow = Mathf.Min(slowestWindow, (pos.z - windowZ) / .2f);
                                windowZ = pos.z;
                            }
                            if (f == 400)
                            {
                                approach = (pos.z - approach) / 2;
                                first = pos.z;
                                if (keys.obstacle != "open")
                                {
                                    bool behind = keys.obstacle == "exit";
                                    var wall = Array.Find(banks, b => behind ? b.center.z < -1 : b.center.x > 1);
                                    var side = behind ? Vector3.back : Vector3.right;
                                    wall.center = side * (Vector3.Dot(pos, side) + .52f * controls.RibbonLength + .5f);
                                }
                            }
                            if (f == 410) first = (pos.z - first) / .2f;
                            if (f == 450) along = pos.z;
                            if (f == 550) { along = (pos.z - along) / 2; departure = pos; }
                            if (f == 600) leaving = Vector3.ProjectOnPlane(pos - departure, Vector3.up).magnitude;
                        }
                        if (!coat.Display || !coat.Display.enabled) throw new InvalidOperationException("Coat not active.");
                        var nose = contacts.muzzle.position;
                        if (keys.lookout)
                        {
                            float size = cam.orthographicSize;
                            Vector2 anchor = cam.WorldToViewportPoint(new Vector3(pos.x, river.water.SurfaceY, pos.z));
                            if (f == 30) { normalSize = size; normalAnchor = anchor; }
                            if (f > 30)
                            {
                                maxSizeStep = Mathf.Max(maxSizeStep, Mathf.Abs(size - lastSize) / normalSize);
                                anchorError = Mathf.Max(anchorError, Vector2.Distance(anchor, normalAnchor));
                            }
                            lastSize = size;
                            if (f is 36 or 49 or 135 or 237 or 460 or 470 or 557 or 695)
                            {
                                bool up = f is 135 or 557;
                                var gear = f switch { 237 => Gear.Slow, 460 or 470 => Gear.Cruise, _ => Gear.Park };
                                Bounds patch = river.GetComponent<MeshRenderer>().bounds;
                                float margin = patch.extents.z - Mathf.Abs(patch.center.z - cam.transform.position.z) - size * cam.aspect;
                                bool viewOK = margin >= 0 && controls.Gears.Gear == gear && controls.Gears.Upright == up
                                    && (up ? rise.Weight > .99f && size > 1.25f * normalSize
                                        : rise.Weight < .01f && Mathf.Abs(size / normalSize - 1) < .015f)
                                    && maxSizeStep < .04f && anchorError < .005f;
                                Debug.Log($"[Lookout] {(viewOK ? "PASS" : "FAIL")} f={f} {controls.Gears.Gear} up={rise.Weight:F3} size={size:F3} ratio={size / normalSize:F3} step={maxSizeStep:F4} anchor={anchorError:F4} margin={margin:F3}");
                                if (!viewOK) { EditorApplication.Exit(1); return; }
                            }
                        }
                        else if (f >= 40 && f <= 150 && !nearBank && keys.obstacle == null)
                        {
                            beganRise |= rise.Up;
                            var localNose = nose - pos;
                            var delta = localNose - lastNose;
                            var toChest = Quaternion.Inverse(contacts.chest.rotation);
                            var leftPalm = toChest * contacts.leftPaw.rotation;
                            var rightPalm = toChest * contacts.rightPaw.rotation;
                            if (f >= 42)
                            {
                                peakWrist = Mathf.Max(peakWrist, Mathf.Max(Quaternion.Angle(lastLeft, leftPalm),
                                    Quaternion.Angle(lastRight, rightPalm)));
                                peakTurn = Mathf.Max(peakTurn, Quaternion.Angle(lastChest, contacts.chest.rotation));
                                peakJolt = Mathf.Max(peakJolt, (delta - noseStep).magnitude / controls.BodyLength);
                                peakPitchStep = Mathf.Max(peakPitchStep, Mathf.Abs(rise.Raised - lastPitch));
                            }
                            lastChest = contacts.chest.rotation;
                            lastLeft = leftPalm;
                            lastRight = rightPalm;
                            lastNose = localNose;
                            noseStep = delta;
                            lastPitch = rise.Raised;
                            if (f == 150)
                            {
                                bool smooth = beganRise == interrupt && controls.BackstrokeSteering && peakWrist < 18f
                                    && peakTurn < (midRoll ? 18f : interrupt ? 10f : 4f)
                                    && peakJolt < (midRoll ? .06f : .04f) && peakPitchStep < 7f;
                                Debug.Log($"[Start] {(smooth ? "PASS" : "FAIL")} rise {beganRise}, peak chest step {peakTurn:F2} deg, pitch step {peakPitchStep:F2} deg, wrist step {peakWrist:F2} deg, muzzle second difference {peakJolt:F3} BL");
                                if (!smooth || interrupt) { EditorApplication.Exit(smooth ? 0 : 1); return; }
                            }
                        }
                        csv.AppendLine(FormattableString.Invariant($"{f},{pos.x},{pos.y},{pos.z},{controls.DivePath.Depth},{particles.ActiveLines},{particles.LineSegments},{paw},{web},{coat.Signals.Flow.x},{coat.Signals.Drift.x},{coat.Signals.Flow.w},{controls.transform.eulerAngles.y},{nose.x},{nose.z}"));
                        if (keys.obstacle != null && f >= (keys.obstacle == "contact" ? 375 : 200))
                        {
                            foreach (var wall in banks) CheckGap(wall);
                            if (rock) CheckGap(rock);
                            // Only the wall-normal component is blocked. Separate natural
                            // drift with the river from the player's two lateral inputs.
                            if (f > 475 && f <= 700) flowZ += river.VelocityAt(pos).z * Time.deltaTime;
                            if (f == 475) heldZ = pos.z;
                            if (f == 550) { drift = pos.z - flowZ - heldZ; left = pos.z - flowZ; }
                            if (f == 625) { left = pos.z - flowZ - left; right = pos.z - flowZ; }
                            if (f == 700) { right = pos.z - flowZ - right; atWall = pos.z; pullAway = pos.x; }
                            // A sprint may reach the opposite bank before the test ends.
                            if (f == 875) pullAway = (pullAway - pos.x) * (keys.obstacle == "back" ? -1 : 1);
                            if (keys.obstacle == "corner" && f == 850) atWall = pos.z;
                            if (keys.obstacle == "coast")
                            {
                                if (f == 600) along = pos.z;
                                if (f == 800) { along = (pos.z - along) / 4; departure = pos; }
                            }
                            void CheckGap(Collider obstacle)
                            {
                                minGap = Mathf.Min(minGap, (obstacle.ClosestPoint(nose) - nose).magnitude);
                                minGap = Mathf.Min(minGap, (obstacle.ClosestPoint(pos) - pos).magnitude);
                            }
                        }
                        int total = contacts.WakeEvents + contacts.PawEvents + contacts.WebEvents;
                        if (f < 301 && particles.LineSegments > 0) earlyLines++;
                        if (f == 38) idle = total == 0 && maxAir + maxSpray + maxFoam == 0;
                        if (f == 301) beforeDive = contacts.Entries;
                        if (f == keys.Surface) diveEntry = contacts.Entries > beforeDive;
                        if (f == 735) beforeFlight = contacts.Entries;
                        if (contacts.chest.position.y < -.6f && contacts.tail.position.y < -.4f)
                        {
                            deep++;
                            deepChanges += total - prev;
                            swept |= particles.ActiveLines;
                            if (particles.LineSegments > 0) lineFrames++;
                            pawBend = Mathf.Max(pawBend, paw);
                            webBend = Mathf.Max(webBend, web);
                        }
                        prev = total;
                        if (f%25 == 0)
                            Debug.Log($"[River] {f} {controls.Gears.Gear} {controls.transform.position:F2} events {contacts.WakeEvents}/{contacts.PawEvents}/{contacts.WebEvents}/{contacts.Entries} air {particles.AirCount} spray {particles.SprayCount} foam {particles.FoamCount}");
                        if (video ? f%2 == 0 : f%50 == 0)
                        {
                            cam.Render();
                            var old = RenderTexture.active;
                            RenderTexture.active = target;
                            image.ReadPixels(new Rect(0,0,target.width,target.height),0,0);
                            RenderTexture.active = old;
                            File.WriteAllBytes($"{output}/f{f:D4}.png",image.EncodeToPNG());
                        }
                        if (++keys.frame < (keys.lookout ? 700 : keys.PaceTest ? 625 : keys.obstacle == "corner" ? 1100 : keys.obstacle != null ? 950 : 850)) return;
                        File.WriteAllText($"{output}/motion.csv",csv.ToString());
                        if (keys.lookout) { EditorApplication.Exit(0); return; }
                        if (keys.PaceTest)
                        {
                            // Compare like durations across the stroke cycle. At 10 degrees
                            // only the component parallel to the bank should survive contact.
                            float parallel = approach * (keys.obstacle == "graze" ? Mathf.Cos(10f * Mathf.Deg2Rad) : 1f);
                            bool okPace = approach > .3f && minGap > .005f && (keys.obstacle == "open" || minGap < .35f)
                                && first > Mathf.Max(.93f * approach, .98f * slowestWindow)
                                && along > .985f * parallel && leaving > .9f * approach
                                && pos.x < departure.x - .15f;
                            Debug.Log($"[Contact] {keys.obstacle} {(okPace ? "PASS" : "FAIL")} approach {approach:F3}, first 0.2s {first:F3}, along {along:F3}, leaving 1s {leaving:F3}, gap {minGap:F3}");
                            EditorApplication.Exit(okPace ? 0 : 1);
                            return;
                        }
                        if (keys.obstacle != null)
                        {
                            if (keys.obstacle == "coast")
                            {
                                bool coast = minGap > .005f && departure.x > 1.55f && along > .54f && pos.x < departure.x - .8f;
                                Debug.Log($"[Contact] coast {(coast ? "PASS" : "FAIL")} gap {minGap:F3}, along {along:F3}, pull away {departure.x - pos.x:F3}");
                                EditorApplication.Exit(coast ? 0 : 1);
                                return;
                            }
                            bool passed = minGap > .005f && minGap < .35f && (keys.obstacle switch
                            {
                                "rock" => atWall < 4 && pos.z < atWall - .65f,
                                "corner" => atWall > 17 && pos.z < atWall - .65f,
                                "reverse" => Mathf.Abs(drift) + Mathf.Abs(left) + Mathf.Abs(right) < .05f && pullAway > .65f,
                                _ => Mathf.Abs(drift) < .10f && left > .06f && right < -.06f
                                    && pullAway > .65f && (keys.obstacle is not ("dive" or "roll") || deep > 50)
                            });
                            Debug.Log($"[Contact] {keys.obstacle} {(passed ? "PASS" : "FAIL")} gap {minGap:F3}, drift {drift:F3}, nudges {left:F3}/{right:F3}, pull away {pullAway:F2}, wall Z {atWall:F2}, end {pos:F2}");
                            EditorApplication.Exit(passed ? 0 : 1);
                            return;
                        }
                        Debug.Log($"[Flow] lines {swept}, active {lineFrames}, before dive {earlyLines}, max sweep offsets {pawBend:F2}/{webBend:F2} mm");
                        Debug.Log($"[River] idle {idle}, events {contacts.WakeEvents}/{contacts.PawEvents}/{contacts.WebEvents}/{contacts.Entries}, dive {diveEntry}, deep {deep}, deepChanges {deepChanges}, surface {surfaced}, jumped {jumped}, max bubbles {maxAir}, spray {maxSpray}, foam {maxFoam}");
                        // Uniform water carries the whole rig together. A bend from local
                        // flow differences should only appear in the sheared river.
                        bool flowOk = !keys.flowTest || (mode == "river"
                            ? pawBend > .1f && webBend > .1f
                            : pawBend < .01f && webBend < .01f);
                        bool ok = idle && flowOk && earlyLines == 0
                            && contacts.WakeEvents > 0 && contacts.PawEvents > 0 && contacts.WebEvents > 0
                            && diveEntry && (keys.flowTest ? swept == 15 : jumped && contacts.Entries > beforeFlight)
                            && maxAir > 0 && maxSpray > 0 && maxFoam > 0 && deep > 20 && deepChanges == 0 && surfaced && lineFrames > 0;
                        Debug.Log(ok ? "[River] PASS" : "[River] FAIL");
                        EditorApplication.Exit(ok ? 0 : 1);
                    }
                    catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
                }
            }
            catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }
    }
}
