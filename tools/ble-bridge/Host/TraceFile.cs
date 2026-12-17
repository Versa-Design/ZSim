using System;
using System.Globalization;
using System.IO;
using ZSim.Core.Devices.Bridge;

namespace ZSim.BleBridge.Host
{
    /// <summary>
    /// <c>--trace &lt;file&gt;</c>: every frame and link event in the BLE trace format
    /// section 7 (<c>&lt;microseconds&gt; &lt;conn&gt; &lt;TX|RX|EV&gt; &lt;characteristic or event&gt; &lt;hex or text&gt;</c>), for
    /// capturing test data from a real bike. Lines starting with '#' are comments. Written through its own single writer.
    /// </summary>
    internal sealed class TraceFile : IDisposable
    {
        private readonly LineOutput output;

        private TraceFile(LineOutput output)
        {
            this.output = output;
        }

        public string Path { get; private set; } = string.Empty;

        public static TraceFile Open(string path, string bridgeVersion, string mode)
        {
            string full = System.IO.Path.GetFullPath(path);
            string? directory = System.IO.Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var stream = new FileStream(full, FileMode.Create, FileAccess.Write, FileShare.Read);
            var trace = new TraceFile(new LineOutput(stream, "bridge-trace")) { Path = full };
            trace.Comment("ZSim BLE trace v1; ZSim.BleBridge " + bridgeVersion + ", " + mode);
            trace.Comment("started " + DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture)
                + " at clock " + BridgeProtocol.TimestampNow().ToString(CultureInfo.InvariantCulture) + " us (QueryPerformanceCounter)");
            trace.Comment("<microseconds> <conn> <TX|RX|EV> <characteristic or event> <hex or text>");
            return trace;
        }

        public void Write(BridgeTraceEntry entry)
        {
            output.Enqueue(entry.Format());
        }

        public void Comment(string text)
        {
            output.Enqueue("# " + text.Replace('\n', ' '));
        }

        public void Dispose()
        {
            output.Dispose();
        }
    }
}
