#nullable enable
using System;
using System.Collections.Generic;

namespace ZSim.Core.Quality
{
    /// <summary>The ride camera's anti-aliasing filter on top of the tier's MSAA.</summary>
    public enum PostAntialiasing
    {
        None = 0,
        Fxaa = 1,
        Smaa = 2,
    }

    /// <summary>
    /// What a split-screen ride draws less of on a slow tier: the single trees' and single small
    /// things' culling distances, a factor on the roadside density and a factor on the NPC crowd (the riders drawn and the
    /// traffic). <see cref="None"/> leaves the tier as it is.
    /// </summary>
    public readonly struct SplitTrims
    {
        public SplitTrims(float treeCullM, float nearCullM, float densityFactor, float crowdFactor)
        {
            TreeCullM = treeCullM;
            NearCullM = nearCullM;
            DensityFactor = densityFactor;
            CrowdFactor = crowdFactor;
        }

        /// <summary>Single trees are drawn to here, metres.</summary>
        public float TreeCullM { get; }

        /// <summary>Single bushes, rocks and animals are drawn to here, metres.</summary>
        public float NearCullM { get; }

        /// <summary>The roadside density is multiplied by this.</summary>
        public float DensityFactor { get; }

        /// <summary>The NPC riders drawn and the traffic are multiplied by this.</summary>
        public float CrowdFactor { get; }

        /// <summary>True when anything is trimmed.</summary>
        public bool Trims => DensityFactor < 1f || CrowdFactor < 1f;

        /// <summary><paramref name="count"/> after the crowd factor, never below one when it was one or more.</summary>
        public int Crowd(int count)
        {
            return count <= 0 ? count : Math.Max(1, (int)Math.Round(count * CrowdFactor, MidpointRounding.AwayFromZero));
        }

        public override string ToString()
        {
            return "trees " + TreeCullM.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " m, near "
                + NearCullM.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " m, density x"
                + DensityFactor.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + ", crowd x"
                + CrowdFactor.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        }
    }

    /// <summary>
    /// What the device and the tier decide about rendering, beyond the tier's pipeline asset:
    /// the tier a device starts on, the 3-D view's resolution on a phone or tablet, the distances the ride camera culls
    /// small things and trees at, the post anti-aliasing, and the display refresh rate that paces a frame-rate target.
    /// </summary>
    public static class DeviceQuality
    {
        /// <summary>Below this much memory (as Unity reports it; a 6 GB phone reports about 5.5 GB) a phone starts on Low.</summary>
        public const int LowMemoryMb = 5000;

        /// <summary>The lowest display refresh rate the pacing picks.</summary>
        public const int MinRefreshHz = 60;

        /// <summary>The smallest render scale the pixel cap goes down to.</summary>
        public const float MinRenderScale = 0.5f;

        /// <summary>
        /// The tier a device starts on before the rider picks one in Settings: High (the rider lowers it in Settings if the ride
        /// does not run smoothly), except a phone with little memory, which starts
        /// on Low.
        /// </summary>
        public static QualityTier DefaultTier(bool isMobile, int systemMemoryMb)
        {
            return isMobile && systemMemoryMb > 0 && systemMemoryMb < LowMemoryMb ? QualityTier.Low : QualityTier.High;
        }

        /// <summary>
        /// Whether the tier draws screen-space ambient occlusion: Ultra everywhere and High on a PC. A phone or tablet's
        /// High keeps 4x MSAA but not SSAO, which halved a mid-range tablet's frame rate.
        /// </summary>
        public static bool AmbientOcclusion(QualityTier tier, bool isMobile)
        {
            return tier == QualityTier.Ultra || (tier == QualityTier.High && !isMobile);
        }

        /// <summary>The most pixels the 3-D view renders per frame on a phone or tablet, per tier.</summary>
        public static int PixelCap(QualityTier tier)
        {
            switch (tier)
            {
                case QualityTier.Low: return 1_600_000;
                case QualityTier.Medium: return 2_000_000;
                case QualityTier.High: return 2_300_000;
                default: return 3_700_000;
            }
        }

        /// <summary>
        /// The render scale for a screen of <paramref name="width"/> × <paramref name="height"/>: the tier asset's own scale,
        /// lowered on a phone or tablet so the 3-D view stays under the tier's pixel cap (the menus and HUD keep the screen's
        /// resolution). A PC keeps the asset's scale.
        /// </summary>
        public static float RenderScale(QualityTier tier, float assetScale, int width, int height, bool isMobile)
        {
            if (!isMobile || width <= 0 || height <= 0)
            {
                return assetScale;
            }

            double pixels = (double)width * height;
            float capped = (float)Math.Sqrt(PixelCap(tier) / pixels);
            return Math.Max(MinRenderScale, Math.Min(assetScale, capped));
        }

        /// <summary>
        /// The lowest render scale the adaptive resolution (<see cref="AdaptiveRenderScale"/>) steps down to from
        /// <paramref name="startScale"/>: three quarters of it on Low and Medium, 70 % on High and Ultra, never below
        /// <see cref="MinRenderScale"/>.
        /// </summary>
        public static float AdaptiveFloor(QualityTier tier, float startScale)
        {
            float fraction = tier >= QualityTier.High ? 0.7f : 0.75f;
            return Math.Min(startScale, Math.Max(MinRenderScale, startScale * fraction));
        }

        /// <summary>The distance the ride camera stops drawing bushes, rocks, verges and posts at (the near layer), in metres.</summary>
        public static float NearCullM(QualityTier tier)
        {
            switch (tier)
            {
                case QualityTier.Low: return 150f;
                case QualityTier.Medium: return 220f;
                case QualityTier.High: return 300f;
                default: return 380f;
            }
        }

        /// <summary>The distance the ride camera stops drawing single trees at (the far crowns go on), in metres.</summary>
        public static float TreeCullM(QualityTier tier)
        {
            switch (tier)
            {
                case QualityTier.Low: return 350f;
                case QualityTier.Medium: return 500f;
                case QualityTier.High: return 700f;
                default: return 900f;
            }
        }

        /// <summary>Panes from which a Low split-screen ride is trimmed (3 and 4; 2 panes held 30 fps on a low-end tablet).</summary>
        public const int TrimFromPanes = 3;

        /// <summary>
        /// What a ride of <paramref name="panes"/> panes on <paramref name="tier"/> draws: on Low with
        /// 3 or 4 panes single trees to 200 m (350 alone), single bushes and animals to 90 m (150), the roadside at 0.6 of its
        /// density and half the NPC crowd (riders drawn 8 → 4, traffic halved), for at least 24 fps with 4 riders on the
        /// low-end tablet. Every other tier and pane count keeps the tier's own distances and full density and crowd.
        /// </summary>
        public static SplitTrims SplitTrim(QualityTier tier, int panes)
        {
            if (tier == QualityTier.Low && panes >= TrimFromPanes)
            {
                return new SplitTrims(200f, 90f, 0.6f, 0.5f);
            }

            return new SplitTrims(TreeCullM(tier), NearCullM(tier), 1f, 1f);
        }

        /// <summary>
        /// The post anti-aliasing: none at Low, FXAA at Medium (no MSAA there), none at High and Ultra, whose 4× MSAA
        /// already smooths the edges.
        /// </summary>
        public static PostAntialiasing Antialiasing(QualityTier tier)
        {
            return tier == QualityTier.Medium ? PostAntialiasing.Fxaa : PostAntialiasing.None;
        }

        /// <summary>
        /// The display refresh rate that paces <paramref name="targetFps"/> evenly: the lowest available rate of at least
        /// <see cref="MinRefreshHz"/> that is a whole multiple of the target (60 Hz for 60 fps and for 30 fps). Never below
        /// 60 Hz, so touch stays responsive and the menus (60 fps) and rides share one mode. With no such rate, or no target,
        /// the highest rate; null when the display lists none.
        /// </summary>
        public static int? RefreshRateFor(int targetFps, IReadOnlyList<int> availableHz)
        {
            if (availableHz.Count == 0)
            {
                return null;
            }

            int best = 0;
            int highest = 0;
            foreach (int hz in availableHz)
            {
                highest = Math.Max(highest, hz);
                if (targetFps > 0 && hz >= Math.Max(targetFps, MinRefreshHz) && hz % targetFps == 0 && (best == 0 || hz < best))
                {
                    best = hz;
                }
            }

            if (targetFps <= 0)
            {
                return highest;
            }

            return best > 0 ? best : highest;
        }
    }
}
