using System;
using System.Collections.Generic;
using System.Globalization;

namespace ZSim.BleBridge.Host
{
    /// <summary>Command line of ZSim.BleBridge.exe (see <see cref="Usage"/>).</summary>
    internal sealed class BridgeOptions
    {
        public const string Usage =
            "ZSim.BleBridge - Windows Bluetooth LE transport of ZSim (tools/ble-bridge/PROTOCOL.md)\n"
            + "\n"
            + "  ZSim.BleBridge.exe [--trace <file>] [--parent <pid>]\n"
            + "      Bridge mode: newline-delimited JSON requests on stdin, answers and events on stdout,\n"
            + "      human-readable diagnostics on stderr. Ends on quit, at end of input, or when <pid> exits.\n"
            + "  ZSim.BleBridge.exe --console [--seconds <n>] [--scan-seconds <n>] [--name <prefix>] [--trace <file>]\n"
            + "      Real-bike check: scan for ZInfinity / ZBike2.0 (FTMS 0x1826), connect to the first one, request the MTU,\n"
            + "      enable the control point indications, Indoor Bike Data and Zycle Information, write Request Control,\n"
            + "      print decoded telemetry for <n> s (30), write Set Target Resistance Level 0 and disconnect.\n"
            + "  ZSim.BleBridge.exe --console --scan-only [--seconds <n>] [--trace <file>]\n"
            + "      List every advertiser for <n> s (10), active scanning.\n"
            + "  ZSim.BleBridge.exe --console --multi <n> [--seconds <n>] [--scan-seconds <n>] [--name <prefix>] [--trace <file>]\n"
            + "      Several trainers at once: connect to up to <n> of them at the same time, take control of each,\n"
            + "      receive telemetry for <n> s (60) while writing simulation parameters to every one every 2 s, report per\n"
            + "      trainer the frame rate, the gap histogram and the control round trip, release the brakes, disconnect.\n"
            + "  ZSim.BleBridge.exe --console --reconnect [--seconds <n>] [--scan-seconds <n>] [--name <prefix>] [--trace <file>]\n"
            + "      Power-cycle check: connect through the app's device controller with a ride active, timestamp\n"
            + "      every drop, the bike's next advertisement, Ready and the first telemetry, for <n> s (300).\n"
            + "  --trace <file>   log every frame with timestamps\n"
            + "  --help           this text\n";

        public bool Console { get; private set; }

        public bool ScanOnly { get; private set; }

        public bool Help { get; private set; }

        public string? TracePath { get; private set; }

        public int? ParentProcessId { get; private set; }

        public double? Seconds { get; private set; }

        public double ScanSeconds { get; private set; } = 30;

        /// <summary>How many trainers <c>--multi</c> connects to at once; 0 without it.</summary>
        public int Multi { get; private set; }

        public bool Reconnect { get; private set; }

        public List<string> NamePrefixes { get; } = new List<string>();

        public static bool TryParse(string[] args, out BridgeOptions options, out string? error)
        {
            options = new BridgeOptions();
            error = null;
            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                switch (arg)
                {
                    case "--console":
                        options.Console = true;
                        break;
                    case "--scan-only":
                        options.ScanOnly = true;
                        break;
                    case "--help":
                    case "-h":
                    case "/?":
                        options.Help = true;
                        break;
                    case "--trace":
                        if (!TryValue(args, ref i, out string? trace))
                        {
                            error = "--trace needs a file name";
                            return false;
                        }

                        options.TracePath = trace;
                        break;
                    case "--parent":
                        if (!TryValue(args, ref i, out string? parent) || !int.TryParse(parent, NumberStyles.None, CultureInfo.InvariantCulture, out int pid))
                        {
                            error = "--parent needs a process id";
                            return false;
                        }

                        options.ParentProcessId = pid;
                        break;
                    case "--seconds":
                    case "--scan-seconds":
                        if (!TryValue(args, ref i, out string? text)
                            || !double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds)
                            || seconds <= 0
                            || seconds > 24 * 3600)
                        {
                            error = arg + " needs a positive number of seconds";
                            return false;
                        }

                        if (arg == "--seconds")
                        {
                            options.Seconds = seconds;
                        }
                        else
                        {
                            options.ScanSeconds = seconds;
                        }

                        break;
                    case "--multi":
                        if (!TryValue(args, ref i, out string? count) || !int.TryParse(count, NumberStyles.None, CultureInfo.InvariantCulture, out int multi) || multi < 1 || multi > 16)
                        {
                            error = "--multi needs a number of trainers (1 to 16)";
                            return false;
                        }

                        options.Multi = multi;
                        break;
                    case "--reconnect":
                        options.Reconnect = true;
                        break;
                    case "--name":
                        if (!TryValue(args, ref i, out string? name) || string.IsNullOrWhiteSpace(name))
                        {
                            error = "--name needs a name prefix";
                            return false;
                        }

                        options.NamePrefixes.Add(name);
                        break;
                    default:
                        error = "unknown argument '" + arg + "'";
                        return false;
                }
            }

            if (options.ScanOnly && !options.Console)
            {
                error = "--scan-only goes with --console";
                return false;
            }

            if (options.Multi > 0 && (!options.Console || options.ScanOnly))
            {
                error = "--multi goes with --console and without --scan-only";
                return false;
            }

            if (options.Reconnect && (!options.Console || options.ScanOnly || options.Multi > 0))
            {
                error = "--reconnect goes with --console, without --scan-only and --multi";
                return false;
            }

            return true;
        }

        private static bool TryValue(string[] args, ref int index, out string? value)
        {
            value = null;
            if (index + 1 >= args.Length || args[index + 1].StartsWith("--", StringComparison.Ordinal))
            {
                return false;
            }

            index++;
            value = args[index];
            return true;
        }
    }
}
