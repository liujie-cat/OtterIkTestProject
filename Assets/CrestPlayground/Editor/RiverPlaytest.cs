using System;
using System.IO;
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
            public bool Go => frame is >= 40 and < 45 or >= 61 and < 66 or >= 164 and < 169 or >= 536 and < 820;
            public bool Dive => frame is >= 301 and < 306 or >= 440 and < 445;
            public bool JumpDown => frame == 665;
            public bool Back => false;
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
                controls.InputOverride = keys;
                bool video = Array.Exists(Environment.GetCommandLineArgs(), arg => arg == "-riverFrames");
                bool nearBank = Array.Exists(Environment.GetCommandLineArgs(), arg => arg == "-nearBank");
                var target = new RenderTexture(1152,648,24);
                var image = new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
                cam.targetTexture = target;
                Directory.CreateDirectory(Output);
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
                        if (nearBank && f < 290) yaw = 50;
                        // Return to open water to leave room for the jump planner's clearance envelope.
                        if (nearBank && f >= 490 && f < 610) yaw = -48;
                        var aim = Quaternion.Euler(0,yaw,0)*Vector3.forward;
                        keys.ScreenPosition = cam.WorldToScreenPoint(controls.SurfaceAimOrigin + aim * 2.5f * controls.BodyLength);
                        maxAir = Mathf.Max(maxAir,particles.AirCount);
                        maxSpray = Mathf.Max(maxSpray,particles.SprayCount);
                        maxFoam = Mathf.Max(maxFoam,particles.FoamCount);
                        jumped |= rider.JumpAirborne;
                        surfaced |= f > 460 && f < 536 && controls.DivePath.Depth < .04f;
                        int total = contacts.WakeEvents + contacts.PawEvents + contacts.WebEvents;
                        if (f == 38) idle = total == 0 && maxAir + maxSpray + maxFoam == 0;
                        if (f == 301) beforeDive = contacts.Entries;
                        if (f == 440) diveEntry = contacts.Entries > beforeDive;
                        if (f == 735) beforeFlight = contacts.Entries;
                        if (contacts.chest.position.y < -.6f && contacts.tail.position.y < -.4f)
                        {
                            deep++;
                            deepChanges += total - prev;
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
                            File.WriteAllBytes($"{Output}/f{f:D4}.png",image.EncodeToPNG());
                        }
                        if (++keys.frame < 850) return;
                        Debug.Log($"[River] idle {idle}, events {contacts.WakeEvents}/{contacts.PawEvents}/{contacts.WebEvents}/{contacts.Entries}, dive {diveEntry}, deep {deep}, deepChanges {deepChanges}, surface {surfaced}, jumped {jumped}, max bubbles {maxAir}, spray {maxSpray}, foam {maxFoam}");
                        bool ok = idle && contacts.WakeEvents > 0 && contacts.PawEvents > 0 && contacts.WebEvents > 0
                            && diveEntry && contacts.Entries > beforeFlight
                            && maxAir > 0 && maxSpray > 0 && maxFoam > 0 && deep > 20 && deepChanges == 0 && surfaced && jumped;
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
