using UnityEngine;

namespace OtterLocomotion
{
    // Horizontal water velocity in world metres/second. Sample without changing the simulation.
    public interface IWaterCurrent
    {
        Vector3 VelocityAt(Vector3 point);
    }

    // The slowly varying channel surface, in world metres, without wakes or wind.
    // Height() still supplies the combined waterline for contacts.
    public interface IRiverProfile
    {
        float Elevation(Vector3 point);
    }

    // World-space height at the query's XZ. A renderer can supply background
    // waves without feeding the swimmer's own splash back into the simulation.
    public interface IWaterSurface
    {
        float Height(Vector3 point, float secondsAhead = 0f);
    }

    // A live GPU sample describes the current frame only. Providers can supply
    // a repeatable flight surface when they cannot predict individual ripples.
    public interface IWaterForecast
    {
        float ForecastHeight(Vector3 point, float secondsAhead);
    }

    /// <summary>
    /// The sea: water filling the unit cube this sits on (scaled to the sea's size and depth) up to its top
    /// face. The one place the water's height is kept: what floats in the water or marks it reads the surface here.
    /// </summary>
    [DisallowMultipleComponent]
    public class Water : MonoBehaviour
    {
        // A scene can supply a field without making locomotion depend on a renderer.
        public IWaterCurrent Current { get; set; }
        public IWaterSurface Surface { get; set; }
        public float HeightAt(Vector3 point, float secondsAhead = 0f) =>
            Surface?.Height(point, secondsAhead) ?? Datum(point);
        internal float ForecastHeightAt(Vector3 point, float secondsAhead) =>
            Surface is IWaterForecast forecast ? forecast.ForecastHeight(point, secondsAhead) : HeightAt(point, secondsAhead);
        public IRiverProfile Profile { get; set; }
        public float Datum(Vector3 p) => Profile != null ? Profile.Elevation(p) : SurfaceY;
        public float BedAt(Vector3 p) => Profile != null ? FloorY + Datum(p) - SurfaceY : FloorY;

        // A symmetric footprint rejects cell-edge discontinuities in the derivative.
        public Vector3 Grade(Vector3 p, float radius = .07f)
        {
            if (Profile == null) return Vector3.zero;
            var dx = Vector3.right * radius;
            var dz = Vector3.forward * radius;
            return new Vector3(Datum(p + dx) - Datum(p - dx), 0f,
                Datum(p + dz) - Datum(p - dz)) / (2f * radius);
        }

        public Vector3 CurrentAt(Vector3 point)
        {
            if (Current == null) return Vector3.zero;
            float depth = Depth(point);
            if (depth < -.015f || point.y < BedAt(point)) return Vector3.zero;
            return Current.VelocityAt(point) * Mathf.InverseLerp(-.015f, .015f, depth);
        }

        /// <summary>Mean level for projection and depth planning. Use HeightAt for local contact.</summary>
        public float SurfaceY => transform.TransformPoint(0f, 0.5f, 0f).y;
        /// <summary>Height of the sea floor (m, world): the box's bottom face.</summary>
        public float FloorY => transform.TransformPoint(0f, -0.5f, 0f).y;

        /// <summary>How far below the surface a point lies (m; negative above it); out past the box's sides it is never in the water.</summary>
        public float Depth(Vector3 point) =>
            InsideFootprint(point) ? HeightAt(point) - point.y : float.NegativeInfinity;

        // Future route geometry uses the same datum as the planner. A live
        // displacement sample is only valid for contact at the current tick.
        internal float PlanningDepth(Vector3 point) =>
            InsideFootprint(point) ? Datum(point) - point.y : float.NegativeInfinity;

        private bool InsideFootprint(Vector3 point)
        {
            Vector3 local = transform.InverseTransformPoint(point);
            return Mathf.Abs(local.x) <= .5f && Mathf.Abs(local.z) <= .5f;
        }
    }
}
