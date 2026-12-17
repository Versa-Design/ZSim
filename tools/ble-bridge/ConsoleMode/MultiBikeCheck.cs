using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ZSim.BleBridge.Host;
using ZSim.Core.Devices.Ble;
using ZSim.Core.Devices.Bridge;
using ZSim.Core.Protocol.Dis;
using ZSim.Core.Protocol.Ftms;
using ZSim.Core.Ride;

namespace ZSim.BleBridge.ConsoleMode
{
    /// <summary>
    /// <c>--console --multi &lt;n&gt;</c>: the measurement behind local split screen. Scans for up to <c>n</c>
    /// trainers, connects to all of them at the same time, takes control of each, and for the given seconds receives
    /// their telemetry while writing simulation parameters to every one every two seconds, as a ride with that many
    /// riders would. Reports per bike the connect time, the frame rate, the longest silence and the control-point
    /// round trip. Releases every brake and disconnects at the end.
    /// </summary>
    internal sealed class MultiBikeCheck
    {
        private static readonly string[] DefaultPrefixes = { "ZInfinity", "ZBike2.0", "Zycle ZPro" };
        private static readonly TimeSpan IndicationWait = TimeSpan.FromSeconds(2);

        private readonly BridgeClient client;
        private readonly BridgeOptions options;
        private readonly Action<string> print;
        private readonly CancellationToken stop;
        private readonly Stopwatch clock = Stopwatch.StartNew();

        public MultiBikeCheck(BridgeClient client, BridgeOptions options, Action<string> print, CancellationToken stop)
        {
            this.client = client;
            this.options = options;
            this.print = print;
            this.stop = stop;
        }

        public async Task<int> RunAsync()
        {
            int wanted = options.Multi;
            string[] prefixes = options.NamePrefixes.Count > 0 ? options.NamePrefixes.ToArray() : DefaultPrefixes;
            double scanSeconds = Math.Min(options.ScanSeconds, 20);
            print("Scanning up to " + Format(scanSeconds, "0.#") + " s for " + wanted + " trainer(s): " + string.Join(" / ", prefixes) + " (FTMS 0x1826)...");
            var found = new Dictionary<string, BridgeAdvertisement>();
            var enough = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            void OnAdvertisement(BridgeAdvertisement advertisement)
            {
                string? name = advertisement.Name;
                if (name == null || !prefixes.Any(prefix => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
                {
                    return;
                }

                lock (found)
                {
                    if (found.ContainsKey(advertisement.Address) || found.Count >= wanted)
                    {
                        return;
                    }

                    found[advertisement.Address] = advertisement;
                    print("  found " + name + " [" + advertisement.Address + "] " + advertisement.Rssi.ToString(CultureInfo.InvariantCulture) + " dBm");
                    if (found.Count >= wanted)
                    {
                        enough.TrySetResult(true);
                    }
                }
            }

            client.AdvertisementReceived += OnAdvertisement;
            IDisposable scan = client.Scanner.StartScan(new BleScanFilter(new[] { KnownUuids.FtmsService }, prefixes), _ => { });
            await Task.WhenAny(enough.Task, Delay(TimeSpan.FromSeconds(scanSeconds))).ConfigureAwait(false);
            scan.Dispose();
            client.AdvertisementReceived -= OnAdvertisement;
            List<Bike> bikes;
            lock (found)
            {
                bikes = found.Values.Select((advertisement, index) => new Bike(index + 1, advertisement)).ToList();
            }

            if (bikes.Count == 0)
            {
                print("No trainer found.");
                return ConsoleSession.ExitNotFound;
            }

            print("Connecting to " + bikes.Count + " trainer(s) at the same time...");
            await Task.WhenAll(bikes.Select(ConnectAsync)).ConfigureAwait(false);
            List<Bike> up = bikes.Where(bike => bike.Ready).ToList();
            print(up.Count + " of " + bikes.Count + " connected and configured.");

            double seconds = options.Seconds ?? 60;
            if (up.Count > 0 && !stop.IsCancellationRequested)
            {
                print("Telemetry from " + up.Count + " trainer(s) for " + Format(seconds, "0") + " s, writing simulation parameters to each every 2 s (Ctrl+C stops):");
                foreach (Bike bike in up)
                {
                    bike.StartCounting(clock.Elapsed.TotalSeconds);
                }

                var measured = Stopwatch.StartNew();
                int round = 0;
                while (measured.Elapsed.TotalSeconds < seconds && !stop.IsCancellationRequested)
                {
                    await Delay(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
                    round++;
                    // A gentle ripple around flat so the brakes get a different target every time, as in a ride.
                    double grade = (round % 4) * 0.5;
                    await Task.WhenAll(up.Where(bike => bike.Gatt != null && bike.Gatt.IsConnected).Select(bike => WriteSimulationAsync(bike, grade))).ConfigureAwait(false);
                    if (round % 5 == 0)
                    {
                        print("  +" + Format(measured.Elapsed.TotalSeconds, "0") + " s  " + string.Join("   ", up.Select(bike => bike.Live())));
                    }
                }

                double took = measured.Elapsed.TotalSeconds;
                foreach (Bike bike in up)
                {
                    bike.StopCounting(clock.Elapsed.TotalSeconds, took);
                }
            }

            foreach (Bike bike in bikes)
            {
                await ReleaseAsync(bike).ConfigureAwait(false);
            }

            print(string.Empty);
            print("Result (" + up.Count + " of " + wanted + " wanted):");
            foreach (Bike bike in bikes)
            {
                print("  " + bike.Summary());
            }

            bool allGood = up.Count == wanted && up.All(bike => bike.Healthy);
            print(allGood ? "PASS: every trainer stayed connected, sent telemetry throughout and answered every control write." : "CHECK: see the lines above.");
            return up.Count == 0 ? ConsoleSession.ExitConnectFailed : ConsoleSession.ExitOk;
        }

        private static string Format(double value, string format)
        {
            return value.ToString(format, CultureInfo.InvariantCulture);
        }

        private async Task Delay(TimeSpan duration)
        {
            try
            {
                await Task.Delay(duration, stop).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Ctrl+C: the caller goes on with the clean-up.
            }
        }

        private async Task ConnectAsync(Bike bike)
        {
            var time = Stopwatch.StartNew();
            try
            {
                var gatt = (BridgeGattClient)await client.Connector.ConnectAsync(bike.Advertisement.Address, stop).ConfigureAwait(false);
                bike.Gatt = gatt;
                bike.ConnectSeconds = time.Elapsed.TotalSeconds;
                gatt.Disconnected += reason =>
                {
                    bike.Drops++;
                    print("  #" + bike.Index + " link down: " + reason + ".");
                };
                bike.Mtu = await gatt.RequestMtuAsync(185, stop).ConfigureAwait(false);
                GattServiceCollection services = await gatt.DiscoverAsync(stop).ConfigureAwait(false);
                bike.Serial = await ReadTextAsync(gatt, services, KnownUuids.SerialNumber).ConfigureAwait(false);
                bike.Firmware = await ReadTextAsync(gatt, services, KnownUuids.FirmwareRevision).ConfigureAwait(false);
                bike.Model = await ReadTextAsync(gatt, services, KnownUuids.ModelNumber).ConfigureAwait(false);
                GattCharacteristic? range = services.FindCharacteristic(KnownUuids.FtmsService, KnownUuids.FtmsSupportedResistanceLevelRange);
                if (range != null && FtmsSupportedRangeCodec.TryDecode(await gatt.ReadAsync(range, stop).ConfigureAwait(false), out FtmsSupportedRange decoded))
                {
                    bike.ResistanceRange = decoded;
                }

                bike.ControlPoint = services.FindCharacteristic(KnownUuids.FtmsService, KnownUuids.FtmsControlPoint);
                GattCharacteristic? indoorBikeData = services.FindCharacteristic(KnownUuids.FtmsService, KnownUuids.FtmsIndoorBikeData);
                GattCharacteristic? information = services.FindCharacteristic(KnownUuids.ZycleService, KnownUuids.ZycleInformation);
                if (indoorBikeData == null)
                {
                    bike.Error = "no Indoor Bike Data";
                    return;
                }

                if (bike.ControlPoint != null)
                {
                    await gatt.SubscribeAsync(bike.ControlPoint, indicate: true, bike.OnControlPoint, stop).ConfigureAwait(false);
                }

                await gatt.SubscribeAsync(indoorBikeData, indicate: false, value => bike.OnIndoorBikeData(value, clock.Elapsed.TotalSeconds), stop).ConfigureAwait(false);
                if (information != null)
                {
                    await gatt.SubscribeAsync(information, indicate: false, _ => Interlocked.Increment(ref bike.InformationFrames), stop).ConfigureAwait(false);
                }

                if (bike.ControlPoint != null)
                {
                    FtmsControlPointResponse? answer = await WriteAsync(bike, FtmsControlPointCodec.EncodeRequestControl(), stop).ConfigureAwait(false);
                    bike.Control = answer.HasValue ? answer.Value.ToString() : "no answer";
                }

                bike.ConfigureSeconds = time.Elapsed.TotalSeconds;
                bike.Ready = true;
                print("  #" + bike.Index + " " + bike.Advertisement.Name + " [" + bike.Advertisement.Address + "] ready in " + Format(bike.ConfigureSeconds, "0.00") + " s (link " + Format(bike.ConnectSeconds, "0.00")
                    + " s): serial " + bike.Serial + ", firmware " + bike.Firmware + ", control: " + bike.Control + ".");
            }
            catch (Exception exception)
            {
                bike.Error = exception is BridgeException bridge ? bridge.Code + ": " + bridge.Message : exception.GetType().Name + ": " + exception.Message;
                print("  #" + bike.Index + " " + bike.Advertisement.Name + " [" + bike.Advertisement.Address + "] failed after " + Format(time.Elapsed.TotalSeconds, "0.00") + " s: " + bike.Error);
            }
        }

        private async Task<string> ReadTextAsync(BridgeGattClient gatt, GattServiceCollection services, BleUuid uuid)
        {
            GattCharacteristic? characteristic = services.FindCharacteristic(KnownUuids.DeviceInformationService, uuid);
            if (characteristic == null)
            {
                return "-";
            }

            try
            {
                return DisStringCodec.Decode(await gatt.ReadAsync(characteristic, stop).ConfigureAwait(false));
            }
            catch (BridgeException)
            {
                return "?";
            }
        }

        private async Task WriteSimulationAsync(Bike bike, double gradePercent)
        {
            if (bike.ControlPoint == null)
            {
                return;
            }

            try
            {
                var time = Stopwatch.StartNew();
                byte[] frame = FtmsControlPointCodec.EncodeSetIndoorBikeSimulation(new IndoorBikeSimulationParameters(0.0, gradePercent, 0.004, 0.51));
                FtmsControlPointResponse? answer = await WriteAsync(bike, frame, stop).ConfigureAwait(false);
                bike.Writes++;
                if (!answer.HasValue)
                {
                    bike.WriteTimeouts++;
                    return;
                }

                double ms = time.Elapsed.TotalMilliseconds;
                bike.WriteMsTotal += ms;
                bike.WriteMsMax = Math.Max(bike.WriteMsMax, ms);
                if (answer.Value.Result != FtmsResultCode.Success)
                {
                    bike.WriteRefusals++;
                    bike.LastRefusal = answer.Value.ToString();
                }
            }
            catch (OperationCanceledException)
            {
                // Stopping.
            }
            catch (Exception exception)
            {
                bike.Writes++;
                bike.WriteErrors++;
                bike.Error = exception.Message;
            }
        }

        private async Task<FtmsControlPointResponse?> WriteAsync(Bike bike, byte[] frame, CancellationToken cancellationToken)
        {
            var answer = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
            Volatile.Write(ref bike.Pending, answer);
            await bike.Gatt!.WriteAsync(bike.ControlPoint!, frame, withResponse: true, cancellationToken).ConfigureAwait(false);
            Task done = await Task.WhenAny(answer.Task, Task.Delay(IndicationWait, CancellationToken.None)).ConfigureAwait(false);
            if (done != answer.Task)
            {
                Interlocked.CompareExchange(ref bike.Pending, null, answer);
                return null;
            }

            return FtmsControlPointCodec.TryDecodeResponse(answer.Task.Result, out FtmsControlPointResponse response) ? response : (FtmsControlPointResponse?)null;
        }

        private async Task ReleaseAsync(Bike bike)
        {
            BridgeGattClient? gatt = bike.Gatt;
            if (gatt == null || !gatt.IsConnected)
            {
                return;
            }

            try
            {
                if (bike.ControlPoint != null)
                {
                    // The firmware keeps the last target after a disconnect (public guide rule 10): leave the brake free.
                    int level = Math.Max(0, bike.ResistanceRange?.Minimum ?? 0);
                    await WriteAsync(bike, FtmsControlPointCodec.EncodeSetTargetResistanceLevel(level), CancellationToken.None).ConfigureAwait(false);
                }
            }
            catch (Exception exception)
            {
                print("  #" + bike.Index + " releasing the brake failed: " + exception.Message);
            }

            bike.Closing = true;
            await gatt.DisconnectAsync().ConfigureAwait(false);
        }

        private sealed class Bike
        {
            public readonly int Index;
            public readonly BridgeAdvertisement Advertisement;
            public BridgeGattClient? Gatt;
            public GattCharacteristic? ControlPoint;
            public FtmsSupportedRange? ResistanceRange;
            public TaskCompletionSource<byte[]>? Pending;
            public bool Ready;
            public bool Closing;
            public string? Error;
            public string Serial = "-";
            public string Firmware = "-";
            public string Model = "-";
            public string Control = "none";
            public int Mtu;
            public double ConnectSeconds;
            public double ConfigureSeconds;
            public int Drops;
            public int InformationFrames;
            public int Writes;
            public int WriteTimeouts;
            public int WriteRefusals;
            public int WriteErrors;
            public string? LastRefusal;
            public double WriteMsTotal;
            public double WriteMsMax;

            private readonly object gate = new object();
            private bool counting;
            private int frames;
            private int undecodable;
            private double lastFrameAt;
            private TelemetryGapStats gaps = new TelemetryGapStats();
            private double longestGap;
            private double measuredSeconds;
            private int lastPowerW;
            private double lastCadenceRpm;

            public Bike(int index, BridgeAdvertisement advertisement)
            {
                Index = index;
                Advertisement = advertisement;
            }

            public bool Healthy
            {
                get
                {
                    int drops = Closing ? Drops - 1 : Drops;
                    return Ready && drops <= 0 && frames > 0 && longestGap < 3.0 && WriteTimeouts == 0 && WriteErrors == 0;
                }
            }

            public void StartCounting(double now)
            {
                lock (gate)
                {
                    counting = true;
                    frames = 0;
                    gaps = new TelemetryGapStats();
                    longestGap = 0;
                    lastFrameAt = now;
                }
            }

            public void StopCounting(double now, double seconds)
            {
                lock (gate)
                {
                    counting = false;
                    longestGap = Math.Max(longestGap, now - lastFrameAt);
                    measuredSeconds = seconds;
                }
            }

            public void OnControlPoint(byte[] value)
            {
                Interlocked.Exchange(ref Pending, null)?.TrySetResult(value);
            }

            public void OnIndoorBikeData(byte[] value, double now)
            {
                lock (gate)
                {
                    if (FtmsIndoorBikeDataCodec.TryDecode(value, out IndoorBikeData data))
                    {
                        lastPowerW = data.InstantaneousPowerW ?? lastPowerW;
                        lastCadenceRpm = data.InstantaneousCadenceRpm ?? lastCadenceRpm;
                    }
                    else
                    {
                        undecodable++;
                    }

                    if (!counting)
                    {
                        return;
                    }

                    frames++;
                    gaps.OnSample((long)(now * 1000.0));
                    longestGap = Math.Max(longestGap, now - lastFrameAt);
                    lastFrameAt = now;
                }
            }

            /// <summary>The Indoor Bike Data gaps by bucket, e.g. " &lt;=250:290 &lt;=500:3 ... &gt;3000:0".</summary>
            private string Histogram()
            {
                lock (gate)
                {
                    var text = new System.Text.StringBuilder();
                    int[] bounds = TelemetryGapStats.BucketUpperMs;
                    for (int i = 0; i <= bounds.Length; i++)
                    {
                        text.Append(i < bounds.Length ? " <=" + bounds[i].ToString(CultureInfo.InvariantCulture) : " >" + bounds[bounds.Length - 1].ToString(CultureInfo.InvariantCulture))
                            .Append(':').Append(gaps.Bucket(i).ToString(CultureInfo.InvariantCulture));
                    }

                    return text.ToString();
                }
            }

            public string Live()
            {
                lock (gate)
                {
                    return "#" + Index + " " + lastPowerW.ToString(CultureInfo.InvariantCulture) + " W " + Format(lastCadenceRpm, "0") + " rpm (" + frames.ToString(CultureInfo.InvariantCulture) + " frames)";
                }
            }

            public string Summary()
            {
                string head = "#" + Index + " " + Advertisement.Name + " [" + Advertisement.Address + "] serial " + Serial + " fw " + Firmware + " model " + Model + ": ";
                if (!Ready)
                {
                    return head + "NOT READY (" + (Error ?? "cancelled") + ")";
                }

                int drops = Closing ? Math.Max(0, Drops - 1) : Drops;
                double hz = measuredSeconds > 0 ? frames / measuredSeconds : 0;
                int answered = Writes - WriteTimeouts - WriteErrors;
                return head + "ready in " + Format(ConfigureSeconds, "0.00") + " s, MTU " + Mtu.ToString(CultureInfo.InvariantCulture)
                    + ", control " + Control
                    + ", telemetry " + frames.ToString(CultureInfo.InvariantCulture) + " frames (" + Format(hz, "0.00") + " Hz, longest silence " + Format(longestGap, "0.00") + " s"
                    + (undecodable > 0 ? ", " + undecodable.ToString(CultureInfo.InvariantCulture) + " undecodable" : string.Empty) + ")"
                    + ", Zycle info " + InformationFrames.ToString(CultureInfo.InvariantCulture)
                    + ", control writes " + answered.ToString(CultureInfo.InvariantCulture) + "/" + Writes.ToString(CultureInfo.InvariantCulture) + " answered"
                    + (answered > 0 ? " (mean " + Format(WriteMsTotal / answered, "0") + " ms, max " + Format(WriteMsMax, "0") + " ms)" : string.Empty)
                    + (WriteRefusals > 0 ? ", " + WriteRefusals.ToString(CultureInfo.InvariantCulture) + " refused (" + LastRefusal + ")" : string.Empty)
                    + ", link drops " + drops.ToString(CultureInfo.InvariantCulture)
                    + ", gaps" + Histogram()
                    + (Error != null ? ", last error: " + Error : string.Empty);
            }
        }
    }
}
