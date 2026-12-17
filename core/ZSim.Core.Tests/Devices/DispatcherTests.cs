#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using ZSim.Core.Devices;
using ZSim.Core.Devices.Ble;
using ZSim.Core.Tests.Devices.Fakes;

namespace ZSim.Core.Tests.Devices
{
    [TestFixture]
    public class DispatcherTests
    {
        private static readonly GattCharacteristic Data = new GattCharacteristic(KnownUuids.FtmsService, KnownUuids.FtmsIndoorBikeData, GattCharacteristicProperties.Notify | GattCharacteristicProperties.Read);

        [Test]
        public void ImmediateDispatcherRunsInline()
        {
            bool ran = false;

            ImmediateDispatcher.Instance.Post(() => ran = true);

            Assert.That(ran, Is.True);
        }

        [Test]
        public void QueuedDispatcherRunsNothingUntilPumped()
        {
            var dispatcher = new QueuedDispatcher();
            bool ran = false;

            dispatcher.Post(() => ran = true);

            Assert.That(ran, Is.False);
            Assert.That(dispatcher.PendingCount, Is.EqualTo(1));
            Assert.That(dispatcher.Pump(), Is.EqualTo(1));
            Assert.That(ran, Is.True);
        }

        [Test]
        public void ActionsRunInPostingOrderAndThosePostedWhilePumpingRunAfterThem()
        {
            var dispatcher = new QueuedDispatcher();
            var order = new List<string>();
            dispatcher.Post(() =>
            {
                order.Add("a");
                dispatcher.Post(() => order.Add("d"));
            });
            dispatcher.Post(() => order.Add("b"));
            dispatcher.Post(() => order.Add("c"));

            dispatcher.Pump();

            Assert.That(order, Is.EqualTo(new[] { "a", "b", "c", "d" }));
        }

        [Test]
        public void PumpHonoursItsBudget()
        {
            var dispatcher = new QueuedDispatcher();
            int count = 0;
            for (int i = 0; i < 5; i++)
            {
                dispatcher.Post(() => count++);
            }

            Assert.That(dispatcher.Pump(maxActions: 3), Is.EqualTo(3));
            Assert.That(count, Is.EqualTo(3));
            Assert.That(dispatcher.PendingCount, Is.EqualTo(2));
        }

        [Test]
        public void AnExceptionLeavesTheRemainingActionsQueued()
        {
            var dispatcher = new QueuedDispatcher();
            bool later = false;
            dispatcher.Post(() => throw new InvalidOperationException("boom"));
            dispatcher.Post(() => later = true);

            Assert.Throws<InvalidOperationException>(() => dispatcher.Pump());
            Assert.That(later, Is.False);
            dispatcher.Pump();
            Assert.That(later, Is.True);
        }

        [Test]
        public void PostsFromPluginThreadsRunOnThePumpingThreadInOrder()
        {
            var dispatcher = new QueuedDispatcher();
            var observed = new List<(int Value, int Thread)>();
            var producer = new Thread(() =>
            {
                for (int i = 0; i < 100; i++)
                {
                    int value = i;
                    dispatcher.Post(() => observed.Add((value, Environment.CurrentManagedThreadId)));
                }
            });

            producer.Start();
            producer.Join();
            Assert.That(observed, Is.Empty);
            dispatcher.Pump();

            Assert.That(observed.Select(o => o.Value), Is.EqualTo(Enumerable.Range(0, 100)));
            Assert.That(observed.Select(o => o.Thread), Is.All.EqualTo(Environment.CurrentManagedThreadId));
        }

        [Test]
        public void DispatchedClientDeliversCompletionsAndNotificationsInArrivalOrder()
        {
            var dispatcher = new QueuedDispatcher();
            var clock = new ManualClock();
            var fake = new FakeGattClient("id", new[] { new GattService(KnownUuids.FtmsService, new[] { Data }) });
            fake.ReadValues[KnownUuids.FtmsIndoorBikeData] = new byte[] { 0x42 };
            var client = new DispatchedGattClient(fake, dispatcher, clock);
            var events = new List<string>();

            client.SubscribeAsync(Data, false, (value, arrival) => events.Add("notify " + value[0] + " @" + arrival.TotalMilliseconds), CancellationToken.None)
                .ContinueWith(_ => events.Add("subscribed"), TaskContinuationOptions.ExecuteSynchronously);
            fake.Notify(KnownUuids.FtmsIndoorBikeData, new byte[] { 1 });
            clock.Advance(TimeSpan.FromMilliseconds(5));
            client.ReadAsync(Data, CancellationToken.None)
                .ContinueWith(read => events.Add("read " + read.Result[0]), TaskContinuationOptions.ExecuteSynchronously);
            fake.Notify(KnownUuids.FtmsIndoorBikeData, new byte[] { 2 });

            Assert.That(events, Is.Empty, "nothing before the pump");
            clock.Advance(TimeSpan.FromMilliseconds(30));
            dispatcher.Pump();

            Assert.That(events, Is.EqualTo(new[] { "subscribed", "notify 1 @0", "read 66", "notify 2 @5" }));
        }

        [Test]
        public void DispatchedClientMarshalsCompletionsFromAPluginThread()
        {
            var dispatcher = new QueuedDispatcher();
            var plugin = new WorkerThreadGattClient();
            var client = new DispatchedGattClient(plugin, dispatcher);
            int? continuationThread = null;

            Task<byte[]> read = client.ReadAsync(Data, CancellationToken.None);
            read.ContinueWith(_ => continuationThread = Environment.CurrentManagedThreadId, TaskContinuationOptions.ExecuteSynchronously);
            Assert.That(SpinWait.SpinUntil(() => dispatcher.PendingCount > 0, TimeSpan.FromSeconds(5)), Is.True);

            Assert.That(read.IsCompleted, Is.False, "completed by the plugin thread, but not yet delivered");
            dispatcher.Pump();

            Assert.That(read.Result, Is.EqualTo(new byte[] { 7 }));
            Assert.That(continuationThread, Is.EqualTo(Environment.CurrentManagedThreadId));
            Assert.That(plugin.CompletionThread, Is.Not.EqualTo(Environment.CurrentManagedThreadId));
        }

        [Test]
        public void ADetachedClientDropsLateCallbacks()
        {
            var dispatcher = new QueuedDispatcher();
            var fake = new FakeGattClient("id", new[] { new GattService(KnownUuids.FtmsService, new[] { Data }) });
            var client = new DispatchedGattClient(fake, dispatcher);
            int notifications = 0;
            int disconnections = 0;
            client.Disconnected += _ => disconnections++;
            client.SubscribeAsync(Data, false, _ => notifications++, CancellationToken.None);
            dispatcher.Pump();

            fake.Notify(KnownUuids.FtmsIndoorBikeData, new byte[] { 1 });
            client.Detach();
            fake.DropLink();
            dispatcher.Pump();

            Assert.That(notifications, Is.EqualTo(0));
            Assert.That(disconnections, Is.EqualTo(0));
        }

        [Test]
        public void APlatformThatThrowsSynchronouslyYieldsAFaultedTask()
        {
            var client = new DispatchedGattClient(new WorkerThreadGattClient { ThrowOnRead = true }, ImmediateDispatcher.Instance);

            Task<byte[]> read = client.ReadAsync(Data, CancellationToken.None);

            Assert.That(read.IsFaulted, Is.True);
            Assert.That(read.Exception!.InnerException, Is.TypeOf<InvalidOperationException>());
        }

        [Test]
        public void TheControllerOnlyMovesWhenTheDispatcherIsPumped()
        {
            var rig = new BikeRig(BikeProfile.ZBike20(), queued: true);

            rig.Controller.Connect(BikeRig.PlatformId, "ZBike2.0");

            Assert.That(rig.Controller.State, Is.EqualTo(ConnectionState.Connecting));
            Assert.That(rig.Queued!.PendingCount, Is.GreaterThan(0));
            Assert.That(rig.Connector.Attempts, Is.EqualTo(1));

            rig.Queued.Pump();

            Assert.That(rig.Controller.State, Is.EqualTo(ConnectionState.Ready));
        }

        /// <summary>A plugin whose read completes on a worker thread, as the Windows DLL and the mobile asset do.</summary>
        private sealed class WorkerThreadGattClient : IGattClient
        {
            public event Action<BleDisconnectReason>? Disconnected;

            public string PlatformId
            {
                get { return "worker"; }
            }

            public bool ThrowOnRead { get; set; }

            public int? CompletionThread { get; private set; }

            public Task<byte[]> ReadAsync(GattCharacteristic characteristic, CancellationToken cancellationToken)
            {
                if (ThrowOnRead)
                {
                    throw new InvalidOperationException("stack error");
                }

                return Task.Run(() =>
                {
                    CompletionThread = Environment.CurrentManagedThreadId;
                    return new byte[] { 7 };
                });
            }

            public Task<int> RequestMtuAsync(int mtu, CancellationToken cancellationToken)
            {
                return Task.FromResult(mtu);
            }

            public Task<GattServiceCollection> DiscoverAsync(CancellationToken cancellationToken)
            {
                return Task.FromResult(GattServiceCollection.Empty);
            }

            public Task WriteAsync(GattCharacteristic characteristic, byte[] value, bool withResponse, CancellationToken cancellationToken)
            {
                return Task.CompletedTask;
            }

            public Task SubscribeAsync(GattCharacteristic characteristic, bool indicate, Action<byte[]> onValue, CancellationToken cancellationToken)
            {
                return Task.CompletedTask;
            }

            public Task UnsubscribeAsync(GattCharacteristic characteristic, CancellationToken cancellationToken)
            {
                return Task.CompletedTask;
            }

            public Task DisconnectAsync()
            {
                Disconnected?.Invoke(BleDisconnectReason.LocalRequest);
                return Task.CompletedTask;
            }
        }
    }
}
