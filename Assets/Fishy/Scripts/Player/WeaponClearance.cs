using UnityEngine;

namespace Fishy
{
    /// <summary>
    /// Keeps a long weapon (the Anchor's greatsword, the oar, the swordfish) out of the sand. After the animation
    /// has posed the arm, if the weapon's tip would dip below the ground it is tipped up around the hand just
    /// enough to clear it, so it never clips through the floor in the ready pose, walking or mid-swing.
    /// </summary>
    [DefaultExecutionOrder(1100)]   // after FisherAnimator (1000) has posed the arm this frame
    public class WeaponClearance : MonoBehaviour
    {
        public Transform Feet;        // the fisher's root (its y is the ground); defaults to the top of the hierarchy
        float length = -1f;
        Quaternion rest;

        void Start()
        {
            rest = transform.localRotation;
            // The weapon points along its local +Y from the hand: measure how far it reaches.
            float reach = 0f;
            foreach (var mf in GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                var b = mf.sharedMesh.bounds;   // measured in the mesh's own space, so a tilted weapon isn't overestimated
                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3(i % 2 == 0 ? b.min.x : b.max.x, (i / 2) % 2 == 0 ? b.min.y : b.max.y, i / 4 == 0 ? b.min.z : b.max.z);
                    reach = Mathf.Max(reach, Vector3.Dot(mf.transform.TransformPoint(corner) - transform.position, transform.up));
                }
            }
            length = reach;
        }

        void LateUpdate()
        {
            if (Feet == null) Feet = transform.root;
            if (length <= 0f) return;
            transform.localRotation = rest;
            float ground = Feet.position.y + 0.12f;
            Vector3 up = transform.up;
            Vector3 tip = transform.position + up * length;
            if (tip.y >= ground) return;
            // Tip the weapon up around the hand, turning toward straight up, until the tip clears the ground.
            float handAbove = transform.position.y - ground;
            if (handAbove <= 0.02f) return;
            float wantSin = Mathf.Clamp(-handAbove / length, -1f, 1f);          // the lowest the tip may point
            float have = Mathf.Asin(Mathf.Clamp(up.y, -1f, 1f));
            float need = Mathf.Asin(wantSin);
            Vector3 axis = Vector3.Cross(up, Vector3.up);
            if (axis.sqrMagnitude < 1e-6f) axis = transform.right;
            transform.rotation = Quaternion.AngleAxis((need - have) * Mathf.Rad2Deg, axis.normalized) * transform.rotation;
        }
    }
}
