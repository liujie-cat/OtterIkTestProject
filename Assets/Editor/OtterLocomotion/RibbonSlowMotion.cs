using UnityEditor;
using UnityEngine;

namespace OtterLocomotion.EditorTools
{
    [InitializeOnLoad]
    static class RibbonSlowMotion
    {
        const string MenuPath = "Tools/Otter Locomotion/Ribbon Slow Motion (32%)";
        static bool active;
        static float timeScale;

        static RibbonSlowMotion()
        {
            AssemblyReloadEvents.beforeAssemblyReload += Restore;
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.ExitingPlayMode) Restore();
            };
        }

        [MenuItem(MenuPath)]
        static void Toggle()
        {
            if (active)
            {
                Restore();
                return;
            }
            timeScale = Time.timeScale;
            // Keep the same simulated seconds per physics tick, so this only changes playback speed.
            Time.timeScale = 0.32f * timeScale;
            active = true;
        }

        [MenuItem(MenuPath, true)]
        static bool Validate()
        {
            Menu.SetChecked(MenuPath, active);
            return EditorApplication.isPlaying && (active || Time.timeScale > 0f);
        }

        static void Restore()
        {
            if (!active) return;
            Time.timeScale = timeScale;
            active = false;
        }
    }
}
