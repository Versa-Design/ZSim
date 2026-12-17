#nullable enable
using System;
using System.Buffers.Binary;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Fit;

namespace ZSim.Core.Tests.Fit
{
    [TestFixture]
    public class FitActivityEncoderTests
    {
        /// <summary>2026-10-15T09:00:00Z.</summary>
        private const uint Start = 1160989200u;

        private static FitActivityInfo Info(bool gear = true)
        {
            return new FitActivityInfo
            {
                TimeCreated = Start,
                SerialNumber = 12345,
                ProductName = "ZSim",
                GearDeveloperFields = gear,
            };
        }

        private static FitLap Lap()
        {
            return new FitLap
            {
                MessageIndex = 0,
                StartTime = Start,
                Timestamp = Start + 3,
                TotalElapsedTimeS = 3,
                TotalTimerTimeS = 3,
                TotalDistanceM = 25.5,
                AvgSpeedMps = 8.5,
                MaxSpeedMps = 8.75,
                AvgHeartRateBpm = 141,
                MaxHeartRateBpm = 142,
                AvgCadenceRpm = 90,
                MaxCadenceRpm = 91,
                AvgPowerW = 250,
                MaxPowerW = 260,
                TotalAscentM = 1.4,
                TotalWorkJ = 750,
                Trigger = FitLapTrigger.SessionEnd,
            };
        }

        private static FitSession Session()
        {
            return new FitSession
            {
                MessageIndex = 0,
                StartTime = Start,
                Timestamp = Start + 3,
                TotalElapsedTimeS = 3,
                TotalTimerTimeS = 3,
                TotalDistanceM = 25.5,
                AvgSpeedMps = 8.5,
                MaxSpeedMps = 8.75,
                AvgHeartRateBpm = 141,
                MaxHeartRateBpm = 142,
                AvgCadenceRpm = 90,
                MaxCadenceRpm = 91,
                AvgPowerW = 250,
                MaxPowerW = 260,
                TotalAscentM = 1.4,
                TotalWorkJ = 750,
                FirstLapIndex = 0,
                NumLaps = 1,
                NormalizedPowerW = 254.6,
                TrainingStressScore = 64.04,
                IntensityFactor = 0.8004,
                ThresholdPowerW = 250,
            };
        }

        private static FitRecord[] Records()
        {
            return new[]
            {
                new FitRecord(Start, 250, 90, 140, 8.25, 12.34, 123.4, -3.45, 5, 2.5),
                new FitRecord(Start + 1, 260, 91, 141, 8.5, 20.84, 123.6, -3.45, 5, 2.5),
                new FitRecord(Start + 2, 240, 89, 142, 8.75, 29.59, 123.8, 0.0, 6, 2.75),
            };
        }

        private static byte[] SmallActivity(bool gear = true)
        {
            var encoder = new FitActivityEncoder(Info(gear));
            encoder.WriteTimerEvent(Start, FitEventType.Start);
            foreach (FitRecord record in Records())
            {
                encoder.WriteRecord(record);
            }

            encoder.WriteTimerEvent(Start + 3, FitEventType.StopAll);
            encoder.WriteLap(Lap());
            encoder.WriteSession(Session());
            encoder.WriteActivity(new FitActivity { Timestamp = Start + 3, TotalTimerTimeS = 3, LocalTimestamp = Start + 3 + 7200 });
            return encoder.ToArray();
        }

        [Test]
        public void TheHeaderFollowsTheSpecification()
        {
            byte[] file = SmallActivity();

            Assert.Multiple(() =>
            {
                Assert.That(file[0], Is.EqualTo(14), "header size");
                Assert.That(file[1], Is.EqualTo(0x20), "protocol version 2.0");
                Assert.That(BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(2)), Is.EqualTo(FitProfile.ProfileVersion), "profile version, little-endian");
                Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(4)), Is.EqualTo((uint)(file.Length - 14 - 2)), "data size excludes header and CRC");
                Assert.That(System.Text.Encoding.ASCII.GetString(file, 8, 4), Is.EqualTo(".FIT"), "data type");
                Assert.That(BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(12)), Is.EqualTo(FitCrc.Compute(new ReadOnlySpan<byte>(file, 0, 12))), "header CRC");
            });
        }

        [Test]
        public void TheFileCrcCoversTheHeaderAndTheRecords()
        {
            byte[] file = SmallActivity();
            ushort stored = BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(file.Length - 2));

            Assert.Multiple(() =>
            {
                Assert.That(stored, Is.EqualTo(FitCrc.Compute(new ReadOnlySpan<byte>(file, 0, file.Length - 2))), "over header and records");
                Assert.That(FitCrc.Compute(file), Is.EqualTo((ushort)0), "the CRC of the whole file, CRC included, is zero");

                // A valid header CRC brings the running CRC back to 0 after the header, so computing from the first record gives the same value.
                Assert.That(stored, Is.EqualTo(FitCrc.Compute(new ReadOnlySpan<byte>(file, 14, file.Length - 14 - 2))), "records alone");
                Assert.That(FitDecoder.CheckIntegrity(file), Is.True);
                Assert.That(FitDecoder.IsFit(file), Is.True);
            });
        }

        [Test]
        public void TheFirstMessageIsTheFileIdDefinitionInLittleEndian()
        {
            byte[] file = SmallActivity();

            Assert.Multiple(() =>
            {
                Assert.That(file[14], Is.EqualTo(0x40), "record header: definition message, local type 0");
                Assert.That(file[15], Is.EqualTo(0), "reserved");
                Assert.That(file[16], Is.EqualTo(0), "architecture: little-endian");
                Assert.That(file[17], Is.EqualTo(0), "global message number 0 (file_id), low byte");
                Assert.That(file[18], Is.EqualTo(0), "global message number 0 (file_id), high byte");
                Assert.That(file[19], Is.EqualTo(6), "number of fields");
                Assert.That(new[] { file[20], file[21], file[22] }, Is.EqualTo(new byte[] { 0, 1, 0x00 }), "type: field 0, 1 byte, enum");
                Assert.That(new[] { file[23], file[24], file[25] }, Is.EqualTo(new byte[] { 1, 2, 0x84 }), "manufacturer: field 1, 2 bytes, uint16");
            });
        }

        [Test]
        public void MessagesAreWrittenInTheOrderOfAnActivityFile()
        {
            FitFile file = FitDecoder.Decode(SmallActivity());

            int[] expected =
            {
                FitProfile.MesgNum.FileId,
                FitProfile.MesgNum.FileCreator,
                FitProfile.MesgNum.DeveloperDataId,
                FitProfile.MesgNum.FieldDescription,
                FitProfile.MesgNum.FieldDescription,
                FitProfile.MesgNum.DeviceInfo,
                FitProfile.MesgNum.Event,
                FitProfile.MesgNum.Record,
                FitProfile.MesgNum.Record,
                FitProfile.MesgNum.Record,
                FitProfile.MesgNum.Event,
                FitProfile.MesgNum.Lap,
                FitProfile.MesgNum.Session,
                FitProfile.MesgNum.Activity,
            };
            var actual = new int[file.Messages.Count];
            for (int i = 0; i < actual.Length; i++)
            {
                actual[i] = file.Messages[i].GlobalMessageNumber;
            }

            Assert.That(actual, Is.EqualTo(expected));
        }

        [Test]
        public void WithoutGearFieldsThereAreNoDeveloperMessages()
        {
            FitFile file = FitDecoder.Decode(SmallActivity(gear: false));

            Assert.Multiple(() =>
            {
                Assert.That(file.CountOf(FitProfile.MesgNum.DeveloperDataId), Is.EqualTo(0));
                Assert.That(file.CountOf(FitProfile.MesgNum.FieldDescription), Is.EqualTo(0));
                foreach (FitMessage record in file.Of(FitProfile.MesgNum.Record))
                {
                    Assert.That(record.DeveloperFields, Is.Empty);
                }
            });
        }

        [Test]
        public void FileIdIdentifiesAnActivityFromTheApplication()
        {
            FitMessage m = FitDecoder.Decode(SmallActivity()).Messages[0];

            Assert.Multiple(() =>
            {
                Assert.That(m.GetInteger(FitProfile.FileIdField.Type), Is.EqualTo(FitProfile.FileType.Activity));
                Assert.That(m.GetInteger(FitProfile.FileIdField.Manufacturer), Is.EqualTo(FitProfile.Manufacturer.Development));
                Assert.That(m.GetInteger(FitProfile.FileIdField.Product), Is.EqualTo(1));
                Assert.That(m.GetInteger(FitProfile.FileIdField.SerialNumber), Is.EqualTo(12345));
                Assert.That(m.GetInteger(FitProfile.FileIdField.TimeCreated), Is.EqualTo(Start));
                Assert.That(m.GetString(FitProfile.FileIdField.ProductName), Is.EqualTo("ZSim"));
                Assert.That(m.GetField(FitProfile.FileIdField.SerialNumber)!.BaseType, Is.EqualTo(FitBaseType.UInt32Z));
            });
        }

        [Test]
        public void ASerialNumberOfZeroIsWrittenAsNotPresent()
        {
            var info = Info();
            info.SerialNumber = 0;
            var encoder = new FitActivityEncoder(info);

            FitMessage fileId = FitDecoder.Decode(encoder.ToArray()).Messages[0];

            Assert.That(fileId.GetInteger(FitProfile.FileIdField.SerialNumber), Is.Null);
        }

        [Test]
        public void FileCreatorAndDeviceInfoDescribeTheCreatingApplication()
        {
            FitFile file = FitDecoder.Decode(SmallActivity());
            FitMessage creator = file.Of(FitProfile.MesgNum.FileCreator).Single();
            FitMessage device = file.Of(FitProfile.MesgNum.DeviceInfo).Single();

            Assert.Multiple(() =>
            {
                Assert.That(creator.GetInteger(FitProfile.FileCreatorField.SoftwareVersion), Is.EqualTo(100));
                Assert.That(device.GetInteger(FitProfile.Timestamp), Is.EqualTo(Start));
                Assert.That(device.GetInteger(FitProfile.DeviceInfoField.DeviceIndex), Is.EqualTo(FitProfile.DeviceIndex.Creator));
                Assert.That(device.GetInteger(FitProfile.DeviceInfoField.Manufacturer), Is.EqualTo(FitProfile.Manufacturer.Development));
                Assert.That(device.GetInteger(FitProfile.DeviceInfoField.SerialNumber), Is.EqualTo(12345));
                Assert.That(device.GetInteger(FitProfile.DeviceInfoField.Product), Is.EqualTo(1));
                Assert.That(device.GetInteger(FitProfile.DeviceInfoField.SoftwareVersion), Is.EqualTo(100));
            });
        }

        [Test]
        public void TimerEventsBracketTheRecords()
        {
            FitMessage[] events = FitDecoder.Decode(SmallActivity()).Of(FitProfile.MesgNum.Event).ToArray();

            Assert.Multiple(() =>
            {
                Assert.That(events, Has.Length.EqualTo(2));
                Assert.That(events[0].GetInteger(FitProfile.Timestamp), Is.EqualTo(Start));
                Assert.That(events[0].GetInteger(FitProfile.EventField.Event), Is.EqualTo(0), "timer");
                Assert.That(events[0].GetInteger(FitProfile.EventField.EventType), Is.EqualTo(0), "start");
                Assert.That(events[1].GetInteger(FitProfile.Timestamp), Is.EqualTo(Start + 3));
                Assert.That(events[1].GetInteger(FitProfile.EventField.Event), Is.EqualTo(0), "timer");
                Assert.That(events[1].GetInteger(FitProfile.EventField.EventType), Is.EqualTo(4), "stop_all");
            });
        }

        [Test]
        public void ARecordIsWrittenWithTheProfilesScalesAndBaseTypes()
        {
            FitMessage m = FitDecoder.Decode(SmallActivity()).Of(FitProfile.MesgNum.Record).First();

            Assert.Multiple(() =>
            {
                Assert.That(m.GetInteger(FitProfile.Timestamp), Is.EqualTo(Start), "timestamp");
                Assert.That(m.GetInteger(FitProfile.RecordField.Power), Is.EqualTo(250), "power, W");
                Assert.That(m.GetInteger(FitProfile.RecordField.Cadence), Is.EqualTo(90), "cadence, rpm");
                Assert.That(m.GetInteger(FitProfile.RecordField.HeartRate), Is.EqualTo(140), "heart rate, bpm");
                Assert.That(m.GetInteger(FitProfile.RecordField.Speed), Is.EqualTo(8250), "speed, 1/1000 m/s");
                Assert.That(m.GetInteger(FitProfile.RecordField.Distance), Is.EqualTo(1234), "distance, 1/100 m");
                Assert.That(m.GetInteger(FitProfile.RecordField.Altitude), Is.EqualTo(3117), "altitude, (m + 500) * 5");
                Assert.That(m.GetInteger(FitProfile.RecordField.Grade), Is.EqualTo(-345), "grade, 1/100 %");

                Assert.That(m.GetField(FitProfile.Timestamp)!.BaseType, Is.EqualTo(FitBaseType.UInt32));
                Assert.That(m.GetField(FitProfile.RecordField.Power)!.BaseType, Is.EqualTo(FitBaseType.UInt16));
                Assert.That(m.GetField(FitProfile.RecordField.Cadence)!.BaseType, Is.EqualTo(FitBaseType.UInt8));
                Assert.That(m.GetField(FitProfile.RecordField.HeartRate)!.BaseType, Is.EqualTo(FitBaseType.UInt8));
                Assert.That(m.GetField(FitProfile.RecordField.Speed)!.BaseType, Is.EqualTo(FitBaseType.UInt16));
                Assert.That(m.GetField(FitProfile.RecordField.Distance)!.BaseType, Is.EqualTo(FitBaseType.UInt32));
                Assert.That(m.GetField(FitProfile.RecordField.Altitude)!.BaseType, Is.EqualTo(FitBaseType.UInt16));
                Assert.That(m.GetField(FitProfile.RecordField.Grade)!.BaseType, Is.EqualTo(FitBaseType.SInt16));
            });
        }

        [Test]
        public void ARecordDefinitionWithGearFieldsSetsTheDeveloperDataFlag()
        {
            byte[] withGear = SmallActivity(gear: true);
            byte[] withoutGear = SmallActivity(gear: false);

            // Definition of local type 6, global message 20 (record), 8 native fields; with developer data the header is 0x66, otherwise 0x46.
            int definition = FitTestBytes.IndexOf(withGear, FitTestBytes.Hex("66 00 00 14 00 08"));
            int plainDefinition = FitTestBytes.IndexOf(withoutGear, FitTestBytes.Hex("46 00 00 14 00 08"));

            Assert.Multiple(() =>
            {
                Assert.That(definition, Is.GreaterThan(14));
                Assert.That(plainDefinition, Is.GreaterThan(14));
                Assert.That(FitTestBytes.IndexOf(withoutGear, FitTestBytes.Hex("66 00 00 14 00 08")), Is.EqualTo(-1));

                // After the eight 3-byte field definitions: the developer field count, then (number, size, developer data index) twice.
                int afterNativeFields = definition + 6 + (8 * 3);
                byte[] developerPart = new byte[7];
                Array.Copy(withGear, afterNativeFields, developerPart, 0, 7);
                Assert.That(developerPart, Is.EqualTo(FitTestBytes.Hex("02  00 01 00  01 04 00")));
            });
        }

        [Test]
        public void ADataMessageOfALocalTypeNeverPrecedesItsDefinition()
        {
            // The decoder rejects a data message that comes before its definition, so decoding the whole file proves the order.
            Assert.DoesNotThrow(() => FitDecoder.Decode(SmallActivity()));
            Assert.DoesNotThrow(() => FitDecoder.Decode(SmallActivity(gear: false)));
        }

        [Test]
        public void GearIndexAndRatioAreDeveloperFieldsDescribedByName()
        {
            FitFile file = FitDecoder.Decode(SmallActivity());
            FitMessage id = file.Of(FitProfile.MesgNum.DeveloperDataId).Single();
            FitMessage[] descriptions = file.Of(FitProfile.MesgNum.FieldDescription).ToArray();
            FitMessage firstRecord = file.Of(FitProfile.MesgNum.Record).First();

            Assert.Multiple(() =>
            {
                Assert.That(id.GetField(FitProfile.DeveloperDataIdField.ApplicationId)!.GetBytes(), Is.EqualTo(FitDeveloperFields.ApplicationId()));
                Assert.That(id.GetInteger(FitProfile.DeveloperDataIdField.DeveloperDataIndex), Is.EqualTo(0));
                Assert.That(id.GetInteger(FitProfile.DeveloperDataIdField.ManufacturerId), Is.EqualTo(FitProfile.Manufacturer.Development));
                Assert.That(id.GetInteger(FitProfile.DeveloperDataIdField.ApplicationVersion), Is.EqualTo(FitDeveloperFields.ApplicationVersion));

                Assert.That(descriptions, Has.Length.EqualTo(2));
                Assert.That(descriptions[0].GetInteger(FitProfile.FieldDescriptionField.DeveloperDataIndex), Is.EqualTo(0));
                Assert.That(descriptions[0].GetInteger(FitProfile.FieldDescriptionField.FieldDefinitionNumber), Is.EqualTo(0));
                Assert.That(descriptions[0].GetInteger(FitProfile.FieldDescriptionField.FitBaseTypeId), Is.EqualTo(0x02), "uint8");
                Assert.That(descriptions[0].GetString(FitProfile.FieldDescriptionField.FieldName), Is.EqualTo("gear_index"));
                Assert.That(descriptions[0].GetString(FitProfile.FieldDescriptionField.Units), Is.EqualTo("index"));
                Assert.That(descriptions[1].GetInteger(FitProfile.FieldDescriptionField.FieldDefinitionNumber), Is.EqualTo(1));
                Assert.That(descriptions[1].GetInteger(FitProfile.FieldDescriptionField.FitBaseTypeId), Is.EqualTo(0x88), "float32");
                Assert.That(descriptions[1].GetString(FitProfile.FieldDescriptionField.FieldName), Is.EqualTo("gear_ratio"));
                Assert.That(descriptions[1].GetString(FitProfile.FieldDescriptionField.Units), Is.EqualTo("ratio"));

                Assert.That(firstRecord.DeveloperFields, Has.Count.EqualTo(2));
                Assert.That(firstRecord.GetDeveloperField("gear_index")!.GetInt64(), Is.EqualTo(5));
                Assert.That(firstRecord.GetDeveloperField("gear_index")!.BaseType, Is.EqualTo(FitBaseType.UInt8));
                Assert.That(firstRecord.GetDeveloperField("gear_ratio")!.GetDouble(), Is.EqualTo(2.5));
                Assert.That(firstRecord.GetDeveloperField("gear_ratio")!.BaseType, Is.EqualTo(FitBaseType.Float32));
                Assert.That(firstRecord.GetDeveloperField(FitDeveloperFields.DeveloperDataIndex, FitDeveloperFields.GearRatioFieldNumber)!.Units, Is.EqualTo("ratio"));
            });
        }

        [Test]
        public void MissingOptionalValuesAreWrittenAsTheInvalidValue()
        {
            var encoder = new FitActivityEncoder(Info());
            encoder.WriteRecord(new FitRecord(Start, 200, 80, null, 5.0, 10.0, 50.0, 1.0));
            encoder.WriteRecord(new FitRecord(Start + 1, 200, 80, 0, 5.0, 15.0, 50.0, 1.0, null, double.NaN));
            FitMessage[] records = FitDecoder.Decode(encoder.ToArray()).Of(FitProfile.MesgNum.Record).ToArray();

            Assert.Multiple(() =>
            {
                foreach (FitMessage record in records)
                {
                    Assert.That(record.GetInteger(FitProfile.RecordField.HeartRate), Is.Null, "no heart rate (null or 0)");
                    Assert.That(record.GetField(FitProfile.RecordField.HeartRate)!.GetUInt64(), Is.EqualTo(0xFFUL));
                    Assert.That(record.GetDeveloperField("gear_index")!.IsValid, Is.False, "no gear index");
                    Assert.That(record.GetDeveloperField("gear_ratio")!.IsValid, Is.False, "no gear ratio");
                    Assert.That(record.GetInteger(FitProfile.RecordField.Power), Is.EqualTo(200));
                }
            });
        }

        [Test]
        public void OutOfRangeAndNonNumericValuesAreClampedOrInvalidated()
        {
            var encoder = new FitActivityEncoder(Info());
            encoder.WriteRecord(new FitRecord(Start, -50, -3, 300, double.NaN, -5.0, 20000.0, 400.0));
            FitMessage m = FitDecoder.Decode(encoder.ToArray()).Of(FitProfile.MesgNum.Record).Single();

            Assert.Multiple(() =>
            {
                Assert.That(m.GetInteger(FitProfile.RecordField.Power), Is.EqualTo(0), "negative power");
                Assert.That(m.GetInteger(FitProfile.RecordField.Cadence), Is.EqualTo(0), "negative cadence");
                Assert.That(m.GetInteger(FitProfile.RecordField.HeartRate), Is.EqualTo(254), "heart rate above the range");
                Assert.That(m.GetInteger(FitProfile.RecordField.Speed), Is.Null, "speed that is not a number");
                Assert.That(m.GetInteger(FitProfile.RecordField.Distance), Is.EqualTo(0), "negative distance");
                Assert.That(m.GetInteger(FitProfile.RecordField.Altitude), Is.EqualTo(65534), "altitude above the range");
                Assert.That(m.GetInteger(FitProfile.RecordField.Grade), Is.EqualTo(32766), "grade above the range");
            });
        }

        [Test]
        public void ALapIsWrittenWithTheProfilesScalesAndTheLapTrigger()
        {
            FitMessage m = FitDecoder.Decode(SmallActivity()).Of(FitProfile.MesgNum.Lap).Single();

            Assert.Multiple(() =>
            {
                Assert.That(m.GetInteger(FitProfile.Timestamp), Is.EqualTo(Start + 3));
                Assert.That(m.GetInteger(FitProfile.MessageIndex), Is.EqualTo(0));
                Assert.That(m.GetInteger(FitProfile.LapField.Event), Is.EqualTo(FitProfile.EventKind.Lap));
                Assert.That(m.GetInteger(FitProfile.LapField.EventType), Is.EqualTo((int)FitEventType.Stop));
                Assert.That(m.GetInteger(FitProfile.LapField.StartTime), Is.EqualTo(Start));
                Assert.That(m.GetInteger(FitProfile.LapField.TotalElapsedTime), Is.EqualTo(3000), "ms");
                Assert.That(m.GetInteger(FitProfile.LapField.TotalTimerTime), Is.EqualTo(3000), "ms");
                Assert.That(m.GetInteger(FitProfile.LapField.TotalDistance), Is.EqualTo(2550), "1/100 m");
                Assert.That(m.GetInteger(FitProfile.LapField.AvgSpeed), Is.EqualTo(8500));
                Assert.That(m.GetInteger(FitProfile.LapField.MaxSpeed), Is.EqualTo(8750));
                Assert.That(m.GetInteger(FitProfile.LapField.AvgHeartRate), Is.EqualTo(141));
                Assert.That(m.GetInteger(FitProfile.LapField.MaxHeartRate), Is.EqualTo(142));
                Assert.That(m.GetInteger(FitProfile.LapField.AvgCadence), Is.EqualTo(90));
                Assert.That(m.GetInteger(FitProfile.LapField.MaxCadence), Is.EqualTo(91));
                Assert.That(m.GetInteger(FitProfile.LapField.AvgPower), Is.EqualTo(250));
                Assert.That(m.GetInteger(FitProfile.LapField.MaxPower), Is.EqualTo(260));
                Assert.That(m.GetInteger(FitProfile.LapField.TotalAscent), Is.EqualTo(1), "1.4 m rounds to 1");
                Assert.That(m.GetInteger(FitProfile.LapField.LapTrigger), Is.EqualTo((int)FitLapTrigger.SessionEnd));
                Assert.That(m.GetInteger(FitProfile.LapField.Sport), Is.EqualTo(FitProfile.Sport.Cycling));
                Assert.That(m.GetInteger(FitProfile.LapField.SubSport), Is.EqualTo(FitProfile.SubSport.VirtualActivity));
                Assert.That(m.GetInteger(FitProfile.LapField.TotalWork), Is.EqualTo(750));
            });
        }

        [Test]
        public void ASessionCarriesTheTrainingMetricsAsCyclingVirtualActivity()
        {
            FitMessage m = FitDecoder.Decode(SmallActivity()).Of(FitProfile.MesgNum.Session).Single();

            Assert.Multiple(() =>
            {
                Assert.That(m.GetInteger(FitProfile.Timestamp), Is.EqualTo(Start + 3));
                Assert.That(m.GetInteger(FitProfile.SessionField.Event), Is.EqualTo(FitProfile.EventKind.Session));
                Assert.That(m.GetInteger(FitProfile.SessionField.EventType), Is.EqualTo((int)FitEventType.Stop));
                Assert.That(m.GetInteger(FitProfile.SessionField.StartTime), Is.EqualTo(Start));
                Assert.That(m.GetInteger(FitProfile.SessionField.Sport), Is.EqualTo(2), "cycling");
                Assert.That(m.GetInteger(FitProfile.SessionField.SubSport), Is.EqualTo(58), "virtual_activity");
                Assert.That(m.GetInteger(FitProfile.SessionField.TotalElapsedTime), Is.EqualTo(3000));
                Assert.That(m.GetInteger(FitProfile.SessionField.TotalTimerTime), Is.EqualTo(3000));
                Assert.That(m.GetInteger(FitProfile.SessionField.TotalDistance), Is.EqualTo(2550));
                Assert.That(m.GetInteger(FitProfile.SessionField.AvgSpeed), Is.EqualTo(8500));
                Assert.That(m.GetInteger(FitProfile.SessionField.MaxSpeed), Is.EqualTo(8750));
                Assert.That(m.GetInteger(FitProfile.SessionField.AvgHeartRate), Is.EqualTo(141));
                Assert.That(m.GetInteger(FitProfile.SessionField.MaxHeartRate), Is.EqualTo(142));
                Assert.That(m.GetInteger(FitProfile.SessionField.AvgCadence), Is.EqualTo(90));
                Assert.That(m.GetInteger(FitProfile.SessionField.MaxCadence), Is.EqualTo(91));
                Assert.That(m.GetInteger(FitProfile.SessionField.AvgPower), Is.EqualTo(250));
                Assert.That(m.GetInteger(FitProfile.SessionField.MaxPower), Is.EqualTo(260));
                Assert.That(m.GetInteger(FitProfile.SessionField.TotalAscent), Is.EqualTo(1));
                Assert.That(m.GetInteger(FitProfile.SessionField.FirstLapIndex), Is.EqualTo(0));
                Assert.That(m.GetInteger(FitProfile.SessionField.NumLaps), Is.EqualTo(1));
                Assert.That(m.GetInteger(FitProfile.SessionField.NormalizedPower), Is.EqualTo(255), "254.6 W");
                Assert.That(m.GetInteger(FitProfile.SessionField.TrainingStressScore), Is.EqualTo(640), "64.04 rounds to 64.0, scale 10");
                Assert.That(m.GetInteger(FitProfile.SessionField.IntensityFactor), Is.EqualTo(800), "0.8004 rounds to 0.800, scale 1000");
                Assert.That(m.GetInteger(FitProfile.SessionField.ThresholdPower), Is.EqualTo(250));
                Assert.That(m.GetInteger(FitProfile.SessionField.TotalWork), Is.EqualTo(750));
            });
        }

        [Test]
        public void TheActivityMessageClosesTheFileWithTheLocalTime()
        {
            FitFile file = FitDecoder.Decode(SmallActivity());
            FitMessage m = file.Of(FitProfile.MesgNum.Activity).Single();

            Assert.Multiple(() =>
            {
                Assert.That(file.Messages[file.Messages.Count - 1], Is.SameAs(m), "the activity message is last");
                Assert.That(m.GetInteger(FitProfile.Timestamp), Is.EqualTo(Start + 3));
                Assert.That(m.GetInteger(FitProfile.ActivityField.TotalTimerTime), Is.EqualTo(3000));
                Assert.That(m.GetInteger(FitProfile.ActivityField.NumSessions), Is.EqualTo(1));
                Assert.That(m.GetInteger(FitProfile.ActivityField.Type), Is.EqualTo(FitProfile.ActivityType.Manual));
                Assert.That(m.GetInteger(FitProfile.ActivityField.Event), Is.EqualTo(FitProfile.EventKind.Activity));
                Assert.That(m.GetInteger(FitProfile.ActivityField.EventType), Is.EqualTo((int)FitEventType.Stop));
                Assert.That(m.GetInteger(FitProfile.ActivityField.LocalTimestamp), Is.EqualTo(Start + 3 + 7200));
            });
        }

        [Test]
        public void UnknownLapAndSessionValuesAreWrittenAsInvalid()
        {
            var encoder = new FitActivityEncoder(Info());
            encoder.WriteLap(new FitLap { StartTime = Start, Timestamp = Start + 1, TotalElapsedTimeS = 1, TotalTimerTimeS = 1 });
            encoder.WriteSession(new FitSession { StartTime = Start, Timestamp = Start + 1, TotalElapsedTimeS = 1, TotalTimerTimeS = 1, NumLaps = 1 });
            FitFile file = FitDecoder.Decode(encoder.ToArray());
            FitMessage lap = file.Of(FitProfile.MesgNum.Lap).Single();
            FitMessage session = file.Of(FitProfile.MesgNum.Session).Single();

            Assert.Multiple(() =>
            {
                Assert.That(lap.GetInteger(FitProfile.LapField.AvgPower), Is.Null);
                Assert.That(lap.GetInteger(FitProfile.LapField.AvgHeartRate), Is.Null);
                Assert.That(lap.GetInteger(FitProfile.LapField.AvgSpeed), Is.Null);
                Assert.That(lap.GetInteger(FitProfile.LapField.TotalAscent), Is.Null);
                Assert.That(lap.GetInteger(FitProfile.LapField.TotalWork), Is.Null);
                Assert.That(session.GetInteger(FitProfile.SessionField.NormalizedPower), Is.Null);
                Assert.That(session.GetInteger(FitProfile.SessionField.TrainingStressScore), Is.Null);
                Assert.That(session.GetInteger(FitProfile.SessionField.IntensityFactor), Is.Null);
                Assert.That(session.GetInteger(FitProfile.SessionField.ThresholdPower), Is.Null);
                Assert.That(session.GetInteger(FitProfile.SessionField.AvgHeartRate), Is.Null);
                Assert.That(session.GetInteger(FitProfile.SessionField.TotalElapsedTime), Is.EqualTo(1000));
            });
        }

        [Test]
        public void ALongProductNameIsTruncatedToFifteenBytesPlusTheTerminator()
        {
            var info = Info();
            info.ProductName = "Zycle Simulator for the ZBike";
            var encoder = new FitActivityEncoder(info);

            string? name = FitDecoder.Decode(encoder.ToArray()).Messages[0].GetString(FitProfile.FileIdField.ProductName);

            Assert.That(name, Is.EqualTo("Zycle Simulator"));
        }

        [Test]
        public void ALongProductNameWithMultiByteLettersIsNotCutInsideACharacter()
        {
            // 4 ASCII bytes + ten two-byte letters = 24 bytes; 15 bytes would end in the middle of the sixth letter.
            var info = Info();
            string accented = new string(new[] { (char)0xC1, (char)0xC9, (char)0xCD, (char)0xD3, (char)0xDA }); // A, E, I, O, U with acute accent
            info.ProductName = "ZSim" + accented + accented;
            var encoder = new FitActivityEncoder(info);

            string? name = FitDecoder.Decode(encoder.ToArray()).Messages[0].GetString(FitProfile.FileIdField.ProductName);

            Assert.That(name, Is.EqualTo("ZSim" + accented));
        }

        [Test]
        public void AnEmptyProductNameIsWrittenAsNotPresent()
        {
            var info = Info();
            info.ProductName = string.Empty;
            var encoder = new FitActivityEncoder(info);

            Assert.That(FitDecoder.Decode(encoder.ToArray()).Messages[0].GetString(FitProfile.FileIdField.ProductName), Is.Null);
        }

        [Test]
        public void ToArrayMayBeCalledRepeatedlyAndKeepsGrowing()
        {
            var encoder = new FitActivityEncoder(Info());
            byte[] first = encoder.ToArray();
            encoder.WriteRecord(Records()[0]);
            byte[] second = encoder.ToArray();

            Assert.Multiple(() =>
            {
                Assert.That(FitDecoder.CheckIntegrity(first), Is.True);
                Assert.That(FitDecoder.CheckIntegrity(second), Is.True);
                Assert.That(second.Length, Is.GreaterThan(first.Length));
                Assert.That(FitDecoder.Decode(first).CountOf(FitProfile.MesgNum.Record), Is.EqualTo(0));
                Assert.That(FitDecoder.Decode(second).CountOf(FitProfile.MesgNum.Record), Is.EqualTo(1));
                Assert.That(encoder.DataSize, Is.EqualTo(second.Length - 16));
            });
        }

        [Test]
        public void ATimeCreatedThatIsNotAUtcFitTimestampIsRefused()
        {
            Assert.Multiple(() =>
            {
                Assert.Throws<ArgumentException>(() => new FitActivityEncoder(new FitActivityInfo()), "zero");
                Assert.Throws<ArgumentException>(() => new FitActivityEncoder(new FitActivityInfo { TimeCreated = 1000 }), "system time");
                Assert.Throws<ArgumentException>(() => new FitActivityEncoder(new FitActivityInfo { TimeCreated = FitTime.Invalid }), "invalid");
                Assert.Throws<ArgumentNullException>(() => new FitActivityEncoder(null!));
            });
        }

        [Test]
        public void NullMessagesAreRefused()
        {
            var encoder = new FitActivityEncoder(Info());

            Assert.Multiple(() =>
            {
                Assert.Throws<ArgumentNullException>(() => encoder.WriteLap(null!));
                Assert.Throws<ArgumentNullException>(() => encoder.WriteSession(null!));
                Assert.Throws<ArgumentNullException>(() => encoder.WriteActivity(null!));
            });
        }

        [Test]
        public void AFileWithoutRecordsIsStillAWellFormedFitFile()
        {
            var encoder = new FitActivityEncoder(Info());

            Assert.That(FitDecoder.CheckIntegrity(encoder.ToArray()), Is.True);
        }
    }
}
