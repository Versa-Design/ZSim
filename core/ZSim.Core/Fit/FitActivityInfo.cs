#nullable enable
namespace ZSim.Core.Fit
{
    /// <summary>Identity of the file and of the creating application: the content of <c>file_id</c>, <c>file_creator</c> and <c>device_info</c>.</summary>
    public sealed class FitActivityInfo
    {
        /// <summary>When the file was created, as a FIT timestamp (must be a UTC value, see <see cref="FitTime.MinUtcTimestamp"/>).</summary>
        public uint TimeCreated { get; set; }

        /// <summary>The manufacturer id; "development" (255) until Zycle has an assigned one.</summary>
        public ushort Manufacturer { get; set; } = FitProfile.Manufacturer.Development;

        /// <summary>Product id within the manufacturer.</summary>
        public ushort Product { get; set; } = 1;

        /// <summary>Serial number of the creating device; 0 means none (it is the invalid value of uint32z).</summary>
        public uint SerialNumber { get; set; }

        /// <summary>Human-readable product name, at most 15 UTF-8 bytes are kept.</summary>
        public string ProductName { get; set; } = "ZSim";

        /// <summary>Software version times 100 (100 means 1.00).</summary>
        public ushort SoftwareVersion { get; set; } = 100;

        /// <summary>When true, every record carries the gear index and gear ratio as developer fields (<see cref="FitDeveloperFields"/>).</summary>
        public bool GearDeveloperFields { get; set; } = true;
    }
}
