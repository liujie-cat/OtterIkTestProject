#if UNITY_EDITOR
using UnityEngine;

namespace OtterLocomotion.Testing
{
    // One call per rendered simulation frame, after the pose, secondary motion and camera.
    // EditorApplication.update is not synchronised to LateUpdate.
    [DefaultExecutionOrder(30000), AddComponentMenu("")]
    public sealed class MotionLabTick : MonoBehaviour
    {
        public System.Action tick;
        public bool recording;
        public float seconds;
        void LateUpdate() => tick?.Invoke();
        void OnGUI()
        {
            if (recording)
                GUI.Box(new Rect(Screen.width - 164, 12, 152, 26), $"● REC  {seconds:F1}s   F8");
        }
    }
}
#endif
