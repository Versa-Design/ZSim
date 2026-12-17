#nullable enable
using System;
using System.Buffers.Binary;
using System.Text;

namespace ZSim.Core.Fit
{
    /// <summary>
    /// Writes a FIT activity file (FIT Protocol 2.0): a 14-byte header with its own CRC, definition and data messages
    /// with normal record headers, little-endian architecture, and the file CRC over header and records.
    /// <para>
    /// Call order: construct (writes <c>file_id</c>, <c>file_creator</c>, the developer data description and
    /// <c>device_info</c>), <see cref="WriteTimerEvent"/> (start), then <see cref="WriteRecord"/> for each second with
    /// <see cref="WriteLap"/> after the records of each lap, <see cref="WriteTimerEvent"/> (stop), <see cref="WriteSession"/>,
    /// <see cref="WriteActivity"/> and finally <see cref="ToArray"/>. This is the order Garmin devices write and the one
    /// the Activity file type documents; the encoder does not enforce it.
    /// </para>
    /// <para>
    /// Every message type uses its own local message type (0-15) with a fixed definition written just before its first
    /// data message. Fields the producer does not have are written as the base type's invalid value.
    /// </para>
    /// </summary>
    public sealed class FitActivityEncoder
    {
        private const byte LocalFileId = 0;
        private const byte LocalFileCreator = 1;
        private const byte LocalDeveloperDataId = 2;
        private const byte LocalFieldDescription = 3;
        private const byte LocalDeviceInfo = 4;
        private const byte LocalEvent = 5;
        private const byte LocalRecord = 6;
        private const byte LocalLap = 7;
        private const byte LocalSession = 8;
        private const byte LocalActivity = 9;

        private const int ProductNameSize = 16;
        private const int FieldNameSize = 64; // the size Garmin's own developer data example gives field_name
        private const int UnitsSize = 16;
        private const int ApplicationIdSize = 16;

        // Record header bits (FIT Protocol, "Record Header"): bit 6 = definition message, bit 5 = developer data present.
        private const byte DefinitionHeader = 0x40;
        private const byte DeveloperDataFlag = 0x20;

        private static readonly MessageDef FileIdDef = new MessageDef(LocalFileId, FitProfile.MesgNum.FileId, new[]
        {
            F(FitProfile.FileIdField.Type, FitBaseType.Enum),
            F(FitProfile.FileIdField.Manufacturer, FitBaseType.UInt16),
            F(FitProfile.FileIdField.Product, FitBaseType.UInt16),
            F(FitProfile.FileIdField.SerialNumber, FitBaseType.UInt32Z),
            F(FitProfile.FileIdField.TimeCreated, FitBaseType.UInt32),
            F(FitProfile.FileIdField.ProductName, FitBaseType.String, ProductNameSize),
        });

        private static readonly MessageDef FileCreatorDef = new MessageDef(LocalFileCreator, FitProfile.MesgNum.FileCreator, new[]
        {
            F(FitProfile.FileCreatorField.SoftwareVersion, FitBaseType.UInt16),
        });

        private static readonly MessageDef DeveloperDataIdDef = new MessageDef(LocalDeveloperDataId, FitProfile.MesgNum.DeveloperDataId, new[]
        {
            F(FitProfile.DeveloperDataIdField.ApplicationId, FitBaseType.Byte, ApplicationIdSize),
            F(FitProfile.DeveloperDataIdField.ManufacturerId, FitBaseType.UInt16),
            F(FitProfile.DeveloperDataIdField.DeveloperDataIndex, FitBaseType.UInt8),
            F(FitProfile.DeveloperDataIdField.ApplicationVersion, FitBaseType.UInt32),
        });

        private static readonly MessageDef FieldDescriptionDef = new MessageDef(LocalFieldDescription, FitProfile.MesgNum.FieldDescription, new[]
        {
            F(FitProfile.FieldDescriptionField.DeveloperDataIndex, FitBaseType.UInt8),
            F(FitProfile.FieldDescriptionField.FieldDefinitionNumber, FitBaseType.UInt8),
            F(FitProfile.FieldDescriptionField.FitBaseTypeId, FitBaseType.UInt8),
            F(FitProfile.FieldDescriptionField.FieldName, FitBaseType.String, FieldNameSize),
            F(FitProfile.FieldDescriptionField.Units, FitBaseType.String, UnitsSize),
        });

        private static readonly MessageDef DeviceInfoDef = new MessageDef(LocalDeviceInfo, FitProfile.MesgNum.DeviceInfo, new[]
        {
            F(FitProfile.Timestamp, FitBaseType.UInt32),
            F(FitProfile.DeviceInfoField.DeviceIndex, FitBaseType.UInt8),
            F(FitProfile.DeviceInfoField.Manufacturer, FitBaseType.UInt16),
            F(FitProfile.DeviceInfoField.SerialNumber, FitBaseType.UInt32Z),
            F(FitProfile.DeviceInfoField.Product, FitBaseType.UInt16),
            F(FitProfile.DeviceInfoField.SoftwareVersion, FitBaseType.UInt16),
        });

        private static readonly MessageDef EventDef = new MessageDef(LocalEvent, FitProfile.MesgNum.Event, new[]
        {
            F(FitProfile.Timestamp, FitBaseType.UInt32),
            F(FitProfile.EventField.Event, FitBaseType.Enum),
            F(FitProfile.EventField.EventType, FitBaseType.Enum),
        });

        private static readonly Field[] RecordFields =
        {
            F(FitProfile.Timestamp, FitBaseType.UInt32),
            F(FitProfile.RecordField.Altitude, FitBaseType.UInt16),
            F(FitProfile.RecordField.HeartRate, FitBaseType.UInt8),
            F(FitProfile.RecordField.Cadence, FitBaseType.UInt8),
            F(FitProfile.RecordField.Distance, FitBaseType.UInt32),
            F(FitProfile.RecordField.Speed, FitBaseType.UInt16),
            F(FitProfile.RecordField.Power, FitBaseType.UInt16),
            F(FitProfile.RecordField.Grade, FitBaseType.SInt16),
        };

        private static readonly MessageDef RecordDef = new MessageDef(LocalRecord, FitProfile.MesgNum.Record, RecordFields);

        // Developer fields are (field_definition_number, size, developer_data_index) in the definition.
        private static readonly MessageDef RecordWithGearDef = new MessageDef(LocalRecord, FitProfile.MesgNum.Record, RecordFields, new[]
        {
            new Field(FitDeveloperFields.GearIndexFieldNumber, (byte)FitBaseTypes.SizeOf(FitDeveloperFields.GearIndexBaseType), FitDeveloperFields.DeveloperDataIndex),
            new Field(FitDeveloperFields.GearRatioFieldNumber, (byte)FitBaseTypes.SizeOf(FitDeveloperFields.GearRatioBaseType), FitDeveloperFields.DeveloperDataIndex),
        });

        private static readonly MessageDef LapDef = new MessageDef(LocalLap, FitProfile.MesgNum.Lap, new[]
        {
            F(FitProfile.Timestamp, FitBaseType.UInt32),
            F(FitProfile.MessageIndex, FitBaseType.UInt16),
            F(FitProfile.LapField.Event, FitBaseType.Enum),
            F(FitProfile.LapField.EventType, FitBaseType.Enum),
            F(FitProfile.LapField.StartTime, FitBaseType.UInt32),
            F(FitProfile.LapField.TotalElapsedTime, FitBaseType.UInt32),
            F(FitProfile.LapField.TotalTimerTime, FitBaseType.UInt32),
            F(FitProfile.LapField.TotalDistance, FitBaseType.UInt32),
            F(FitProfile.LapField.AvgSpeed, FitBaseType.UInt16),
            F(FitProfile.LapField.MaxSpeed, FitBaseType.UInt16),
            F(FitProfile.LapField.AvgHeartRate, FitBaseType.UInt8),
            F(FitProfile.LapField.MaxHeartRate, FitBaseType.UInt8),
            F(FitProfile.LapField.AvgCadence, FitBaseType.UInt8),
            F(FitProfile.LapField.MaxCadence, FitBaseType.UInt8),
            F(FitProfile.LapField.AvgPower, FitBaseType.UInt16),
            F(FitProfile.LapField.MaxPower, FitBaseType.UInt16),
            F(FitProfile.LapField.TotalAscent, FitBaseType.UInt16),
            F(FitProfile.LapField.LapTrigger, FitBaseType.Enum),
            F(FitProfile.LapField.Sport, FitBaseType.Enum),
            F(FitProfile.LapField.SubSport, FitBaseType.Enum),
            F(FitProfile.LapField.TotalWork, FitBaseType.UInt32),
        });

        private static readonly MessageDef SessionDef = new MessageDef(LocalSession, FitProfile.MesgNum.Session, new[]
        {
            F(FitProfile.Timestamp, FitBaseType.UInt32),
            F(FitProfile.MessageIndex, FitBaseType.UInt16),
            F(FitProfile.SessionField.Event, FitBaseType.Enum),
            F(FitProfile.SessionField.EventType, FitBaseType.Enum),
            F(FitProfile.SessionField.StartTime, FitBaseType.UInt32),
            F(FitProfile.SessionField.Sport, FitBaseType.Enum),
            F(FitProfile.SessionField.SubSport, FitBaseType.Enum),
            F(FitProfile.SessionField.TotalElapsedTime, FitBaseType.UInt32),
            F(FitProfile.SessionField.TotalTimerTime, FitBaseType.UInt32),
            F(FitProfile.SessionField.TotalDistance, FitBaseType.UInt32),
            F(FitProfile.SessionField.AvgSpeed, FitBaseType.UInt16),
            F(FitProfile.SessionField.MaxSpeed, FitBaseType.UInt16),
            F(FitProfile.SessionField.AvgHeartRate, FitBaseType.UInt8),
            F(FitProfile.SessionField.MaxHeartRate, FitBaseType.UInt8),
            F(FitProfile.SessionField.AvgCadence, FitBaseType.UInt8),
            F(FitProfile.SessionField.MaxCadence, FitBaseType.UInt8),
            F(FitProfile.SessionField.AvgPower, FitBaseType.UInt16),
            F(FitProfile.SessionField.MaxPower, FitBaseType.UInt16),
            F(FitProfile.SessionField.TotalAscent, FitBaseType.UInt16),
            F(FitProfile.SessionField.FirstLapIndex, FitBaseType.UInt16),
            F(FitProfile.SessionField.NumLaps, FitBaseType.UInt16),
            F(FitProfile.SessionField.NormalizedPower, FitBaseType.UInt16),
            F(FitProfile.SessionField.TrainingStressScore, FitBaseType.UInt16),
            F(FitProfile.SessionField.IntensityFactor, FitBaseType.UInt16),
            F(FitProfile.SessionField.ThresholdPower, FitBaseType.UInt16),
            F(FitProfile.SessionField.TotalWork, FitBaseType.UInt32),
        });

        private static readonly MessageDef ActivityDef = new MessageDef(LocalActivity, FitProfile.MesgNum.Activity, new[]
        {
            F(FitProfile.Timestamp, FitBaseType.UInt32),
            F(FitProfile.ActivityField.TotalTimerTime, FitBaseType.UInt32),
            F(FitProfile.ActivityField.NumSessions, FitBaseType.UInt16),
            F(FitProfile.ActivityField.Type, FitBaseType.Enum),
            F(FitProfile.ActivityField.Event, FitBaseType.Enum),
            F(FitProfile.ActivityField.EventType, FitBaseType.Enum),
            F(FitProfile.ActivityField.LocalTimestamp, FitBaseType.UInt32),
        });

        private readonly bool[] defined = new bool[16];
        private readonly bool gearFields;
        private readonly MessageDef recordDef;
        private byte[] data = new byte[16 * 1024];
        private int length;

        public FitActivityEncoder(FitActivityInfo info)
        {
            if (info == null)
            {
                throw new ArgumentNullException(nameof(info));
            }

            if (info.TimeCreated < FitTime.MinUtcTimestamp || info.TimeCreated == FitTime.Invalid)
            {
                throw new ArgumentException("TimeCreated must be a UTC FIT timestamp.", nameof(info));
            }

            gearFields = info.GearDeveloperFields;
            recordDef = gearFields ? RecordWithGearDef : RecordDef;

            WriteFileId(info);
            WriteFileCreator(info);
            if (gearFields)
            {
                WriteDeveloperDataId();
                WriteGearFieldDescriptions();
            }

            WriteDeviceInfo(info);
        }

        /// <summary>Number of bytes of messages written so far (the "data size" of the header).</summary>
        public int DataSize
        {
            get { return length; }
        }

        /// <summary>Writes an <c>event</c> message for the timer (<see cref="FitEventType.Start"/> at the beginning, <see cref="FitEventType.StopAll"/> at the end).</summary>
        public void WriteTimerEvent(uint timestamp, FitEventType eventType)
        {
            int start = BeginData(EventDef);
            PutU32(timestamp);
            PutU8(FitProfile.EventKind.Timer);
            PutU8((byte)eventType);
            EndData(start, EventDef);
        }

        /// <summary>Writes one <c>record</c> message (and its developer fields, when the file has them).</summary>
        public void WriteRecord(in FitRecord record)
        {
            int start = BeginData(recordDef);
            PutU32(record.Timestamp);
            PutU16(FitScaling.EncodeAltitude(record.AltitudeM));
            PutU8(record.HeartRateBpm.HasValue && record.HeartRateBpm.Value > 0
                ? FitScaling.ToUInt8(record.HeartRateBpm.Value)
                : FitScaling.InvalidUInt8);
            PutU8(FitScaling.ToUInt8(record.CadenceRpm));
            PutU32(FitScaling.EncodeDistance(record.DistanceM));
            PutU16(FitScaling.EncodeSpeed(record.SpeedMps));
            PutU16(FitScaling.ToUInt16(record.PowerW));
            PutS16(FitScaling.EncodeGrade(record.GradePercent));
            if (gearFields)
            {
                PutU8(record.GearIndex.HasValue ? FitScaling.ToUInt8(record.GearIndex.Value) : FitScaling.InvalidUInt8);
                if (record.GearRatio.HasValue && !double.IsNaN(record.GearRatio.Value) && !double.IsInfinity(record.GearRatio.Value))
                {
                    PutF32((float)record.GearRatio.Value);
                }
                else
                {
                    PutU32(FitScaling.InvalidUInt32);
                }
            }

            EndData(start, recordDef);
        }

        /// <summary>Writes one <c>lap</c> message; call it after the records of the lap.</summary>
        public void WriteLap(FitLap lap)
        {
            if (lap == null)
            {
                throw new ArgumentNullException(nameof(lap));
            }

            int start = BeginData(LapDef);
            PutU32(lap.Timestamp);
            PutU16(lap.MessageIndex);
            PutU8(FitProfile.EventKind.Lap);
            PutU8((byte)FitEventType.Stop);
            PutU32(lap.StartTime);
            PutU32(FitScaling.EncodeTime(lap.TotalElapsedTimeS));
            PutU32(FitScaling.EncodeTime(lap.TotalTimerTimeS));
            PutU32(FitScaling.EncodeDistance(lap.TotalDistanceM));
            PutU16(OptScaled(lap.AvgSpeedMps, FitScaling.EncodeSpeed));
            PutU16(OptScaled(lap.MaxSpeedMps, FitScaling.EncodeSpeed));
            PutU8(OptU8(lap.AvgHeartRateBpm));
            PutU8(OptU8(lap.MaxHeartRateBpm));
            PutU8(OptU8(lap.AvgCadenceRpm));
            PutU8(OptU8(lap.MaxCadenceRpm));
            PutU16(OptU16(lap.AvgPowerW));
            PutU16(OptU16(lap.MaxPowerW));
            PutU16(OptU16(lap.TotalAscentM));
            PutU8((byte)lap.Trigger);
            PutU8(FitProfile.Sport.Cycling);
            PutU8(FitProfile.SubSport.VirtualActivity);
            PutU32(OptU32(lap.TotalWorkJ));
            EndData(start, LapDef);
        }

        /// <summary>Writes the <c>session</c> message; call it after the last lap.</summary>
        public void WriteSession(FitSession session)
        {
            if (session == null)
            {
                throw new ArgumentNullException(nameof(session));
            }

            int start = BeginData(SessionDef);
            PutU32(session.Timestamp);
            PutU16(session.MessageIndex);
            PutU8(FitProfile.EventKind.Session);
            PutU8((byte)FitEventType.Stop);
            PutU32(session.StartTime);
            PutU8(FitProfile.Sport.Cycling);
            PutU8(FitProfile.SubSport.VirtualActivity);
            PutU32(FitScaling.EncodeTime(session.TotalElapsedTimeS));
            PutU32(FitScaling.EncodeTime(session.TotalTimerTimeS));
            PutU32(FitScaling.EncodeDistance(session.TotalDistanceM));
            PutU16(OptScaled(session.AvgSpeedMps, FitScaling.EncodeSpeed));
            PutU16(OptScaled(session.MaxSpeedMps, FitScaling.EncodeSpeed));
            PutU8(OptU8(session.AvgHeartRateBpm));
            PutU8(OptU8(session.MaxHeartRateBpm));
            PutU8(OptU8(session.AvgCadenceRpm));
            PutU8(OptU8(session.MaxCadenceRpm));
            PutU16(OptU16(session.AvgPowerW));
            PutU16(OptU16(session.MaxPowerW));
            PutU16(OptU16(session.TotalAscentM));
            PutU16(session.FirstLapIndex);
            PutU16(session.NumLaps);
            PutU16(OptU16(session.NormalizedPowerW));
            PutU16(OptScaled(session.TrainingStressScore, FitScaling.TrainingStressScale));
            PutU16(OptScaled(session.IntensityFactor, FitScaling.IntensityFactorScale));
            PutU16(OptU16(session.ThresholdPowerW));
            PutU32(OptU32(session.TotalWorkJ));
            EndData(start, SessionDef);
        }

        /// <summary>Writes the closing <c>activity</c> message.</summary>
        public void WriteActivity(FitActivity activity)
        {
            if (activity == null)
            {
                throw new ArgumentNullException(nameof(activity));
            }

            int start = BeginData(ActivityDef);
            PutU32(activity.Timestamp);
            PutU32(FitScaling.EncodeTime(activity.TotalTimerTimeS));
            PutU16(activity.NumSessions);
            PutU8(FitProfile.ActivityType.Manual);
            PutU8(FitProfile.EventKind.Activity);
            PutU8((byte)FitEventType.Stop);
            PutU32(activity.LocalTimestamp);
            EndData(start, ActivityDef);
        }

        /// <summary>
        /// Returns the complete file: header (with header CRC), the messages written so far and the file CRC.
        /// May be called more than once; messages written afterwards are included by the next call.
        /// </summary>
        public byte[] ToArray()
        {
            int total = FitProfile.HeaderSize + length + 2;
            byte[] file = new byte[total];
            file[0] = FitProfile.HeaderSize;
            file[1] = FitProfile.ProtocolVersion;
            BinaryPrimitives.WriteUInt16LittleEndian(new Span<byte>(file, 2, 2), FitProfile.ProfileVersion);
            BinaryPrimitives.WriteUInt32LittleEndian(new Span<byte>(file, 4, 4), (uint)length);
            file[8] = (byte)'.';
            file[9] = (byte)'F';
            file[10] = (byte)'I';
            file[11] = (byte)'T';
            BinaryPrimitives.WriteUInt16LittleEndian(new Span<byte>(file, 12, 2), FitCrc.Compute(new ReadOnlySpan<byte>(file, 0, 12)));
            Buffer.BlockCopy(data, 0, file, FitProfile.HeaderSize, length);
            BinaryPrimitives.WriteUInt16LittleEndian(new Span<byte>(file, total - 2, 2), FitCrc.Compute(new ReadOnlySpan<byte>(file, 0, total - 2)));
            return file;
        }

        private static Field F(byte number, FitBaseType type)
        {
            return new Field(number, (byte)FitBaseTypes.SizeOf(type), (byte)type);
        }

        private static Field F(byte number, FitBaseType type, int size)
        {
            return new Field(number, (byte)size, (byte)type);
        }

        private static byte OptU8(double? value)
        {
            return value.HasValue ? FitScaling.ToUInt8(value.Value) : FitScaling.InvalidUInt8;
        }

        private static ushort OptU16(double? value)
        {
            return value.HasValue ? FitScaling.ToUInt16(value.Value) : FitScaling.InvalidUInt16;
        }

        private static uint OptU32(double? value)
        {
            return value.HasValue ? FitScaling.ToUInt32(value.Value) : FitScaling.InvalidUInt32;
        }

        private static ushort OptScaled(double? value, Func<double, ushort> encode)
        {
            return value.HasValue ? encode(value.Value) : FitScaling.InvalidUInt16;
        }

        private static ushort OptScaled(double? value, double scale)
        {
            return value.HasValue ? FitScaling.ToUInt16(value.Value * scale) : FitScaling.InvalidUInt16;
        }

        private void WriteFileId(FitActivityInfo info)
        {
            int start = BeginData(FileIdDef);
            PutU8(FitProfile.FileType.Activity);
            PutU16(info.Manufacturer);
            PutU16(info.Product);
            PutU32(info.SerialNumber);
            PutU32(info.TimeCreated);
            PutString(info.ProductName, ProductNameSize);
            EndData(start, FileIdDef);
        }

        private void WriteFileCreator(FitActivityInfo info)
        {
            int start = BeginData(FileCreatorDef);
            PutU16(info.SoftwareVersion);
            EndData(start, FileCreatorDef);
        }

        private void WriteDeveloperDataId()
        {
            int start = BeginData(DeveloperDataIdDef);
            PutBytes(FitDeveloperFields.ApplicationId(), ApplicationIdSize);
            PutU16(FitProfile.Manufacturer.Development);
            PutU8(FitDeveloperFields.DeveloperDataIndex);
            PutU32(FitDeveloperFields.ApplicationVersion);
            EndData(start, DeveloperDataIdDef);
        }

        private void WriteGearFieldDescriptions()
        {
            WriteFieldDescription(
                FitDeveloperFields.GearIndexFieldNumber,
                FitDeveloperFields.GearIndexBaseType,
                FitDeveloperFields.GearIndexName,
                FitDeveloperFields.GearIndexUnits);
            WriteFieldDescription(
                FitDeveloperFields.GearRatioFieldNumber,
                FitDeveloperFields.GearRatioBaseType,
                FitDeveloperFields.GearRatioName,
                FitDeveloperFields.GearRatioUnits);
        }

        private void WriteFieldDescription(byte fieldNumber, FitBaseType baseType, string name, string units)
        {
            int start = BeginData(FieldDescriptionDef);
            PutU8(FitDeveloperFields.DeveloperDataIndex);
            PutU8(fieldNumber);
            PutU8((byte)baseType);
            PutString(name, FieldNameSize);
            PutString(units, UnitsSize);
            EndData(start, FieldDescriptionDef);
        }

        private void WriteDeviceInfo(FitActivityInfo info)
        {
            int start = BeginData(DeviceInfoDef);
            PutU32(info.TimeCreated);
            PutU8(FitProfile.DeviceIndex.Creator);
            PutU16(info.Manufacturer);
            PutU32(info.SerialNumber);
            PutU16(info.Product);
            PutU16(info.SoftwareVersion);
            EndData(start, DeviceInfoDef);
        }

        /// <summary>Writes the definition message of <paramref name="def"/> if this is its first use, then the data message header.</summary>
        private int BeginData(MessageDef def)
        {
            if (!defined[def.LocalType])
            {
                WriteDefinition(def);
                defined[def.LocalType] = true;
            }

            Ensure(1 + def.DataSize);
            int start = length;
            data[length++] = def.LocalType;
            return start;
        }

        private void EndData(int start, MessageDef def)
        {
            if (length - start != 1 + def.DataSize)
            {
                throw new InvalidOperationException(
                    "Internal error: the data message of local type " + def.LocalType + " does not match its definition.");
            }
        }

        private void WriteDefinition(MessageDef def)
        {
            bool hasDeveloperFields = def.DeveloperFields.Length > 0;
            Ensure(6 + (def.Fields.Length * 3) + (hasDeveloperFields ? 1 + (def.DeveloperFields.Length * 3) : 0));

            data[length++] = (byte)(DefinitionHeader | (hasDeveloperFields ? DeveloperDataFlag : 0) | def.LocalType);
            data[length++] = 0; // reserved
            data[length++] = 0; // architecture: little-endian
            PutU16(def.GlobalNumber);
            data[length++] = (byte)def.Fields.Length;
            foreach (Field field in def.Fields)
            {
                data[length++] = field.Number;
                data[length++] = field.Size;
                data[length++] = field.TypeOrIndex;
            }

            if (hasDeveloperFields)
            {
                data[length++] = (byte)def.DeveloperFields.Length;
                foreach (Field field in def.DeveloperFields)
                {
                    data[length++] = field.Number;
                    data[length++] = field.Size;
                    data[length++] = field.TypeOrIndex;
                }
            }
        }

        private void Ensure(int extra)
        {
            if (length + extra <= data.Length)
            {
                return;
            }

            int size = data.Length;
            while (size < length + extra)
            {
                size *= 2;
            }

            Array.Resize(ref data, size);
        }

        private void PutU8(byte value)
        {
            data[length++] = value;
        }

        private void PutU16(ushort value)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(new Span<byte>(data, length, 2), value);
            length += 2;
        }

        private void PutS16(short value)
        {
            BinaryPrimitives.WriteInt16LittleEndian(new Span<byte>(data, length, 2), value);
            length += 2;
        }

        private void PutU32(uint value)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(new Span<byte>(data, length, 4), value);
            length += 4;
        }

        private void PutF32(float value)
        {
            PutU32(unchecked((uint)BitConverter.SingleToInt32Bits(value)));
        }

        /// <summary>A fixed-size UTF-8 string field: truncated on a character boundary, always NUL-terminated, NUL-padded.</summary>
        private void PutString(string? value, int size)
        {
            Array.Clear(data, length, size);
            if (!string.IsNullOrEmpty(value))
            {
                byte[] utf8 = Encoding.UTF8.GetBytes(value);
                int count = Math.Min(utf8.Length, size - 1);
                while (count > 0 && count < utf8.Length && (utf8[count] & 0xC0) == 0x80)
                {
                    count--;
                }

                Buffer.BlockCopy(utf8, 0, data, length, count);
            }

            length += size;
        }

        private void PutBytes(byte[] value, int size)
        {
            Array.Clear(data, length, size);
            Buffer.BlockCopy(value, 0, data, length, Math.Min(value.Length, size));
            length += size;
        }

        private readonly struct Field
        {
            public Field(byte number, byte size, byte typeOrIndex)
            {
                Number = number;
                Size = size;
                TypeOrIndex = typeOrIndex;
            }

            public byte Number { get; }

            public byte Size { get; }

            /// <summary>The base type byte for a native field; the developer data index for a developer field.</summary>
            public byte TypeOrIndex { get; }
        }

        private sealed class MessageDef
        {
            public MessageDef(byte localType, ushort globalNumber, Field[] fields, Field[]? developerFields = null)
            {
                LocalType = localType;
                GlobalNumber = globalNumber;
                Fields = fields;
                DeveloperFields = developerFields ?? Array.Empty<Field>();
                int size = 0;
                foreach (Field field in Fields)
                {
                    size += field.Size;
                }

                foreach (Field field in DeveloperFields)
                {
                    size += field.Size;
                }

                DataSize = size;
            }

            public byte LocalType { get; }

            public ushort GlobalNumber { get; }

            public Field[] Fields { get; }

            public Field[] DeveloperFields { get; }

            public int DataSize { get; }
        }
    }
}
