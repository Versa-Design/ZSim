#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ZSim.Core.Devices;
using ZSim.Core.Devices.Android;
using ZSim.Core.Devices.Ble;
using ZSim.Core.Tests.Devices.Fakes;

namespace ZSim.Core.Tests.Devices.Android
{
    /// <summary>A plugin call that starts a GATT operation, as the scripted plugin recorded it.</summary>
    public sealed class AndroidOperationCall
    {
        public AndroidOperationCall(string kind, int connection, int operation, string? service = null, string? characteristic = null, int number = 0, string? hex = null, bool flag = false)
        {
            Kind = kind;
            Connection = connection;
            Operation = operation;
            Service = service;
            Characteristic = characteristic;
            Number = number;
            Hex = hex;
            Flag = flag;
        }

        /// <summary>"mtu", "discover", "notify", "read" or "write".</summary>
        public string Kind { get; }

        public int Connection { get; }

        public int Operation { get; }

        public string? Service { get; }

        public string? Characteristic { get; }

        /// <summary>mtu: the MTU; notify: the CCCD mode.</summary>
        public int Number { get; }

        public string? Hex { get; }

        /// <summary>write: with response; discover: refresh the cache.</summary>
        public bool Flag { get; }
    }

    /// <summary>A connect call recorded by the scripted plugin.</summary>
    public sealed class AndroidConnectCall
    {
        public AndroidConnectCall(int connection, string address, int timeoutMs, int retries, int retryDelayMs)
        {
            Connection = connection;
            Address = address;
            TimeoutMs = timeoutMs;
            Retries = retries;
            RetryDelayMs = retryDelayMs;
        }

        public int Connection { get; }

        public string Address { get; }

        public int TimeoutMs { get; }

        public int Retries { get; }

        public int RetryDelayMs { get; }
    }

    /// <summary>A scan start recorded by the scripted plugin, with the time it was made.</summary>
    public sealed class AndroidScanCall
    {
        public AndroidScanCall(string[] serviceUuids, string[] names, int mode, TimeSpan at)
        {
            ServiceUuids = serviceUuids;
            Names = names;
            Mode = mode;
            At = at;
        }

        public string[] ServiceUuids { get; }

        public string[] Names { get; }

        public int Mode { get; }

        public TimeSpan At { get; }
    }

    /// <summary>
    /// The Java plugin played by the test: every call is recorded and answered with <see cref="NextResult"/> (then Ok);
    /// the test writes the plugin's event lines with <see cref="Emit"/>, synchronously, as the plugin thread would.
    /// </summary>
    public sealed class ScriptedAndroidPlugin : IAndroidBlePlugin
    {
        private readonly IClock clock;
        private Action<string>? sink;
        private int? nextResult;

        public ScriptedAndroidPlugin(IClock clock)
        {
            this.clock = clock;
        }

        public string? InitializeFailure { get; set; }

        public int AdapterState { get; set; } = (int)AndroidAdapterState.On;

        public int SdkInt { get; set; } = 34;

        public bool LocationEnabled { get; set; } = true;

        public int InitializeCount { get; private set; }

        public (int Operation, int Discovery, int Disconnect) Timeouts { get; private set; }

        public bool IsShutdown { get; private set; }

        public List<AndroidScanCall> ScanStarts { get; } = new List<AndroidScanCall>();

        public int ScanStops { get; private set; }

        public List<AndroidConnectCall> Connects { get; } = new List<AndroidConnectCall>();

        public List<AndroidOperationCall> Operations { get; } = new List<AndroidOperationCall>();

        public List<int> Disconnects { get; } = new List<int>();

        /// <summary>The result of the next call that returns one (then Ok again).</summary>
        public int NextResult
        {
            set { nextResult = value; }
        }

        public AndroidOperationCall LastOperation
        {
            get { return Operations.Last(); }
        }

        public void Emit(string line)
        {
            sink?.Invoke(line);
        }

        public void EmitConnected(int connection, int bondState = AndroidBleProtocol.BondNone, int attempts = 1)
        {
            Emit(AndroidBleEvent.FormatConnected(connection, bondState, attempts));
        }

        public void EmitDisconnected(int connection, int status, bool requested = false, bool wasConnected = true)
        {
            Emit(AndroidBleEvent.FormatDisconnected(connection, status, requested, wasConnected));
        }

        /// <summary>Answers <paramref name="call"/> with a "done" line.</summary>
        public void EmitDone(AndroidOperationCall call, int status = AndroidBleProtocol.GattSuccess, int value = 0, string? text = null)
        {
            Emit(AndroidBleEvent.FormatDone(call.Connection, call.Operation, status, value, text));
        }

        public string? Initialize(Action<string> onEvent, int operationTimeoutMs, int discoveryTimeoutMs, int disconnectTimeoutMs)
        {
            InitializeCount++;
            sink = onEvent;
            Timeouts = (operationTimeoutMs, discoveryTimeoutMs, disconnectTimeoutMs);
            return InitializeFailure;
        }

        public void Shutdown()
        {
            IsShutdown = true;
            sink = null;
        }

        public int GetAdapterState()
        {
            return AdapterState;
        }

        public bool IsLocationEnabled()
        {
            return LocationEnabled;
        }

        public int GetSdkInt()
        {
            return SdkInt;
        }

        public int GetBondState(string address)
        {
            return AndroidBleProtocol.BondNone;
        }

        public int StartScan(string[] serviceUuids, string[] names, int scanMode)
        {
            ScanStarts.Add(new AndroidScanCall(serviceUuids, names, scanMode, clock.Now));
            return Result();
        }

        public void StopScan()
        {
            ScanStops++;
        }

        public int Connect(int connection, string address, int timeoutMs, int retries, int retryDelayMs)
        {
            Connects.Add(new AndroidConnectCall(connection, address, timeoutMs, retries, retryDelayMs));
            return Result();
        }

        public int RequestMtu(int connection, int operation, int mtu)
        {
            return Record(new AndroidOperationCall("mtu", connection, operation, number: mtu));
        }

        public int Discover(int connection, int operation, bool refreshCache)
        {
            return Record(new AndroidOperationCall("discover", connection, operation, flag: refreshCache));
        }

        public int SetNotification(int connection, int operation, string service, string characteristic, int mode)
        {
            return Record(new AndroidOperationCall("notify", connection, operation, service, characteristic, mode));
        }

        public int Read(int connection, int operation, string service, string characteristic)
        {
            return Record(new AndroidOperationCall("read", connection, operation, service, characteristic));
        }

        public int Write(int connection, int operation, string service, string characteristic, string hex, bool withResponse)
        {
            return Record(new AndroidOperationCall("write", connection, operation, service, characteristic, hex: hex, flag: withResponse));
        }

        public void Disconnect(int connection)
        {
            Disconnects.Add(connection);
        }

        private int Record(AndroidOperationCall call)
        {
            Operations.Add(call);
            return Result();
        }

        private int Result()
        {
            int result = nextResult ?? AndroidBlePluginCodes.Ok;
            nextResult = null;
            return result;
        }
    }

    /// <summary>Runtime permissions the test grants or denies; the prompt stays open until it answers.</summary>
    public sealed class FakeAndroidPermissions : IAndroidBlePermissions
    {
        private Action<IReadOnlyList<string>>? pending;

        /// <summary>The permissions not granted now.</summary>
        public List<string> NotGranted { get; } = new List<string>();

        public int Requests { get; private set; }

        public bool IsPromptOpen
        {
            get { return pending != null; }
        }

        public IReadOnlyList<string> Missing
        {
            get { return NotGranted.ToArray(); }
        }

        public void Request(Action<IReadOnlyList<string>> onResult)
        {
            Requests++;
            pending = onResult;
        }

        public void Grant()
        {
            NotGranted.Clear();
            Answer();
        }

        public void Deny()
        {
            Answer();
        }

        private void Answer()
        {
            Action<IReadOnlyList<string>>? callback = pending;
            pending = null;
            callback?.Invoke(NotGranted.ToArray());
        }
    }

    /// <summary>
    /// The Java plugin emulated over a <see cref="FakeBike"/>: connections are the bike's FakeGattClients, every call is
    /// answered with the event lines the real plugin writes (synchronously, so the client's dispatcher queues them), and
    /// every call is written to <see cref="Transcript"/> in order. Scan results are pushed by the test.
    /// </summary>
    public sealed class EmulatedAndroidPlugin : IAndroidBlePlugin
    {
        private readonly FakeBike bike;
        private readonly Dictionary<int, FakeGattClient> links = new Dictionary<int, FakeGattClient>();
        private Action<string>? sink;

        public EmulatedAndroidPlugin(FakeBike bike)
        {
            this.bike = bike;
        }

        /// <summary>"connect 1", "mtu 1 185", "discover 1", "notify 1 2ad9 2", "write 1 2ad9 00 rsp", "disconnect 1", ...</summary>
        public List<string> Transcript { get; } = new List<string>();

        public List<string> ConnectAttempts { get; } = new List<string>();

        public int ScanStarts { get; private set; }

        public string[] LastScanServices { get; private set; } = Array.Empty<string>();

        public string[] LastScanNames { get; private set; } = Array.Empty<string>();

        public int LinkCount
        {
            get { return links.Count; }
        }

        public void Emit(string line)
        {
            sink?.Invoke(line);
        }

        public string? Initialize(Action<string> onEvent, int operationTimeoutMs, int discoveryTimeoutMs, int disconnectTimeoutMs)
        {
            sink = onEvent;
            return null;
        }

        public void Shutdown()
        {
            sink = null;
        }

        public int GetAdapterState()
        {
            return (int)AndroidAdapterState.On;
        }

        public bool IsLocationEnabled()
        {
            return true;
        }

        public int GetSdkInt()
        {
            return 34;
        }

        public int GetBondState(string address)
        {
            return AndroidBleProtocol.BondNone;
        }

        public int StartScan(string[] serviceUuids, string[] names, int scanMode)
        {
            ScanStarts++;
            LastScanServices = serviceUuids;
            LastScanNames = names;
            Transcript.Add("scan " + string.Join(",", serviceUuids) + " " + string.Join(",", names));
            return AndroidBlePluginCodes.Ok;
        }

        public void StopScan()
        {
            Transcript.Add("scan stop");
        }

        public int Connect(int connection, string address, int timeoutMs, int retries, int retryDelayMs)
        {
            Transcript.Add("connect " + connection);
            ConnectAttempts.Add(address);
            FakeGattClient gatt = bike.Connect(address);
            links[connection] = gatt;
            gatt.Disconnected += reason =>
            {
                if (links.Remove(connection))
                {
                    int status = reason == BleDisconnectReason.LocalRequest ? 0 : reason == BleDisconnectReason.LinkLoss ? 8 : 19;
                    Emit(AndroidBleEvent.FormatDisconnected(connection, status, reason == BleDisconnectReason.LocalRequest, true));
                }
            };
            Emit(AndroidBleEvent.FormatConnected(connection, AndroidBleProtocol.BondNone, 1));
            return AndroidBlePluginCodes.Ok;
        }

        public int RequestMtu(int connection, int operation, int mtu)
        {
            Transcript.Add("mtu " + connection + " " + mtu);
            return Run(connection, operation, gatt => gatt.RequestMtuAsync(mtu, CancellationToken.None), granted => (granted, null));
        }

        public int Discover(int connection, int operation, bool refreshCache)
        {
            Transcript.Add("discover " + connection);
            return Run(connection, operation, gatt => gatt.DiscoverAsync(CancellationToken.None), services => (services.Count, AndroidBleProtocol.FormatServices(services)));
        }

        public int SetNotification(int connection, int operation, string service, string characteristic, int mode)
        {
            Transcript.Add("notify " + connection + " " + Short(characteristic) + " " + mode);
            if (!links.TryGetValue(connection, out FakeGattClient? gatt))
            {
                return Done(connection, operation, AndroidBlePluginCodes.NotConnected);
            }

            GattCharacteristic? target = Find(gatt, service, characteristic);
            if (target == null)
            {
                return Done(connection, operation, AndroidBlePluginCodes.NotFound);
            }

            if (mode == AndroidBleProtocol.NotifyOff)
            {
                return Run(connection, operation, client => Ok(client.UnsubscribeAsync(target, CancellationToken.None)), _ => (0, null));
            }

            BleUuid serviceUuid = target.ServiceUuid;
            BleUuid characteristicUuid = target.Uuid;
            return Run(
                connection,
                operation,
                client => Ok(client.SubscribeAsync(
                    target,
                    mode == AndroidBleProtocol.NotifyIndications,
                    value => Emit(AndroidBleEvent.FormatNotify(connection, serviceUuid, characteristicUuid, value)),
                    CancellationToken.None)),
                _ => (0, null));
        }

        public int Read(int connection, int operation, string service, string characteristic)
        {
            Transcript.Add("read " + connection + " " + Short(characteristic));
            if (!links.TryGetValue(connection, out FakeGattClient? gatt))
            {
                return Done(connection, operation, AndroidBlePluginCodes.NotConnected);
            }

            GattCharacteristic? target = Find(gatt, service, characteristic);
            if (target == null)
            {
                return Done(connection, operation, AndroidBlePluginCodes.NotFound);
            }

            return Run(connection, operation, client => client.ReadAsync(target, CancellationToken.None), value => (0, AndroidBleProtocol.ToHex(value)), readFailure: 0x02);
        }

        public int Write(int connection, int operation, string service, string characteristic, string hex, bool withResponse)
        {
            Transcript.Add("write " + connection + " " + Short(characteristic) + " " + hex + (withResponse ? " rsp" : " cmd"));
            if (!links.TryGetValue(connection, out FakeGattClient? gatt))
            {
                return Done(connection, operation, AndroidBlePluginCodes.NotConnected);
            }

            GattCharacteristic? target = Find(gatt, service, characteristic);
            if (target == null || !AndroidBleProtocol.TryParseHex(hex, out byte[] value))
            {
                return Done(connection, operation, AndroidBlePluginCodes.NotFound);
            }

            return Run(connection, operation, client => Ok(client.WriteAsync(target, value, withResponse, CancellationToken.None)), _ => (0, null));
        }

        public void Disconnect(int connection)
        {
            Transcript.Add("disconnect " + connection);
            if (links.TryGetValue(connection, out FakeGattClient? gatt))
            {
                gatt.DisconnectAsync();
            }
            else
            {
                Emit(AndroidBleEvent.FormatDisconnected(connection, 0, true, false));
            }
        }

        private static string Short(string uuid)
        {
            return BleUuid.TryParse(uuid, out BleUuid parsed) ? parsed.ToShortString() : uuid;
        }

        private static GattCharacteristic? Find(FakeGattClient gatt, string service, string characteristic)
        {
            return BleUuid.TryParse(service, out BleUuid serviceUuid) && BleUuid.TryParse(characteristic, out BleUuid characteristicUuid)
                ? gatt.Services.FindCharacteristic(serviceUuid, characteristicUuid)
                : null;
        }

        private static async Task<bool> Ok(Task task)
        {
            await task.ConfigureAwait(false);
            return true;
        }

        private int Done(int connection, int operation, int status, int value = 0, string? text = null)
        {
            Emit(AndroidBleEvent.FormatDone(connection, operation, status, value, text));
            return AndroidBlePluginCodes.Ok;
        }

        // Runs the FakeGattClient operation and answers with "done" when it completes (at once unless the test holds it).
        private int Run<T>(int connection, int operation, Func<FakeGattClient, Task<T>> call, Func<T, (int Value, string? Text)> answer, int readFailure = 0x0E)
        {
            if (!links.TryGetValue(connection, out FakeGattClient? gatt))
            {
                return Done(connection, operation, AndroidBlePluginCodes.NotConnected);
            }

            call(gatt).ContinueWith(
                finished =>
                {
                    if (finished.Status == TaskStatus.RanToCompletion)
                    {
                        (int value, string? text) = answer(finished.Result);
                        Done(connection, operation, AndroidBleProtocol.GattSuccess, value, text);
                    }
                    else
                    {
                        _ = finished.Exception;
                        Done(connection, operation, gatt.IsConnected ? readFailure : AndroidBlePluginCodes.Disconnected);
                    }
                },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
            return AndroidBlePluginCodes.Ok;
        }
    }
}
