using UnityEngine;

namespace Fishy
{
    /// <summary>
    /// Keeps a weapon out of the ground. After the animation has posed the arm each frame, it finds the weapon's
    /// lowest point in the world; if that point is below the ground, the weapon is turned around the hand just
    /// enough to lift it clear. It doesn't assume which way the model points, so it works for every weapon.
    /// </summary>
    [DefaultExecutionOrder(1100)]   // after FisherAnimator (1000) has posed the arm this frame
    public class WeaponClearance : MonoBehaviour
    {
        const float Margin = 0.06f;   // how far above the ground the lowest point is kept

        Transform feet;
        Quaternion rest;
        MeshFilter[] meshes;
        SkinnedMeshRenderer[] skins;
        bool ready;

        void Start()
        {
            rest = transform.localRotation;
            var cc = GetComponentInParent<CharacterController>();
            feet = cc != null ? cc.transform : transform.root;
            meshes = GetComponentsInChildren<MeshFilter>(true);
            skins = GetComponentsInChildren<SkinnedMeshRenderer>(true);
            ready = true;
        }

        void LateUpdate()
        {
            if (!ready) return;
            transform.localRotation = rest;
            float ground = feet.position.y + Margin;
            Vector3 pivot = transform.position;
            // Two passes: the first lift can bring a different corner lowest.
            for (int pass = 0; pass < 3; pass++)
            {
                if (!Lowest(out Vector3 low) || low.y >= ground) return;
                Vector3 arm = low - pivot;
                float r = arm.magnitude;
                if (r < 0.05f) return;
                if (pivot.y - ground <= 0.02f) return;   // the hand itself is at the ground: nothing sensible to do
                // Turn the arm (hand -> lowest point) up toward vertical until that point sits at the ground.
                float have = Mathf.Asin(Mathf.Clamp(arm.y / r, -1f, 1f));
                float need = Mathf.Asin(Mathf.Clamp((ground - pivot.y) / r, -1f, 1f));
                Vector3 axis = Vector3.Cross(arm, Vector3.up);
                if (axis.sqrMagnitude < 1e-6f) axis = feet.right;
                transform.RotateAround(pivot, axis.normalized, (need - have) * Mathf.Rad2Deg + 1f);
            }
        }

        bool Lowest(out Vector3 low)
        {
            low = Vector3.zero;
            float best = float.MaxValue;
            bool any = false;
            foreach (var mf in meshes)
            {
                if (mf == null || mf.sharedMesh == null) continue;
                Corners(mf.transform, mf.sharedMesh.bounds, ref best, ref low, ref any);
            }
            foreach (var sk in skins)
            {
                if (sk == null) continue;
                Corners(sk.transform, sk.localBounds, ref best, ref low, ref any);
            }
            return any;
        }

        static void Corners(Transform t, Bounds b, ref float best, ref Vector3 low, ref bool any)
        {
            for (int i = 0; i < 8; i++)
            {
                var c = new Vector3(i % 2 == 0 ? b.min.x : b.max.x, (i / 2) % 2 == 0 ? b.min.y : b.max.y, i / 4 == 0 ? b.min.z : b.max.z);
                var w = t.TransformPoint(c);
                if (w.y < best) { best = w.y; low = w; any = true; }
            }
        }
    }
}
