using UnityEngine;

namespace Fishy
{
    /// <summary>
    /// Over-the-shoulder orbit camera. Mouse or right stick turns it; it pulls in while aiming a cast
    /// and frames the fish while you reel. Click the game view to capture the mouse, Esc to free it.
    /// </summary>
    public class ThirdPersonCamera : MonoBehaviour
    {
        public Transform Target;
        public float Distance = 6.5f;
        public float AimDistance = 4f;
        public float Height = 1.6f;
        public float MinPitch = -15f, MaxPitch = 65f;
        public float Smooth = 12f;

        public bool Aiming;
        public Transform Focus;      // something to keep in frame (the hooked fish)
        public Transform LockTarget; // locked-on enemy

        float yaw, pitch = 18f;
        float currentDistance;
        Vector3 shoulder;

        public float Yaw => yaw;

        void Start()
        {
            currentDistance = Distance;
            if (Target != null) yaw = Target.eulerAngles.y;
        }

        Vector3 lastShake;

        void LateUpdate()
        {
            if (Target == null) return;
            transform.position -= lastShake;

            if (Shop.Blocking) return;

            if (GameInput.EscapeDown)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            else if (Cursor.lockState != CursorLockMode.Locked && GameInput.PrimaryDown && !HUD.PointerOverPanel)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }

            Vector2 look = GameInput.Look;
            yaw += look.x;
            pitch = Mathf.Clamp(pitch - look.y, MinPitch, MaxPitch);

            if (LockTarget != null)
            {
                Vector3 to = LockTarget.position - Target.position;
                to.y = 0f;
                if (to.sqrMagnitude > 0.01f)
                    yaw = Mathf.LerpAngle(yaw, Quaternion.LookRotation(to).eulerAngles.y, 6f * Time.deltaTime);
            }

            float wantDistance = Aiming ? AimDistance : Distance;
            Vector3 wantShoulder = Aiming ? new Vector3(0.9f, 0.1f, 0f) : Vector3.zero;
            if (Focus != null)
            {
                // Pull back a little so the fight and the fisher both fit.
                float d = Vector3.Distance(Focus.position, Target.position);
                wantDistance = Mathf.Lerp(Distance, Distance + 3f, Mathf.InverseLerp(4f, 20f, d));
            }
            currentDistance = Mathf.Lerp(currentDistance, wantDistance, 8f * Time.deltaTime);
            shoulder = Vector3.Lerp(shoulder, wantShoulder, 8f * Time.deltaTime);

            Quaternion rot = Quaternion.Euler(pitch, yaw, 0f);
            Vector3 pivot = Target.position + Vector3.up * Height + rot * shoulder;
            Vector3 want = pivot - rot * Vector3.forward * currentDistance;

            // Don't dip under the sand.
            if (want.y < 0.4f) want.y = 0.4f;

            transform.position = Vector3.Lerp(transform.position, want, 1f - Mathf.Exp(-Smooth * Time.deltaTime));
            transform.rotation = Quaternion.LookRotation(pivot - transform.position + rot * Vector3.forward * 2f);
            lastShake = Juice.ShakeOffset(transform);
            transform.position += lastShake;
        }

        /// <summary>Camera's flat forward and right, for movement.</summary>
        public void FlatAxes(out Vector3 forward, out Vector3 right)
        {
            Quaternion r = Quaternion.Euler(0f, yaw, 0f);
            forward = r * Vector3.forward;
            right = r * Vector3.right;
        }

        /// <summary>Where the camera is aiming, flattened a bit for casting.</summary>
        public Vector3 AimDirection
        {
            get
            {
                Quaternion r = Quaternion.Euler(Mathf.Min(pitch, 30f) * 0.3f, yaw, 0f);
                return r * Vector3.forward;
            }
        }
    }
}
