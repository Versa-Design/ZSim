#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using ZSim.Core.Devices;
using ZSim.Core.Protocol.Ftms;
using ZSim.Core.Tests.Devices.Fakes;

namespace ZSim.Core.Tests.Devices
{
    [TestFixture]
    public class ControlWriteQueueTests
    {
        private static readonly byte[] SimulationA = { 0x11, 0x00, 0x00, 0x64, 0x00, 0x33, 0x33 };
        private static readonly byte[] SimulationB = { 0x11, 0x00, 0x00, 0xC8, 0x00, 0x33, 0x33 };
        private static readonly byte[] SimulationC = { 0x11, 0x00, 0x00, 0x2C, 0x01, 0x33, 0x33 };
        private static readonly byte[] Power = { 0x05, 0xFA, 0x00 };
        private static readonly byte[] Resistance = { 0x04, 0x05 };

        private ManualClock clock = null!;
        private List<byte[]> written = null!;
        private Func<byte[], Task> writer = null!;
        private ControlWriteQueue queue = null!;

        [SetUp]
        public void SetUp()
        {
            clock = new ManualClock();
            written = new List<byte[]>();
            writer = frame =>
            {
                written.Add(frame);
                return Task.CompletedTask;
            };
            queue = new ControlWriteQueue(clock, frame => writer(frame));
        }

        [Test]
        public void OnlyOneRequestIsInFlight()
        {
            Task<ControlResult> power = queue.EnqueueAsync(Power);
            Task<ControlResult> resistance = queue.EnqueueAsync(Resistance);

            Assert.That(written, Has.Count.EqualTo(1));
            Assert.That(queue.InFlightOpCode, Is.EqualTo(FtmsOpCode.SetTargetPower));
            Assert.That(queue.PendingCount, Is.EqualTo(1));

            Assert.That(queue.HandleIndication(new byte[] { 0x80, 0x05, 0x01 }), Is.True);

            Assert.Multiple(() =>
            {
                Assert.That(power.Result, Is.EqualTo(ControlResult.Success));
                Assert.That(resistance.IsCompleted, Is.False);
                Assert.That(written.Select(FakeGattClient.Hex), Is.EqualTo(new[] { "05 FA 00", "04 05" }));
            });
        }

        [Test]
        public void AnIndicationForAnotherOpCodeIsIgnored()
        {
            Task<ControlResult> power = queue.EnqueueAsync(Power);

            Assert.That(queue.HandleIndication(new byte[] { 0x80, 0x11, 0x01 }), Is.False, "a late answer to a request that timed out");
            Assert.That(queue.HandleIndication(new byte[] { 0x80, 0x05 }), Is.False, "malformed");
            Assert.That(queue.HandleIndication(new byte[] { 0x00, 0x05, 0x01 }), Is.False, "not a response code");
            Assert.That(power.IsCompleted, Is.False);

            queue.HandleIndication(new byte[] { 0x80, 0x05, 0x01 });
            Assert.That(power.Result, Is.EqualTo(ControlResult.Success));
        }

        [Test]
        public void AnIndicationWithNothingInFlightIsIgnored()
        {
            Assert.That(queue.HandleIndication(new byte[] { 0x80, 0x05, 0x01 }), Is.False);
        }

        [TestCase(0x01, ControlResult.Success)]
        [TestCase(0x02, ControlResult.NotSupported)]
        [TestCase(0x03, ControlResult.InvalidParameter)]
        [TestCase(0x04, ControlResult.OperationFailed)]
        [TestCase(0x05, ControlResult.ControlNotPermitted)]
        [TestCase(0x09, ControlResult.OperationFailed)]
        public void ResultCodesAreMapped(int code, ControlResult expected)
        {
            Task<ControlResult> power = queue.EnqueueAsync(Power);

            queue.HandleIndication(new byte[] { 0x80, 0x05, (byte)code });

            Assert.That(power.Result, Is.EqualTo(expected));
        }

        [Test]
        public void TheRequestTimesOutAfterTwoSecondsAndTheNextOneGoesOut()
        {
            Task<ControlResult> power = queue.EnqueueAsync(Power);
            Task<ControlResult> resistance = queue.EnqueueAsync(Resistance);

            clock.Advance(TimeSpan.FromMilliseconds(1999));
            queue.Tick();
            Assert.That(power.IsCompleted, Is.False);

            clock.Advance(TimeSpan.FromMilliseconds(1));
            queue.Tick();

            Assert.Multiple(() =>
            {
                Assert.That(power.Result, Is.EqualTo(ControlResult.Timeout));
                Assert.That(resistance.IsCompleted, Is.False);
                Assert.That(written.Select(FakeGattClient.Hex), Is.EqualTo(new[] { "05 FA 00", "04 05" }));
                Assert.That(queue.InFlightOpCode, Is.EqualTo(FtmsOpCode.SetTargetResistanceLevel));
            });

            queue.HandleIndication(new byte[] { 0x80, 0x05, 0x01 });
            Assert.That(resistance.IsCompleted, Is.False, "the late power answer does not complete the resistance request");
        }

        [Test]
        public void SimulationRequestsCoalesceLatestWins()
        {
            Task<ControlResult> a = queue.EnqueueAsync(SimulationA, coalesce: true);
            Task<ControlResult> b = queue.EnqueueAsync(SimulationB, coalesce: true);
            Task<ControlResult> c = queue.EnqueueAsync(SimulationC, coalesce: true);

            Assert.That(c, Is.SameAs(b));
            Assert.That(queue.PendingCount, Is.EqualTo(1));

            queue.HandleIndication(new byte[] { 0x80, 0x11, 0x01 });
            queue.HandleIndication(new byte[] { 0x80, 0x11, 0x01 });

            Assert.Multiple(() =>
            {
                Assert.That(a.Result, Is.EqualTo(ControlResult.Success));
                Assert.That(b.Result, Is.EqualTo(ControlResult.Success));
                Assert.That(written, Is.EqualTo(new[] { SimulationA, SimulationC }));
            });
        }

        [Test]
        public void CoalescingNeverJumpsOverAnotherRequest()
        {
            queue.EnqueueAsync(SimulationA, coalesce: true);
            queue.EnqueueAsync(SimulationB, coalesce: true);
            queue.EnqueueAsync(Power);
            queue.EnqueueAsync(SimulationC, coalesce: true);

            Assert.That(queue.PendingCount, Is.EqualTo(3), "the last simulation must still follow the power target");
            for (int i = 0; i < 4; i++)
            {
                queue.HandleIndication(new byte[] { 0x80, written.Last()[0], 0x01 });
            }

            Assert.That(written, Is.EqualTo(new[] { SimulationA, SimulationB, Power, SimulationC }));
        }

        [Test]
        public void NonCoalescingRequestsAreNeverMerged()
        {
            queue.EnqueueAsync(Power);
            queue.EnqueueAsync(Power);
            queue.EnqueueAsync(Power);

            Assert.That(queue.PendingCount, Is.EqualTo(2));
        }

        [Test]
        public void AFailedWriteCompletesAsOperationFailedAndTheQueueMovesOn()
        {
            writer = frame =>
            {
                written.Add(frame);
                return frame[0] == 0x05 ? Task.FromException(new InvalidOperationException("GATT error")) : Task.CompletedTask;
            };

            Task<ControlResult> power = queue.EnqueueAsync(Power);
            Task<ControlResult> resistance = queue.EnqueueAsync(Resistance);

            Assert.That(power.Result, Is.EqualTo(ControlResult.OperationFailed));
            Assert.That(queue.InFlightOpCode, Is.EqualTo(FtmsOpCode.SetTargetResistanceLevel));
            Assert.That(resistance.IsCompleted, Is.False);
        }

        [Test]
        public void AWriterThatThrowsCompletesAsOperationFailed()
        {
            writer = frame => throw new InvalidOperationException("not connected");

            Task<ControlResult> power = queue.EnqueueAsync(Power);

            Assert.That(power.Result, Is.EqualTo(ControlResult.OperationFailed));
            Assert.That(queue.IsBusy, Is.False);
        }

        [Test]
        public void TheIndicationMayArriveBeforeTheWriteCompletes()
        {
            var pendingWrite = new TaskCompletionSource<bool>();
            writer = frame =>
            {
                written.Add(frame);
                return pendingWrite.Task;
            };

            Task<ControlResult> power = queue.EnqueueAsync(Power);
            queue.HandleIndication(new byte[] { 0x80, 0x05, 0x01 });
            pendingWrite.SetException(new InvalidOperationException("late failure report"));

            Assert.That(power.Result, Is.EqualTo(ControlResult.Success));
        }

        [Test]
        public void CloseCompletesEverythingAndRefusesNewRequests()
        {
            Task<ControlResult> inFlight = queue.EnqueueAsync(Power);
            Task<ControlResult> pending = queue.EnqueueAsync(Resistance);

            queue.Close(ControlResult.Disconnected);

            Assert.Multiple(() =>
            {
                Assert.That(inFlight.Result, Is.EqualTo(ControlResult.Disconnected));
                Assert.That(pending.Result, Is.EqualTo(ControlResult.Disconnected));
                Assert.That(queue.EnqueueAsync(Power).Result, Is.EqualTo(ControlResult.Disconnected));
                Assert.That(written, Has.Count.EqualTo(1));
                Assert.That(queue.IsClosed, Is.True);
            });
        }

        [Test]
        public void CancelPendingKeepsTheRequestInFlight()
        {
            Task<ControlResult> inFlight = queue.EnqueueAsync(Power);
            Task<ControlResult> pending = queue.EnqueueAsync(Resistance);

            queue.CancelPending(ControlResult.Disconnected);

            Assert.That(pending.Result, Is.EqualTo(ControlResult.Disconnected));
            Assert.That(inFlight.IsCompleted, Is.False);
            queue.HandleIndication(new byte[] { 0x80, 0x05, 0x01 });
            Assert.That(inFlight.Result, Is.EqualTo(ControlResult.Success));
        }

        [Test]
        public void ARequestEnqueuedFromAContinuationLinesUpBehindTheWaitingOnes()
        {
            Task<ControlResult> first = queue.EnqueueAsync(Power);
            queue.EnqueueAsync(Resistance);
            first.ContinueWith(_ => queue.EnqueueAsync(SimulationA), TaskContinuationOptions.ExecuteSynchronously);

            queue.HandleIndication(new byte[] { 0x80, 0x05, 0x01 });
            queue.HandleIndication(new byte[] { 0x80, 0x04, 0x01 });

            Assert.That(written, Is.EqualTo(new[] { Power, Resistance, SimulationA }));
        }
    }
}
