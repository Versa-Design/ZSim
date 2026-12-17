#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Protocol;
using ZSim.Core.Protocol.Zycle;

namespace ZSim.Core.Tests.Protocol
{
    [TestFixture]
    public class ZycleCommandCodecTests
    {
        private static readonly ZycleCommand[] Requests =
        {
            ZycleCommand.Version,
            ZycleCommand.GetCogs,
            ZycleCommand.GetRaceMode,
            ZycleCommand.SetMasses,
            ZycleCommand.GetMasses,
        };

        // ---------------------------------------------------------------- requests

        [TestCaseSource(typeof(ProtocolVectors), nameof(ProtocolVectors.ZycleCommandWriteVectors))]
        public void EncodesTheFixtureWrite(ProtocolVector v)
        {
            byte[] encoded = EncodeFromDecodedFields(v);

            Assert.That(encoded, Is.EqualTo(v.Bytes), v.Note ?? string.Empty);
        }

        [Test]
        public void EncodesThePublishedVersionRequest()
        {
            Assert.That(ZycleCommandCodec.EncodeVersion(), Is.EqualTo(new byte[] { 0x00, 0x01 }));
        }

        [Test]
        public void EveryParameterlessRequestIsItsBigEndianCommandValue()
        {
            Assert.Multiple(() =>
            {
                Assert.That(ZycleCommandCodec.EncodeGetCogs(), Is.EqualTo(new byte[] { 0x11, 0x00 }));
                Assert.That(ZycleCommandCodec.EncodeGetRaceMode(), Is.EqualTo(new byte[] { 0x30, 0x07 }));
                Assert.That(ZycleCommandCodec.EncodeGetMasses(), Is.EqualTo(new byte[] { 0x30, 0x09 }));
            });
        }

        [Test]
        public void TheParameterisedRequestsCarryTheirOctets()
        {
            Assert.Multiple(() =>
            {
                Assert.That(ZycleCommandCodec.EncodeSetMasses(12000, 5000), Is.EqualTo(new byte[] { 0x30, 0x08, 0x2E, 0xE0, 0x13, 0x88 }));
                Assert.That(ZycleCommandCodec.EncodeSetMasses(ZycleCommandCodec.KeepMass, 300), Is.EqualTo(new byte[] { 0x30, 0x08, 0xFF, 0xFF, 0x01, 0x2C }));
            });
        }

        [TestCase(75.0, 7500)]
        [TestCase(82.345, 8235)]
        [TestCase(8.0, 800)]
        [TestCase(0.0, 0)]
        [TestCase(-3.0, 0)]
        [TestCase(700.0, 65534)]
        public void AMassIsSentInHundredthsOfAKilogram(double kg, int centiKg)
        {
            Assert.That(ZycleCommandCodec.ToCentiKg(kg), Is.EqualTo(centiKg), "never 0xFFFF, which would keep the mass");
        }

        [Test]
        public void EncodeRequestAcceptsTheCommandsWithoutParametersOnly()
        {
            foreach (ZycleCommand command in Requests)
            {
                bool parameterless = command == ZycleCommand.Version || command.ToString().StartsWith("Get", StringComparison.Ordinal);
                if (parameterless)
                {
                    byte[] frame = ZycleCommandCodec.EncodeRequest(command);
                    Assert.That(frame, Is.EqualTo(new[] { (byte)((ushort)command >> 8), (byte)((ushort)command & 0xFF) }), command.ToString());
                }
                else
                {
                    Assert.Throws<ArgumentException>(() => ZycleCommandCodec.EncodeRequest(command), command.ToString());
                }
            }

            Assert.Throws<ArgumentException>(() => ZycleCommandCodec.EncodeRequest((ZycleCommand)0x7777), "not a command of this codec");
            Assert.Throws<ArgumentException>(() => ZycleCommandCodec.EncodeRequest((ZycleCommand)0), "not a command of this codec");
        }

        [Test]
        public void TheCodecKnowsOnlyTheCommandsTheAppSends()
        {
            // The app reads the bike's configuration and gives it the rider's masses. Every other command value, the
            // ones that change a stored setting and the ones Zycle reserves, is absent: the codec cannot produce it.
            ushort[] named = Enum.GetValues(typeof(ZycleCommand)).Cast<ZycleCommand>().Select(c => (ushort)c).OrderBy(c => c).ToArray();

            Assert.That(named, Is.EqualTo(new ushort[] { 0x0001, 0x1100, 0x3007, 0x3008, 0x3009 }));
        }

        // ---------------------------------------------------------------- answers

        [TestCaseSource(typeof(ProtocolVectors), nameof(ProtocolVectors.ZycleCommandNotificationVectors))]
        public void DecodesTheFixtureAnswer(ProtocolVector v)
        {
            ZycleCommand request = RequestOf(v);

            ZycleCommandResponse response = ZycleCommandCodec.Decode(request, v.Bytes);

            Assert.Multiple(() =>
            {
                Assert.That(response.Command, Is.EqualTo(ZycleCommandCodec.ResponseTo(request)), "the command the answer is typed as");
                Assert.That(v.Bytes, Has.Length.EqualTo(ZycleCommandCodec.ResponseLength), "answers are 28 octets");

                if (v.Has("invalid_command"))
                {
                    Assert.That(response.IsInvalidCommand, Is.True, "invalid command marker");
                    AssertNoPayload(response);
                    return;
                }

                Assert.That(response.IsInvalidCommand, Is.False, "invalid command marker");
                if (v.Has("firmware_major"))
                {
                    Assert.That(response.FirmwareMajor, Is.EqualTo(v.Int("firmware_major")), "major");
                    Assert.That(response.FirmwareMinor, Is.EqualTo(v.Int("firmware_minor")), "minor");
                }

                if (v.Has("cogs"))
                {
                    Assert.That(CogsOf(response), Is.EqualTo(v.IntList("cogs")), "cogs");
                }

                if (v.Has("race_mode"))
                {
                    Assert.That(response.RaceMode, Is.EqualTo(v.Int("race_mode") != 0), "race mode");
                }

                if (v.Has("rider_mass_kg"))
                {
                    Assert.That(response.RiderMassKg, Is.EqualTo(v.Double("rider_mass_kg")).Within(1e-9), "rider mass");
                    Assert.That(response.BikeMassKg, Is.EqualTo(v.Double("bike_mass_kg")).Within(1e-9), "bike mass");
                }
            });
        }

        [Test]
        public void ThePublishedVersionAnswerHasNoCommandEcho()
        {
            // zbike-infinity-test-vectors:zycle_command_version_notification. The payload starts at octet 0.
            ZycleCommandResponse response = ZycleCommandCodec.Decode(
                ZycleCommand.Version,
                ProtocolVectors.Get("zbike-infinity-test-vectors", "zycle_command_version_notification").Bytes);

            Assert.Multiple(() =>
            {
                Assert.That(response.Command, Is.EqualTo(ZycleCommand.Version));
                Assert.That(response.FirmwareMajor, Is.EqualTo(1));
                Assert.That(response.FirmwareMinor, Is.EqualTo(39), "0x27");
                Assert.That(response.IsInvalidCommand, Is.False);
            });
        }

        [Test]
        public void ReadingAnAnswerAsTheWrongCommandGivesGarbageNotAnError()
        {
            // The frame cannot say what it answers: the caller must know. A Version answer read as Get cogs is just 26 odd octets.
            byte[] versionAnswer = ProtocolVectors.Get("zbike-infinity-test-vectors", "zycle_command_version_notification").Bytes;

            ZycleCommandResponse asCogs = ZycleCommandCodec.Decode(ZycleCommand.GetCogs, versionAnswer);

            Assert.That(CogsOf(asCogs).Take(3), Is.EqualTo(new[] { 1, 39, 0 }));
        }

        [Test]
        public void ASetIsAnsweredLikeItsGet()
        {
            Assert.Multiple(() =>
            {
                Assert.That(ZycleCommandCodec.ResponseTo(ZycleCommand.SetMasses), Is.EqualTo(ZycleCommand.GetMasses));
                Assert.That(ZycleCommandCodec.ResponseTo(ZycleCommand.Version), Is.EqualTo(ZycleCommand.Version));
                Assert.That(ZycleCommandCodec.ResponseTo(ZycleCommand.GetCogs), Is.EqualTo(ZycleCommand.GetCogs));
            });
        }

        [Test]
        public void MultiOctetValuesAreBigEndian()
        {
            ZycleCommandResponse masses = ZycleCommandCodec.Decode(ZycleCommand.GetMasses, Answer("12 34 03 E8"));

            Assert.Multiple(() =>
            {
                Assert.That(masses.RiderMassKg, Is.EqualTo(0x1234 / 100.0).Within(1e-9));
                Assert.That(masses.BikeMassKg, Is.EqualTo(10.0).Within(1e-9));
            });
        }

        [Test]
        public void ARaceModeOctetOtherThanZeroReadsAsOn()
        {
            Assert.Multiple(() =>
            {
                Assert.That(ZycleCommandCodec.Decode(ZycleCommand.GetRaceMode, Answer("00")).RaceMode, Is.False);
                Assert.That(ZycleCommandCodec.Decode(ZycleCommand.GetRaceMode, Answer("01")).RaceMode, Is.True);
                Assert.That(ZycleCommandCodec.Decode(ZycleCommand.GetRaceMode, Answer("07")).RaceMode, Is.True, "any non-zero value is on");
            });
        }

        [Test]
        public void OnlyTheAccessorOfTheAnsweredCommandHasAValue()
        {
            ZycleCommandResponse version = ZycleCommandCodec.Decode(ZycleCommand.Version, Answer("01 29"));
            ZycleCommandResponse race = ZycleCommandCodec.Decode(ZycleCommand.GetRaceMode, Answer("01"));

            Assert.Multiple(() =>
            {
                Assert.That(version.FirmwareMajor, Is.EqualTo(1));
                Assert.That(version.FirmwareMinor, Is.EqualTo(41));
                Assert.That(version.RaceMode, Is.Null);
                Assert.That(version.RiderMassKg, Is.Null);
                Assert.That(race.FirmwareMajor, Is.Null);
                Assert.That(race.FirmwareMinor, Is.Null);
                Assert.That(race.RaceMode, Is.True);
                Assert.Throws<InvalidOperationException>(() => race.CopyCogsTo(new byte[26]));
                Assert.Throws<InvalidOperationException>(() => version.CopyCogsTo(new byte[26]));
            });
        }

        [Test]
        public void CopyingToADestinationThatIsTooSmallThrows()
        {
            ZycleCommandResponse cogs = ZycleCommandCodec.Decode(ZycleCommand.GetCogs, Answer("34 00"));

            Assert.Multiple(() =>
            {
                Assert.Throws<ArgumentException>(() => cogs.CopyCogsTo(new byte[25]));
            });
        }

        // ---------------------------------------------------------------- the invalid-command marker and bad frames

        [Test]
        public void AnUnknownCommandIsAnsweredCAAndZeros()
        {
            byte[] answer = new byte[ZycleCommandCodec.ResponseLength];
            answer[0] = ZycleCommandCodec.InvalidCommandMarker;

            foreach (ZycleCommand request in Requests)
            {
                ZycleCommandResponse response = ZycleCommandCodec.Decode(request, answer);
                Assert.That(response.IsInvalidCommand, Is.True, request.ToString());
                AssertNoPayload(response);
            }
        }

        [Test]
        public void TheMarkerIsRecognisedOnAShortFrameToo()
        {
            Assert.Multiple(() =>
            {
                Assert.That(ZycleCommandCodec.Decode(ZycleCommand.GetCogs, new byte[] { 0xCA }).IsInvalidCommand, Is.True);
                Assert.That(ZycleCommandCodec.Decode(ZycleCommand.GetCogs, new byte[] { 0xCA, 0, 0 }).IsInvalidCommand, Is.True);
            });
        }

        [Test]
        public void CAFollowedByAnythingElseIsPayload()
        {
            byte[] answer = new byte[ZycleCommandCodec.ResponseLength];
            answer[0] = 0xCA;
            answer[5] = 1;

            ZycleCommandResponse response = ZycleCommandCodec.Decode(ZycleCommand.Version, answer);

            Assert.Multiple(() =>
            {
                Assert.That(response.IsInvalidCommand, Is.False);
                Assert.That(response.FirmwareMajor, Is.EqualTo(0xCA));
            });
        }

        [TestCase(ZycleCommand.Version, 2)]
        [TestCase(ZycleCommand.GetCogs, 26)]
        [TestCase(ZycleCommand.GetRaceMode, 1)]
        [TestCase(ZycleCommand.GetMasses, 4)]
        [TestCase(ZycleCommand.SetMasses, 4)]
        public void AnAnswerIsAsLongAsItsPayloadOrMore(ZycleCommand request, int payloadLength)
        {
            byte[] exact = Enumerable.Repeat((byte)1, payloadLength).ToArray();
            byte[] shorter = Enumerable.Repeat((byte)1, payloadLength - 1).ToArray();

            Assert.Multiple(() =>
            {
                Assert.That(ZycleCommandCodec.PayloadLength(ZycleCommandCodec.ResponseTo(request)), Is.EqualTo(payloadLength));
                Assert.That(ZycleCommandCodec.TryDecode(request, exact, out _), Is.True, "the payload alone (a small MTU truncates the 28 octets)");
                Assert.That(ZycleCommandCodec.TryDecode(request, shorter, out _), Is.False, "one octet short");
                Assert.Throws<ProtocolFormatException>(() => ZycleCommandCodec.Decode(request, shorter));
            });
        }

        [Test]
        public void RejectsAnEmptyFrameAndAnUnknownRequest()
        {
            Assert.Multiple(() =>
            {
                Assert.That(ZycleCommandCodec.TryDecode(ZycleCommand.Version, ReadOnlySpan<byte>.Empty, out _), Is.False);
                Assert.That(ZycleCommandCodec.TryDecode((ZycleCommand)0, Answer("01 02"), out _), Is.False, "no answer layout");
                Assert.That(ZycleCommandCodec.TryDecode((ZycleCommand)0x7777, Answer("01 02"), out _), Is.False);
                Assert.Throws<ProtocolFormatException>(() => ZycleCommandCodec.Decode((ZycleCommand)0x7777, Answer("01 02")));
            });
        }

        [Test]
        public void TryDecodeNeverThrowsForAnyLengthOrRequest()
        {
            for (int length = 0; length <= 40; length++)
            {
                byte[] frame = Enumerable.Repeat((byte)0xFF, length).ToArray();
                foreach (ZycleCommand request in Requests.Concat(new[] { (ZycleCommand)0, (ZycleCommand)0xFFFF }))
                {
                    Assert.DoesNotThrow(() => ZycleCommandCodec.TryDecode(request, frame, out _), "length " + length + ", " + request);
                }
            }
        }

        [Test]
        public void IgnoresOctetsBeyondThePayloadAndBeyondTwentyEight()
        {
            byte[] answer = new byte[40];
            answer[0] = 1;
            answer[1] = 41;
            answer[35] = 0x55;

            ZycleCommandResponse response = ZycleCommandCodec.Decode(ZycleCommand.Version, answer);

            Assert.That(response.FirmwareMinor, Is.EqualTo(41));
        }

        // ---------------------------------------------------------------- helpers

        private static ZycleCommand RequestOf(ProtocolVector v)
        {
            // The published Version vector predates the 'request' key: a firmware_major means the Version answer.
            if (v.Has("request"))
            {
                return (ZycleCommand)v.HexInt("request");
            }

            Assert.That(v.Has("firmware_major"), Is.True, v + ": no 'request' and not a version answer");
            return ZycleCommand.Version;
        }

        private static byte[] EncodeFromDecodedFields(ProtocolVector v)
        {
            var command = (ZycleCommand)v.HexInt("command");
            switch (command)
            {
                case ZycleCommand.SetMasses:
                    return ZycleCommandCodec.EncodeSetMasses((ushort)v.Int("rider_mass_centikg"), (ushort)v.Int("bike_mass_centikg"));
                default:
                    return ZycleCommandCodec.EncodeRequest(command);
            }
        }

        /// <summary>A 28-octet answer: the given payload from octet 0, zero padded.</summary>
        private static byte[] Answer(string payload)
        {
            byte[] answer = new byte[ZycleCommandCodec.ResponseLength];
            ProtocolVector.ParseHex(payload).CopyTo(answer, 0);
            return answer;
        }

        private static int[] CogsOf(ZycleCommandResponse response)
        {
            byte[] cogs = new byte[ZycleCommandCodec.CogsLength];
            response.CopyCogsTo(cogs);
            return cogs.Select(c => (int)c).ToArray();
        }

        private static void AssertNoPayload(ZycleCommandResponse response)
        {
            Assert.Multiple(() =>
            {
                Assert.That(response.FirmwareMajor, Is.Null);
                Assert.That(response.RaceMode, Is.Null);
                Assert.That(response.RiderMassKg, Is.Null);
                Assert.That(response.BikeMassKg, Is.Null);
                Assert.Throws<InvalidOperationException>(() => response.CopyCogsTo(new byte[26]));
            });
        }
    }
}
