using UnityEngine;

namespace Fishy
{
    /// <summary>Keeps the sea stocked.</summary>
    public class FishSpawner : MonoBehaviour
    {
        public int TargetCount = 8;
        public float RespawnDelay = 3f;

        float nextSpawn, nextBoss;

        void Start()
        {
            for (int i = 0; i < TargetCount; i++) SpawnOne();
        }

        void Update()
        {
            int inSea = 0;
            foreach (var f in Fish.All)
                if (f != null && !f.Puppet && !f.Spec.Boss && f.Current != Fish.State.Dead) inSea++;

            // The boss lure wakes the Drowned King: one at a time, rising from the deep water.
            if (Progression.EquippedId(GearSlot.Bait) == "bait.kinglure" && Time.time >= nextBoss)
            {
                bool bossAround = false;
                foreach (var f in Fish.All)
                    if (f != null && f.Spec.Boss && f.Current != Fish.State.Dead) { bossAround = true; break; }
                if (!bossAround)
                {
                    var p = World.RandomSeaPoint(FishSpec.DrownedKing.Depth);
                    p.z = Mathf.Clamp(p.z, 10f, 16f);
                    Fish.Spawn(FishSpec.DrownedKing, p);
                    GameState.Say("The water goes still. Something huge is down there...", Toon.Sky);
                    nextBoss = Time.time + 20f;
                }
            }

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
