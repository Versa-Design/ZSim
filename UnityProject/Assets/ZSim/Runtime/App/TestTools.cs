#nullable enable
using UnityEngine;

namespace ZSim.Unity.App
{
    /// <summary>
    /// The test tools' switch: boosts on demand and jumps along the
    /// route, for testing now and kept out of the final version. Two locks: the build must define ZSIM_TEST_TOOLS (the
    /// file Assets/csc.rsp; the build scripts' -NoTestTools leaves it out), and the rider must turn them on in Settings.
    /// Everything else of the tools is compiled only with the define.
    /// </summary>
    public static class TestTools
    {
#if ZSIM_TEST_TOOLS
        /// <summary>True in a build with the tools (the define ZSIM_TEST_TOOLS).</summary>
        public const bool Built = true;
#else
        /// <summary>True in a build with the tools (the define ZSIM_TEST_TOOLS).</summary>
        public const bool Built = false;
#endif

        /// <summary>PlayerPrefs key of the Settings switch (1 on).</summary>
        public const string Key = "zsim.test.tools";

        /// <summary>
        /// True when the build has the tools and the switch in Settings is on (off by default); <c>-zsimTestTools</c> turns
        /// them on for one run without changing the switch (scripted captures).
        /// </summary>
        public static bool On
        {
            get => Built && (PlayerPrefs.GetInt(Key, 0) != 0 || AppFlow.HasFlag("-zsimTestTools"));
            set
            {
                PlayerPrefs.SetInt(Key, value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }

        /// <summary>PlayerPrefs key of the demo bike's switch (1 on).</summary>
        public const string DemoBikeKey = "zsim.test.demo_bike";

        /// <summary>
        /// True when the demo bike is offered: a build with the tools and its switch in Settings on (off by default), or
        /// <c>-zsimDemoBike</c> for one run, or any scripted run (<see cref="AppFlow.IsScripted"/>, <c>-zsimSplit</c>), which
        /// ride the simulated bike by design. Off, Devices does not list it, Home never names it and RIDE without a Zycle
        /// device opens Devices. <see cref="ZSim.Unity.Devices.DeviceManager.UseDemoBike"/> itself still works (tests,
        /// scripted runs).
        /// </summary>
        public static bool DemoBike
        {
            get => AppFlow.IsScripted || AppFlow.HasFlag("-zsimDemoBike") || AppFlow.ArgumentAfter("-zsimSplit") != null
                || (Built && PlayerPrefs.GetInt(DemoBikeKey, 0) != 0);
            set
            {
                PlayerPrefs.SetInt(DemoBikeKey, value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }

        /// <summary>PlayerPrefs key of the frame readout's switch (1 on).</summary>
        public const string FpsKey = "zsim.test.fps";

        /// <summary>
        /// True when the build has the tools and the FPS switch in Settings is on (off by default); <c>-zsimFps</c> shows the
        /// readout for one run. Independent of <see cref="On"/>: watching the frame rate does not mark a ride as a test ride.
        /// </summary>
        public static bool FpsShown
        {
            get => Built && (PlayerPrefs.GetInt(FpsKey, 0) != 0 || AppFlow.HasFlag("-zsimFps"));
            set
            {
                PlayerPrefs.SetInt(FpsKey, value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }
    }
}
