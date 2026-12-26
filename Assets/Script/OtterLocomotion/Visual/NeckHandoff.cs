using UnityEngine;

namespace OtterLocomotion {
    // After NeckLook (190), before held objects (200), paw targets and water contacts.
    // The source solver owns pose transitions. This layer adds only inertia.
    [DefaultExecutionOrder(195)]
    public sealed class NeckHandoff : MonoBehaviour {
        readonly Transform[] chain=new Transform[OtterRig.Neck.Length];
        readonly Quaternion[] last=new Quaternion[OtterRig.Neck.Length];
        readonly Vector3[] rate=new Vector3[OtterRig.Neck.Length];
        internal float TargetStep {get; private set;}
        Quaternion lastTarget;
        OtterControls input;
        PathRider track;
        readonly Quaternion[] target=new Quaternion[OtterRig.Neck.Length];
        bool ready;

        void Start(){
            input=GetComponent<OtterControls>();
            track=GetComponent<PathRider>();
            if(!input || !track){enabled=false;return;}
            for(int k=0;k<chain.Length;k++){
                chain[k]=OtterRig.FindActiveBone(transform,OtterRig.Neck[k]);
                if(!chain[k]){enabled=false;return;}
            }
        }
        void OnDisable(){ready=false;}

        // Critically damped rotation in the tangent space of the previous
        // displayed pose. Take the short arc even if the solver flips q to -q.
        Quaternion Follow(int k,Quaternion goal,float dt,bool agile){
            if(!ready || dt>.12f){
                rate[k]=Vector3.zero;
                return goal;
            }
            var q=goal*Quaternion.Inverse(last[k]);
            var v=new Vector3(q.x,q.y,q.z);
            float len=v.magnitude;
            Vector3 error=len>1e-7f?v*(2*Mathf.Rad2Deg*Mathf.Atan2(len,Mathf.Abs(q.w))*Mathf.Sign(q.w)/len):Vector3.zero;
            // Retain quick, intentional turns and the full arc of an airborne roll.
            float frequency=agile?89f:54f;
            float decay=Mathf.Exp(-frequency*dt);
            Vector3 tangent=rate[k]-frequency*error;
            Vector3 step=error*(1-decay)+tangent*(dt*decay);
            rate[k]=(rate[k]-frequency*dt*tangent)*decay;
            return (Quaternion.AngleAxis(step.magnitude,step)*last[k]).normalized;
        }

        void LateUpdate(){
            float dt=Time.deltaTime;
            if(dt<=0)return;
            bool agile=track.Maneuvering || input.SwimmingToBall || input.PawsBusy || track.JumpActive;
            // Record solver rotations before moving a parent. Transport each
            // segment offset with the filtered parent, preserving its length.
            for(int k=0;k<chain.Length;k++)target[k]=chain[k].rotation;
            TargetStep=ready?Quaternion.Angle(lastTarget,target[target.Length-1]):0;
            lastTarget=target[target.Length-1];
            Vector3 point=chain[0].position;
            for(int k=0;k<chain.Length;k++){
                var bone=chain[k];
                var turn=Follow(k,target[k],dt,agile);
                var next=k+1<chain.Length?point+turn*(Quaternion.Inverse(bone.rotation)*
                    (chain[k+1].position-bone.position)):point;
                bone.SetPositionAndRotation(point,turn);
                point=next;
                last[k]=turn;
            }
            ready=true;
        }
    }
}
