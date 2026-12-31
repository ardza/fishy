using UnityEngine;

namespace Fishy
{
    /// <summary>Spins something forever (propeller hats).</summary>
    public class Spin : MonoBehaviour
    {
        public Vector3 DegreesPerSecond = new Vector3(0f, 360f, 0f);
        /// <summary>If set, spin about this local axis at <see cref="Speed"/> instead (for bones with odd axes).</summary>
        public Vector3 Axis;
        public float Speed = 540f;

        void Update()
        {
            if (Axis != Vector3.zero) transform.Rotate(Axis, Speed * Time.deltaTime, Space.Self);
            else transform.Rotate(DegreesPerSecond * Time.deltaTime, Space.Self);
        }
    }
}
