#if UNITY_STANDALONE
using System;
using System.IO;
using UnityEngine;

namespace OtterLocomotion.Testing
{
    // Same gesture edges and world aim in either host. No pose/physics overrides.
    [DefaultExecutionOrder(3000)]
    public sealed class TransitionCheck : MonoBehaviour, OtterControls.IInput, OtterControls.IRibbonInput, OtterControls.IJumpInput
    {
        static readonly string[] Args = Environment.GetCommandLineArgs();
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void StartCheck()
        {
            int i = Array.IndexOf(Args,"-transition");
            if (!Application.isBatchMode || i < 0 || i+1 >= Args.Length) return;
            var check = new GameObject("Transition check").AddComponent<TransitionCheck>();
            check.mode = Args[i+1];
            Time.captureFramerate = 60;
        }

        string mode;
        Vector3 approach;
        int f, jumpAt=266, launchFrame=-1, events;
        float swimSize, uprightSize;
        Camera eye;
        float peakSpine, peakHead, largestStep, previousStation;
        bool jumped, airborne, landed, returned, stood, dived, dolphin, prone;
        OtterControls controls;
        PathRider rider;
        Transform head, chest;
        Quaternion lastHead, lastChest;
        Vector3 lastHeadAt;
        StreamWriter log;
        bool Tap(int start) => f >= start && f < start+5;
        bool Jump => mode=="jump";
        bool DiveTest => mode=="dive";
        bool ReturnSwim => !Jump && !DiveTest && Array.IndexOf(Args,"-returnSwim")>=0;
        public bool Go => Tap(40) || Tap(155) || (ReturnSwim && Tap(815)) ||
            (Jump && f>=210 && f<540) ||
            (mode=="dolphin" && f>=340 && f<510);
        public bool Dive => DiveTest && (Tap(414) || Tap(684));
        public bool Back => !Jump && !DiveTest && (Tap(515) || Tap(526));
        public bool JumpDown => Jump && f==jumpAt;
        public Vector2 ScreenPosition => Vector2.one*300;
        public bool Project(Vector2 screen,Vector3 origin,out Vector3 target,out bool idle)
        {
            Vector3 heading = Jump && f<430 ? approach : Vector3.forward;
            target=origin+heading*1.3f;
            idle=false;
            return true;
        }

        void Start()
        {
            controls=FindFirstObjectByType<OtterControls>();
            // Approach the open lane from the spawn position. In a centred
            // pool, swimming diagonally would aim the landing at the wall.
            approach = new Vector3(Mathf.Clamp(-controls.transform.position.x, -.37f, .37f), 0, 1).normalized;
            int at=Array.IndexOf(Args,"-jumpAt");
            if (at>=0 && at+1<Args.Length) jumpAt=int.Parse(Args[at+1]);
            controls.InputOverride=this;
            eye=controls.inputCamera ? controls.inputCamera : Camera.main;
            controls.Control+=OnControl;
            rider=controls.GetComponent<PathRider>();
            head=OtterRig.FindActiveBone(controls.transform,OtterRig.Head);
            chest=OtterRig.FindActiveBone(controls.transform,OtterRig.Chest);
            log=new StreamWriter(Path.ChangeExtension(Application.consoleLogPath,"csv"));
            log.WriteLine("frame,gear,gait,jump,air,ribbon,rolling,up,depth,head,spine,step,x,y,z,headY,chestY,yaw,trackY,tangentY,bank,station,size,eligible,events,reject");
        }

        void OnControl(ControlEvent e)
        {
            if (e.kind==ControlEventKind.Jump) events++;
        }

        void OnDestroy()
        {
            if(controls)controls.Control-=OnControl;
        }

        void Snapshot()
        {
            var cam = controls.inputCamera ? controls.inputCamera : Camera.main;
            if(!cam)return;
            var saved=RenderTexture.active;
            var target=cam.targetTexture;
            var rt=target ? target : RenderTexture.GetTemporary(1280,720,24);
            cam.targetTexture=rt;
            cam.Render();
            RenderTexture.active=rt;
            var tex=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
            tex.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
            File.WriteAllBytes(Path.ChangeExtension(Application.consoleLogPath,null)+"-"+f+".png",tex.EncodeToPNG());
            Destroy(tex);
            RenderTexture.active=saved;
            if(!target){cam.targetTexture=null;RenderTexture.ReleaseTemporary(rt);}
        }

        void LateUpdate()
        {
            if(!controls)return;
            var gears=controls.Gears;
            var pos=controls.transform.position;
            if (Jump && !jumped && rider.JumpActive) launchFrame=f;
            if(f==514)swimSize=eye.orthographicSize;
            if(gears.Upright && controls.LookoutWeight>.999f)uprightSize=eye.orthographicSize;
            jumped|=rider.JumpActive;
            airborne|=rider.JumpAirborne;
            landed|=airborne && !rider.JumpActive;
            returned|=landed && controls.RibbonSteering && gears.Gait==Gait.ProneTogether;
            stood|=gears.Upright && controls.LookoutWeight>.96f;
            dived|=controls.DivePath.Depth>.13f;
            dolphin|=gears.Gait==Gait.Dolphin;
            prone|=gears.Gait==Gait.ProneTogether && controls.RibbonSteering;
            var dh=Quaternion.Angle(lastHead,head.rotation);
            var dc=Quaternion.Angle(lastChest,chest.rotation);
            // Measure the actual handoff, including the end of the recovery
            // bridge. The first launch and the intended roll into prone are excluded.
            float station = rider.Path.Travelled;
            if ((Jump && landed && controls.RibbonSteering) ||
                (!Jump && !DiveTest && f>=526) || (DiveTest && f>=414))
            {
                peakSpine = Mathf.Max(peakSpine,dc);
                peakHead = Mathf.Max(peakHead,dh);
                largestStep = Mathf.Max(largestStep,station-previousStation);
            }
            previousStation = station;
            log.WriteLine(FormattableString.Invariant($"{f},{gears.Gear},{gears.Gait},{rider.JumpStage},{rider.JumpAirborne},{controls.RibbonSteering},{rider.Maneuvering},{controls.LookoutWeight:F4},{controls.DivePath.Depth:F4},{dh:F4},{dc:F4},{Vector3.Distance(lastHeadAt,head.position):F6},{pos.x:F5},{pos.y:F5},{pos.z:F5},{head.position.y:F5},{chest.position.y:F5},{controls.transform.eulerAngles.y:F3},{rider.Path.Present.position.y:F5},{rider.Path.Present.Ahead.y:F6},{rider.Path.Present.roll:F4},{rider.Path.Travelled:F5},{eye.orthographicSize:F5},{gears.JumpEligible},{events},{(int)rider.LastJumpReject}"));
            lastHead=head.rotation;lastChest=chest.rotation;lastHeadAt=head.position;
            bool still = Array.IndexOf(Args,"-stills")>=0 &&
                (f==324 || f==380 || f==410 || f==466 || f==514 || f==601 || f==676 || f==807 || f==960);
            bool film = Array.IndexOf(Args,"-filmFrames")>=0 && f%2==0 &&
                (Jump ? f>=210 && f<630 : f>=480 && f<990);
            if(still || film) Snapshot();
            if(++f<1030)return;
            enabled=false;
            log.Dispose();
            float zoom=uprightSize/Mathf.Max(.001f,swimSize);
            if(Jump)Debug.Log($"LAUNCH edge={jumpAt} events={events} launch={launchFrame} reject={rider.LastJumpReject}");
            else if(!DiveTest)Debug.Log($"LOOKOUT swim={swimSize:F4} upright={uprightSize:F4} zoom={zoom:F4} final={eye.orthographicSize:F4}");
            bool ok=Jump?events==1 && jumped && airborne && landed && returned : DiveTest?dived && !gears.Underwater && controls.DivePath.Depth<.01f :
                stood && Mathf.Abs(zoom-1.42f)<.01f && (mode=="dolphin"?dolphin:prone);
            // At 60 Hz, a 10 cm station would imply a 6 m/s burst in this test lane.
            if(ReturnSwim)ok &= controls.LookoutWeight<.001f && Mathf.Abs(eye.orthographicSize-swimSize)<.001f;
            ok &= largestStep < .10f && peakSpine < 15 && peakHead < 10;
            Debug.Log($"TRANSITION {mode} ok={ok} jump={jumped} air={airborne} landed={landed} returned={returned} upright={stood} prone={prone} dolphin={dolphin} dive={dived} maxStation={largestStep:F4} maxChest={peakSpine:F2} maxHead={peakHead:F2}");
            Application.Quit(ok?0:8);
        }
    }
}
#endif
