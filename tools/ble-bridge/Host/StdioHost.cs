using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ZSim.BleBridge.WinRt;
using ZSim.Core.Devices.Bridge;

namespace ZSim.BleBridge.Host
{
    /// <summary>
    /// Bridge mode: <see cref="BridgeServer"/> over stdin/stdout with the Windows Runtime back end. Requests are read in
    /// order on the main loop; every response and event goes through one stdout writer. Ends on <c>quit</c>, at the end
    /// of stdin (the host closed the pipe or died), when the parent process exits, or on Ctrl+C, always closing the links.
    /// </summary>
    internal static class StdioHost
    {
        private static readonly TimeSpan ShutdownBudget = TimeSpan.FromSeconds(5);

        public static async Task<int> RunAsync(BridgeOptions options, string version)
        {
            using var stop = new CancellationTokenSource();
            using var output = new LineOutput(Console.OpenStandardOutput(), "bridge-stdout");
            TraceFile? trace = options.TracePath == null ? null : TraceFile.Open(options.TracePath, version, "bridge mode");
            BridgeServer? server = null;
            var backend = new WinRtBackend(BridgeProtocol.TimestampNow, (level, message, connection) => server?.Log(level, message, connection));
            server = new BridgeServer(backend, output.Enqueue, new BridgeServerOptions
            {
                BridgeVersion = version,
                OsDescription = RuntimeInformation.OSDescription,
            });
            if (trace != null)
            {
                server.Traced += trace.Write;
                Diagnostic("tracing to " + trace.Path);
            }

            Console.CancelKeyPress += (sender, args) =>
            {
                args.Cancel = true;
                stop.Cancel();
            };
            if (options.ParentProcessId.HasValue)
            {
                WatchParent(options.ParentProcessId.Value, stop);
            }

            Diagnostic("ZSim.BleBridge " + version + " protocol " + BridgeProtocol.Version + " ready on stdin/stdout (pid " + Environment.ProcessId + ")");

            // A console read cannot be cancelled: on a stop request the loop is left blocked and the process ends when
            // RunAsync returns.
            Task<string> loop = ReadLoopAsync(server);
            Task stopped = Task.Delay(Timeout.Infinite, stop.Token);
            string reason = await Task.WhenAny(loop, stopped).ConfigureAwait(false) == loop
                ? await loop.ConfigureAwait(false)
                : "stop requested";

            await Task.WhenAny(server.ShutdownAsync(), Task.Delay(ShutdownBudget)).ConfigureAwait(false);
            Diagnostic("exiting (" + reason + ")");
            output.Complete(TimeSpan.FromSeconds(2));
            trace?.Dispose();
            return 0;
        }

        private static async Task<string> ReadLoopAsync(BridgeServer server)
        {
            try
            {
                // Some hosts (Windows PowerShell, .NET Framework and Mono process writers) start the pipe with a UTF-8 BOM.
                using var input = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false), detectEncodingFromByteOrderMarks: true, 16 * 1024);
                while (true)
                {
                    string? line = await input.ReadLineAsync().ConfigureAwait(false);
                    if (line == null)
                    {
                        return "end of input";
                    }

                    if (line.Length == 0)
                    {
                        continue;
                    }

                    await server.HandleLineAsync(line).ConfigureAwait(false);
                    if (server.IsQuitRequested)
                    {
                        return "quit";
                    }
                }
            }
            catch (IOException exception)
            {
                return "stdin failed: " + exception.Message;
            }
        }

        /// <summary>stderr: for people, never parsed by the host.</summary>
        public static void Diagnostic(string message)
        {
            try
            {
                Console.Error.WriteLine("[ble-bridge] " + message);
            }
            catch (IOException)
            {
            }
        }

        // The pipe normally ends with the parent; this also covers a parent that dies while another process holds the pipe.
        private static void WatchParent(int processId, CancellationTokenSource stop)
        {
            Process parent;
            try
            {
                parent = Process.GetProcessById(processId);
            }
            catch (ArgumentException)
            {
                Diagnostic("parent process " + processId + " is not running; exiting");
                stop.Cancel();
                return;
            }

            _ = Task.Run(async () =>
            {
                await parent.WaitForExitAsync().ConfigureAwait(false);
                Diagnostic("parent process " + processId + " exited");
                stop.Cancel();
            });
        }
    }
}
