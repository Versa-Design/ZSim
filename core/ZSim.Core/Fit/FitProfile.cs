#nullable enable
namespace ZSim.Core.Fit
{
    /// <summary>
    /// The numbers of the FIT Profile that the activity encoder and the tests use: file header constants,
    /// global message numbers (<c>mesg_num</c>), field definition numbers per message and a few enumeration values.
    /// Every name below is the Profile's message or field name.
    /// <para>
    /// Provenance. The numbers were first written from memory of the public FIT Protocol and Profile, then compared with
    /// three public sources read during development: Garmin's FIT Protocol article (header, record headers, definition
    /// messages with developer fields, base types, CRC table, compressed timestamps, the developer_data_id and
    /// field_description examples), Garmin's <c>fit-c-sdk</c> (<c>fit.h</c>: header size, protocol and profile version
    /// macros; <c>fit_convert.c</c>: CRC coverage) and the message and type tables of python-fitparse's <c>profile.py</c>
    /// (generated from Garmin's Profile.xlsx; used for every field number, base type, scale and enumeration value below).
    /// They agree. They have NOT been checked by running Garmin's decoder (or Strava, or intervals.icu) over a file written
    /// by this code; that remains to be done.
    /// </para>
    /// </summary>
    public static class FitProfile
    {
        /// <summary>Header size written by the encoder: the 14-byte header with its own CRC.</summary>
        public const byte HeaderSize = 14;

        /// <summary>Protocol version 2.0 (major in the high nibble, minor in the low nibble). Developer data needs 2.0.</summary>
        public const byte ProtocolVersion = 0x20;

        /// <summary>
        /// Profile version 21.158 as the SDK writes it: <c>major * FIT_PROFILE_VERSION_SCALE + minor</c> with a scale of 1000
        /// (Garmin's <c>fit.h</c>), so 21158. The scale of 100 of older SDKs cannot hold a minor version above 99. Readers do
        /// not validate this number.
        /// </summary>
        public const ushort ProfileVersion = 21158;

        /// <summary>Field 253 <c>timestamp</c> (date_time), the same number in every message that has one.</summary>
        public const byte Timestamp = 253;

        /// <summary>Field 254 <c>message_index</c> (message_index), the same number in every message that has one.</summary>
        public const byte MessageIndex = 254;

        /// <summary>Global message numbers (Profile type <c>mesg_num</c>).</summary>
        public static class MesgNum
        {
            public const ushort FileId = 0;
            public const ushort Session = 18;
            public const ushort Lap = 19;
            public const ushort Record = 20;
            public const ushort Event = 21;
            public const ushort DeviceInfo = 23;
            public const ushort Activity = 34;
            public const ushort FileCreator = 49;
            public const ushort FieldDescription = 206;
            public const ushort DeveloperDataId = 207;
        }

        /// <summary>Message <c>file_id</c> (0).</summary>
        public static class FileIdField
        {
            public const byte Type = 0;
            public const byte Manufacturer = 1;
            public const byte Product = 2;
            public const byte SerialNumber = 3;
            public const byte TimeCreated = 4;

            /// <summary><c>product_name</c> (string).</summary>
            public const byte ProductName = 8;
        }

        /// <summary>Message <c>file_creator</c> (49).</summary>
        public static class FileCreatorField
        {
            public const byte SoftwareVersion = 0;
            public const byte HardwareVersion = 1;
        }

        /// <summary>Message <c>device_info</c> (23).</summary>
        public static class DeviceInfoField
        {
            public const byte DeviceIndex = 0;
            public const byte Manufacturer = 2;
            public const byte SerialNumber = 3;
            public const byte Product = 4;

            /// <summary><c>software_version</c> (uint16, scale 100).</summary>
            public const byte SoftwareVersion = 5;
        }

        /// <summary>Message <c>event</c> (21).</summary>
        public static class EventField
        {
            public const byte Event = 0;
            public const byte EventType = 1;
        }

        /// <summary>Message <c>record</c> (20); the fields ZSim writes at 1 Hz.</summary>
        public static class RecordField
        {
            /// <summary><c>altitude</c> (uint16, scale 5, offset 500, m).</summary>
            public const byte Altitude = 2;

            /// <summary><c>heart_rate</c> (uint8, bpm).</summary>
            public const byte HeartRate = 3;

            /// <summary><c>cadence</c> (uint8, rpm).</summary>
            public const byte Cadence = 4;

            /// <summary><c>distance</c> (uint32, scale 100, m).</summary>
            public const byte Distance = 5;

            /// <summary><c>speed</c> (uint16, scale 1000, m/s). The classic field, not <c>enhanced_speed</c> (73).</summary>
            public const byte Speed = 6;

            /// <summary><c>power</c> (uint16, W).</summary>
            public const byte Power = 7;

            /// <summary><c>grade</c> (sint16, scale 100, %).</summary>
            public const byte Grade = 9;
        }

        /// <summary>Message <c>lap</c> (19).</summary>
        public static class LapField
        {
            public const byte Event = 0;
            public const byte EventType = 1;
            public const byte StartTime = 2;

            /// <summary><c>total_elapsed_time</c> (uint32, scale 1000, s).</summary>
            public const byte TotalElapsedTime = 7;

            /// <summary><c>total_timer_time</c> (uint32, scale 1000, s).</summary>
            public const byte TotalTimerTime = 8;

            /// <summary><c>total_distance</c> (uint32, scale 100, m).</summary>
            public const byte TotalDistance = 9;

            /// <summary><c>avg_speed</c> (uint16, scale 1000, m/s).</summary>
            public const byte AvgSpeed = 13;

            public const byte MaxSpeed = 14;
            public const byte AvgHeartRate = 15;
            public const byte MaxHeartRate = 16;
            public const byte AvgCadence = 17;
            public const byte MaxCadence = 18;
            public const byte AvgPower = 19;
            public const byte MaxPower = 20;

            /// <summary><c>total_ascent</c> (uint16, m).</summary>
            public const byte TotalAscent = 21;

            /// <summary><c>lap_trigger</c> (enum <see cref="FitLapTrigger"/>).</summary>
            public const byte LapTrigger = 24;

            /// <summary><c>sport</c> (enum).</summary>
            public const byte Sport = 25;

            /// <summary><c>sub_sport</c> (enum).</summary>
            public const byte SubSport = 39;

            /// <summary><c>total_work</c> (uint32, J).</summary>
            public const byte TotalWork = 41;
        }

        /// <summary>Message <c>session</c> (18).</summary>
        public static class SessionField
        {
            public const byte Event = 0;
            public const byte EventType = 1;
            public const byte StartTime = 2;
            public const byte Sport = 5;
            public const byte SubSport = 6;
            public const byte TotalElapsedTime = 7;
            public const byte TotalTimerTime = 8;
            public const byte TotalDistance = 9;
            public const byte AvgSpeed = 14;
            public const byte MaxSpeed = 15;
            public const byte AvgHeartRate = 16;
            public const byte MaxHeartRate = 17;
            public const byte AvgCadence = 18;
            public const byte MaxCadence = 19;
            public const byte AvgPower = 20;
            public const byte MaxPower = 21;
            public const byte TotalAscent = 22;
            public const byte FirstLapIndex = 25;
            public const byte NumLaps = 26;

            /// <summary><c>normalized_power</c> (uint16, W).</summary>
            public const byte NormalizedPower = 34;

            /// <summary><c>training_stress_score</c> (uint16, scale 10).</summary>
            public const byte TrainingStressScore = 35;

            /// <summary><c>intensity_factor</c> (uint16, scale 1000).</summary>
            public const byte IntensityFactor = 36;

            /// <summary><c>threshold_power</c> (uint16, W).</summary>
            public const byte ThresholdPower = 45;

            /// <summary><c>total_work</c> (uint32, J).</summary>
            public const byte TotalWork = 48;
        }

        /// <summary>Message <c>activity</c> (34).</summary>
        public static class ActivityField
        {
            public const byte TotalTimerTime = 0;
            public const byte NumSessions = 1;
            public const byte Type = 2;
            public const byte Event = 3;
            public const byte EventType = 4;
            public const byte LocalTimestamp = 5;
        }

        /// <summary>Message <c>developer_data_id</c> (207).</summary>
        public static class DeveloperDataIdField
        {
            public const byte ApplicationId = 1;
            public const byte ManufacturerId = 2;
            public const byte DeveloperDataIndex = 3;
            public const byte ApplicationVersion = 4;
        }

        /// <summary>Message <c>field_description</c> (206).</summary>
        public static class FieldDescriptionField
        {
            public const byte DeveloperDataIndex = 0;
            public const byte FieldDefinitionNumber = 1;
            public const byte FitBaseTypeId = 2;
            public const byte FieldName = 3;
            public const byte Units = 8;
        }

        /// <summary>Profile type <c>file</c>.</summary>
        public static class FileType
        {
            public const byte Activity = 4;
        }

        /// <summary>Profile type <c>manufacturer</c>.</summary>
        public static class Manufacturer
        {
            /// <summary>"development" (255): the value for software that has no assigned manufacturer id.</summary>
            public const ushort Development = 255;
        }

        /// <summary>Profile type <c>sport</c>.</summary>
        public static class Sport
        {
            public const byte Cycling = 2;
        }

        /// <summary>Profile type <c>sub_sport</c>.</summary>
        public static class SubSport
        {
            /// <summary>"virtual_activity" (58): what indoor simulators write; Strava shows a virtual ride.</summary>
            public const byte VirtualActivity = 58;
        }

        /// <summary>Profile type <c>event</c>.</summary>
        public static class EventKind
        {
            public const byte Timer = 0;
            public const byte Session = 8;
            public const byte Lap = 9;
            public const byte Activity = 26;
        }

        /// <summary>Profile type <c>activity</c>.</summary>
        public static class ActivityType
        {
            public const byte Manual = 0;
        }

        /// <summary>Profile type <c>device_index</c>.</summary>
        public static class DeviceIndex
        {
            public const byte Creator = 0;
        }
    }
}
