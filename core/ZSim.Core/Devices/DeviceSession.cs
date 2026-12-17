#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;
using ZSim.Core.Devices.Ble;

namespace ZSim.Core.Devices
{
    /// <summary>
    /// One connection attempt and, if it succeeds, the connection: the dispatched GATT client, what discovery found, the
    /// cancellation that ends it. Every GATT operation of the attempt goes through here so that it is bounded by a
    /// timeout (checked on <see cref="TimerQueue.RunDue"/>) and abandoned as soon as the session ends; notifications of
    /// an ended session are dropped.
    /// </summary>
    internal sealed class DeviceSession
    {
        private readonly CancellationTokenSource cancellation = new CancellationTokenSource();
        private readonly IDispatcher dispatcher;
        private readonly IClock clock;
        private readonly TimerQueue timers;
        private readonly TimeSpan operationTimeout;
        private DispatchedGattClient? gatt;

        public DeviceSession(IDispatcher dispatcher, IClock clock, TimerQueue timers, TimeSpan operationTimeout)
        {
            this.dispatcher = dispatcher;
            this.clock = clock;
            this.timers = timers;
            this.operationTimeout = operationTimeout;
        }

        /// <summary>False once the session ended (link lost, attempt failed, user disconnect).</summary>
        public bool IsActive { get; private set; } = true;

        /// <summary>Set when the user asked to disconnect: the end of this session must not trigger a reconnection.</summary>
        public bool DisconnectRequested { get; set; }

        public CancellationToken Cancellation
        {
            get { return cancellation.Token; }
        }

        public GattServiceCollection Services { get; set; } = GattServiceCollection.Empty;

        public int? Mtu { get; set; }

        /// <summary>Per-session state of the controller subclass.</summary>
        public object? Context { get; set; }

        public DispatchedGattClient Gatt
        {
            get { return gatt ?? throw new InvalidOperationException("The session has no connection yet."); }
        }

        public bool HasGatt
        {
            get { return gatt != null; }
        }

        public void ThrowIfInactive()
        {
            if (!IsActive)
            {
                throw new OperationCanceledException("The device session has ended.");
            }
        }

        /// <summary>Connects through <paramref name="connector"/>; a client that arrives after the session ended is disconnected.</summary>
        public Task<IGattClient> ConnectAsync(IBleConnector connector, string platformId, TimeSpan timeout)
        {
            ThrowIfInactive();
            Task<IGattClient> connect = DispatchedTask.Marshal(DispatchedTask.Invoke(() => connector.ConnectAsync(platformId, cancellation.Token)), dispatcher);
            connect.ContinueWith(
                finished =>
                {
                    if (finished.Status == TaskStatus.RanToCompletion && !IsActive && finished.Result != null)
                    {
                        Observe(DispatchedTask.Invoke(() => finished.Result.DisconnectAsync()));
                    }
                },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
            return Guard(connect, timeout, "connect to " + platformId);
        }

        public void Attach(IGattClient client, Action<DeviceSession, BleDisconnectReason> onDisconnected)
        {
            var dispatched = new DispatchedGattClient(client, dispatcher, clock);
            dispatched.Disconnected += reason => onDisconnected(this, reason);
            gatt = dispatched;
        }

        public Task<int> RequestMtuAsync(int mtu)
        {
            ThrowIfInactive();
            return Guard(Gatt.RequestMtuAsync(mtu, cancellation.Token), operationTimeout, "MTU request");
        }

        public Task<GattServiceCollection> DiscoverAsync()
        {
            ThrowIfInactive();
            return Guard(Gatt.DiscoverAsync(cancellation.Token), operationTimeout, "service discovery");
        }

        public Task<byte[]> ReadAsync(GattCharacteristic characteristic)
        {
            ThrowIfInactive();
            return Guard(Gatt.ReadAsync(characteristic, cancellation.Token), operationTimeout, "read " + characteristic);
        }

        public Task WriteAsync(GattCharacteristic characteristic, byte[] value, bool withResponse)
        {
            ThrowIfInactive();
            return Guard(Gatt.WriteAsync(characteristic, value, withResponse, cancellation.Token), operationTimeout, "write " + characteristic);
        }

        /// <summary>A write bounded by nothing but the session (the control queue applies its own timeout).</summary>
        public Task WriteUnguardedAsync(GattCharacteristic characteristic, byte[] value, bool withResponse)
        {
            if (!IsActive)
            {
                return Task.FromException(new OperationCanceledException("The device session has ended."));
            }

            return Gatt.WriteAsync(characteristic, value, withResponse, cancellation.Token);
        }

        /// <summary>Subscribes; <paramref name="handler"/> receives each value with its arrival time while the session is active.</summary>
        public Task SubscribeAsync(GattCharacteristic characteristic, bool indicate, Action<byte[], TimeSpan> handler)
        {
            ThrowIfInactive();
            Task subscribed = Gatt.SubscribeAsync(
                characteristic,
                indicate,
                (value, arrival) =>
                {
                    if (IsActive)
                    {
                        handler(value, arrival);
                    }
                },
                cancellation.Token);
            return Guard(subscribed, operationTimeout, (indicate ? "enable indications on " : "enable notifications on ") + characteristic);
        }

        /// <summary>Disables notifications or indications on <paramref name="characteristic"/> (CCCD back to 0).</summary>
        public Task UnsubscribeAsync(GattCharacteristic characteristic)
        {
            ThrowIfInactive();
            return Guard(Gatt.UnsubscribeAsync(characteristic, cancellation.Token), operationTimeout, "disable notifications on " + characteristic);
        }

        /// <summary>
        /// Completes like <paramref name="task"/>, or faults with <see cref="TimeoutException"/> once
        /// <paramref name="timeout"/> has elapsed, or is cancelled when the session ends.
        /// </summary>
        public Task<T> Guard<T>(Task<T> task, TimeSpan timeout, string operation)
        {
            var completion = new TaskCompletionSource<T>();
            ScheduledTimer timer = timers.Schedule(timeout, () => completion.TrySetException(new TimeoutException(operation + " timed out after " + timeout.TotalSeconds + " s.")));
            CancellationTokenRegistration registration = cancellation.Token.Register(() =>
            {
                timer.Cancel();
                completion.TrySetCanceled();
            });
            task.ContinueWith(
                finished =>
                {
                    timer.Cancel();
                    registration.Dispose();
                    DispatchedTask.Transfer(finished, completion);
                },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
            return completion.Task;
        }

        public Task Guard(Task task, TimeSpan timeout, string operation)
        {
            return Guard(ToBoolTask(task), timeout, operation);
        }

        /// <summary>
        /// Ends the session: marks it inactive, stops its callbacks and cancels whatever it was waiting for (the awaiting
        /// code resumes inline and finds the session inactive).
        /// </summary>
        public void End()
        {
            if (!IsActive)
            {
                return;
            }

            IsActive = false;
            gatt?.Detach();
            cancellation.Cancel();
        }

        /// <summary>Closes the link without waiting; failures are ignored (the link may already be down).</summary>
        public void DisconnectInBackground()
        {
            if (gatt != null)
            {
                Observe(DispatchedTask.Invoke(() => gatt.Inner.DisconnectAsync()));
            }
        }

        /// <summary>Closes the link and waits for it, at most <paramref name="timeout"/>; never throws.</summary>
        public Task DisconnectAsync(TimeSpan timeout)
        {
            if (gatt == null)
            {
                return Task.CompletedTask;
            }

            var completion = new TaskCompletionSource<bool>();
            ScheduledTimer timer = timers.Schedule(timeout, () => completion.TrySetResult(false));
            DispatchedTask.Marshal(DispatchedTask.Invoke(() => gatt.Inner.DisconnectAsync()), dispatcher).ContinueWith(
                finished =>
                {
                    _ = finished.Exception;
                    timer.Cancel();
                    completion.TrySetResult(true);
                },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
            return completion.Task;
        }

        private static void Observe(Task task)
        {
            task.ContinueWith(
                finished => _ = finished.Exception,
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously | TaskContinuationOptions.OnlyOnFaulted,
                TaskScheduler.Default);
        }

        private static async Task<bool> ToBoolTask(Task task)
        {
            await task.ConfigureAwait(false);
            return true;
        }
    }
}
