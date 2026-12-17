using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ZSim.BleBridge.Host;
using ZSim.BleBridge.WinRt;
using ZSim.Core.Devices;
using ZSim.Core.Devices.Ble;
using ZSim.Core.Devices.Bridge;
using ZSim.Core.Protocol.Dis;
using ZSim.Core.Protocol.Ftms;
using ZSim.Core.Protocol.Zycle;

namespace ZSim.BleBridge.ConsoleMode
{
    /// <summary>
    /// <c>--console</c>: a real-bike check, through the same protocol code Unity uses (BridgeClient ↔ in-process
    /// link ↔ BridgeServer ↔ Windows Runtime), decoding frames with the core codecs. <c>--scan-only</c> lists advertisers.
    /// Ctrl+C ends early but still releases the brake and disconnects; a second Ctrl+C exits at once.
    /// </summary>
    internal sealed class ConsoleSession
    {
        public const int ExitOk = 0;
        public const int ExitBridgeFailed = 2;
        public const int ExitRadio = 3;
        public const int ExitNotFound = 4;
        public const int ExitConnectFailed = 5;
        public const int ExitGattFailed = 6;
        public const int ExitCancelled = 130;

        private static readonly TimeSpan IndicationWait = TimeSpan.FromSeconds(2);

        private readonly BridgeOptions options;
        private readonly string version;
        private readonly Stopwatch elapsed = Stopwatch.StartNew();
        private readonly object printGate = new object();
        private readonly CancellationTokenSource stop = new CancellationTokenSource();
        private readonly ConcurrentDictionary<string, int> frames = new ConcurrentDictionary<string, int>();
        private TaskCompletionSource<byte[]>? pendingIndication;
        private bool speedNotePrinted;
        private bool zbike20;

        private ConsoleSession(BridgeOptions options, string version)
        {
            this.options = options;
            this.version = version;
        }

        public static async Task<int> RunAsync(BridgeOptions options, string version)
        {
            var session = new ConsoleSession(options, version);
            return await session.RunAsync().ConfigureAwait(false);
        }

        private static string Hex(byte[] value)
        {
            return BridgeProtocol.ToSpacedHex(value);
        }

        private static string Format(double value, string format)
        {
            return value.ToString(format, CultureInfo.InvariantCulture);
        }

        private static string AppearanceName(int appearance)
        {
            switch (appearance)
            {
                case 0x0040: return "phone";
                case 0x0080: return "computer";
                case 0x00C0: return "watch";
                case 0x0340: return "heart rate sensor";
                case 0x0341: return "heart rate belt";
                case 0x03C0: return "HID";
                case 0x03C1: return "keyboard";
                case 0x03C2: return "mouse";
                case 0x0480: return "cycling";
                case 0x0484: return "cycling power sensor";
                default: return string.Empty;
            }
        }

        private static string CompanyName(ushort company)
        {
            switch (company)
            {
                case 0x0006: return "Microsoft";
                case 0x004C: return "Apple";
                case 0x0059: return "Nordic";
                case 0x0075: return "Samsung";
                case 0x00E0: return "Google";
                case 0x01DA: return "Logitech";
                default: return string.Empty;
            }
        }

        private static string Describe(BridgeAdvertisement advertisement)
        {
            var text = new StringBuilder();
            text.Append(advertisement.Address);
            if (advertisement.AddressType != null)
            {
                text.Append(' ').Append(advertisement.AddressType);
            }

            text.Append("  ").Append(advertisement.Rssi.ToString(CultureInfo.InvariantCulture)).Append(" dBm");
            text.Append("  ").Append(advertisement.Name == null ? "(no name)" : "\"" + advertisement.Name + "\"");
            if (advertisement.Connectable == true)
            {
                text.Append("  connectable");
            }

            if (advertisement.Appearance.HasValue)
            {
                string name = AppearanceName(advertisement.Appearance.Value);
                text.Append("  appearance 0x").Append(advertisement.Appearance.Value.ToString("x4", CultureInfo.InvariantCulture));
                if (name.Length > 0)
                {
                    text.Append(" (").Append(name).Append(')');
                }
            }

            if (advertisement.ServiceUuids.Count > 0)
            {
                text.Append("  services ").Append(string.Join(" ", advertisement.ServiceUuids.Select(uuid => uuid.ToShortString())));
            }

            foreach (BleServiceData data in advertisement.ServiceData)
            {
                text.Append("  data ").Append(data.Uuid.ToShortString()).Append('=').Append(BridgeProtocol.ToHex(data.Data.Span));
            }

            foreach (BridgeManufacturerData data in advertisement.ManufacturerData)
            {
                string company = CompanyName(data.CompanyId);
                text.Append("  mfr 0x").Append(data.CompanyId.ToString("x4", CultureInfo.InvariantCulture));
                if (company.Length > 0)
                {
                    text.Append(" (").Append(company).Append(')');
                }

                text.Append(' ').Append(data.Data.Length.ToString(CultureInfo.InvariantCulture)).Append(" B");
            }

            return text.ToString();
        }

        // What makes an advertiser worth printing again: not the RSSI, which changes with every packet.
        private static string Signature(BridgeAdvertisement advertisement)
        {
            return advertisement.Name + "|" + advertisement.AddressType + "|" + advertisement.Connectable + "|" + advertisement.Appearance
                + "|" + string.Join(",", advertisement.ServiceUuids.Select(uuid => uuid.ToShortString()))
                + "|" + string.Join(",", advertisement.ServiceData.Select(data => data.Uuid.ToShortString()))
                + "|" + string.Join(",", advertisement.ManufacturerData.Select(data => data.CompanyId));
        }

        private async Task<int> RunAsync()
        {
            Console.CancelKeyPress += OnCancelKeyPress;
            TraceFile? trace = options.TracePath == null ? null : TraceFile.Open(options.TracePath, version, options.ScanOnly ? "console scan" : "console ride");
            var dispatcher = new SingleThreadDispatcher("console-dispatcher");
            var loopback = new LoopbackLink();
            BridgeServer? server = null;
            var backend = new WinRtBackend(BridgeProtocol.TimestampNow, (level, message, connection) => server?.Log(level, message, connection));
            server = new BridgeServer(backend, loopback.FromServer, new BridgeServerOptions
            {
                BridgeVersion = version,
                OsDescription = RuntimeInformation.OSDescription,
            });
            if (trace != null)
            {
                server.Traced += trace.Write;
            }

            var client = new BridgeClient(loopback, dispatcher, new StopwatchClock(), new BridgeClientOptions { ClientName = "ZSim.BleBridge console" });
            client.LogReceived += message =>
            {
                if (message.Level != BridgeProtocol.Levels.Debug)
                {
                    Print("  bridge " + message.Level + ": " + message.Message);
                }
            };
            client.Diagnostic += message =>
            {
                if (!message.StartsWith("BLE bridge ", StringComparison.Ordinal))
                {
                    Print("  note: " + message);
                }
            };
            using var ticker = new Timer(_ => dispatcher.Post(client.Tick), null, 100, 100);
            Print("ZSim.BleBridge " + version + " console (protocol " + BridgeProtocol.Version + ", " + RuntimeInformation.OSDescription + ")"
                + (trace != null ? ", tracing to " + trace.Path : string.Empty));
            loopback.Start(server);
            int exit;
            try
            {
                exit = await RunModeAsync(client, dispatcher).ConfigureAwait(false);
            }
            finally
            {
                client.Dispose();
                await loopback.StopAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
                trace?.Dispose();
                dispatcher.Dispose();
                Console.CancelKeyPress -= OnCancelKeyPress;
            }

            return exit;
        }

        private async Task<int> RunModeAsync(BridgeClient client, SingleThreadDispatcher dispatcher)
        {
            DateTime giveUp = DateTime.UtcNow.AddSeconds(10);
            while (client.State != BridgeClientState.Ready && client.State != BridgeClientState.Failed && DateTime.UtcNow < giveUp)
            {
                await Task.Delay(20).ConfigureAwait(false);
            }

            BridgeInfo? info = client.Info;
            if (client.State != BridgeClientState.Ready || info == null)
            {
                Print("The bridge did not start (" + client.State + ").");
                return ExitBridgeFailed;
            }

            Print("Bluetooth radio: " + BridgeProtocol.FormatRadio(info.Radio) + ".");
            if (info.Radio == BridgeRadioState.Off)
            {
                Print("Bluetooth is switched off: switch it on in Windows Settings > Bluetooth & devices and run again.");
                return ExitRadio;
            }

            if (info.Radio == BridgeRadioState.Unavailable)
            {
                Print("This PC has no Bluetooth LE adapter with central role that Windows exposes to applications.");
                return ExitRadio;
            }

            if (options.Multi > 0)
            {
                return await new MultiBikeCheck(client, options, Print, stop.Token).RunAsync().ConfigureAwait(false);
            }

            if (options.Reconnect)
            {
                return await new ReconnectCheck(client, dispatcher, options, Print, stop.Token).RunAsync().ConfigureAwait(false);
            }

            return options.ScanOnly ? await ScanOnlyAsync(client).ConfigureAwait(false) : await RideAsync(client).ConfigureAwait(false);
        }

        private async Task<int> ScanOnlyAsync(BridgeClient client)
        {
            double seconds = options.Seconds ?? 10;
            var printed = new Dictionary<string, string>();
            int advertisements = 0;
            Print("Scanning " + Format(seconds, "0.#") + " s for every advertiser (active scanning; Ctrl+C stops)...");

            void OnAdvertisement(BridgeAdvertisement advertisement)
            {
                string signature = Signature(advertisement);
                bool update;
                lock (printed)
                {
                    advertisements++;
                    if (printed.TryGetValue(advertisement.Address, out string? previous) && previous == signature)
                    {
                        return;
                    }

                    update = previous != null;
                    printed[advertisement.Address] = signature;
                }

                Print("  " + Stamp() + (update ? " ~ " : " + ") + Describe(advertisement));
            }

            client.AdvertisementReceived += OnAdvertisement;
            IDisposable scan = client.Scanner.StartScan(new BleScanFilter(null, null), _ => { });
            await WaitAsync(TimeSpan.FromSeconds(seconds)).ConfigureAwait(false);
            scan.Dispose();
            await Task.Delay(100).ConfigureAwait(false);
            client.AdvertisementReceived -= OnAdvertisement;
            lock (printed)
            {
                Print("Seen " + printed.Count + " advertiser(s) in " + advertisements + " advertisement(s) over " + Format(seconds, "0.#")
                    + " s ('~' = the same address again with new content, usually its scan response).");
            }

            return ExitOk;
        }

        private async Task<int> RideAsync(BridgeClient client)
        {
            string[] prefixes = options.NamePrefixes.Count > 0 ? options.NamePrefixes.ToArray() : new[] { "ZInfinity", "ZBike2.0" };
            Print("Scanning up to " + Format(options.ScanSeconds, "0.#") + " s for " + string.Join(" / ", prefixes) + " (FTMS 0x1826)...");
            var found = new TaskCompletionSource<BridgeAdvertisement>(TaskCreationOptions.RunContinuationsAsynchronously);

            void OnAdvertisement(BridgeAdvertisement advertisement)
            {
                string? name = advertisement.Name;
                if (name != null && prefixes.Any(prefix => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
                {
                    found.TrySetResult(advertisement);
                }
            }

            client.AdvertisementReceived += OnAdvertisement;
            IDisposable scan = client.Scanner.StartScan(new BleScanFilter(new[] { KnownUuids.FtmsService }, prefixes), _ => { });
            await Task.WhenAny(found.Task, WaitAsync(TimeSpan.FromSeconds(options.ScanSeconds))).ConfigureAwait(false);
            scan.Dispose();
            client.AdvertisementReceived -= OnAdvertisement;
            if (!found.Task.IsCompleted)
            {
                Print(stop.IsCancellationRequested ? "Cancelled." : "No " + string.Join(" / ", prefixes) + " found. Is the bike on and not connected to another app (the ZBike 2.0 takes one connection)?");
                return stop.IsCancellationRequested ? ExitCancelled : ExitNotFound;
            }

            BridgeAdvertisement bike = found.Task.Result;
            zbike20 = bike.Name != null && bike.Name.StartsWith("ZBike2.0", StringComparison.OrdinalIgnoreCase);
            Print("Found " + Describe(bike));
            Print("Connecting to " + bike.Name + " [" + bike.Address + "]...");
            var connectTime = Stopwatch.StartNew();
            BridgeGattClient gatt;
            try
            {
                gatt = (BridgeGattClient)await client.Connector.ConnectAsync(bike.Address, stop.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                Print("Cancelled.");
                return ExitCancelled;
            }
            catch (Exception exception)
            {
                Print("Connect failed: " + Describe(exception));
                return ExitConnectFailed;
            }

            var linkDown = new TaskCompletionSource<BleDisconnectReason>(TaskCreationOptions.RunContinuationsAsynchronously);
            gatt.Disconnected += reason =>
            {
                Print("Link down: " + reason + ".");
                linkDown.TrySetResult(reason);
            };
            Print("Connected in " + Format(connectTime.Elapsed.TotalSeconds, "0.00") + " s (MTU at connect " + gatt.Mtu + ", paired in Windows: " + (gatt.IsPairedInWindows ? "YES - remove it in Settings if GATT access fails" : "no") + ").");
            int exit = ExitOk;
            GattCharacteristic? controlPoint = null;
            FtmsSupportedRange? resistanceRange = null;
            double telemetrySeconds = options.Seconds ?? 30;
            try
            {
                int mtu = await gatt.RequestMtuAsync(185, stop.Token).ConfigureAwait(false);
                Print("MTU: asked 185; Windows negotiates it itself and reports " + mtu + (mtu < 103 ? " - too small for the 100-octet Power Diagram (needs 103)." : "."));
                GattServiceCollection services = await gatt.DiscoverAsync(stop.Token).ConfigureAwait(false);
                PrintServices(services);
                await PrintDeviceInformationAsync(gatt, services).ConfigureAwait(false);
                resistanceRange = await ReadRangeAsync(gatt, services, KnownUuids.FtmsSupportedResistanceLevelRange, "Supported Resistance Level Range", string.Empty).ConfigureAwait(false);
                await ReadRangeAsync(gatt, services, KnownUuids.FtmsSupportedPowerRange, "Supported Power Range", " W").ConfigureAwait(false);

                controlPoint = services.FindCharacteristic(KnownUuids.FtmsService, KnownUuids.FtmsControlPoint);
                GattCharacteristic? indoorBikeData = services.FindCharacteristic(KnownUuids.FtmsService, KnownUuids.FtmsIndoorBikeData);
                GattCharacteristic? information = services.FindCharacteristic(KnownUuids.ZycleService, KnownUuids.ZycleInformation);
                if (indoorBikeData == null)
                {
                    Print("No Indoor Bike Data (0x2AD2) in the FTMS service: not a bike this check understands.");
                    return ExitGattFailed;
                }

                var enabled = new List<string>();
                if (controlPoint != null)
                {
                    await gatt.SubscribeAsync(controlPoint, indicate: true, OnControlPoint, stop.Token).ConfigureAwait(false);
                    enabled.Add("control point 2ad9 (indications)");
                }

                await gatt.SubscribeAsync(indoorBikeData, indicate: false, OnIndoorBikeData, stop.Token).ConfigureAwait(false);
                enabled.Add("Indoor Bike Data 2ad2");
                if (information != null)
                {
                    await gatt.SubscribeAsync(information, indicate: false, OnZycleInformation, stop.Token).ConfigureAwait(false);
                    enabled.Add("Zycle Information db6d0001");
                }

                Print("Enabled: " + string.Join(", ", enabled) + ".");
                if (controlPoint != null)
                {
                    await WriteControlAsync(gatt, controlPoint, FtmsControlPointCodec.EncodeRequestControl(), "Request Control", stop.Token).ConfigureAwait(false);
                }
                else
                {
                    Print("No FTMS control point: telemetry only.");
                }

                Print("Telemetry for " + Format(telemetrySeconds, "0.#") + " s (Ctrl+C to stop early):");
                frames.Clear();
                await Task.WhenAny(WaitAsync(TimeSpan.FromSeconds(telemetrySeconds)), linkDown.Task).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                Print("Cancelled.");
                exit = ExitCancelled;
            }
            catch (Exception exception)
            {
                Print("GATT step failed: " + Describe(exception));
                exit = ExitGattFailed;
            }
            finally
            {
                if (gatt.IsConnected && controlPoint != null)
                {
                    // Release the brake: the firmware keeps the last target after a disconnect (public guide rule 10).
                    int level = Math.Max(0, resistanceRange?.Minimum ?? 0);
                    try
                    {
                        await WriteControlAsync(gatt, controlPoint, FtmsControlPointCodec.EncodeSetTargetResistanceLevel(level), "Set Target Resistance Level " + level, CancellationToken.None).ConfigureAwait(false);
                    }
                    catch (Exception exception)
                    {
                        Print("Releasing the brake failed: " + Describe(exception));
                    }
                }

                if (gatt.IsConnected)
                {
                    await gatt.DisconnectAsync().ConfigureAwait(false);
                    Print("Disconnected.");
                }

                PrintSummary(telemetrySeconds);
            }

            return exit;
        }

        private async Task WaitAsync(TimeSpan duration)
        {
            try
            {
                await Task.Delay(duration, stop.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Ctrl+C: the caller goes on with the clean-up.
            }
        }

        private async Task WriteControlAsync(BridgeGattClient gatt, GattCharacteristic controlPoint, byte[] frame, string label, CancellationToken cancellationToken)
        {
            var answer = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
            Volatile.Write(ref pendingIndication, answer);
            await gatt.WriteAsync(controlPoint, frame, withResponse: true, cancellationToken).ConfigureAwait(false);
            Task done = await Task.WhenAny(answer.Task, Task.Delay(IndicationWait, CancellationToken.None)).ConfigureAwait(false);
            if (done != answer.Task)
            {
                Interlocked.CompareExchange(ref pendingIndication, null, answer);
                Print(label + " (" + Hex(frame) + "): no indication within " + IndicationWait.TotalSeconds + " s.");
                return;
            }

            byte[] value = answer.Task.Result;
            Print(label + " (" + Hex(frame) + ") -> " + Hex(value)
                + (FtmsControlPointCodec.TryDecodeResponse(value, out FtmsControlPointResponse response) ? " (" + response + ")" : " (not a control point response)"));
        }

        private void OnControlPoint(byte[] value)
        {
            Count("2ad9");
            TaskCompletionSource<byte[]>? waiting = Interlocked.Exchange(ref pendingIndication, null);
            if (waiting != null)
            {
                waiting.TrySetResult(value);
                return;
            }

            Print(Stamp() + "  CP   " + Hex(value));
        }

        private void OnIndoorBikeData(byte[] value)
        {
            Count("2ad2");
            if (!FtmsIndoorBikeDataCodec.TryDecode(value, out IndoorBikeData data))
            {
                Print(Stamp() + "  IBD  undecodable (" + value.Length + " octets) [" + BridgeProtocol.ToHex(value) + "]");
                return;
            }

            var line = new StringBuilder();
            line.Append(Stamp()).Append("  IBD ");
            if (data.InstantaneousSpeedKmh.HasValue)
            {
                line.Append(' ').Append(Format(data.InstantaneousSpeedKmh.Value, "0.00")).Append(" km/h");
            }

            if (data.InstantaneousCadenceRpm.HasValue)
            {
                line.Append("  ").Append(Format(data.InstantaneousCadenceRpm.Value, "0.0")).Append(" rpm");
            }

            if (data.InstantaneousPowerW.HasValue)
            {
                line.Append("  ").Append(data.InstantaneousPowerW.Value.ToString(CultureInfo.InvariantCulture)).Append(" W");
            }

            if (data.ResistanceLevel.HasValue)
            {
                line.Append("  level ").Append(data.ResistanceLevel.Value.ToString(CultureInfo.InvariantCulture));
            }

            if (data.TotalDistanceM.HasValue)
            {
                line.Append("  ").Append(data.TotalDistanceM.Value.ToString(CultureInfo.InvariantCulture)).Append(" m");
            }

            if (data.ElapsedTimeS.HasValue)
            {
                line.Append("  ").Append(data.ElapsedTimeS.Value.ToString(CultureInfo.InvariantCulture)).Append(" s");
            }

            line.Append("  [").Append(BridgeProtocol.ToHex(value)).Append(']');
            Print(line.ToString());
            if (zbike20 && !speedNotePrinted)
            {
                speedNotePrinted = true;
                Print("        (ZBike 2.0: the speed field carries a tenth of the true speed)");
            }
        }

        private void OnZycleInformation(byte[] value)
        {
            Count("db6d0001");
            Print(Stamp() + "  ZINF " + (ZycleInformationCodec.TryDecode(value, out ZycleInformation information)
                ? information.ToString()
                : "undecodable (" + value.Length + " octets)") + "  [" + BridgeProtocol.ToHex(value) + "]");
        }

        private void PrintServices(GattServiceCollection services)
        {
            Print("Services (uncached discovery): " + services.Count);
            foreach (GattService service in services)
            {
                Print("  " + service.Uuid.ToShortString() + ": " + (service.Characteristics.Count == 0
                    ? "(no characteristics visible)"
                    : string.Join(" ", service.Characteristics.Select(characteristic => characteristic.Uuid.ToShortString() + "(" + Properties(characteristic.Properties) + ")"))));
            }
        }

        private static string Properties(GattCharacteristicProperties properties)
        {
            var names = new List<string>();
            if ((properties & GattCharacteristicProperties.Read) != 0)
            {
                names.Add("r");
            }

            if ((properties & GattCharacteristicProperties.Write) != 0)
            {
                names.Add("w");
            }

            if ((properties & GattCharacteristicProperties.WriteWithoutResponse) != 0)
            {
                names.Add("wnr");
            }

            if ((properties & GattCharacteristicProperties.Notify) != 0)
            {
                names.Add("n");
            }

            if ((properties & GattCharacteristicProperties.Indicate) != 0)
            {
                names.Add("i");
            }

            return string.Join(",", names);
        }

        private async Task PrintDeviceInformationAsync(BridgeGattClient gatt, GattServiceCollection services)
        {
            var parts = new List<string>();
            foreach ((BleUuid uuid, string label) in new[]
            {
                (KnownUuids.ModelNumber, "model"),
                (KnownUuids.FirmwareRevision, "firmware"),
                (KnownUuids.SerialNumber, "serial"),
                (KnownUuids.HardwareRevision, "hardware"),
            })
            {
                GattCharacteristic? characteristic = services.FindCharacteristic(KnownUuids.DeviceInformationService, uuid);
                if (characteristic == null)
                {
                    continue;
                }

                try
                {
                    byte[] value = await gatt.ReadAsync(characteristic, stop.Token).ConfigureAwait(false);
                    parts.Add(label + " \"" + DisStringCodec.Decode(value) + "\"");
                }
                catch (BridgeException exception)
                {
                    parts.Add(label + " unreadable (" + exception.Code + ")");
                }
            }

            Print("Device Information: " + (parts.Count == 0 ? "none" : string.Join(", ", parts)) + ".");
        }

        private async Task<FtmsSupportedRange?> ReadRangeAsync(BridgeGattClient gatt, GattServiceCollection services, BleUuid uuid, string name, string unit)
        {
            GattCharacteristic? characteristic = services.FindCharacteristic(KnownUuids.FtmsService, uuid);
            if (characteristic == null)
            {
                Print(name + ": absent.");
                return null;
            }

            byte[] value = await gatt.ReadAsync(characteristic, stop.Token).ConfigureAwait(false);
            if (!FtmsSupportedRangeCodec.TryDecode(value, out FtmsSupportedRange range))
            {
                Print(name + ": " + Hex(value) + " (not a range).");
                return null;
            }

            Print(name + ": " + range.Minimum + "-" + range.Maximum + unit + ", step " + range.Increment + " [" + Hex(value) + "].");
            return range;
        }

        private void PrintSummary(double plannedSeconds)
        {
            if (frames.IsEmpty)
            {
                Print("No telemetry frames received.");
                return;
            }

            Print("Frames: " + string.Join(", ", frames.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair =>
                pair.Key + " " + pair.Value + " (" + Format(pair.Value / plannedSeconds, "0.0") + " Hz over " + Format(plannedSeconds, "0") + " s)")) + ".");
        }

        private void Count(string key)
        {
            frames.AddOrUpdate(key, 1, (_, count) => count + 1);
        }

        private string Stamp()
        {
            return "+" + Format(elapsed.Elapsed.TotalSeconds, "0.000") + " s";
        }

        private string Describe(Exception exception)
        {
            while (exception is AggregateException aggregate && aggregate.InnerExceptions.Count == 1)
            {
                exception = aggregate.InnerExceptions[0];
            }

            if (exception is BridgeException bridge)
            {
                return bridge.Code + ": " + bridge.Message + (bridge.IsAccessDenied ? " (see Settings > Bluetooth & devices)" : string.Empty);
            }

            return exception.GetType().Name + ": " + exception.Message;
        }

        private void Print(string line)
        {
            lock (printGate)
            {
                Console.Out.WriteLine(line);
            }
        }

        private void OnCancelKeyPress(object? sender, ConsoleCancelEventArgs args)
        {
            if (stop.IsCancellationRequested)
            {
                // Second Ctrl+C: exit at once.
                return;
            }

            args.Cancel = true;
            Print("Stopping (releasing the brake and disconnecting; Ctrl+C again to quit at once)...");
            stop.Cancel();
        }
    }
}
