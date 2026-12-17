#nullable enable
using System;
using NUnit.Framework;
using ZSim.Core.Fit;

namespace ZSim.Core.Tests.Fit
{
    [TestFixture]
    public class FitTimeTests
    {
        [Test]
        public void TheEpochIsTheLastDayOf1989()
        {
            Assert.Multiple(() =>
            {
                Assert.That(FitTime.Epoch, Is.EqualTo(new DateTime(1989, 12, 31, 0, 0, 0, DateTimeKind.Utc)));
                Assert.That(FitTime.Epoch.Kind, Is.EqualTo(DateTimeKind.Utc));
                Assert.That(new DateTimeOffset(FitTime.Epoch).ToUnixTimeSeconds(), Is.EqualTo(FitTime.UnixEpochOffsetSeconds));
                Assert.That(FitTime.UnixEpochOffsetSeconds, Is.EqualTo(631065600L));
            });
        }

        [Test]
        public void ConvertsAKnownInstant()
        {
            // 2026-10-15T09:00:00Z is Unix time 1792054800, i.e. 1792054800 - 631065600 FIT seconds.
            var instant = new DateTime(2026, 10, 15, 9, 0, 0, DateTimeKind.Utc);

            Assert.That(FitTime.FromUtc(instant), Is.EqualTo(1160989200u));
            Assert.That(FitTime.ToUtc(1160989200u), Is.EqualTo(instant));
        }

        [Test]
        public void TruncatesFractionsOfASecond()
        {
            var instant = new DateTime(2026, 10, 15, 9, 0, 1, 999, DateTimeKind.Utc);

            Assert.That(FitTime.FromUtc(instant), Is.EqualTo(1160989201u));
        }

        [Test]
        public void ALocalTimeIsConvertedToUtcWhateverTheMachineZone()
        {
            var utc = new DateTime(2026, 10, 15, 9, 0, 0, DateTimeKind.Utc);

            Assert.That(FitTime.FromUtc(utc.ToLocalTime()), Is.EqualTo(FitTime.FromUtc(utc)));
        }

        [Test]
        public void AnUnspecifiedKindIsTakenToBeUtc()
        {
            var unspecified = new DateTime(2026, 10, 15, 9, 0, 0, DateTimeKind.Unspecified);

            Assert.That(FitTime.FromUtc(unspecified), Is.EqualTo(1160989200u));
        }

        [Test]
        public void TheSmallestUtcTimestampIsMidJuly1998()
        {
            DateTime first = FitTime.ToUtc(FitTime.MinUtcTimestamp);

            Assert.That(FitTime.FromUtc(first), Is.EqualTo(FitTime.MinUtcTimestamp));
            Assert.That(first.Year, Is.EqualTo(1998));
            Assert.Throws<ArgumentOutOfRangeException>(() => FitTime.FromUtc(first.AddSeconds(-1)));
        }

        [Test]
        public void InstantsWithoutAUtcFitTimestampAreRejected()
        {
            Assert.Multiple(() =>
            {
                Assert.Throws<ArgumentOutOfRangeException>(() => FitTime.FromUtc(default(DateTime)), "default");
                Assert.Throws<ArgumentOutOfRangeException>(() => FitTime.FromUtc(new DateTime(1985, 1, 1, 0, 0, 0, DateTimeKind.Utc)), "before the epoch");
                Assert.Throws<ArgumentOutOfRangeException>(() => FitTime.FromUtc(new DateTime(2200, 1, 1, 0, 0, 0, DateTimeKind.Utc)), "after the range");
            });
        }
    }
}
