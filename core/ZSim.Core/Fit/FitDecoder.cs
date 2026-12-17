#nullable enable
using System;
using System.Buffers.Binary;
using System.Collections.Generic;

namespace ZSim.Core.Fit
{
    /// <summary>
    /// A decoder for FIT files that is sufficient to read back what <see cref="FitActivityEncoder"/> writes and the
    /// activity files of other producers: the 12- or 14-byte header (with header CRC), definition messages in either
    /// byte order, data messages with normal and compressed-timestamp headers, developer fields (described by
    /// <c>field_description</c> messages) and the file CRC. It is not a general-purpose library: it does not interpret
    /// Profile types, scales, subfields, components or accumulation, and it reads the first file of a chained file only.
    /// </summary>
    public static class FitDecoder
    {
        private const int MinHeaderSize = 12;
        private const int SupportedProtocolMajor = 2;

        /// <summary>True when the data starts with a well-formed FIT file header (size, signature, protocol version and, if present and non-zero, header CRC).</summary>
        public static bool IsFit(ReadOnlySpan<byte> data)
        {
            return ParseHeader(data, out _) == null;
        }

        /// <summary>True when the header is well-formed, the data is complete and the file CRC matches; it does not decode the messages.</summary>
        public static bool CheckIntegrity(ReadOnlySpan<byte> data)
        {
            if (ParseHeader(data, out FitFileHeader header) != null)
            {
                return false;
            }

            long end = header.Size + (long)header.DataSize;
            if (data.Length < end + 2)
            {
                return false;
            }

            int dataEnd = (int)end;
            return BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(dataEnd)) == FitCrc.Compute(data.Slice(0, dataEnd));
        }

        /// <summary>Decodes a FIT file or throws <see cref="FitFormatException"/>. The CRC of the file is verified.</summary>
        public static FitFile Decode(ReadOnlySpan<byte> data)
        {
            string? error = ParseHeader(data, out FitFileHeader header);
            if (error != null)
            {
                throw new FitFormatException(error);
            }

            long dataEnd = header.Size + (long)header.DataSize;
            if (data.Length < dataEnd + 2)
            {
                throw new FitFormatException(
                    "The file is truncated: the header announces " + header.DataSize + " bytes of messages and a CRC but only "
                    + (data.Length - header.Size) + " bytes follow the header.");
            }

            int end = (int)dataEnd;
            ushort stored = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(end));
            ushort computed = FitCrc.Compute(data.Slice(0, end));
            if (stored != computed)
            {
                throw new FitFormatException("File CRC mismatch: stored 0x" + stored.ToString("X4") + ", computed 0x" + computed.ToString("X4") + ".");
            }

            var parser = new Parser(data.Slice(0, end).ToArray(), header.Size);
            return new FitFile(header, parser.Run(), stored, data.Length - (end + 2));
        }

        private static string? ParseHeader(ReadOnlySpan<byte> data, out FitFileHeader header)
        {
            header = default;
            if (data.Length < MinHeaderSize)
            {
                return "The data (" + data.Length + " bytes) is shorter than a FIT file header.";
            }

            int size = data[0];
            if (size < MinHeaderSize)
            {
                return "Invalid FIT header size " + size + ".";
            }

            if (data.Length < size)
            {
                return "The data (" + data.Length + " bytes) is shorter than its header (" + size + " bytes).";
            }

            if (data[8] != (byte)'.' || data[9] != (byte)'F' || data[10] != (byte)'I' || data[11] != (byte)'T')
            {
                return "The \".FIT\" signature is missing from the header.";
            }

            byte protocol = data[1];
            if ((protocol >> 4) > SupportedProtocolMajor)
            {
                return "Unsupported FIT protocol version " + (protocol >> 4) + "." + (protocol & 0x0F) + ".";
            }

            ushort profile = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(2));
            uint dataSize = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(4));
            ushort? headerCrc = null;
            if (size >= 14)
            {
                ushort stored = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(12));
                if (stored != 0 && stored != FitCrc.Compute(data.Slice(0, 12)))
                {
                    return "Header CRC mismatch: stored 0x" + stored.ToString("X4") + ", computed 0x" + FitCrc.Compute(data.Slice(0, 12)).ToString("X4") + ".";
                }

                headerCrc = stored;
            }

            header = new FitFileHeader(size, protocol, profile, dataSize, headerCrc);
            return null;
        }

        private static int DescriptionKey(int developerDataIndex, int fieldNumber)
        {
            return (developerDataIndex << 8) | (fieldNumber & 0xFF);
        }

        private readonly struct FieldDef
        {
            public FieldDef(int number, int size, FitBaseType baseType)
            {
                Number = number;
                Size = size;
                BaseType = baseType;
            }

            public int Number { get; }

            public int Size { get; }

            public FitBaseType BaseType { get; }
        }

        private readonly struct DeveloperFieldDef
        {
            public DeveloperFieldDef(int number, int size, int developerDataIndex)
            {
                Number = number;
                Size = size;
                DeveloperDataIndex = developerDataIndex;
            }

            public int Number { get; }

            public int Size { get; }

            public int DeveloperDataIndex { get; }
        }

        private sealed class Definition
        {
            public Definition(bool bigEndian, int globalNumber, FieldDef[] fields, DeveloperFieldDef[] developerFields)
            {
                BigEndian = bigEndian;
                GlobalNumber = globalNumber;
                Fields = fields;
                DeveloperFields = developerFields;
                int size = 0;
                foreach (FieldDef field in fields)
                {
                    size += field.Size;
                }

                foreach (DeveloperFieldDef field in developerFields)
                {
                    size += field.Size;
                }

                DataSize = size;
            }

            public bool BigEndian { get; }

            public int GlobalNumber { get; }

            public FieldDef[] Fields { get; }

            public DeveloperFieldDef[] DeveloperFields { get; }

            public int DataSize { get; }
        }

        private sealed class FieldDescription
        {
            public FieldDescription(FitBaseType baseType, string? name, string? units)
            {
                BaseType = baseType;
                Name = name;
                Units = units;
            }

            public FitBaseType BaseType { get; }

            public string? Name { get; }

            public string? Units { get; }
        }

        private sealed class Parser
        {
            private readonly byte[] data;
            private readonly Definition?[] definitions = new Definition?[16];
            private readonly Dictionary<int, FieldDescription> descriptions = new Dictionary<int, FieldDescription>();
            private readonly List<FitMessage> messages = new List<FitMessage>();
            private int pos;
            private uint lastTimestamp;
            private bool haveTimestamp;

            public Parser(byte[] data, int start)
            {
                this.data = data;
                pos = start;
            }

            public List<FitMessage> Run()
            {
                while (pos < data.Length)
                {
                    byte header = data[pos++];
                    if ((header & 0x80) != 0)
                    {
                        // Compressed timestamp header: a data message of local type 0-3 carrying a 5-bit time offset.
                        messages.Add(ReadData((header >> 5) & 0x03, header & 0x1F));
                    }
                    else if ((header & 0x40) != 0)
                    {
                        definitions[header & 0x0F] = ReadDefinition((header & 0x20) != 0);
                    }
                    else
                    {
                        messages.Add(ReadData(header & 0x0F, -1));
                    }
                }

                return messages;
            }

            private Definition ReadDefinition(bool hasDeveloperFields)
            {
                int at = pos - 1;
                Require(5, "definition message", at);
                pos++; // reserved
                byte architecture = data[pos++];
                if (architecture > 1)
                {
                    throw new FitFormatException("Unknown architecture " + architecture + " in the definition message at offset " + at + ".");
                }

                bool bigEndian = architecture == 1;
                ushort globalNumber = bigEndian
                    ? BinaryPrimitives.ReadUInt16BigEndian(new ReadOnlySpan<byte>(data, pos, 2))
                    : BinaryPrimitives.ReadUInt16LittleEndian(new ReadOnlySpan<byte>(data, pos, 2));
                pos += 2;
                int fieldCount = data[pos++];

                Require(fieldCount * 3, "definition message", at);
                var fields = new FieldDef[fieldCount];
                for (int i = 0; i < fieldCount; i++)
                {
                    int number = data[pos];
                    int size = data[pos + 1];
                    byte code = data[pos + 2];
                    pos += 3;
                    if (!FitBaseTypes.TryFromCode(code, out FitBaseType type))
                    {
                        throw new FitFormatException("Unknown base type 0x" + code.ToString("X2") + " for field " + number + " in the definition message at offset " + at + ".");
                    }

                    int elementSize = FitBaseTypes.SizeOf(type);
                    if (size == 0 || size % elementSize != 0)
                    {
                        throw new FitFormatException("Field " + number + " of the definition message at offset " + at + " has size " + size + ", not a multiple of its base type size " + elementSize + ".");
                    }

                    fields[i] = new FieldDef(number, size, type);
                }

                DeveloperFieldDef[] developerFields = Array.Empty<DeveloperFieldDef>();
                if (hasDeveloperFields)
                {
                    Require(1, "definition message", at);
                    int developerCount = data[pos++];
                    Require(developerCount * 3, "definition message", at);
                    developerFields = new DeveloperFieldDef[developerCount];
                    for (int i = 0; i < developerCount; i++)
                    {
                        developerFields[i] = new DeveloperFieldDef(data[pos], data[pos + 1], data[pos + 2]);
                        pos += 3;
                    }
                }

                return new Definition(bigEndian, globalNumber, fields, developerFields);
            }

            private FitMessage ReadData(int localType, int timeOffset)
            {
                int at = pos - 1;
                Definition definition = definitions[localType]
                    ?? throw new FitFormatException("The data message at offset " + at + " uses local message type " + localType + " before it is defined.");
                Require(definition.DataSize, "data message", at);

                var fields = new List<FitField>(definition.Fields.Length + 1);
                bool hasTimestampField = false;
                foreach (FieldDef field in definition.Fields)
                {
                    fields.Add(new FitField(field.Number, field.BaseType, Take(field.Size), definition.BigEndian, false, 0, null, null));
                    if (field.Number == FitProfile.Timestamp)
                    {
                        hasTimestampField = true;
                    }
                }

                var developerFields = new List<FitField>(definition.DeveloperFields.Length);
                foreach (DeveloperFieldDef field in definition.DeveloperFields)
                {
                    FitBaseType type = FitBaseType.Byte;
                    string? name = null;
                    string? units = null;
                    if (descriptions.TryGetValue(DescriptionKey(field.DeveloperDataIndex, field.Number), out FieldDescription? description)
                        && field.Size % FitBaseTypes.SizeOf(description.BaseType) == 0)
                    {
                        type = description.BaseType;
                        name = description.Name;
                        units = description.Units;
                    }

                    developerFields.Add(new FitField(field.Number, type, Take(field.Size), definition.BigEndian, true, field.DeveloperDataIndex, name, units));
                }

                if (timeOffset >= 0 && !hasTimestampField)
                {
                    if (!haveTimestamp)
                    {
                        throw new FitFormatException("The compressed-timestamp message at offset " + at + " comes before any full timestamp.");
                    }

                    // Reconstruct the timestamp from the low five bits (FIT Protocol, "Compressed Timestamp Header").
                    uint timestamp = (lastTimestamp & 0xFFFFFFE0u) + (uint)timeOffset;
                    if (timeOffset < (int)(lastTimestamp & 0x1F))
                    {
                        timestamp += 0x20;
                    }

                    byte[] raw = new byte[4];
                    if (definition.BigEndian)
                    {
                        BinaryPrimitives.WriteUInt32BigEndian(raw, timestamp);
                    }
                    else
                    {
                        BinaryPrimitives.WriteUInt32LittleEndian(raw, timestamp);
                    }

                    fields.Insert(0, new FitField(FitProfile.Timestamp, FitBaseType.UInt32, raw, definition.BigEndian, false, 0, null, null));
                }

                var message = new FitMessage(definition.GlobalNumber, localType, fields, developerFields);

                FitField? timestampField = message.GetField(FitProfile.Timestamp);
                if (timestampField != null && timestampField.BaseType == FitBaseType.UInt32 && timestampField.IsValid)
                {
                    lastTimestamp = (uint)timestampField.GetUInt64();
                    haveTimestamp = true;
                }

                if (definition.GlobalNumber == FitProfile.MesgNum.FieldDescription)
                {
                    RegisterDescription(message);
                }

                return message;
            }

            private void RegisterDescription(FitMessage message)
            {
                long? index = message.GetInteger(FitProfile.FieldDescriptionField.DeveloperDataIndex);
                long? number = message.GetInteger(FitProfile.FieldDescriptionField.FieldDefinitionNumber);
                long? typeId = message.GetInteger(FitProfile.FieldDescriptionField.FitBaseTypeId);
                if (index == null || number == null || typeId == null || !FitBaseTypes.TryFromCode((byte)typeId.Value, out FitBaseType type))
                {
                    return;
                }

                descriptions[DescriptionKey((int)index.Value, (int)number.Value)] = new FieldDescription(
                    type,
                    message.GetString(FitProfile.FieldDescriptionField.FieldName),
                    message.GetString(FitProfile.FieldDescriptionField.Units));
            }

            private byte[] Take(int size)
            {
                byte[] raw = new byte[size];
                Buffer.BlockCopy(data, pos, raw, 0, size);
                pos += size;
                return raw;
            }

            private void Require(int bytes, string what, int at)
            {
                if (pos + bytes > data.Length)
                {
                    throw new FitFormatException("The " + what + " at offset " + at + " is truncated.");
                }
            }
        }
    }
}
