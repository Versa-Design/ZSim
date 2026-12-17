#nullable enable
using NUnit.Framework;
using ZSim.Core.Fit;

namespace ZSim.Core.Tests.Fit
{
    /// <summary>
    /// Pins the numbers of <see cref="FitProfile"/> to literals. The encoder and the other tests use the constants, so a typo
    /// there would round-trip unnoticed; these literals are the numbers as published in the Profile (compared with Garmin's
    /// protocol article, <c>fit.h</c> and the generated profile of python-fitparse), written once more here so that an accidental
    /// edit is caught.
    /// </summary>
    [TestFixture]
    public class FitProfileTests
    {
        [Test]
        public void HeaderConstants()
        {
            Assert.Multiple(() =>
            {
                Assert.That(FitProfile.HeaderSize, Is.EqualTo(14));
                Assert.That(FitProfile.ProtocolVersion, Is.EqualTo(0x20), "protocol 2.0");
                Assert.That(FitProfile.ProfileVersion, Is.EqualTo(21158), "profile 21.158 on the scale of 1000");
                Assert.That(FitProfile.Timestamp, Is.EqualTo(253));
                Assert.That(FitProfile.MessageIndex, Is.EqualTo(254));
            });
        }

        [Test]
        public void GlobalMessageNumbers()
        {
            Assert.Multiple(() =>
            {
                Assert.That(FitProfile.MesgNum.FileId, Is.EqualTo(0));
                Assert.That(FitProfile.MesgNum.Session, Is.EqualTo(18));
                Assert.That(FitProfile.MesgNum.Lap, Is.EqualTo(19));
                Assert.That(FitProfile.MesgNum.Record, Is.EqualTo(20));
                Assert.That(FitProfile.MesgNum.Event, Is.EqualTo(21));
                Assert.That(FitProfile.MesgNum.DeviceInfo, Is.EqualTo(23));
                Assert.That(FitProfile.MesgNum.Activity, Is.EqualTo(34));
                Assert.That(FitProfile.MesgNum.FileCreator, Is.EqualTo(49));
                Assert.That(FitProfile.MesgNum.FieldDescription, Is.EqualTo(206));
                Assert.That(FitProfile.MesgNum.DeveloperDataId, Is.EqualTo(207));
            });
        }

        [Test]
        public void RecordFieldNumbers()
        {
            Assert.Multiple(() =>
            {
                Assert.That(FitProfile.RecordField.Altitude, Is.EqualTo(2));
                Assert.That(FitProfile.RecordField.HeartRate, Is.EqualTo(3));
                Assert.That(FitProfile.RecordField.Cadence, Is.EqualTo(4));
                Assert.That(FitProfile.RecordField.Distance, Is.EqualTo(5));
                Assert.That(FitProfile.RecordField.Speed, Is.EqualTo(6));
                Assert.That(FitProfile.RecordField.Power, Is.EqualTo(7));
                Assert.That(FitProfile.RecordField.Grade, Is.EqualTo(9));
            });
        }

        [Test]
        public void FileIdFileCreatorDeviceInfoAndEventFieldNumbers()
        {
            Assert.Multiple(() =>
            {
                Assert.That(FitProfile.FileIdField.Type, Is.EqualTo(0));
                Assert.That(FitProfile.FileIdField.Manufacturer, Is.EqualTo(1));
                Assert.That(FitProfile.FileIdField.Product, Is.EqualTo(2));
                Assert.That(FitProfile.FileIdField.SerialNumber, Is.EqualTo(3));
                Assert.That(FitProfile.FileIdField.TimeCreated, Is.EqualTo(4));
                Assert.That(FitProfile.FileIdField.ProductName, Is.EqualTo(8));
                Assert.That(FitProfile.FileCreatorField.SoftwareVersion, Is.EqualTo(0));
                Assert.That(FitProfile.DeviceInfoField.DeviceIndex, Is.EqualTo(0));
                Assert.That(FitProfile.DeviceInfoField.Manufacturer, Is.EqualTo(2));
                Assert.That(FitProfile.DeviceInfoField.SerialNumber, Is.EqualTo(3));
                Assert.That(FitProfile.DeviceInfoField.Product, Is.EqualTo(4));
                Assert.That(FitProfile.DeviceInfoField.SoftwareVersion, Is.EqualTo(5));
                Assert.That(FitProfile.EventField.Event, Is.EqualTo(0));
                Assert.That(FitProfile.EventField.EventType, Is.EqualTo(1));
            });
        }

        [Test]
        public void LapFieldNumbers()
        {
            Assert.Multiple(() =>
            {
                Assert.That(FitProfile.LapField.Event, Is.EqualTo(0));
                Assert.That(FitProfile.LapField.EventType, Is.EqualTo(1));
                Assert.That(FitProfile.LapField.StartTime, Is.EqualTo(2));
                Assert.That(FitProfile.LapField.TotalElapsedTime, Is.EqualTo(7));
                Assert.That(FitProfile.LapField.TotalTimerTime, Is.EqualTo(8));
                Assert.That(FitProfile.LapField.TotalDistance, Is.EqualTo(9));
                Assert.That(FitProfile.LapField.AvgSpeed, Is.EqualTo(13));
                Assert.That(FitProfile.LapField.MaxSpeed, Is.EqualTo(14));
                Assert.That(FitProfile.LapField.AvgHeartRate, Is.EqualTo(15));
                Assert.That(FitProfile.LapField.MaxHeartRate, Is.EqualTo(16));
                Assert.That(FitProfile.LapField.AvgCadence, Is.EqualTo(17));
                Assert.That(FitProfile.LapField.MaxCadence, Is.EqualTo(18));
                Assert.That(FitProfile.LapField.AvgPower, Is.EqualTo(19));
                Assert.That(FitProfile.LapField.MaxPower, Is.EqualTo(20));
                Assert.That(FitProfile.LapField.TotalAscent, Is.EqualTo(21));
                Assert.That(FitProfile.LapField.LapTrigger, Is.EqualTo(24));
                Assert.That(FitProfile.LapField.Sport, Is.EqualTo(25));
                Assert.That(FitProfile.LapField.SubSport, Is.EqualTo(39));
                Assert.That(FitProfile.LapField.TotalWork, Is.EqualTo(41));
            });
        }

        [Test]
        public void SessionFieldNumbers()
        {
            Assert.Multiple(() =>
            {
                Assert.That(FitProfile.SessionField.Event, Is.EqualTo(0));
                Assert.That(FitProfile.SessionField.EventType, Is.EqualTo(1));
                Assert.That(FitProfile.SessionField.StartTime, Is.EqualTo(2));
                Assert.That(FitProfile.SessionField.Sport, Is.EqualTo(5));
                Assert.That(FitProfile.SessionField.SubSport, Is.EqualTo(6));
                Assert.That(FitProfile.SessionField.TotalElapsedTime, Is.EqualTo(7));
                Assert.That(FitProfile.SessionField.TotalTimerTime, Is.EqualTo(8));
                Assert.That(FitProfile.SessionField.TotalDistance, Is.EqualTo(9));
                Assert.That(FitProfile.SessionField.AvgSpeed, Is.EqualTo(14));
                Assert.That(FitProfile.SessionField.MaxSpeed, Is.EqualTo(15));
                Assert.That(FitProfile.SessionField.AvgHeartRate, Is.EqualTo(16));
                Assert.That(FitProfile.SessionField.MaxHeartRate, Is.EqualTo(17));
                Assert.That(FitProfile.SessionField.AvgCadence, Is.EqualTo(18));
                Assert.That(FitProfile.SessionField.MaxCadence, Is.EqualTo(19));
                Assert.That(FitProfile.SessionField.AvgPower, Is.EqualTo(20));
                Assert.That(FitProfile.SessionField.MaxPower, Is.EqualTo(21));
                Assert.That(FitProfile.SessionField.TotalAscent, Is.EqualTo(22));
                Assert.That(FitProfile.SessionField.FirstLapIndex, Is.EqualTo(25));
                Assert.That(FitProfile.SessionField.NumLaps, Is.EqualTo(26));
                Assert.That(FitProfile.SessionField.NormalizedPower, Is.EqualTo(34));
                Assert.That(FitProfile.SessionField.TrainingStressScore, Is.EqualTo(35));
                Assert.That(FitProfile.SessionField.IntensityFactor, Is.EqualTo(36));
                Assert.That(FitProfile.SessionField.ThresholdPower, Is.EqualTo(45));
                Assert.That(FitProfile.SessionField.TotalWork, Is.EqualTo(48));
            });
        }

        [Test]
        public void ActivityAndDeveloperDataFieldNumbers()
        {
            Assert.Multiple(() =>
            {
                Assert.That(FitProfile.ActivityField.TotalTimerTime, Is.EqualTo(0));
                Assert.That(FitProfile.ActivityField.NumSessions, Is.EqualTo(1));
                Assert.That(FitProfile.ActivityField.Type, Is.EqualTo(2));
                Assert.That(FitProfile.ActivityField.Event, Is.EqualTo(3));
                Assert.That(FitProfile.ActivityField.EventType, Is.EqualTo(4));
                Assert.That(FitProfile.ActivityField.LocalTimestamp, Is.EqualTo(5));
                Assert.That(FitProfile.DeveloperDataIdField.ApplicationId, Is.EqualTo(1));
                Assert.That(FitProfile.DeveloperDataIdField.ManufacturerId, Is.EqualTo(2));
                Assert.That(FitProfile.DeveloperDataIdField.DeveloperDataIndex, Is.EqualTo(3));
                Assert.That(FitProfile.DeveloperDataIdField.ApplicationVersion, Is.EqualTo(4));
                Assert.That(FitProfile.FieldDescriptionField.DeveloperDataIndex, Is.EqualTo(0));
                Assert.That(FitProfile.FieldDescriptionField.FieldDefinitionNumber, Is.EqualTo(1));
                Assert.That(FitProfile.FieldDescriptionField.FitBaseTypeId, Is.EqualTo(2));
                Assert.That(FitProfile.FieldDescriptionField.FieldName, Is.EqualTo(3));
                Assert.That(FitProfile.FieldDescriptionField.Units, Is.EqualTo(8));
            });
        }

        [Test]
        public void EnumerationValues()
        {
            Assert.Multiple(() =>
            {
                Assert.That(FitProfile.FileType.Activity, Is.EqualTo(4));
                Assert.That(FitProfile.Manufacturer.Development, Is.EqualTo(255));
                Assert.That(FitProfile.Sport.Cycling, Is.EqualTo(2));
                Assert.That(FitProfile.SubSport.VirtualActivity, Is.EqualTo(58));
                Assert.That(FitProfile.EventKind.Timer, Is.EqualTo(0));
                Assert.That(FitProfile.EventKind.Session, Is.EqualTo(8));
                Assert.That(FitProfile.EventKind.Lap, Is.EqualTo(9));
                Assert.That(FitProfile.EventKind.Activity, Is.EqualTo(26));
                Assert.That(FitProfile.ActivityType.Manual, Is.EqualTo(0));
                Assert.That(FitProfile.DeviceIndex.Creator, Is.EqualTo(0));
                Assert.That((int)FitEventType.Start, Is.EqualTo(0));
                Assert.That((int)FitEventType.Stop, Is.EqualTo(1));
                Assert.That((int)FitEventType.StopAll, Is.EqualTo(4));
                Assert.That((int)FitLapTrigger.Manual, Is.EqualTo(0));
                Assert.That((int)FitLapTrigger.PositionMarked, Is.EqualTo(6));
                Assert.That((int)FitLapTrigger.SessionEnd, Is.EqualTo(7));
            });
        }

        [Test]
        public void TheGearDeveloperFieldsAreDescribedAsDocumented()
        {
            Assert.Multiple(() =>
            {
                Assert.That(FitDeveloperFields.DeveloperDataIndex, Is.EqualTo(0));
                Assert.That(FitDeveloperFields.GearIndexFieldNumber, Is.EqualTo(0));
                Assert.That(FitDeveloperFields.GearRatioFieldNumber, Is.EqualTo(1));
                Assert.That(FitDeveloperFields.GearIndexName, Is.EqualTo("gear_index"));
                Assert.That(FitDeveloperFields.GearRatioName, Is.EqualTo("gear_ratio"));
                Assert.That(FitDeveloperFields.GearIndexBaseType, Is.EqualTo(FitBaseType.UInt8));
                Assert.That(FitDeveloperFields.GearRatioBaseType, Is.EqualTo(FitBaseType.Float32));
                Assert.That(FitDeveloperFields.ApplicationId(), Has.Length.EqualTo(16));
                Assert.That(FitDeveloperFields.ApplicationId(), Is.Not.SameAs(FitDeveloperFields.ApplicationId()), "callers get a copy");
            });
        }

        [Test]
        public void TheActivityInfoDefaultsIdentifyZSimAsADevelopmentProduct()
        {
            var info = new FitActivityInfo();

            Assert.Multiple(() =>
            {
                Assert.That(info.Manufacturer, Is.EqualTo(255));
                Assert.That(info.ProductName, Is.EqualTo("ZSim"));
                Assert.That(info.SoftwareVersion, Is.EqualTo(100));
                Assert.That(info.GearDeveloperFields, Is.True);
                Assert.That(info.SerialNumber, Is.EqualTo(0u));
            });
        }
    }
}
