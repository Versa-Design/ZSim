#nullable enable
namespace ZSim.Core.Diagnostics
{
    /// <summary>
    /// Receives every entry the <see cref="StructuredLogger"/> accepts. Called on the logging thread, under the
    /// logger's lock, so a sink must be quick and must not log. Sinks: the ring buffer here; the Unity console
    /// and the per-session files are adapters outside the core.
    /// </summary>
    public interface ILogSink
    {
        void Write(in LogEntry entry);
    }
}
