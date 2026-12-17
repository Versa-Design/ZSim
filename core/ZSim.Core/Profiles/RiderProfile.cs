#nullable enable
using System;
using System.Collections.Generic;

namespace ZSim.Core.Profiles
{
    /// <summary>
    /// One rider on this device (name, FTP, weight, units and zones; sex and height
    /// for the avatar): what the ride's physics, W/kg, workout targets,
    /// zone colours and the avatar's body read. Values are clamped to sensible ranges when set, so a profile is always usable.
    /// </summary>
    public sealed class RiderProfile
    {
        public const int MaxNameLength = 24;
        public const int MinFtpW = 50;
        public const int MaxFtpW = 600;
        public const int DefaultFtpW = 220;
        public const double MinWeightKg = 30.0;
        public const double MaxWeightKg = 200.0;
        public const double DefaultWeightKg = 75.0;
        public const int MinHeightCm = 150;
        public const int MaxHeightCm = 200;
        public const int DefaultHeightCm = 175;
        public const string DefaultName = "Rider";

        private string name = DefaultName;
        private int ftpW = DefaultFtpW;
        private double weightKg = DefaultWeightKg;
        private int heightCm = DefaultHeightCm;
        private int[]? customZones;

        public RiderProfile(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                throw new ArgumentException("A profile needs an id.", nameof(id));
            }

            Id = id;
        }

        /// <summary>A local id (a GUID), stable across renames.</summary>
        public string Id { get; }

        /// <summary>1 to 24 characters; blank becomes "Rider".</summary>
        public string Name
        {
            get => name;
            set
            {
                string trimmed = (value ?? string.Empty).Trim();
                name = trimmed.Length == 0 ? DefaultName : trimmed.Length > MaxNameLength ? trimmed.Substring(0, MaxNameLength) : trimmed;
            }
        }

        /// <summary>Functional threshold power, 50-600 W.</summary>
        public int FtpW
        {
            get => ftpW;
            set => ftpW = Math.Max(MinFtpW, Math.Min(MaxFtpW, value));
        }

        /// <summary>Body weight, 30-200 kg, kept to 0.1 kg.</summary>
        public double WeightKg
        {
            get => weightKg;
            set => weightKg = double.IsNaN(value) ? DefaultWeightKg : Math.Round(Math.Max(MinWeightKg, Math.Min(MaxWeightKg, value)), 1);
        }

        /// <summary>Height, 150-200 cm: the avatar's size and fit, and the CdA body factor.</summary>
        public int HeightCm
        {
            get => heightCm;
            set => heightCm = Math.Max(MinHeightCm, Math.Min(MaxHeightCm, value));
        }

        /// <summary>Which base body the avatar uses.</summary>
        public Sex Sex { get; set; } = Sex.Male;

        public UnitSystem Units { get; set; } = UnitSystem.Metric;

        /// <summary>True when the rider set their own zone limits.</summary>
        public bool HasCustomZones => customZones != null;

        /// <summary>The rider's zones: their own limits, or Coggan's from the FTP.</summary>
        public ZoneScheme Zones => customZones != null ? ZoneScheme.Custom(customZones) : ZoneScheme.Automatic;

        /// <summary>Sets custom zone limits (six rising percentages of FTP); throws when they are not valid.</summary>
        public void SetCustomZones(IReadOnlyList<int> upperPercent)
        {
            ZoneScheme scheme = ZoneScheme.Custom(upperPercent);
            customZones = new int[scheme.UpperPercent.Count];
            for (int i = 0; i < customZones.Length; i++)
            {
                customZones[i] = scheme.UpperPercent[i];
            }
        }

        /// <summary>Back to automatic (Coggan) zones.</summary>
        public void UseAutomaticZones()
        {
            customZones = null;
        }

        /// <summary>Watts per kilogram at a power.</summary>
        public double WattsPerKg(double powerW)
        {
            return powerW / weightKg;
        }

        public RiderProfile Copy(string id)
        {
            var copy = new RiderProfile(id) { Name = name, FtpW = ftpW, WeightKg = weightKg, HeightCm = heightCm, Sex = Sex, Units = Units };
            if (customZones != null)
            {
                copy.SetCustomZones(customZones);
            }

            return copy;
        }
    }
}
