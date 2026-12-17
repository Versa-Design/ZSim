#nullable enable
namespace ZSim.Core.Protocol.Zycle
{
    /// <summary>
    /// 128-bit UUIDs of the Zycle proprietary service (not advertised). Base DB6Dxxxx-A18D-44AE-90F1-38D01DEC8F51 with
    /// the 16-bit alias in the xxxx position. The service has more characteristics than these; they are reserved by
    /// Zycle and the app never reads, writes or subscribes to them.
    /// </summary>
    public static class ZycleUuids
    {
        public const string Service = "db6dba4b-a18d-44ae-90f1-38d01dec8f51";
        public const string Information = "db6d0001-a18d-44ae-90f1-38d01dec8f51";
        public const string Rose = "db6d0004-a18d-44ae-90f1-38d01dec8f51";
        public const string Command = "db6d0005-a18d-44ae-90f1-38d01dec8f51";

        /// <summary>Button Event: every press of a handlebar button.</summary>
        public const string ButtonEvent = "db6d0007-a18d-44ae-90f1-38d01dec8f51";
    }
}
