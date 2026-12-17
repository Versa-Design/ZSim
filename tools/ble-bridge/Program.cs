using System;
using System.Reflection;
using System.Threading.Tasks;
using ZSim.BleBridge.ConsoleMode;
using ZSim.BleBridge.Host;

namespace ZSim.BleBridge
{
    /// <summary>
    /// ZSim.BleBridge.exe: the Windows Bluetooth LE transport of ZSim as a sidecar process. Bridge mode (default) speaks
    /// the line protocol of PROTOCOL.md on stdin/stdout for Unity; <c>--console</c> is the hands-on check with a real bike.
    /// </summary>
    internal static class Program
    {
        private static async Task<int> Main(string[] args)
        {
            if (!BridgeOptions.TryParse(args, out BridgeOptions options, out string? error))
            {
                Console.Error.WriteLine("ZSim.BleBridge: " + error);
                Console.Error.Write(BridgeOptions.Usage);
                return 1;
            }

            if (options.Help)
            {
                Console.Out.Write(BridgeOptions.Usage);
                return 0;
            }

            string version = Version();
            return options.Console
                ? await ConsoleSession.RunAsync(options, version).ConfigureAwait(false)
                : await StdioHost.RunAsync(options, version).ConfigureAwait(false);
        }

        private static string Version()
        {
            string? informational = typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            if (string.IsNullOrEmpty(informational))
            {
                return typeof(Program).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";
            }

            // Drop the source revision the SDK appends ("0.1.0+abc123").
            int plus = informational.IndexOf('+');
            return plus > 0 ? informational.Substring(0, plus) : informational;
        }
    }
}
