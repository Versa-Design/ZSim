using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ZSim.BleBridge.Host;
using ZSim.Core.Devices;
using ZSim.Core.Devices.Ble;
using ZSim.Core.Devices.Bridge;
using ZSim.Core.Devices.ZBike;

namespace ZSim.BleBridge.ConsoleMode
{
    /// <summary>
    /// <c>--console --reconnect</c>: the power-cycle check ("reconnect ≤ 2 s after it re-advertises") through
    /// the app's own <see cref="ZBikeDeviceController"/> (configuration sequence, reconnect policy) over the bridge, with
    /// a ride marked active so reconnection never gives up. A second raw scan timestamps the bike's first advertisement
    /// after each drop. Prints, per drop: re-advertised, Ready again and first telemetry, relative to the drop.
    /// </summary>
    internal sealed class ReconnectCheck
    {
        private static readonly string[] DefaultPrefixes = { "ZInfinity", "ZBike2.0", "Zycle ZPro" };

        private readonly BridgeClient client;
        private readonly SingleThreadDispatcher dispatcher;
        private readonly BridgeOptions options;
        private readonly Action<string> print;
        private readonly CancellationToken stop;
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly List<Drop> drops = new List<Drop>();
        private readonly object gate = new object();
        private ZBikeDeviceController? bike;
        private string? address;
        private Drop? open;
        private ConnectionState last = ConnectionState.Idle;
        private double lastTelemetryPrint = -10;

        public ReconnectCheck(BridgeClient client, SingleThreadDispatcher dispatcher, BridgeOptions options, Action<string> print, CancellationToken stop)
        {
            this.client = client;
            this.dispatcher = dispatcher;
            this.options = options;
            this.print = print;
            this.stop = stop;
        }

        private double Now => clock.Elapsed.TotalSeconds;

        private static string F(double value)
        {
            return value.ToString("0.00", CultureInfo.InvariantCulture);
        }

        public async Task<int> RunAsync()
        {
            string[] prefixes = options.NamePrefixes.Count > 0 ? options.NamePrefixes.ToArray() : DefaultPrefixes;
            double seconds = options.Seconds ?? 300;
            var found = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var controller = new ZBikeDeviceController(client.Connector, client.Scanner, dispatcher, new StopwatchClock());
            bike = controller;
            controller.Diagnostic += message => print(Stamp() + "  controller: " + message);
            controller.StateChanged += OnState;
            controller.TelemetryReceived += OnTelemetry;
            controller.GearChanged += gear => print(Stamp() + "  gear " + (gear.TableIndex.HasValue ? (gear.TableIndex.Value + 1).ToString(CultureInfo.InvariantCulture) : "?") + " (" + gear.Source + ")");
            controller.BikeDiscovered += (advertisement, model) =>
            {
                string? name = advertisement.LocalName;
                if (address != null || name == null || !prefixes.Any(prefix => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
                {
                    return;
                }

                address = advertisement.PlatformId;
                print(Stamp() + "  found " + name + " [" + address + "] " + model + ", " + advertisement.Rssi.ToString(CultureInfo.InvariantCulture) + " dBm");
                controller.StopScan();
                controller.IsRideActive = true;
                controller.Connect(address, name);
                found.TrySetResult(true);
            };

            using var ticker = new Timer(_ => dispatcher.Post(controller.Tick), null, 20, 20);
            print("Scanning for " + string.Join(" / ", prefixes) + "...");
            dispatcher.Post(controller.StartScan);
            await Task.WhenAny(found.Task, Task.Delay(TimeSpan.FromSeconds(options.ScanSeconds), stop)).ConfigureAwait(false);
            if (!found.Task.IsCompleted)
            {
                print("No matching bike advertised.");
                return ConsoleSession.ExitNotFound;
            }

            client.AdvertisementReceived += OnAdvertisement;
            IDisposable rawScan = client.Scanner.StartScan(new BleScanFilter(new[] { KnownUuids.FtmsService }, prefixes), _ => { });
            print("Checking for " + F(seconds) + " s. Once it says Ready and telemetry flows, switch the bike off (unplug it), wait, switch it on again; repeat as often as you like. Ctrl+C ends.");
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(seconds), stop).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }

            rawScan.Dispose();
            client.AdvertisementReceived -= OnAdvertisement;
            var released = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            dispatcher.Post(async () =>
            {
                try
                {
                    if (controller.State == ConnectionState.Ready)
                    {
                        await controller.ReleaseBrakeAsync().ConfigureAwait(false);
                    }

                    await controller.DisconnectAsync().ConfigureAwait(false);
                }
                catch (Exception exception)
                {
                    print("  release/disconnect: " + exception.Message);
                }

                released.TrySetResult(true);
            });
            await Task.WhenAny(released.Task, Task.Delay(TimeSpan.FromSeconds(8))).ConfigureAwait(false);
            Report();
            return ConsoleSession.ExitOk;
        }

        private string Stamp()
        {
            return "+" + Now.ToString("0.000", CultureInfo.InvariantCulture) + " s";
        }

        private void OnState(ConnectionState state)
        {
            ZBikeDeviceController controller = bike!;
            double now = Now;
            string extra = state == ConnectionState.Lost && controller.NextReconnectAt.HasValue ? " (attempt " + controller.ReconnectAttempt + ")" : string.Empty;
            print(Stamp() + "  state " + last + " -> " + state + extra);
            lock (gate)
            {
                if (last == ConnectionState.Ready && state == ConnectionState.Lost)
                {
                    open = new Drop { LostAt = now };
                    drops.Add(open);
                }
                else if (state == ConnectionState.Ready && open != null && open.ReadyAt == null)
                {
                    open.ReadyAt = now;
                }
            }

            if (state == ConnectionState.Ready)
            {
                BikeCapabilities? caps = controller.Capabilities;
                print("  ready: " + controller.Model + ", firmware " + controller.DeviceInformation?.FirmwareRevisionText + ", " + (caps == null ? "no capabilities" : caps.Generation + ", race mode " + (controller.IsRaceModeActive ? "on" : "off"))
                    + ", control " + controller.RequestControlResult + ", period " + controller.NominalTelemetryPeriod.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s");
            }

            last = state;
        }

        private void OnTelemetry(BikeTelemetry sample)
        {
            double now = Now;
            lock (gate)
            {
                if (open != null && open.ReadyAt != null && open.TelemetryAt == null)
                {
                    open.TelemetryAt = now;
                    Drop drop = open;
                    open = null;
                    print(Stamp() + "  RECONNECTED: re-advertised " + Rel(drop.AdvertisedAt, drop) + ", Ready " + Rel(drop.ReadyAt, drop) + ", telemetry " + Rel(drop.TelemetryAt, drop)
                        + " after the drop; Ready " + (drop.AdvertisedAt.HasValue ? F(drop.ReadyAt!.Value - drop.AdvertisedAt.Value) + " s after re-advertising" : "(no advertisement seen)"));
                }
            }

            if (now - lastTelemetryPrint >= 2)
            {
                lastTelemetryPrint = now;
                print(Stamp() + "  " + (sample.Data.InstantaneousPowerW ?? 0) + " W  " + (sample.Data.InstantaneousCadenceRpm ?? 0).ToString("0", CultureInfo.InvariantCulture) + " rpm  "
                    + (sample.SpeedKmh ?? 0).ToString("0.0", CultureInfo.InvariantCulture) + " km/h  level " + sample.Data.ResistanceLevel);
            }
        }

        private static string Rel(double? at, Drop drop)
        {
            return at.HasValue ? "+" + F(at.Value - drop.LostAt) + " s" : "-";
        }

        private void OnAdvertisement(BridgeAdvertisement advertisement)
        {
            if (advertisement.Address != address)
            {
                return;
            }

            lock (gate)
            {
                if (open != null && open.AdvertisedAt == null)
                {
                    open.AdvertisedAt = Now;
                    print(Stamp() + "  bike advertising again (" + F(open.AdvertisedAt.Value - open.LostAt) + " s after the drop)");
                }
            }
        }

        private void Report()
        {
            lock (gate)
            {
                print("Drops: " + drops.Count);
                int i = 0;
                foreach (Drop drop in drops)
                {
                    i++;
                    string afterAdvert = drop.AdvertisedAt.HasValue && drop.ReadyAt.HasValue ? F(drop.ReadyAt.Value - drop.AdvertisedAt.Value) + " s" : "-";
                    print("  " + i + ": re-advertised " + Rel(drop.AdvertisedAt, drop) + ", Ready " + Rel(drop.ReadyAt, drop) + ", telemetry " + Rel(drop.TelemetryAt, drop)
                        + "; advert -> Ready " + afterAdvert + " (target <= 2 s)");
                }
            }
        }

        private sealed class Drop
        {
            public double LostAt;
            public double? AdvertisedAt;
            public double? ReadyAt;
            public double? TelemetryAt;
        }
    }
}
