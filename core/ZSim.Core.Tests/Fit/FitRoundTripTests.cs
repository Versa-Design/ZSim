#nullable enable
using System;
using System.Linq;
using System.Text;
using NUnit.Framework;
using ZSim.Core.Fit;

namespace ZSim.Core.Tests.Fit
{
    [TestFixture]
    public class FitRoundTripTests
    {
        private const int ThreeHours = 3 * 3600;
        private const uint Start = FitTestData.Start;

        private static byte[] EncodeRide(FitRecord[] records, bool gear = true)
        {
            var encoder = new FitActivityEncoder(new FitActivityInfo { TimeCreated = Start, GearDeveloperFields = gear });
            encoder.WriteTimerEvent(Start, FitEventType.Start);

            // One lap per hour, each written after its records, as a device does.
            int lapLength = 3600;
            for (int lap = 0; lap * lapLength < records.Length; lap++)
            {
                int first = lap * lapLength;
                int last = Math.Min(first + lapLength, records.Length);
                for (int i = first; i < last; i++)
                {
                    encoder.WriteRecord(records[i]);
                }

                encoder.WriteLap(new FitLap
                {
                    MessageIndex = (ushort)lap,
                    StartTime = Start + (uint)first,
                    Timestamp = Start + (uint)last,
                    TotalElapsedTimeS = last - first,
                    TotalTimerTimeS = last - first,
                    TotalDistanceM = records[last - 1].DistanceM - records[first].DistanceM,
                    Trigger = last == records.Length ? FitLapTrigger.SessionEnd : FitLapTrigger.Manual,
                });
            }

            encoder.WriteTimerEvent(Start + (uint)records.Length, FitEventType.StopAll);
            encoder.WriteSession(new FitSession
            {
                StartTime = Start,
                Timestamp = Start + (uint)records.Length,
                TotalElapsedTimeS = records.Length,
                TotalTimerTimeS = records.Length,
                NumLaps = (ushort)((records.Length + lapLength - 1) / lapLength),
            });
            encoder.WriteActivity(new FitActivity { Timestamp = Start + (uint)records.Length, TotalTimerTimeS = records.Length, LocalTimestamp = Start + (uint)records.Length });
            return encoder.ToArray();
        }

        [Test]
        public void AThreeHourRideRoundTripsWithoutLosingASample()
        {
            FitRecord[] source = FitTestData.Records(ThreeHours);
            byte[] file = EncodeRide(source);

            FitFile decoded = FitDecoder.Decode(file);
            FitMessage[] records = decoded.Of(FitProfile.MesgNum.Record).ToArray();

            Assert.Multiple(() =>
            {
                Assert.That(FitDecoder.CheckIntegrity(file), Is.True, "integrity");
                Assert.That(decoded.TrailingBytes, Is.EqualTo(0), "no bytes after the CRC");
                Assert.That(records, Has.Length.EqualTo(ThreeHours), "one record per second, none lost");
                Assert.That(decoded.CountOf(FitProfile.MesgNum.Lap), Is.EqualTo(3));
                Assert.That(decoded.CountOf(FitProfile.MesgNum.Session), Is.EqualTo(1));
                Assert.That(decoded.CountOf(FitProfile.MesgNum.Activity), Is.EqualTo(1));
                Assert.That(decoded.CountOf(FitProfile.MesgNum.Event), Is.EqualTo(2));
            });
        }

        [Test]
        public void EveryRecordOfAThreeHourRideKeepsItsValuesWithinTheQuantisation()
        {
            FitRecord[] source = FitTestData.Records(ThreeHours);
            FitMessage[] records = FitDecoder.Decode(EncodeRide(source)).Of(FitProfile.MesgNum.Record).ToArray();

            var problems = new StringBuilder();
            int problemCount = 0;
            for (int i = 0; i < source.Length; i++)
            {
                FitMessage m = records[i];
                FitRecord s = source[i];
                var checks = new (string Name, bool Ok)[]
                {
                    ("timestamp", m.GetInteger(FitProfile.Timestamp) == s.Timestamp),
                    ("power", m.GetInteger(FitProfile.RecordField.Power) == s.PowerW),
                    ("cadence", m.GetInteger(FitProfile.RecordField.Cadence) == s.CadenceRpm),
                    ("heart rate", m.GetInteger(FitProfile.RecordField.HeartRate) == s.HeartRateBpm),
                    ("speed", Math.Abs(FitScaling.DecodeSpeed((ushort)m.GetInteger(FitProfile.RecordField.Speed)!.Value) - s.SpeedMps) < 0.0005),
                    ("distance", Math.Abs(FitScaling.DecodeDistance((uint)m.GetInteger(FitProfile.RecordField.Distance)!.Value) - s.DistanceM) <= 0.005 + 1e-9),
                    ("altitude", Math.Abs(FitScaling.DecodeAltitude((ushort)m.GetInteger(FitProfile.RecordField.Altitude)!.Value) - s.AltitudeM) <= 0.1 + 1e-9),
                    ("grade", Math.Abs(FitScaling.DecodeGrade((short)m.GetInteger(FitProfile.RecordField.Grade)!.Value) - s.GradePercent) < 0.005),
                    ("gear index", m.GetDeveloperField("gear_index")!.GetInt64() == s.GearIndex),
                    ("gear ratio", m.GetDeveloperField("gear_ratio")!.GetDouble() == s.GearRatio),
                };
                foreach ((string name, bool ok) in checks)
                {
                    if (!ok)
                    {
                        problemCount++;
                        if (problemCount <= 10)
                        {
                            problems.AppendLine("record " + i + ": " + name);
                        }
                    }
                }
            }

            Assert.That(problemCount, Is.EqualTo(0), problems.ToString());
        }

        [Test]
        public void TheTimestampsOfAThreeHourRideAreConsecutiveSeconds()
        {
            FitMessage[] records = FitDecoder.Decode(EncodeRide(FitTestData.Records(ThreeHours))).Of(FitProfile.MesgNum.Record).ToArray();

            int breaks = 0;
            for (int i = 1; i < records.Length; i++)
            {
                if (records[i].GetInteger(FitProfile.Timestamp) - records[i - 1].GetInteger(FitProfile.Timestamp) != 1)
                {
                    breaks++;
                }
            }

            Assert.That(breaks, Is.EqualTo(0));
            Assert.That(records[0].GetInteger(FitProfile.Timestamp), Is.EqualTo(Start));
            Assert.That(records[records.Length - 1].GetInteger(FitProfile.Timestamp), Is.EqualTo(Start + ThreeHours - 1));
        }

        [Test]
        public void TheFileSizeOfAThreeHourRideIsWhatTheRecordsNeed()
        {
            byte[] file = EncodeRide(FitTestData.Records(ThreeHours));

            // Per record: 1 header byte + 18 bytes of native fields + 5 bytes of developer fields = 24 bytes.
            int recordBytes = ThreeHours * 24;
            Assert.That(file.Length, Is.GreaterThan(recordBytes));
            Assert.That(file.Length, Is.LessThan(recordBytes + 4096), "the definitions, laps, session and activity add well under 4 KB");
            Assert.That(file.Length, Is.InRange(250_000, 300_000), "about 260 KB for three hours at 1 Hz");
        }

        [Test]
        public void WithoutGearFieldsARecordTakesNineteenBytes()
        {
            byte[] withGear = EncodeRide(FitTestData.Records(600, gear: true), gear: true);
            byte[] without = EncodeRide(FitTestData.Records(600, gear: false), gear: false);

            Assert.That(withGear.Length - without.Length, Is.GreaterThan(600 * 5), "five developer bytes per record plus the developer messages");
            Assert.That(without.Length, Is.LessThan(600 * 19 + 2048));
        }

        [Test]
        public void TheLapsOfAThreeHourRideTileTheRide()
        {
            FitFile decoded = FitDecoder.Decode(EncodeRide(FitTestData.Records(ThreeHours)));
            FitMessage[] laps = decoded.Of(FitProfile.MesgNum.Lap).ToArray();

            Assert.Multiple(() =>
            {
                for (int i = 0; i < laps.Length; i++)
                {
                    Assert.That(laps[i].GetInteger(FitProfile.MessageIndex), Is.EqualTo(i), "message_index of lap " + i);
                    Assert.That(laps[i].GetInteger(FitProfile.LapField.StartTime), Is.EqualTo(Start + (i * 3600)), "start of lap " + i);
                    Assert.That(laps[i].GetInteger(FitProfile.Timestamp), Is.EqualTo(Start + ((i + 1) * 3600)), "end of lap " + i);
                }

                Assert.That(laps[0].GetInteger(FitProfile.LapField.LapTrigger), Is.EqualTo((int)FitLapTrigger.Manual));
                Assert.That(laps[2].GetInteger(FitProfile.LapField.LapTrigger), Is.EqualTo((int)FitLapTrigger.SessionEnd));
            });
        }

        [Test]
        public void ARideThatDoesNotFillAWholeNumberOfLapsStillRoundTrips()
        {
            FitRecord[] source = FitTestData.Records(4000);

            FitFile decoded = FitDecoder.Decode(EncodeRide(source));

            Assert.That(decoded.CountOf(FitProfile.MesgNum.Record), Is.EqualTo(4000));
            Assert.That(decoded.CountOf(FitProfile.MesgNum.Lap), Is.EqualTo(2));
        }

        [Test]
        public void GearFieldsOfAThreeHourRideAreDeveloperFieldsOnEveryRecord()
        {
            FitMessage[] records = FitDecoder.Decode(EncodeRide(FitTestData.Records(ThreeHours))).Of(FitProfile.MesgNum.Record).ToArray();

            int withBothFields = records.Count(r => r.DeveloperFields.Count == 2
                && r.GetDeveloperField("gear_index") != null
                && r.GetDeveloperField("gear_ratio") != null);

            Assert.That(withBothFields, Is.EqualTo(ThreeHours));
            Assert.That(records.Select(r => r.GetDeveloperField("gear_index")!.GetInt64()).Distinct().Count(), Is.EqualTo(12), "all twelve gears of the synthetic ride appear");
        }
    }
}
