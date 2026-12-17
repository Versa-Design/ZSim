#nullable enable
using UnityEngine;

namespace ZSim.Unity.Split
{
    /// <summary>
    /// The camera of one pane of the split screen: the rear-high view without Cinemachine, so
    /// any number of panes work the same way. It follows a smoothed, level proxy of its rider (the time constants of
    /// RiderCameraProxy plus the follow damping of the single-rider camera) at a fixed offset behind and above, looks at
    /// the rider's back, and opens its field of view with speed. Runs after the riders are placed.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public sealed class PaneCamera : MonoBehaviour
    {
        private const float HorizontalTauS = 0.5f;
        private const float VerticalTauS = 0.8f;
        private const float YawTauS = 0.9f;
        private const float RestFovDeg = 60f;
        private const float FastFovDeg = 70f;
        private const float FastSpeedMps = 13.9f;

        private Camera? pane;
        private Transform? target;
        private Vector3 proxy;
        private Vector3 lastTarget;
        private float yaw;
        private float speedMps;
        private bool primed;

        /// <summary>
        /// Behind (negative z) and above the rider, m, in the rider's level frame. Higher and closer than the single-rider
        /// camera (2.6 m up, 7 m back): riders sit on each other's wheels here, and from 7 m the rider behind filled the
        /// foreground of the pane; from here a rider more than about 4.5 m behind is out of the picture.
        /// </summary>
        public Vector3 Offset { get; set; } = new Vector3(0f, 3.0f, -5.6f);

        /// <summary>Height above the rider's wheels the camera looks at, m.</summary>
        public float LookHeightM { get; set; } = 1.0f;

        public Transform? Target
        {
            get => target;
            set
            {
                target = value;
                primed = false;
            }
        }

        private void Awake()
        {
            pane = GetComponent<Camera>();
        }

        private void LateUpdate()
        {
            if (target == null)
            {
                return;
            }

            Vector3 at = target.position;
            float targetYaw = target.eulerAngles.y;
            float dt = Time.deltaTime;
            if (!primed || dt <= 0f)
            {
                if (!primed)
                {
                    proxy = at;
                    yaw = targetYaw;
                    lastTarget = at;
                    speedMps = 0f;
                    primed = true;
                }
            }
            else
            {
                float horizontal = 1f - Mathf.Exp(-dt / HorizontalTauS);
                float vertical = 1f - Mathf.Exp(-dt / VerticalTauS);
                proxy.x = Mathf.Lerp(proxy.x, at.x, horizontal);
                proxy.z = Mathf.Lerp(proxy.z, at.z, horizontal);
                proxy.y = Mathf.Lerp(proxy.y, at.y, vertical);
                yaw += Mathf.DeltaAngle(yaw, targetYaw) * (1f - Mathf.Exp(-dt / YawTauS));
                float measured = Vector3.Distance(at, lastTarget) / dt;
                speedMps = Mathf.Lerp(speedMps, Mathf.Min(measured, 40f), 1f - Mathf.Exp(-dt / 1f));
                lastTarget = at;
            }

            Quaternion level = Quaternion.Euler(0f, yaw, 0f);
            Vector3 eye = proxy + level * Offset;
            Vector3 look = proxy + Vector3.up * LookHeightM;
            transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye, Vector3.up));
            if (pane != null)
            {
                pane.fieldOfView = Mathf.Lerp(RestFovDeg, FastFovDeg, Mathf.Clamp01(speedMps / FastSpeedMps));
            }
        }
    }
}
