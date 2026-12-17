#nullable enable
using System;
using ZSim.Core.Npc;
using ZSim.Core.Physics;
using ZSim.Core.Profiles;

namespace ZSim.Core.Garage
{
    /// <summary>
    /// What the physics sees of a garage choice: the rider's mass and height with the
    /// frame's riding position and mass, the wheel set and its extra mass, the aero helmet and the tyre class. A time-trial
    /// frame gets no draft (<see cref="RiderSetup.IsTimeTrialBike"/>). Ids that do not resolve, or tyres and wheels the frame
    /// cannot take, fall back as in <see cref="AvatarConfig.Normalised"/>. Allocation-free, so NPCs can be set up mid-ride.
    /// </summary>
    public static class GarageSetup
    {
        /// <summary>The setup of a garage preset for a rider of this mass and height.</summary>
        public static RiderSetup ToRiderSetup(AvatarConfig config, double riderMassKg, double heightM, ItemCatalog catalog)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            if (catalog == null)
            {
                throw new ArgumentNullException(nameof(catalog));
            }

            CatalogItem frame = catalog.Find(config.Frame, ItemCategory.Frame) ?? catalog.First(ItemCategory.Frame);
            CatalogItem helmet = catalog.Find(config.Helmet, ItemCategory.Helmet) ?? catalog.First(ItemCategory.Helmet);
            return Build(catalog, frame, config.Wheels, config.Tyres, helmet.AeroHelmet, riderMassKg, heightM);
        }

        /// <summary>The setup of a garage preset for a profile (its weight and height).</summary>
        public static RiderSetup ToRiderSetup(AvatarConfig config, RiderProfile profile, ItemCatalog catalog)
        {
            if (profile == null)
            {
                throw new ArgumentNullException(nameof(profile));
            }

            return ToRiderSetup(config, profile.WeightKg, profile.HeightCm / 100.0, catalog);
        }

        /// <summary>The reference bike (<see cref="AvatarConfig.Reference"/>) for a rider of this mass and height.</summary>
        public static RiderSetup Reference(double riderMassKg, double heightM, ItemCatalog catalog)
        {
            if (catalog == null)
            {
                throw new ArgumentNullException(nameof(catalog));
            }

            CatalogItem frame = catalog.Find("frame_endurance", ItemCategory.Frame) ?? catalog.First(ItemCategory.Frame);
            return Build(catalog, frame, "wheels_shallow", "tyre_slick28", false, riderMassKg, heightM);
        }

        /// <summary>
        /// An NPC on the bike, wheels, helmet and tyres its look has (<see cref="NpcAvatars"/>). Not used by rides yet: NPCs
        /// still ride the fixed setup of their bike type (changing it changes race results).
        /// </summary>
        public static RiderSetup ForNpc(NpcPersonality personality, ItemCatalog catalog)
        {
            if (personality == null)
            {
                throw new ArgumentNullException(nameof(personality));
            }

            if (catalog == null)
            {
                throw new ArgumentNullException(nameof(catalog));
            }

            uint hash = NpcAvatars.Hash(personality.Id);
            CatalogItem frame = catalog.Find(NpcAvatars.FrameId(personality.BikeType), ItemCategory.Frame) ?? catalog.First(ItemCategory.Frame);
            CatalogItem helmet = catalog.Find(NpcAvatars.HelmetId(personality.BikeType, hash), ItemCategory.Helmet) ?? catalog.First(ItemCategory.Helmet);
            return Build(catalog, frame, NpcAvatars.WheelsId(personality.BikeType, hash), null, helmet.AeroHelmet, personality.WeightKg, personality.HeightCm / 100.0);
        }

        internal static RiderSetup Build(ItemCatalog catalog, CatalogItem frame, string? wheelsId, string? tyreId, bool aeroHelmet, double riderMassKg, double heightM)
        {
            CatalogItem wheels = Allowed(catalog, frame.AllowedWheels, wheelsId, ItemCategory.Wheels);
            CatalogItem tyre = Allowed(catalog, frame.AllowedTyres, tyreId, ItemCategory.Tyres);
            return new RiderSetup(
                riderMassKg,
                heightM,
                frame.MassKg + wheels.MassKg,
                frame.Position ?? RidingPosition.RoadHoods,
                wheels.Wheels ?? WheelSet.Standard,
                aeroHelmet,
                tyre.Tyre ?? TyreClass.Road);
        }

        private static CatalogItem Allowed(ItemCatalog catalog, System.Collections.Generic.IReadOnlyList<string> allowed, string? id, ItemCategory category)
        {
            for (int i = 0; i < allowed.Count; i++)
            {
                if (string.Equals(allowed[i], id, StringComparison.Ordinal))
                {
                    return catalog.Find(id, category)!;
                }
            }

            return catalog.Find(allowed[0], category)!;
        }
    }
}
