using UnityEngine;

namespace Fishy
{
    /// <summary>A red-and-white float with simple buoyancy. Nibbles bob it, a bite drags it under.</summary>
    [RequireComponent(typeof(Rigidbody))]
    public class Bobber : MonoBehaviour
    {
        public Collider Col { get; private set; }
        public bool Landed { get; private set; }        // hit the sand instead of the sea
        public bool InWater => World.IsInWater(transform.position);

        Rigidbody rb;
        float dunkUntil;
        bool following;
        bool splashed;

        public static Bobber Create(Vector3 position, Vector3 velocity)
        {
            var go = Toon.Part(PrimitiveType.Sphere, null, position, Vector3.one * 0.28f, Toon.Red, default, true, "Bobber");
            Toon.Part(PrimitiveType.Sphere, go.transform, new Vector3(0f, 0.22f, 0f), new Vector3(0.95f, 0.6f, 0.95f), Color.white);
            Toon.Part(PrimitiveType.Cylinder, go.transform, new Vector3(0f, 0.6f, 0f), new Vector3(0.12f, 0.25f, 0.12f), Toon.Ink);

            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 0.1f;
            rb.linearDamping = 0.05f;
            rb.angularDamping = 2f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.linearVelocity = velocity;

            var b = go.AddComponent<Bobber>();
            b.rb = rb;
            b.Col = go.GetComponent<Collider>();
            World.IgnoreShoreWall(b.Col);
            return b;
        }

        void FixedUpdate()
        {
            if (following || rb.isKinematic) return;
            Vector3 p = transform.position;
            if (!World.IsOverWater(p)) return;

            float depth = World.WaterSurfaceY - p.y; // positive = under water
            if (depth > -0.08f)
            {
                if (!splashed)
                {
                    splashed = true;
                    Splash.Spawn(new Vector3(p.x, World.WaterSurfaceY, p.z), 0.7f, Color.white);
                    Sfx.At(Sfx.S.Plop, p);
                }
                float targetDepth = Time.time < dunkUntil ? 0.45f : 0.02f;
                float spring = (depth - targetDepth) * 60f;
                Vector3 v = rb.linearVelocity;
                rb.AddForce(Vector3.up * (spring - v.y * 6f), ForceMode.Acceleration);
                rb.AddForce(-Physics.gravity, ForceMode.Acceleration); // cancel gravity while floating
                rb.AddForce(new Vector3(-v.x, 0f, -v.z) * 3f, ForceMode.Acceleration);
                // Stay upright
                rb.MoveRotation(Quaternion.Slerp(rb.rotation, Quaternion.identity, 0.2f));
            }
        }

        void OnCollisionEnter(Collision c)
        {
            if (!World.IsOverWater(transform.position)) Landed = true;
        }

        public void Nibble()
        {
            if (rb.isKinematic) return;
            rb.AddForce(Vector3.down * 1.6f, ForceMode.VelocityChange);
            Splash.Spawn(new Vector3(transform.position.x, World.WaterSurfaceY, transform.position.z), 0.35f, Color.white);
            Sfx.At(Sfx.S.Plop, transform.position, 0.5f, 1.3f);
        }

        public void Dunk()
        {
            dunkUntil = Time.time + 1f;
            Splash.Spawn(new Vector3(transform.position.x, World.WaterSurfaceY, transform.position.z), 0.9f, Color.white);
            Sfx.At(Sfx.S.Bite, transform.position);
        }

        /// <summary>While a fish is on the line the bobber rides along above it.</summary>
        public void Follow(Vector3 fishPosition, float dt)
        {
            if (!following)
            {
                following = true;
                rb.isKinematic = true;
                rb.interpolation = RigidbodyInterpolation.None;
            }
            Vector3 target = new Vector3(fishPosition.x, World.WaterSurfaceY - 0.1f + Mathf.Sin(Time.time * 14f) * 0.05f, fishPosition.z);
            transform.position = Vector3.Lerp(transform.position, target, 1f - Mathf.Exp(-10f * dt));
        }
    }
}
