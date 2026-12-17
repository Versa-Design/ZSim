#nullable enable
namespace ZSim.Core.Protocol.Zycle
{
    /// <summary>
    /// Operation mode of the trainer as reported in the Bike Mode octet of Zycle Information.
    /// Only <see cref="BasicResistance"/>, <see cref="Power"/> and
    /// <see cref="Simulation"/> are ridable; any other value, named here or not, means the bike is not in
    /// a state a rider can ride and the two parameter octets must be ignored.
    /// </summary>
    public enum ZycleBikeMode : byte
    {
        Initializing = 0x00,
        BasicResistance = 0x01,
        Power = 0x02,
        Simulation = 0x04,
        Testing = 0xF0,
        NotCalibrated = 0xF1,
        Reflashing = 0xF3,
        Locked = 0xF7,
        EmergencyStop = 0xF8,
        Error = 0xF9,
        RemoteCalibration = 0xFA,
        FactoryCalibration = 0xFB,
        Resetting = 0xFF,
    }
}
