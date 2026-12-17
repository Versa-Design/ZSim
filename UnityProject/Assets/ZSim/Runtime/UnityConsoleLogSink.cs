#nullable enable
using UnityEngine;
using ZSim.Core.Diagnostics;

namespace ZSim.Unity
{
    /// <summary>
    /// Forwards every core log entry to the Unity console with the matching severity. Unity's logger is
    /// thread-safe, so entries logged from device threads arrive too; the per-session files
    /// are a later sink.
    /// </summary>
    public sealed class UnityConsoleLogSink : ILogSink
    {
        public void Write(in LogEntry entry)
        {
            string line = entry.Format();
            switch (entry.Level)
            {
                case LogLevel.Error:
                    Debug.LogError(line);
                    break;
                case LogLevel.Warning:
                    Debug.LogWarning(line);
                    break;
                default:
                    Debug.Log(line);
                    break;
            }
        }
    }
}
