#nullable enable
namespace ZSim.Core.Diagnostics
{
    /// <summary>Severity of a <see cref="LogEntry"/>, in increasing order; the logger drops entries below its minimum level.</summary>
    public enum LogLevel
    {
        Trace = 0,
        Debug = 1,
        Info = 2,
        Warning = 3,
        Error = 4,
    }
}
