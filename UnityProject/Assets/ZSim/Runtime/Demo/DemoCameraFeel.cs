#nullable enable
using Unity.Cinemachine;
using UnityEngine;

namespace ZSim.Unity.Demo
{
    /// <summary>
    /// Speed feel for the rear camera: the field of view opens from 60 to 70 degrees as the speed rises
    /// towards 50 km/h, low-passed with a 1 s time constant and limited to 4 degrees per second, so it never steps.
    /// Nothing here moves the camera: no bob, no noise (owner feedback of 16 Oct).
    /// </summary>
    public sealed class DemoCameraFeel : MonoBehaviour
    {
        [SerializeField] private DemoRideController? ride;
        [SerializeField] private CinemachineCamera? cinemachineCamera;
        [SerializeField] private CinemachineFollow? follow;
        [SerializeField] private float restFovDeg = 60f;
        [SerializeField] private float fastFovDeg = 70f;
        [SerializeField] private float fastSpeedMps = 13.9f;
        [SerializeField] private float fovTauS = 1f;
        [SerializeField] private float fovMaxRateDegPerS = 4f;

        private float fov;

        private void Start()
        {
            fov = restFovDeg;
        }

        private void Update()
        {
            if (ride == null || cinemachineCamera == null)
            {
                return;
            }

            float target = Mathf.Lerp(restFovDeg, fastFovDeg, Mathf.Clamp01((float)ride.SpeedMps / fastSpeedMps));
            float dt = Time.deltaTime;
            float filtered = Mathf.Lerp(fov, target, 1f - Mathf.Exp(-dt / Mathf.Max(fovTauS, 0.01f)));
            float maxStep = fovMaxRateDegPerS * dt;
            fov = Mathf.Clamp(filtered, fov - maxStep, fov + maxStep);
            LensSettings lens = cinemachineCamera.Lens;
            if (Mathf.Abs(lens.FieldOfView - fov) > 0.001f)
            {
                lens.FieldOfView = fov;
                cinemachineCamera.Lens = lens;
            }
        }
    }
}
