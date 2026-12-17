#nullable enable
using UnityEngine;

namespace ZSim.Unity.Demo
{
    /// <summary>
    /// The smoothed proxy the cameras follow and look at instead of the rider root: exponential smoothing of the
    /// rider's position (about 0.35 s horizontally, 0.6 s vertically) and of its heading (0.5 s, shortest arc),
    /// level (no road pitch, no body bob), so lane changes, 50 Hz placement steps and slope changes never reach
    /// the camera. Runs before Cinemachine's late update.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class RiderCameraProxy : MonoBehaviour
    {
        [SerializeField] private Transform? rider;
        [SerializeField] private float horizontalTauS = 0.35f;
        [SerializeField] private float verticalTauS = 0.6f;
        [SerializeField] private float yawTauS = 0.5f;

        private bool primed;
        private float yaw;

        /// <summary>Jumps to the rider on the next frame (scene start, teleports).</summary>
        public void Snap()
        {
            primed = false;
        }

        private void LateUpdate()
        {
            if (rider == null)
            {
                return;
            }

            Vector3 target = rider.position;
            float targetYaw = rider.eulerAngles.y;
            if (!primed)
            {
                transform.SetPositionAndRotation(target, Quaternion.Euler(0f, targetYaw, 0f));
                yaw = targetYaw;
                primed = true;
                return;
            }

            float dt = Time.deltaTime;
            float horizontal = 1f - Mathf.Exp(-dt / Mathf.Max(horizontalTauS, 0.01f));
            float vertical = 1f - Mathf.Exp(-dt / Mathf.Max(verticalTauS, 0.01f));
            float turn = 1f - Mathf.Exp(-dt / Mathf.Max(yawTauS, 0.01f));
            Vector3 p = transform.position;
            p.x = Mathf.Lerp(p.x, target.x, horizontal);
            p.z = Mathf.Lerp(p.z, target.z, horizontal);
            p.y = Mathf.Lerp(p.y, target.y, vertical);
            yaw += Mathf.DeltaAngle(yaw, targetYaw) * turn;
            transform.SetPositionAndRotation(p, Quaternion.Euler(0f, yaw, 0f));
        }
    }
}
