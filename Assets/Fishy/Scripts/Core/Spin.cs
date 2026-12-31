using UnityEngine;

namespace Fishy
{
    /// <summary>Spins something forever (propeller hats).</summary>
    public class Spin : MonoBehaviour
    {
        public Vector3 DegreesPerSecond = new Vector3(0f, 360f, 0f);

        void Update() => transform.Rotate(DegreesPerSecond * Time.deltaTime, Space.Self);
    }
}
