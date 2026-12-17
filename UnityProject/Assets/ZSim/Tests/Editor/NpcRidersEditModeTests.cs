#nullable enable
using NUnit.Framework;
using UnityEngine;
using ZSim.Unity.Demo;

namespace ZSim.Unity.Tests.Editor
{
    /// <summary>
    /// NPC riders and the camera: riders stay drawn while in the picture, also
    /// between the camera and the player; only a camera inside a rider's body hides that rider.
    /// </summary>
    public class NpcRidersEditModeTests
    {
        // The camera 6 m behind and 2 m above a rider at the origin, riding along +Z.
        private static readonly Vector3 Eye = new Vector3(0f, 3f, -6f);

        [Test]
        public void RidersBetweenTheCameraAndThePlayerStayDrawn()
        {
            Assert.That(DemoNpcRiders.CameraInside(Eye, new Vector3(0f, 0f, -3f)), Is.False, "on the line, 3 m behind the rider");
            Assert.That(DemoNpcRiders.CameraInside(Eye, new Vector3(0.6f, 0f, -2f)), Is.False, "half a lane off the line");
            Assert.That(DemoNpcRiders.CameraInside(Eye, new Vector3(1.8f, 0f, -5f)), Is.False, "the next lane just in front of the camera");
            Assert.That(DemoNpcRiders.CameraInside(Eye, new Vector3(1.2f, 1.4f, -6.5f)), Is.False, "beside the lens");
        }

        [Test]
        public void ACameraInsideARidersBodyHidesThatRider()
        {
            Assert.That(DemoNpcRiders.CameraInside(Eye, new Vector3(0f, 2f, -6f)), Is.True, "the lens at the rider's chest");
            Assert.That(DemoNpcRiders.CameraInside(Eye, new Vector3(0.3f, 1.6f, -5.6f)), Is.True, "within 0.8 m of the chest");
            Assert.That(DemoNpcRiders.CameraInside(Eye, new Vector3(0f, 2f, -5f)), Is.False, "1 m away");
        }
    }
}
