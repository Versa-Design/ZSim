#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;

namespace ZSim.Core.Devices.Ble
{
    /// <summary>
    /// Wraps a platform <see cref="IGattClient"/> so that every task completion, notification and disconnection reaches
    /// the core through an <see cref="IDispatcher"/>, whatever thread the plugin used. Notifications are stamped with the
    /// clock on arrival, before they wait in the queue.
    /// </summary>
    public sealed class DispatchedGattClient : IGattClient
    {
        private readonly IGattClient inner;
        private readonly IDispatcher dispatcher;
        private readonly IClock? clock;
        private volatile bool detached;

        public DispatchedGattClient(IGattClient inner, IDispatcher dispatcher, IClock? clock = null)
        {
            this.inner = inner ?? throw new ArgumentNullException(nameof(inner));
            this.dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
            this.clock = clock;
            inner.Disconnected += OnInnerDisconnected;
        }

        public event Action<BleDisconnectReason>? Disconnected;

        public IGattClient Inner
        {
            get { return inner; }
        }

        public string PlatformId
        {
            get { return inner.PlatformId; }
        }

        public Task<int> RequestMtuAsync(int mtu, CancellationToken cancellationToken)
        {
            return DispatchedTask.Marshal(DispatchedTask.Invoke(() => inner.RequestMtuAsync(mtu, cancellationToken)), dispatcher);
        }

        public Task<GattServiceCollection> DiscoverAsync(CancellationToken cancellationToken)
        {
            return DispatchedTask.Marshal(DispatchedTask.Invoke(() => inner.DiscoverAsync(cancellationToken)), dispatcher);
        }

        public Task<byte[]> ReadAsync(GattCharacteristic characteristic, CancellationToken cancellationToken)
        {
            return DispatchedTask.Marshal(DispatchedTask.Invoke(() => inner.ReadAsync(characteristic, cancellationToken)), dispatcher);
        }

        public Task WriteAsync(GattCharacteristic characteristic, byte[] value, bool withResponse, CancellationToken cancellationToken)
        {
            return DispatchedTask.Marshal(DispatchedTask.Invoke(() => inner.WriteAsync(characteristic, value, withResponse, cancellationToken)), dispatcher);
        }

        public Task SubscribeAsync(GattCharacteristic characteristic, bool indicate, Action<byte[]> onValue, CancellationToken cancellationToken)
        {
            if (onValue == null)
            {
                throw new ArgumentNullException(nameof(onValue));
            }

            return SubscribeAsync(characteristic, indicate, (value, _) => onValue(value), cancellationToken);
        }

        /// <summary>Subscribes and passes each value with its arrival time (the clock read on the plugin thread).</summary>
        public Task SubscribeAsync(GattCharacteristic characteristic, bool indicate, Action<byte[], TimeSpan> onValue, CancellationToken cancellationToken)
        {
            if (onValue == null)
            {
                throw new ArgumentNullException(nameof(onValue));
            }

            void OnPlatformValue(byte[] value)
            {
                if (detached)
                {
                    return;
                }

                TimeSpan arrival = clock?.Now ?? TimeSpan.Zero;
                dispatcher.Post(() =>
                {
                    if (!detached)
                    {
                        onValue(value, arrival);
                    }
                });
            }

            return DispatchedTask.Marshal(DispatchedTask.Invoke(() => inner.SubscribeAsync(characteristic, indicate, OnPlatformValue, cancellationToken)), dispatcher);
        }

        public Task UnsubscribeAsync(GattCharacteristic characteristic, CancellationToken cancellationToken)
        {
            return DispatchedTask.Marshal(DispatchedTask.Invoke(() => inner.UnsubscribeAsync(characteristic, cancellationToken)), dispatcher);
        }

        public Task DisconnectAsync()
        {
            return DispatchedTask.Marshal(DispatchedTask.Invoke(() => inner.DisconnectAsync()), dispatcher);
        }

        /// <summary>Stops forwarding notifications and the disconnection event (the session that owned the client has ended).</summary>
        public void Detach()
        {
            detached = true;
            inner.Disconnected -= OnInnerDisconnected;
        }

        private void OnInnerDisconnected(BleDisconnectReason reason)
        {
            if (detached)
            {
                return;
            }

            dispatcher.Post(() =>
            {
                if (!detached)
                {
                    Disconnected?.Invoke(reason);
                }
            });
        }
    }

    /// <summary>Moves task completions onto a dispatcher.</summary>
    internal static class DispatchedTask
    {
        /// <summary>Calls a platform method; a synchronous throw or a null task becomes a faulted task.</summary>
        public static Task<T> Invoke<T>(Func<Task<T>> call)
        {
            try
            {
                return call() ?? Task.FromException<T>(new InvalidOperationException("The platform returned no task."));
            }
            catch (Exception exception)
            {
                return Task.FromException<T>(exception);
            }
        }

        public static Task Invoke(Func<Task> call)
        {
            try
            {
                return call() ?? Task.FromException(new InvalidOperationException("The platform returned no task."));
            }
            catch (Exception exception)
            {
                return Task.FromException(exception);
            }
        }

        /// <summary>A task that completes like <paramref name="task"/>, but from inside <see cref="IDispatcher.Post"/>.</summary>
        public static Task<T> Marshal<T>(Task<T> task, IDispatcher dispatcher)
        {
            var completion = new TaskCompletionSource<T>();
            task.ContinueWith(
                finished => dispatcher.Post(() => Transfer(finished, completion)),
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
            return completion.Task;
        }

        public static Task Marshal(Task task, IDispatcher dispatcher)
        {
            var completion = new TaskCompletionSource<bool>();
            task.ContinueWith(
                finished => dispatcher.Post(() =>
                {
                    if (finished.IsFaulted)
                    {
                        completion.TrySetException(finished.Exception!.InnerExceptions);
                    }
                    else if (finished.IsCanceled)
                    {
                        completion.TrySetCanceled();
                    }
                    else
                    {
                        completion.TrySetResult(true);
                    }
                }),
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
            return completion.Task;
        }

        public static void Transfer<T>(Task<T> finished, TaskCompletionSource<T> completion)
        {
            if (finished.IsFaulted)
            {
                completion.TrySetException(finished.Exception!.InnerExceptions);
            }
            else if (finished.IsCanceled)
            {
                completion.TrySetCanceled();
            }
            else
            {
                completion.TrySetResult(finished.Result);
            }
        }
    }
}
