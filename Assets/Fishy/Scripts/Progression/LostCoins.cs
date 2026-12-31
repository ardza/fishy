using UnityEngine;

namespace Fishy
{
    /// <summary>
    /// Souls-style: the coins you dropped when you died, waiting where you fell, with a beam so you can find them.
    /// Walk into them to get them back.
    /// </summary>
    public class LostCoins : MonoBehaviour
    {
        static LostCoins current;
        Transform bag;
        Vector3 basePos;

        public static void SpawnIfAny()
        {
            if (current != null) Destroy(current.gameObject);
            if (!Progression.HasLostCoins) return;

            var go = new GameObject("Lost Coins");
            Vector3 p = Progression.LostCoinsPosition;
            p.y = 0f;
            go.transform.position = p;
            current = go.AddComponent<LostCoins>();
            current.basePos = p;
            current.bag = Toon.Empty("Bag", go.transform, Vector3.up * 0.6f);
            Toon.Part(PrimitiveType.Sphere, current.bag, Vector3.zero, new Vector3(0.6f, 0.55f, 0.6f), Toon.Hex("A0703E"));
            Toon.Part(PrimitiveType.Cylinder, current.bag, new Vector3(0f, 0.3f, 0f), new Vector3(0.25f, 0.08f, 0.25f), Toon.Hex("7A4B2E"));
            Toon.Part(PrimitiveType.Cylinder, current.bag, new Vector3(0.22f, -0.05f, 0.2f), new Vector3(0.22f, 0.02f, 0.22f), Toon.Hex("FFC83D"), new Vector3(70f, 0f, 20f));
            Toon.Part(PrimitiveType.Cylinder, current.bag, new Vector3(-0.2f, -0.15f, 0.18f), new Vector3(0.22f, 0.02f, 0.22f), Toon.Hex("FFC83D"), new Vector3(80f, 30f, 0f));
            // Beam of light to find it from afar
            Toon.Part(PrimitiveType.Cylinder, go.transform, new Vector3(0f, 6f, 0f), new Vector3(0.12f, 6f, 0.12f), Toon.Hex("FFE680"));
        }

        void Update()
        {
            float t = Time.time;
            bag.localPosition = Vector3.up * (0.6f + Mathf.Sin(t * 2.5f) * 0.12f);
            bag.localRotation = Quaternion.Euler(0f, t * 90f, 0f);

            foreach (var rod in FishingRod.All)
            {
                var p = rod != null ? rod.Player : null;
                if (p == null || p.Stats.IsDead) continue;
                Vector3 d = p.transform.position - basePos;
                d.y = 0f;
                if (d.magnitude < 1.4f)
                {
                    int n = Progression.RecoverLostCoins();
                    GameState.Say($"Recovered {n} coins!", Toon.Yellow);
                    GameInput.Rumble(0.3f, 0.6f, 0.2f);
                    Sfx.Ui(Sfx.S.LevelUp, 0.7f);
                    Splash.Spawn(transform.position + Vector3.up * 0.6f, 1.2f, Toon.Yellow);
                    current = null;
                    Destroy(gameObject);
                    return;
                }
            }
        }
    }
}
