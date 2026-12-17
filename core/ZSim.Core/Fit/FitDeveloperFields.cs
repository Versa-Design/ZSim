#nullable enable
namespace ZSim.Core.Fit
{
    /// <summary>
    /// The developer data ZSim attaches to every <c>record</c> message (FIT Protocol 2.0, "Developer Data"): the gear the
    /// rider is in, as the index into the bike's gear table and as the resulting ratio. They are described by one
    /// <c>developer_data_id</c> message (207) and two <c>field_description</c> messages (206) at the start of the file,
    /// and appear in the definition of the record message as developer fields (field number, size, developer data index).
    /// Readers that do not know the application ignore them; readers that do can map them by name.
    /// </summary>
    public static class FitDeveloperFields
    {
        /// <summary>developer_data_index of ZSim's single developer data id (0 is the first index a file can use).</summary>
        public const byte DeveloperDataIndex = 0;

        /// <summary>field_definition_number of the gear index (developer field 0).</summary>
        public const byte GearIndexFieldNumber = 0;

        /// <summary>field_definition_number of the gear ratio (developer field 1).</summary>
        public const byte GearRatioFieldNumber = 1;

        public const string GearIndexName = "gear_index";
        public const string GearIndexUnits = "index";
        public const string GearRatioName = "gear_ratio";
        public const string GearRatioUnits = "ratio";

        /// <summary>Gear index: the position in the bike's gear table, uint8 (0xFF = unknown).</summary>
        public const FitBaseType GearIndexBaseType = FitBaseType.UInt8;

        /// <summary>Gear ratio: chainring teeth divided by sprocket teeth, float32 (all ones = unknown).</summary>
        public const FitBaseType GearRatioBaseType = FitBaseType.Float32;

        /// <summary>Version of the developer field layout, written as <c>application_version</c>.</summary>
        public const uint ApplicationVersion = 1;

        /// <summary>
        /// <c>application_id</c>: a 16-byte identifier of the application, chosen once for ZSim (an arbitrary UUID, not
        /// registered with Garmin). Replace it if Zycle registers a developer id.
        /// </summary>
        public static byte[] ApplicationId()
        {
            return new byte[] { 0x9D, 0x3E, 0x6A, 0x57, 0x2C, 0x41, 0x4B, 0x8F, 0xA1, 0xD6, 0x5F, 0x0C, 0x7B, 0x3E, 0x8A, 0x24 };
        }
    }
}
