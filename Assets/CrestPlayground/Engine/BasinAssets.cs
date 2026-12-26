using UnityEngine;

namespace OtterBasin
{
    // Pin the compute shaders and spectrum in player builds. No licensed assets
    // are included in the repo. Without the embedded package the factory is null.
    public sealed class BasinAssets : ScriptableObject
    {
        public Object rendererResources, riverSpectrum;
        public static System.Func<GameObject, IBasin> Create;
    }

    public interface IBasin
    {
        void Install(Transform swimmer, Material surface, Transform[] contacts, float height);
        void Wind(float speed, float direction);
        bool Sample(Vector3 position, bool background, out float rise);
    }
}
