using UnityEngine;

namespace Fishy
{
    /// <summary>Keeps the sea stocked.</summary>
    public class FishSpawner : MonoBehaviour
    {
        public int TargetCount = 8;
        public float RespawnDelay = 3f;

        float nextSpawn;

        void Start()
        {
            for (int i = 0; i < TargetCount; i++) SpawnOne();
        }

        void Update()
        {
            int inSea = 0;
            foreach (var f in Fish.All)
                if (f != null && !f.Puppet && f.Current != Fish.State.Dead) inSea++;

            if (inSea < TargetCount && Time.time >= nextSpawn)
            {
                SpawnOne();
                nextSpawn = Time.time + RespawnDelay;
            }
        }

        void SpawnOne()
        {
            var spec = FishSpec.RandomWeighted();
            var p = World.RandomSeaPoint(spec.Depth);
            p.z = Mathf.Max(p.z, 8f); // appear out of sight-ish, then swim in
            Fish.Spawn(spec, p);
        }
    }
}
