#nullable enable
using ZSim.Core.Protocol.Dis;
using ZSim.Core.Protocol.Ftms;
using ZSim.Core.Protocol.HeartRate;
using ZSim.Core.Protocol.Zycle;

namespace ZSim.Core.Devices.Ble
{
    /// <summary>
    /// The services and characteristics the device layer uses, as <see cref="BleUuid"/>s built from the protocol
    /// constants.
    /// </summary>
    public static class KnownUuids
    {
        public static readonly BleUuid FtmsService = BleUuid.FromUInt16(FtmsUuids.Service);
        public static readonly BleUuid FtmsIndoorBikeData = BleUuid.FromUInt16(FtmsUuids.IndoorBikeData);
        public static readonly BleUuid FtmsSupportedResistanceLevelRange = BleUuid.FromUInt16(FtmsUuids.SupportedResistanceLevelRange);
        public static readonly BleUuid FtmsSupportedPowerRange = BleUuid.FromUInt16(FtmsUuids.SupportedPowerRange);
        public static readonly BleUuid FtmsControlPoint = BleUuid.FromUInt16(FtmsUuids.FitnessMachineControlPoint);
        public static readonly BleUuid FtmsStatus = BleUuid.FromUInt16(FtmsUuids.FitnessMachineStatus);

        public static readonly BleUuid ZycleService = BleUuid.Parse(ZycleUuids.Service);
        public static readonly BleUuid ZycleInformation = BleUuid.Parse(ZycleUuids.Information);
        public static readonly BleUuid ZycleCommand = BleUuid.Parse(ZycleUuids.Command);

        /// <summary>Zycle Power Diagram ("power rose", 100 octets): subscribed only while the pedal-stroke panel asks for it.</summary>
        public static readonly BleUuid ZycleRose = BleUuid.Parse(ZycleUuids.Rose);

        /// <summary>Zycle Button Event (Infinity firmware 1.42 and later): every shifter press, subscribed when present.</summary>
        public static readonly BleUuid ZycleButtonEvent = BleUuid.Parse(ZycleUuids.ButtonEvent);

        /// <summary>
        /// Bkool trainer profile (BTP) service, base F03Exxxx-4910-473C-BE46-960948C2F59C.
        /// Not part of Zycle's published API: it marks a Zycle trainer without the Zycle service and carries
        /// the ZBike 2.0's gear before V1.16. Removed from Infinity V1.42, ZBike 2.0 V1.16 and the ZPro V2.
        /// </summary>
        public static readonly BleUuid BtpService = BleUuid.Parse("f03eee01-4910-473c-be46-960948c2f59c");

        /// <summary>BTP command characteristic (write without response, notify, 8 octets).</summary>
        public static readonly BleUuid BtpCommand = BleUuid.Parse("f03ee002-4910-473c-be46-960948c2f59c");

        public static readonly BleUuid DeviceInformationService = BleUuid.FromUInt16(DisUuids.Service);
        public static readonly BleUuid ManufacturerName = BleUuid.FromUInt16(DisUuids.ManufacturerName);
        public static readonly BleUuid ModelNumber = BleUuid.FromUInt16(DisUuids.ModelNumber);
        public static readonly BleUuid SerialNumber = BleUuid.FromUInt16(DisUuids.SerialNumber);
        public static readonly BleUuid HardwareRevision = BleUuid.FromUInt16(DisUuids.HardwareRevision);
        public static readonly BleUuid FirmwareRevision = BleUuid.FromUInt16(DisUuids.FirmwareRevision);

        public static readonly BleUuid HeartRateService = BleUuid.FromUInt16(HeartRateUuids.Service);
        public static readonly BleUuid HeartRateMeasurement = BleUuid.FromUInt16(HeartRateUuids.HeartRateMeasurement);
        public static readonly BleUuid BatteryService = BleUuid.FromUInt16(BatteryUuids.Service);
        public static readonly BleUuid BatteryLevel = BleUuid.FromUInt16(BatteryUuids.BatteryLevel);
    }
}
