#nullable enable
namespace ZSim.Core.Fit
{
    /// <summary>
    /// FIT base types (FIT Protocol, "Types and Fields"). The value is the byte written in a field definition:
    /// bit 7 is the endian-ability flag, bits 0-4 are the base type number.
    /// </summary>
    public enum FitBaseType : byte
    {
        Enum = 0x00,
        SInt8 = 0x01,
        UInt8 = 0x02,
        SInt16 = 0x83,
        UInt16 = 0x84,
        SInt32 = 0x85,
        UInt32 = 0x86,
        String = 0x07,
        Float32 = 0x88,
        Float64 = 0x89,
        UInt8Z = 0x0A,
        UInt16Z = 0x8B,
        UInt32Z = 0x8C,
        Byte = 0x0D,
        SInt64 = 0x8E,
        UInt64 = 0x8F,
        UInt64Z = 0x90,
    }
}
