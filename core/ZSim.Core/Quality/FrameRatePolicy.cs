#nullable enable

namespace ZSim.Core.Quality
{
    /// <summary>
    /// The frame-rate cap: menus at 60 fps, 30 on a phone running on its battery; rides at the quality tier's
    /// target; nothing while a scripted measurement runs, so frame times keep their headroom. Without a cap the menus ran
    /// at about 1,000 fps on the laptop: heat and fan noise on a PC, heat and throttling on a phone.
    /// </summary>
    public static class FrameRatePolicy
    {
        /// <summary>Menus on mains power, or on a PC.</summary>
        public const int MenuFps = 60;

        /// <summary>Menus on a phone running on its battery.</summary>
        public const int MenuOnBatteryFps = 30;

        /// <summary>The value for "no cap" (Unity's <c>Application.targetFrameRate</c> default).</summary>
        public const int Uncapped = -1;

        /// <param name="inRide">A ride scene is showing (the world renders).</param>
        /// <param name="tier">The quality tier the ride runs at.</param>
        /// <param name="isPhone">Android or iOS.</param>
        /// <param name="onBattery">The device runs on its battery (not charging).</param>
        /// <param name="measuring">A scripted run that measures frame times (tour, split measurement, soak, benchmark).</param>
        public static int TargetFps(bool inRide, QualityTier tier, bool isPhone, bool onBattery, bool measuring)
        {
            if (measuring)
            {
                return Uncapped;
            }

            if (inRide)
            {
                return QualityTierCatalog.Get(tier).TargetFps;
            }

            return isPhone && onBattery ? MenuOnBatteryFps : MenuFps;
        }
    }
}
