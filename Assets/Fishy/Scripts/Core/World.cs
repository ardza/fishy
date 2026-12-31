using UnityEngine;

namespace Fishy
{
    /// <summary>
    /// Shared facts about the play space: where the water is, how high its surface sits,
    /// and the invisible wall that keeps fishers on the sand.
    /// The shore runs along the X axis: sand at z &lt; ShoreZ, sea at z &gt; ShoreZ.
    /// </summary>
    public static class World
    {
        public const float WaterSurfaceY = -0.35f;
        public const float SeabedY = -4f;
        public const float ShoreZ = 0.6f;

        // Area fish swim in.
        public const float SeaMinX = -30f, SeaMaxX = 30f;
        public const float SeaMinZ = 4f, SeaMaxZ = 36f;

        public static Collider ShoreWall;

        public static bool IsOverWater(Vector3 p) => p.z > ShoreZ;

        public static bool IsInWater(Vector3 p) => IsOverWater(p) && p.y < WaterSurfaceY + 0.05f;

        /// <summary>Lets bobbers and fish pass through the wall that stops players.</summary>
        public static void IgnoreShoreWall(Collider c)
        {
            if (ShoreWall != null && c != null) Physics.IgnoreCollision(ShoreWall, c, true);
        }

        public static Vector3 RandomSeaPoint(float depthBelowSurface)
        {
            return new Vector3(
                Random.Range(SeaMinX, SeaMaxX),
                WaterSurfaceY - depthBelowSurface,
                Random.Range(SeaMinZ, SeaMaxZ));
        }

        public static Vector3 ClampToSea(Vector3 p)
        {
            p.x = Mathf.Clamp(p.x, SeaMinX, SeaMaxX);
            p.z = Mathf.Clamp(p.z, 3.5f, SeaMaxZ); // clear of the beach slope
            return p;
        }
    }
}
