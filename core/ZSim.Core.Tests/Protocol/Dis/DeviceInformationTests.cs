#nullable enable
using System.Text;
using NUnit.Framework;
using ZSim.Core.Protocol;
using ZSim.Core.Protocol.Dis;

namespace ZSim.Core.Tests.Protocol.Dis
{
    [TestFixture]
    public class DisStringCodecTests
    {
        [Test]
        public void DecodesTheBareUtf8String()
        {
            Assert.That(DisStringCodec.Decode(Encoding.UTF8.GetBytes("ZYCLE")), Is.EqualTo("ZYCLE"));
        }

        [Test]
        public void StopsAtTheFirstNulAndTrims()
        {
            byte[] padded = Encoding.UTF8.GetBytes(" V1.41 - Oct 14 2026 - 10:21:07\0\0\0garbage");

            Assert.That(DisStringCodec.Decode(padded), Is.EqualTo("V1.41 - Oct 14 2026 - 10:21:07"));
        }

        [Test]
        public void AnEmptyValueIsAnEmptyString()
        {
            Assert.That(DisStringCodec.Decode(new byte[0]), Is.EqualTo(string.Empty));
        }
    }

    [TestFixture]
    public class FirmwareRevisionTests
    {
        [Test]
        public void ParsesThePublicGuideExample()
        {
            FirmwareRevision revision = FirmwareRevision.Parse("V1.39 - Aug 24 2026 - 14:17:32");

            Assert.Multiple(() =>
            {
                Assert.That(revision.Major, Is.EqualTo(1));
                Assert.That(revision.Minor, Is.EqualTo(39));
                Assert.That(revision.BuildText, Is.EqualTo("Aug 24 2026 - 14:17:32"));
                Assert.That(revision.ToString(), Is.EqualTo("1.39"));
            });
        }

        [Test]
        public void KeepsTheSpacePaddedDayOfDate()
        {
            FirmwareRevision revision = FirmwareRevision.Parse("V1.15 - Mar  3 2025 - 09:12:45");

            Assert.That(revision.Minor, Is.EqualTo(15));
            Assert.That(revision.BuildText, Is.EqualTo("Mar  3 2025 - 09:12:45"));
        }

        [TestCase("V1.41", 1, 41, "")]
        [TestCase("v2.0 build 7", 2, 0, "build 7")]
        [TestCase("1.40-beta", 1, 40, "beta")]
        [TestCase("  V1.41 - Oct 14 2026 - 10:21:07\0", 1, 41, "Oct 14 2026 - 10:21:07")]
        public void ParsesVariants(string text, int major, int minor, string build)
        {
            Assert.That(FirmwareRevision.TryParse(text, out FirmwareRevision revision), Is.True);
            Assert.That(revision.Major, Is.EqualTo(major));
            Assert.That(revision.Minor, Is.EqualTo(minor));
            Assert.That(revision.BuildText, Is.EqualTo(build));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("V")]
        [TestCase("V1")]
        [TestCase("V1.")]
        [TestCase("4.2.0")]
        [TestCase("V1.41x")]
        [TestCase("V123456.1")]
        [TestCase("firmware 1.41")]
        public void RejectsAnythingElse(string? text)
        {
            Assert.That(FirmwareRevision.TryParse(text, out _), Is.False);
        }

        [Test]
        public void ParseThrowsProtocolFormatException()
        {
            Assert.Throws<ProtocolFormatException>(() => FirmwareRevision.Parse("garbage"));
        }

        [Test]
        public void ComparesByMajorThenMinor()
        {
            FirmwareRevision v139 = FirmwareRevision.Parse("V1.39 - Aug 24 2026 - 14:17:32");
            FirmwareRevision v141 = FirmwareRevision.Parse("V1.41 - Oct 14 2026 - 10:21:07");

            Assert.Multiple(() =>
            {
                Assert.That(v139.CompareTo(v141), Is.LessThan(0));
                Assert.That(v141.IsAtLeast(1, 40), Is.True);
                Assert.That(v139.IsAtLeast(1, 40), Is.False);
                Assert.That(new FirmwareRevision(2, 0, string.Empty).IsAtLeast(1, 40), Is.True);
                Assert.That(FirmwareRevision.Parse("V1.39"), Is.Not.EqualTo(v139), "the build text takes part in equality");
            });
        }
    }

    [TestFixture]
    public class BikeModelDetectorTests
    {
        [TestCase("ZInfinity", BikeModel.ZBikeInfinity)]
        [TestCase("ZBike2.0", BikeModel.ZBike20)]
        [TestCase(" zinfinity\0", BikeModel.ZBikeInfinity)]
        [TestCase("ZInfinity2", BikeModel.Unknown)]
        [TestCase("ZBike", BikeModel.Unknown)]
        [TestCase(null, BikeModel.Unknown)]
        public void RecognisesTheFixedNames(string? name, BikeModel expected)
        {
            Assert.That(BikeModelDetector.FromName(name), Is.EqualTo(expected));
        }

        [Test]
        public void TheAdvertisementNamesAZBikeAndNothingElse()
        {
            Assert.Multiple(() =>
            {
                Assert.That(BikeModelDetector.FromAdvertisement("ZInfinity"), Is.EqualTo(BikeModel.ZBikeInfinity));
                Assert.That(BikeModelDetector.FromAdvertisement("ZBike2.0"), Is.EqualTo(BikeModel.ZBike20));
                Assert.That(BikeModelDetector.FromAdvertisement("Zycle ZPro"), Is.EqualTo(BikeModel.Unknown), "known only after connecting");
                Assert.That(BikeModelDetector.FromAdvertisement(null), Is.EqualTo(BikeModel.Unknown));
            });
        }

        [TestCase(true, false, true)]
        [TestCase(false, true, true)]
        [TestCase(true, true, true)]
        [TestCase(false, false, false)]
        public void AZycleTrainerHasTheZycleServiceOrBtp(bool zycle, bool btp, bool expected)
        {
            Assert.That(BikeModelDetector.IsZycleDevice(zycle, btp), Is.EqualTo(expected));
        }

        [Test]
        public void TheProductNameIsTheModelStringElseTheAdvertisedName()
        {
            Assert.Multiple(() =>
            {
                Assert.That(BikeModelDetector.ProductName("Zycle ZPro\0", "BkoolSmartPro3"), Is.EqualTo("Zycle ZPro"));
                Assert.That(BikeModelDetector.ProductName("  ", "ZDrive MAX"), Is.EqualTo("ZDrive MAX"));
                Assert.That(BikeModelDetector.ProductName(null, null), Is.Null);
            });
        }

        [Test]
        public void TheDisModelStringWinsOverTheAdvertisedName()
        {
            Assert.Multiple(() =>
            {
                Assert.That(BikeModelDetector.Detect("ZInfinity", "ZBike2.0", isZycleDevice: true), Is.EqualTo(BikeModel.ZBike20));
                Assert.That(BikeModelDetector.Detect("ZInfinity", "TX-42", isZycleDevice: true), Is.EqualTo(BikeModel.ZBikeInfinity), "an unknown model string does not override a ZBike name");
                Assert.That(BikeModelDetector.Detect(null, "ZInfinity", isZycleDevice: true), Is.EqualTo(BikeModel.ZBikeInfinity));
                Assert.That(BikeModelDetector.Detect("Zycle ZPro", "Zycle ZPro", isZycleDevice: true), Is.EqualTo(BikeModel.OtherZycle));
                Assert.That(BikeModelDetector.Detect("ZInfinity", "ZInfinity", isZycleDevice: false), Is.EqualTo(BikeModel.Unknown), "the name never makes a Zycle device");
            });
        }

        [Test]
        public void DeviceInformationParsesItsFirmwareAndModel()
        {
            var information = new DeviceInformation("ZYCLE", "ZInfinity", "A1B2C3D4-0000E5F6", "00052840-41414430-00000400", "V1.41 - Oct 14 2026 - 10:21:07");
            var foreign = new DeviceInformation("Acme", "TX-42", null, null, "4.2.0");

            Assert.Multiple(() =>
            {
                Assert.That(information.BikeModel, Is.EqualTo(BikeModel.ZBikeInfinity));
                Assert.That(information.FirmwareRevision!.Value.Minor, Is.EqualTo(41));
                Assert.That(foreign.BikeModel, Is.EqualTo(BikeModel.Unknown));
                Assert.That(foreign.FirmwareRevision, Is.Null);
                Assert.That(foreign.FirmwareRevisionText, Is.EqualTo("4.2.0"));
            });
        }
    }
}
