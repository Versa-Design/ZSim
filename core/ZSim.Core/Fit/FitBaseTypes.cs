#nullable enable
using System;

namespace ZSim.Core.Fit
{
    /// <summary>Size, signedness and the "invalid" bit pattern of each <see cref="FitBaseType"/>.</summary>
    public static class FitBaseTypes
    {
        /// <summary>Mask that extracts the base type number from the byte of a field definition.</summary>
        public const byte NumberMask = 0x1F;

        // Indexed by base type number (0-16).
        private static readonly FitBaseType[] ByNumber =
        {
            FitBaseType.Enum, FitBaseType.SInt8, FitBaseType.UInt8, FitBaseType.SInt16, FitBaseType.UInt16,
            FitBaseType.SInt32, FitBaseType.UInt32, FitBaseType.String, FitBaseType.Float32, FitBaseType.Float64,
            FitBaseType.UInt8Z, FitBaseType.UInt16Z, FitBaseType.UInt32Z, FitBaseType.Byte,
            FitBaseType.SInt64, FitBaseType.UInt64, FitBaseType.UInt64Z,
        };

        /// <summary>
        /// Maps the byte of a field definition to a base type. Only the base type number (bits 0-4) is
        /// considered, as the endian-ability bit carries no information for a decoder.
        /// </summary>
        public static bool TryFromCode(byte code, out FitBaseType type)
        {
            int number = code & NumberMask;
            if (number < ByNumber.Length)
            {
                type = ByNumber[number];
                return true;
            }

            type = FitBaseType.Byte;
            return false;
        }

        /// <summary>Size in bytes of one element of the type (strings and byte arrays count one byte per element).</summary>
        public static int SizeOf(FitBaseType type)
        {
            switch (type)
            {
                case FitBaseType.Enum:
                case FitBaseType.SInt8:
                case FitBaseType.UInt8:
                case FitBaseType.String:
                case FitBaseType.UInt8Z:
                case FitBaseType.Byte:
                    return 1;
                case FitBaseType.SInt16:
                case FitBaseType.UInt16:
                case FitBaseType.UInt16Z:
                    return 2;
                case FitBaseType.SInt32:
                case FitBaseType.UInt32:
                case FitBaseType.Float32:
                case FitBaseType.UInt32Z:
                    return 4;
                case FitBaseType.Float64:
                case FitBaseType.SInt64:
                case FitBaseType.UInt64:
                case FitBaseType.UInt64Z:
                    return 8;
                default:
                    throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown FIT base type.");
            }
        }

        public static bool IsSigned(FitBaseType type)
        {
            return type == FitBaseType.SInt8 || type == FitBaseType.SInt16 || type == FitBaseType.SInt32 || type == FitBaseType.SInt64;
        }

        public static bool IsFloat(FitBaseType type)
        {
            return type == FitBaseType.Float32 || type == FitBaseType.Float64;
        }

        /// <summary>
        /// The raw bit pattern, right-aligned, that marks an element as "invalid" (not present): all ones for the
        /// unsigned types, enum, byte and floats; the maximum positive value for the signed types; zero for the
        /// "z" types and strings.
        /// </summary>
        public static ulong InvalidPattern(FitBaseType type)
        {
            switch (type)
            {
                case FitBaseType.Enum:
                case FitBaseType.UInt8:
                case FitBaseType.Byte:
                    return 0xFF;
                case FitBaseType.SInt8:
                    return 0x7F;
                case FitBaseType.SInt16:
                    return 0x7FFF;
                case FitBaseType.UInt16:
                    return 0xFFFF;
                case FitBaseType.SInt32:
                    return 0x7FFFFFFF;
                case FitBaseType.UInt32:
                case FitBaseType.Float32:
                    return 0xFFFFFFFF;
                case FitBaseType.SInt64:
                    return 0x7FFFFFFFFFFFFFFF;
                case FitBaseType.UInt64:
                case FitBaseType.Float64:
                    return ulong.MaxValue;
                case FitBaseType.String:
                case FitBaseType.UInt8Z:
                case FitBaseType.UInt16Z:
                case FitBaseType.UInt32Z:
                case FitBaseType.UInt64Z:
                    return 0;
                default:
                    throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown FIT base type.");
            }
        }
    }
}
