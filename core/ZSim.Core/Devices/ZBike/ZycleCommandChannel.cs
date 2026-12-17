#nullable enable
using System;
using System.Threading.Tasks;
using ZSim.Core.Devices.Ble;
using ZSim.Core.Protocol.Zycle;

namespace ZSim.Core.Devices.ZBike
{
    /// <summary>
    /// The Zycle Command characteristic of one connection (Infinity): writes one command at a time with
    /// <see cref="ZycleCommandCodec"/>-encoded frames and recognises its answer. The firmware answers on the next periodic
    /// tick, without a command echo, and then repeats the answer to the command written last (by any client) every tick.
    /// The answer to a command is therefore the first notification after
    /// the write that differs from the frame the characteristic was repeating before it; an identical frame is accepted
    /// on its second arrival (two commands can have the same answer). The repeated frame is learnt from the first
    /// notification before the first write. Single-threaded, on the dispatcher thread.
    /// </summary>
    internal sealed class ZycleCommandChannel
    {
        private readonly DeviceSession session;
        private readonly GattCharacteristic characteristic;
        private readonly TimeSpan timeout;
        private readonly Action<string> report;
        private Waiter? waiter;
        private Task tail = Task.CompletedTask;

        public ZycleCommandChannel(DeviceSession session, GattCharacteristic characteristic, TimeSpan timeout, Action<string> report)
        {
            this.session = session;
            this.characteristic = characteristic;
            this.timeout = timeout;
            this.report = report;
        }

        /// <summary>The latest notification: the frame the characteristic repeats until the next command.</summary>
        public byte[]? LastFrame { get; private set; }

        /// <summary>Every notification of the characteristic, in order of arrival.</summary>
        public void OnNotification(byte[] frame)
        {
            // Record the frame before offering it: a waiter completed here resumes inline and the next command takes this
            // frame as the one being repeated.
            LastFrame = frame;
            waiter?.Offer(frame);
        }

        /// <summary>Waits for the first notification unless one has arrived; false when none comes within the timeout.</summary>
        public async Task<bool> LearnRepeatedFrameAsync()
        {
            if (LastFrame != null)
            {
                return true;
            }

            return await AwaitFrameAsync(new Waiter(null), "first Zycle Command notification").ConfigureAwait(false) != null;
        }

        /// <summary>
        /// Writes <paramref name="frame"/>, the encoded <paramref name="request"/>, once the commands sent before it are
        /// answered, and decodes its answer: Success, NotSupported for <c>CA</c>, Timeout without an answer,
        /// OperationFailed for a write timeout or an answer too short to decode. Throws
        /// <see cref="OperationCanceledException"/> once the session has ended; any other write failure faults the task.
        /// </summary>
        public async Task<ZycleCommandResult> SendAsync(ZycleCommand request, byte[] frame)
        {
            Task previous = tail;
            var turn = new TaskCompletionSource<bool>();
            tail = turn.Task;
            try
            {
                await previous.ConfigureAwait(false);
                return await SendNowAsync(request, frame).ConfigureAwait(false);
            }
            finally
            {
                turn.TrySetResult(true);
            }
        }

        private static string Hex(byte[] octets)
        {
            return BitConverter.ToString(octets).Replace('-', ' ');
        }

        private async Task<ZycleCommandResult> SendNowAsync(ZycleCommand request, byte[] frame)
        {
            session.ThrowIfInactive();
            if (!await LearnRepeatedFrameAsync().ConfigureAwait(false))
            {
                return ZycleCommandResult.Refused(ControlResult.Timeout);
            }

            string operation = "Zycle command " + Hex(frame);
            var pending = new Waiter(LastFrame);
            waiter = pending;
            try
            {
                await session.WriteAsync(characteristic, frame, withResponse: false).ConfigureAwait(false);
            }
            catch (TimeoutException exception) when (session.IsActive)
            {
                report(exception.Message);
                Release(pending);
                return ZycleCommandResult.Refused(ControlResult.OperationFailed);
            }
            catch
            {
                Release(pending);
                throw;
            }

            byte[]? answer = await AwaitFrameAsync(pending, operation).ConfigureAwait(false);
            if (answer == null)
            {
                return ZycleCommandResult.Refused(ControlResult.Timeout);
            }

            if (!ZycleCommandCodec.TryDecode(request, answer, out ZycleCommandResponse response))
            {
                report(operation + ": an answer of " + answer.Length + " octets is too short to decode.");
                return new ZycleCommandResult(ControlResult.OperationFailed, default, answer);
            }

            return new ZycleCommandResult(response.IsInvalidCommand ? ControlResult.NotSupported : ControlResult.Success, response, answer);
        }

        private async Task<byte[]?> AwaitFrameAsync(Waiter pending, string operation)
        {
            waiter = pending;
            try
            {
                return await session.Guard(pending.Response, timeout, operation).ConfigureAwait(false);
            }
            catch (TimeoutException exception) when (session.IsActive)
            {
                report(exception.Message);
                return null;
            }
            finally
            {
                Release(pending);
            }
        }

        private void Release(Waiter pending)
        {
            if (ReferenceEquals(waiter, pending))
            {
                waiter = null;
            }
        }

        /// <summary>Waits for the answer to one command: the first notification unless it repeats the frame seen before the write.</summary>
        private sealed class Waiter
        {
            private readonly byte[]? repeated;
            private readonly TaskCompletionSource<byte[]> completion = new TaskCompletionSource<byte[]>();
            private bool skippedRepeat;

            public Waiter(byte[]? repeated)
            {
                this.repeated = repeated;
            }

            public Task<byte[]> Response
            {
                get { return completion.Task; }
            }

            public void Offer(byte[] frame)
            {
                if (!skippedRepeat && repeated != null && frame.AsSpan().SequenceEqual(repeated))
                {
                    skippedRepeat = true;
                    return;
                }

                completion.TrySetResult(frame);
            }
        }
    }
}
