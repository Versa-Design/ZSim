#nullable enable
using System;
using NUnit.Framework;
using ZSim.Core.Fit;

namespace ZSim.Core.Tests.Fit
{
    /// <summary>
    /// The decoder against FIT files assembled byte by byte in the tests (never by the encoder), so that a
    /// misunderstanding shared by encoder and decoder would still show up here.
    /// </summary>
    [TestFixture]
    public class FitDecoderTests
    {
        // Definition of local type 0 = file_id (global 0), little-endian: type (0, enum), manufacturer (1, uint16), serial_number (3, uint32z).
        private const string FileIdDefinition = "40 00 00 00 00 03  00 01 00  01 02 84  03 04 8C";

        // Data of local type 0: type = 4 (activity), manufacturer = 255, serial_number = 0x12345678.
        private const string FileIdData = "00  04  FF 00  78 56 34 12";

        private static byte[] MinimalFile(bool header14 = true)
        {
            return FitTestBytes.File(FitTestBytes.Hex(FileIdDefinition + " " + FileIdData), header14);
        }

        [Test]
        public void DecodesAMinimalFileAssembledByHand()
        {
            FitFile file = FitDecoder.Decode(MinimalFile());

            Assert.Multiple(() =>
            {
                Assert.That(file.Header.Size, Is.EqualTo(14));
                Assert.That(file.Header.ProtocolMajor, Is.EqualTo(2));
                Assert.That(file.Header.ProtocolMinor, Is.EqualTo(0));
                Assert.That(file.Header.ProfileVersion, Is.EqualTo(21158));
                Assert.That(file.Header.DataSize, Is.EqualTo(15u + 8u));
                Assert.That(file.Header.HeaderCrc, Is.Not.Null);
                Assert.That(file.Messages, Has.Count.EqualTo(1));
                Assert.That(file.TrailingBytes, Is.EqualTo(0));

                FitMessage message = file.Messages[0];
                Assert.That(message.GlobalMessageNumber, Is.EqualTo(0));
                Assert.That(message.LocalMessageType, Is.EqualTo(0));
                Assert.That(message.GetInteger(0), Is.EqualTo(4), "type");
                Assert.That(message.GetInteger(1), Is.EqualTo(255), "manufacturer");
                Assert.That(message.GetInteger(3), Is.EqualTo(0x12345678), "serial number");
                Assert.That(message.GetField(3)!.BaseType, Is.EqualTo(FitBaseType.UInt32Z));
                Assert.That(message.GetField(99), Is.Null);
                Assert.That(message.GetInteger(99), Is.Null);
            });
        }

        [Test]
        public void ADecodedFileCanBeQueriedByMessageNumber()
        {
            FitFile file = FitDecoder.Decode(MinimalFile());

            Assert.That(file.CountOf(0), Is.EqualTo(1));
            Assert.That(file.CountOf(20), Is.EqualTo(0));
            Assert.That(file.Of(0), Is.Not.Empty);
        }

        [Test]
        public void ATwelveByteHeaderWithoutHeaderCrcIsSupported()
        {
            FitFile file = FitDecoder.Decode(MinimalFile(header14: false));

            Assert.That(file.Header.Size, Is.EqualTo(12));
            Assert.That(file.Header.HeaderCrc, Is.Null);
            Assert.That(file.Messages[0].GetInteger(3), Is.EqualTo(0x12345678));
        }

        [Test]
        public void AHeaderCrcOfZeroMeansNotComputed()
        {
            byte[] bytes = FitTestBytes.File(FitTestBytes.Hex(FileIdDefinition + " " + FileIdData), header14: true, zeroHeaderCrc: true);

            FitFile file = FitDecoder.Decode(bytes);

            Assert.That(file.Header.HeaderCrc, Is.EqualTo((ushort)0));
            Assert.That(file.Messages, Has.Count.EqualTo(1));
        }

        [Test]
        public void BigEndianDefinitionsAreReadInBigEndian()
        {
            // Local type 1 = record (global 20), architecture 1 (big-endian): power (7, uint16), distance (5, uint32).
            byte[] bytes = FitTestBytes.File(FitTestBytes.Hex(
                "41 00 01 00 14 02  07 02 84  05 04 86" +
                " 01  01 2C  00 01 E2 40"));

            FitMessage message = FitDecoder.Decode(bytes).Messages[0];

            Assert.Multiple(() =>
            {
                Assert.That(message.GlobalMessageNumber, Is.EqualTo(20));
                Assert.That(message.GetInteger(7), Is.EqualTo(300));
                Assert.That(message.GetInteger(5), Is.EqualTo(123456));
            });
        }

        [Test]
        public void ALocalMessageTypeCanBeRedefined()
        {
            // Local type 0 first as file_id (3 fields), then redefined as record with one field.
            byte[] bytes = FitTestBytes.File(FitTestBytes.Hex(
                FileIdDefinition + " " + FileIdData +
                " 40 00 00 14 00 01  07 02 84" +
                " 00  64 00"));

            FitFile file = FitDecoder.Decode(bytes);

            Assert.That(file.Messages, Has.Count.EqualTo(2));
            Assert.That(file.Messages[1].GlobalMessageNumber, Is.EqualTo(20));
            Assert.That(file.Messages[1].GetInteger(7), Is.EqualTo(100));
        }

        [Test]
        public void CompressedTimestampHeadersRebuildTheTimestampFromTheLastOne()
        {
            // 1 000 000 000 is a multiple of 32, so its five low bits are 0.
            //  local 0: record with timestamp (253, uint32) and power (7, uint16)
            //  data   : timestamp 1 000 000 020 (0x3B9ACA14), power 100
            //  local 1: record with power only
            //  compressed header 0xB9 = 1 | local 1 | offset 25 -> 1 000 000 025 (25 >= 20)
            //  compressed header 0xA3 = 1 | local 1 | offset 3  -> 1 000 000 035 (3 < 25 rolls over by 32)
            byte[] bytes = FitTestBytes.File(FitTestBytes.Hex(
                "40 00 00 14 00 02  FD 04 86  07 02 84" +
                " 00  14 CA 9A 3B  64 00" +
                " 41 00 00 14 00 01  07 02 84" +
                " B9  C8 00" +
                " A3  2C 01"));

            FitFile file = FitDecoder.Decode(bytes);

            Assert.Multiple(() =>
            {
                Assert.That(file.Messages, Has.Count.EqualTo(3));
                Assert.That(file.Messages[0].GetInteger(253), Is.EqualTo(1000000020L));
                Assert.That(file.Messages[1].GetInteger(253), Is.EqualTo(1000000025L));
                Assert.That(file.Messages[1].GetInteger(7), Is.EqualTo(200));
                Assert.That(file.Messages[1].LocalMessageType, Is.EqualTo(1));
                Assert.That(file.Messages[2].GetInteger(253), Is.EqualTo(1000000035L));
                Assert.That(file.Messages[2].GetInteger(7), Is.EqualTo(300));
            });
        }

        [Test]
        public void ACompressedTimestampBeforeAnyFullTimestampIsAnError()
        {
            byte[] bytes = FitTestBytes.File(FitTestBytes.Hex(
                "41 00 00 14 00 01  07 02 84" +
                " A3  2C 01"));

            Assert.Throws<FitFormatException>(() => FitDecoder.Decode(bytes));
        }

        [Test]
        public void DecodesEveryBaseTypeIncludingArraysStringsAndInvalidValues()
        {
            // Local type 2 = an unknown message (5000) with one field of each interesting base type.
            byte[] bytes = FitTestBytes.File(FitTestBytes.Hex(
                "42 00 00 88 13 0A" +
                "  00 01 01   01 02 83   02 04 85   03 04 88   04 08 89" +
                "  05 04 07   06 06 84   07 01 0A   08 04 86   09 08 8F" +
                " 02" +
                "  FB" +                       // sint8  -5
                "  D4 FE" +                    // sint16 -300
                "  90 EE FE FF" +              // sint32 -70000
                "  00 00 C0 3F" +              // float32 1.5
                "  00 00 00 00 00 00 02 C0" +  // float64 -2.25
                "  48 69 00 00" +              // string "Hi" in 4 bytes
                "  01 00 02 00 FF FF" +        // uint16[3] = 1, 2, 65535
                "  00" +                       // uint8z 0 = invalid
                "  FF FF FF FF" +              // uint32 invalid
                "  EF CD AB 89 67 45 23 01")); // uint64 0x0123456789ABCDEF

            FitMessage message = FitDecoder.Decode(bytes).Messages[0];

            Assert.Multiple(() =>
            {
                Assert.That(message.GlobalMessageNumber, Is.EqualTo(5000));
                Assert.That(message.GetInteger(0), Is.EqualTo(-5));
                Assert.That(message.GetInteger(1), Is.EqualTo(-300));
                Assert.That(message.GetInteger(2), Is.EqualTo(-70000));
                Assert.That(message.GetNumber(3), Is.EqualTo(1.5));
                Assert.That(message.GetNumber(4), Is.EqualTo(-2.25));
                Assert.That(message.GetString(5), Is.EqualTo("Hi"));
                Assert.That(message.GetField(6)!.Count, Is.EqualTo(3));
                Assert.That(message.GetField(6)!.GetUInt64(0), Is.EqualTo(1UL));
                Assert.That(message.GetField(6)!.GetUInt64(1), Is.EqualTo(2UL));
                Assert.That(message.GetField(6)!.GetUInt64(2), Is.EqualTo(65535UL));
                Assert.That(message.GetInteger(7), Is.Null, "uint8z zero is invalid");
                Assert.That(message.GetInteger(8), Is.Null, "uint32 all ones is invalid");
                Assert.That(message.GetField(9)!.GetUInt64(), Is.EqualTo(0x0123456789ABCDEFUL));
            });
        }

        [Test]
        public void ANumericAccessorOnAStringFieldIsRefused()
        {
            byte[] bytes = FitTestBytes.File(FitTestBytes.Hex(
                "40 00 00 88 13 01  00 04 07" +
                " 00  48 69 00 00"));
            FitField text = FitDecoder.Decode(bytes).Messages[0].GetField(0)!;

            Assert.Throws<InvalidOperationException>(() => text.GetInt64());
            Assert.Throws<InvalidOperationException>(() => text.GetDouble());
        }

        [Test]
        public void ReadingAnElementBeyondTheFieldIsRefused()
        {
            FitField serial = FitDecoder.Decode(MinimalFile()).Messages[0].GetField(3)!;

            Assert.That(serial.Count, Is.EqualTo(1));
            Assert.Throws<ArgumentOutOfRangeException>(() => serial.GetUInt64(1));
            Assert.Throws<ArgumentOutOfRangeException>(() => serial.GetUInt64(-1));
        }

        [Test]
        public void ADeveloperFieldWithoutADescriptionIsRawBytes()
        {
            // Local 3, developer data flag set (0x63): one native field, power; one developer field 5, size 2, index 0.
            byte[] bytes = FitTestBytes.File(FitTestBytes.Hex(
                "63 00 00 14 00 01  07 02 84  01  05 02 00" +
                " 03  C8 00  34 12"));

            FitMessage message = FitDecoder.Decode(bytes).Messages[0];

            Assert.Multiple(() =>
            {
                Assert.That(message.GetInteger(7), Is.EqualTo(200));
                Assert.That(message.DeveloperFields, Has.Count.EqualTo(1));
                FitField field = message.DeveloperFields[0];
                Assert.That(field.IsDeveloper, Is.True);
                Assert.That(field.Number, Is.EqualTo(5));
                Assert.That(field.DeveloperDataIndex, Is.EqualTo(0));
                Assert.That(field.BaseType, Is.EqualTo(FitBaseType.Byte));
                Assert.That(field.Name, Is.Null);
                Assert.That(field.GetBytes(), Is.EqualTo(new byte[] { 0x34, 0x12 }));
            });
        }

        [Test]
        public void ADeveloperFieldIsTypedAndNamedByItsFieldDescription()
        {
            // Local 4 = field_description (206): developer_data_index 0, field number 5, base type 0x84 (uint16),
            // name "x_power" (8 bytes), units "W" (4 bytes). Then local 3 = record with that developer field.
            byte[] bytes = FitTestBytes.File(FitTestBytes.Hex(
                "44 00 00 CE 00 05  00 01 02  01 01 02  02 01 02  03 08 07  08 04 07" +
                " 04  00  05  84  78 5F 70 6F 77 65 72 00  57 00 00 00" +
                " 63 00 00 14 00 01  07 02 84  01  05 02 00" +
                " 03  C8 00  34 12"));

            FitFile file = FitDecoder.Decode(bytes);
            FitField field = file.Messages[1].DeveloperFields[0];

            Assert.Multiple(() =>
            {
                Assert.That(file.Messages[0].GlobalMessageNumber, Is.EqualTo(206));
                Assert.That(field.BaseType, Is.EqualTo(FitBaseType.UInt16));
                Assert.That(field.Name, Is.EqualTo("x_power"));
                Assert.That(field.Units, Is.EqualTo("W"));
                Assert.That(field.GetInt64(), Is.EqualTo(0x1234));
                Assert.That(file.Messages[1].GetDeveloperField("x_power"), Is.SameAs(field));
                Assert.That(file.Messages[1].GetDeveloperField(0, 5), Is.SameAs(field));
                Assert.That(file.Messages[1].GetDeveloperField(1, 5), Is.Null);
                Assert.That(file.Messages[1].GetDeveloperField("nope"), Is.Null);
            });
        }

        [Test]
        public void BytesAfterTheCrcAreCountedButNotDecoded()
        {
            byte[] file = MinimalFile();
            byte[] withTrailer = FitTestBytes.Concat(file, new byte[] { 1, 2, 3, 4, 5 });

            FitFile decoded = FitDecoder.Decode(withTrailer);

            Assert.That(decoded.TrailingBytes, Is.EqualTo(5));
            Assert.That(decoded.Messages, Has.Count.EqualTo(1));
        }

        [Test]
        public void ACorruptedByteFailsTheFileCrc()
        {
            byte[] bytes = MinimalFile();
            bytes[bytes.Length - 5] ^= 0x01;

            Assert.That(FitDecoder.CheckIntegrity(bytes), Is.False);
            Assert.That(FitDecoder.IsFit(bytes), Is.True, "the header is still fine");
            Assert.That(Assert.Throws<FitFormatException>(() => FitDecoder.Decode(bytes))!.Message, Does.Contain("CRC"));
        }

        [Test]
        public void ACorruptedHeaderFailsTheHeaderCrc()
        {
            byte[] bytes = MinimalFile();
            bytes[2] ^= 0x01; // profile version, covered by the header CRC
            FitTestBytes.Seal(bytes);

            Assert.That(FitDecoder.IsFit(bytes), Is.False);
            Assert.That(Assert.Throws<FitFormatException>(() => FitDecoder.Decode(bytes))!.Message, Does.Contain("Header CRC"));
        }

        [Test]
        public void ATruncatedFileIsRejected()
        {
            byte[] bytes = MinimalFile();
            byte[] cut = new byte[bytes.Length - 6];
            Buffer.BlockCopy(bytes, 0, cut, 0, cut.Length);

            Assert.That(FitDecoder.CheckIntegrity(cut), Is.False);
            Assert.That(Assert.Throws<FitFormatException>(() => FitDecoder.Decode(cut))!.Message, Does.Contain("truncated"));
        }

        [Test]
        public void TheSignatureMustBeDotFit()
        {
            byte[] bytes = MinimalFile();
            bytes[8] = (byte)'X';

            Assert.That(FitDecoder.IsFit(bytes), Is.False);
            Assert.Throws<FitFormatException>(() => FitDecoder.Decode(bytes));
        }

        [Test]
        public void AFutureMajorProtocolVersionIsRefused()
        {
            byte[] bytes = FitTestBytes.File(FitTestBytes.Hex(FileIdDefinition + " " + FileIdData), protocol: 0x30);

            Assert.Throws<FitFormatException>(() => FitDecoder.Decode(bytes));
        }

        [Test]
        public void ProtocolVersionOneIsAccepted()
        {
            byte[] bytes = FitTestBytes.File(FitTestBytes.Hex(FileIdDefinition + " " + FileIdData), protocol: 0x10);

            Assert.That(FitDecoder.Decode(bytes).Header.ProtocolMajor, Is.EqualTo(1));
        }

        [Test]
        public void ADataMessageBeforeItsDefinitionIsAnError()
        {
            byte[] bytes = FitTestBytes.File(FitTestBytes.Hex("03  04"));

            Assert.That(Assert.Throws<FitFormatException>(() => FitDecoder.Decode(bytes))!.Message, Does.Contain("before it is defined"));
        }

        [Test]
        public void ADataMessageCutShortByTheEndOfTheDataIsAnError()
        {
            // The definition announces 8 bytes of data but only 3 follow.
            byte[] bytes = FitTestBytes.File(FitTestBytes.Hex(FileIdDefinition + " 00 04 FF"));

            Assert.That(Assert.Throws<FitFormatException>(() => FitDecoder.Decode(bytes))!.Message, Does.Contain("truncated"));
        }

        [Test]
        public void ADefinitionWithAnUnknownBaseTypeIsAnError()
        {
            byte[] bytes = FitTestBytes.File(FitTestBytes.Hex("40 00 00 00 00 01  00 01 1F"));

            Assert.Throws<FitFormatException>(() => FitDecoder.Decode(bytes));
        }

        [Test]
        public void AFieldSizeThatIsNotAMultipleOfItsTypeIsAnError()
        {
            // A uint16 field declared with size 3.
            byte[] bytes = FitTestBytes.File(FitTestBytes.Hex("40 00 00 14 00 01  07 03 84"));

            Assert.Throws<FitFormatException>(() => FitDecoder.Decode(bytes));
        }

        [Test]
        public void AnUnknownArchitectureIsAnError()
        {
            byte[] bytes = FitTestBytes.File(FitTestBytes.Hex("40 00 02 14 00 01  07 02 84"));

            Assert.Throws<FitFormatException>(() => FitDecoder.Decode(bytes));
        }

        [Test]
        public void TooLittleDataToHoldAHeaderIsRejected()
        {
            Assert.That(FitDecoder.IsFit(new byte[5]), Is.False);
            Assert.That(FitDecoder.CheckIntegrity(new byte[5]), Is.False);
            Assert.Throws<FitFormatException>(() => FitDecoder.Decode(new byte[5]));
        }

        [Test]
        public void ADefinitionWithNoFieldsCarriesAnEmptyDataMessage()
        {
            byte[] bytes = FitTestBytes.File(FitTestBytes.Hex("40 00 00 14 00 00  00"));

            FitMessage message = FitDecoder.Decode(bytes).Messages[0];

            Assert.That(message.Fields, Is.Empty);
        }
    }
}
