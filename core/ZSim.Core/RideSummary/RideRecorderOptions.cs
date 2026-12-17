#nullable enable
namespace ZSim.Core.RideSummary
{
    /// <summary>Settings of a <see cref="RideRecorder"/>: who rides (FTP), what the FIT file says about the creator and what it records.</summary>
    public sealed class RideRecorderOptions
    {
        /// <summary>
        /// The rider's functional threshold power in watts. Zero or negative means unknown: the summary then has no intensity
        /// factor, TSS or time in zones, and the FIT session has no threshold power.
        /// </summary>
        public int FtpW { get; set; }

        /// <summary>Write the gear index and ratio of each second as developer fields (see <see cref="Fit.FitDeveloperFields"/>).</summary>
        public bool RecordGear { get; set; } = true;

        /// <summary>The rider's zones for the summary's time in zones; null keeps Coggan's (PowerZones).</summary>
        public ZSim.Core.Profiles.ZoneScheme? Zones { get; set; }

        /// <summary>
        /// Offset of the rider's local time from UTC in seconds, used for the <c>local_timestamp</c> of the activity message.
        /// Taken as a setting, not read from the machine, so that the same ride always produces the same bytes.
        /// </summary>
        public int LocalUtcOffsetSeconds { get; set; }

        /// <summary>Serial number of the device or installation written to <c>file_id</c>; 0 means none.</summary>
        public uint SerialNumber { get; set; }

        /// <summary>Product name written to <c>file_id</c> (at most 15 UTF-8 bytes are kept).</summary>
        public string ProductName { get; set; } = "ZSim";

        /// <summary>Product id written to <c>file_id</c> and <c>device_info</c>.</summary>
        public ushort ProductId { get; set; } = 1;

        /// <summary>Software version times 100 (100 means 1.00).</summary>
        public ushort SoftwareVersion { get; set; } = 100;
    }
}
