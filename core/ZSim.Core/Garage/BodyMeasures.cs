#nullable enable
using System;
using ZSim.Core.Profiles;

namespace ZSim.Core.Garage
{
    /// <summary>
    /// The rider's body in metres: segment lengths, widths and girths from sex, height and build. The
    /// reference (male, 180 cm, athletic) is the demo rider's rig as fitted to its bike; other bodies scale its
    /// lengths with height and its girths with height and build, and a female body has narrower shoulders, wider hips and
    /// slimmer arms. Lengths are joint to joint: hip to knee, knee to ankle, shoulder to elbow, elbow to the hand's grip.
    /// </summary>
    public sealed class BodyMeasures
    {
        public const double ReferenceHeightM = 1.80;
        public const double MinHeightM = 1.50;
        public const double MaxHeightM = 2.00;

        private BodyMeasures()
        {
        }

        public Sex Sex { get; private set; }

        public BodyBuild Build { get; private set; }

        public double HeightM { get; private set; }

        public double ThighM { get; private set; }

        public double ShinM { get; private set; }

        public double UpperArmM { get; private set; }

        public double ForearmM { get; private set; }

        /// <summary>Length of the torso from the top of the seat to the base of the neck, along the lean.</summary>
        public double TorsoM { get; private set; }

        /// <summary>Half the distance between the shoulder joints.</summary>
        public double ShoulderHalfWidthM { get; private set; }

        /// <summary>Half the distance between the hip joints.</summary>
        public double HipHalfWidthM { get; private set; }

        public double ThighRadiusM { get; private set; }

        public double CalfRadiusM { get; private set; }

        public double UpperArmRadiusM { get; private set; }

        public double ForearmRadiusM { get; private set; }

        public double TorsoRadiusM { get; private set; }

        /// <summary>Width, height and depth of the seat (the shorts round the pelvis).</summary>
        public double SeatWidthM { get; private set; }

        public double SeatHeightM { get; private set; }

        public double SeatDepthM { get; private set; }

        /// <summary>The demo rider: male, 180 cm, athletic.</summary>
        public static BodyMeasures Reference { get; } = For(Sex.Male, ReferenceHeightM, BodyBuild.Athletic);

        /// <summary>The body of a rider; the height is held between 150 and 200 cm.</summary>
        public static BodyMeasures For(Sex sex, double heightM, BodyBuild build)
        {
            if (double.IsNaN(heightM))
            {
                heightM = ReferenceHeightM;
            }

            double h = Math.Max(MinHeightM, Math.Min(MaxHeightM, heightM));
            double s = h / ReferenceHeightM;
            bool female = sex == Sex.Female;
            double girth = s * (build == BodyBuild.Slim ? 0.9 : build == BodyBuild.Heavy ? 1.15 : 1.0);
            double trunk = s * (build == BodyBuild.Slim ? 0.92 : build == BodyBuild.Heavy ? 1.2 : 1.0);
            return new BodyMeasures
            {
                Sex = sex,
                Build = build,
                HeightM = h,
                ThighM = 0.45 * s,
                ShinM = 0.44 * s,
                UpperArmM = 0.31 * s * (female ? 0.98 : 1.0),
                ForearmM = 0.32 * s * (female ? 0.98 : 1.0),
                TorsoM = 0.29 * Math.Sqrt(2.0) * s,
                ShoulderHalfWidthM = 0.17 * s * (female ? 0.9 : 1.0),
                HipHalfWidthM = 0.10 * s * (female ? 1.08 : 1.0),
                ThighRadiusM = 0.075 * girth * (female ? 1.04 : 1.0),
                CalfRadiusM = 0.055 * girth * (female ? 0.97 : 1.0),
                UpperArmRadiusM = 0.048 * girth * (female ? 0.85 : 1.0),
                ForearmRadiusM = 0.04 * girth * (female ? 0.85 : 1.0),
                TorsoRadiusM = 0.15 * trunk * (female ? 0.93 : 1.0),
                SeatWidthM = 0.28 * trunk * (female ? 1.08 : 1.0),
                SeatHeightM = 0.20 * s,
                SeatDepthM = 0.26 * trunk,
            };
        }

        /// <summary>The body of the active rider's profile with the build of a garage preset.</summary>
        public static BodyMeasures For(RiderProfile profile, AvatarConfig config)
        {
            if (profile == null)
            {
                throw new ArgumentNullException(nameof(profile));
            }

            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            return For(profile.Sex, profile.HeightCm / 100.0, config.Build);
        }

        /// <summary>The body of an NPC.</summary>
        public static BodyMeasures For(NpcAvatar avatar)
        {
            if (avatar == null)
            {
                throw new ArgumentNullException(nameof(avatar));
            }

            return For(avatar.Sex, avatar.HeightCm / 100.0, avatar.Config.Build);
        }
    }
}
