#nullable enable
using UnityEngine;

namespace ZSim.Unity.Editor
{
    /// <summary>Every generated scene in one batch run: -executeMethod ZSim.Unity.Editor.ZSimSetup.CreateAllScenes.</summary>
    public static class ZSimSetup
    {
        public static void CreateAllScenes()
        {
            BrandSetup.DisableUnitySplash();
            BrandSetup.ApplyIcons();
            LocalizationSetup.CreateAll();
            FontSetup.Apply();
            LineIcons.CreateAll();
            MenuSetup.CreateAll();
            DemoRideSetup.CreateScene();
            Debug.Log("ZSim scenes created: Home, Devices, DemoRide");
        }
    }
}
