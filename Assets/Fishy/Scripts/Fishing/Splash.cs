using UnityEngine;

namespace Fishy
{
    /// <summary>A cartoon puff: a flat ring that pops outward and shrinks away.</summary>
    public class Splash : MonoBehaviour
    {
        float life, age;
        float size;
        Transform[] drops;
        Vector3[] dropVel;

        public static void Spawn(Vector3 position, float size, Color color)
        {
            var go = new GameObject("Splash");
            go.transform.position = position;
            var s = go.AddComponent<Splash>();
            s.size = size;
            s.life = 0.45f;
            Toon.Part(PrimitiveType.Cylinder, go.transform, Vector3.zero, new Vector3(size, 0.02f, size), color, default, false, "Ring");
            int n = 5;
            s.drops = new Transform[n];
            s.dropVel = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                s.drops[i] = Toon.Part(PrimitiveType.Sphere, go.transform, Vector3.zero, Vector3.one * size * 0.18f, color).transform;
                float a = i * Mathf.PI * 2f / n + Random.Range(-0.3f, 0.3f);
                s.dropVel[i] = new Vector3(Mathf.Cos(a), 2.2f, Mathf.Sin(a)) * size * 2.2f;
            }
        }

        void Update()
        {
            float dt = Time.deltaTime;
            age += dt;
            float k = age / life;
            transform.GetChild(0).localScale = new Vector3(size * (1f + k * 1.5f), 0.02f, size * (1f + k * 1.5f)) * (1f - k * 0.6f);
            for (int i = 0; i < drops.Length; i++)
            {
                dropVel[i] += Physics.gravity * dt;
                drops[i].localPosition += dropVel[i] * dt;
                drops[i].localScale = Vector3.one * size * 0.18f * (1f - k);
            }
            if (age >= life) Destroy(gameObject);
        }
    }
}
