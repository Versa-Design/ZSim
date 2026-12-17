#nullable enable
namespace ZSim.Core.Protocol.Dis
{
    /// <summary>
    /// The Device Information Service strings of a connected device, each null when the characteristic is absent or
    /// could not be read (Web Bluetooth, for one, blocks the serial number). On a ZBike: manufacturer <c>ZYCLE</c>, model
    /// <c>ZInfinity</c> or <c>ZBike2.0</c>, firmware <c>V1.41 - &lt;date&gt; - &lt;time&gt;</c>, serial <c>%08X-%08X</c> of the
    /// device address, hardware <c>%08X-%08X-%08X</c> of the nRF part, variant and flash size.
    /// </summary>
    public sealed class DeviceInformation
    {
        public static readonly DeviceInformation Empty = new DeviceInformation(null, null, null, null, null);

        public DeviceInformation(string? manufacturerName, string? modelNumber, string? serialNumber, string? hardwareRevision, string? firmwareRevisionText)
        {
            ManufacturerName = manufacturerName;
            ModelNumber = modelNumber;
            SerialNumber = serialNumber;
            HardwareRevision = hardwareRevision;
            FirmwareRevisionText = firmwareRevisionText;
            FirmwareRevision = Dis.FirmwareRevision.TryParse(firmwareRevisionText, out FirmwareRevision parsed) ? parsed : (FirmwareRevision?)null;
        }

        public string? ManufacturerName { get; }

        public string? ModelNumber { get; }

        /// <summary>Stable and unique per machine: what tells two bikes of the same model apart (the name is fixed per model).</summary>
        public string? SerialNumber { get; }

        public string? HardwareRevision { get; }

        /// <summary>The Firmware Revision String as read.</summary>
        public string? FirmwareRevisionText { get; }

        /// <summary>The firmware revision parsed from <see cref="FirmwareRevisionText"/>; null when absent or not in the ZBike format.</summary>
        public FirmwareRevision? FirmwareRevision { get; }

        /// <summary>The ZBike model the model string names, or <see cref="BikeModel.Unknown"/>.</summary>
        public BikeModel BikeModel
        {
            get { return BikeModelDetector.FromName(ModelNumber); }
        }

        public override string ToString()
        {
            return (ManufacturerName ?? "?") + " " + (ModelNumber ?? "?") + " fw " + (FirmwareRevisionText ?? "?") + " sn " + (SerialNumber ?? "?");
        }
    }
}
