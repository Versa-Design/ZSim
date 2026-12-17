#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ZSim.Core.Protocol.Ftms;

namespace ZSim.Core.Devices
{
    /// <summary>
    /// Serialises Fitness Machine Control Point writes: one request in flight, completed
    /// by the indication that names its op code (<c>80 op result</c>) or by a timeout (2 s by default), then the next.
    /// Coalescable requests (simulation parameters) follow "latest wins": while one is in flight, a new one replaces the
    /// coalescable request waiting at the tail of the queue, and both callers get the result of the write that went out.
    /// </summary>
    /// <remarks>
    /// Single-threaded: call it from the dispatcher thread, and let the write task complete there too (the controllers
    /// write through a <c>DispatchedGattClient</c>). Time comes from the injected clock; <see cref="Tick"/> checks
    /// the timeout. An indication whose op code differs from the request in flight (a late answer to a request that
    /// timed out) is ignored; a late answer with the same op code is indistinguishable and completes the request in flight.
    /// </remarks>
    public sealed class ControlWriteQueue
    {
        public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(2);

        private readonly IClock clock;
        private readonly Func<byte[], Task> write;
        private readonly LinkedList<Request> pending = new LinkedList<Request>();
        private readonly Queue<KeyValuePair<Request, ControlResult>> completions = new Queue<KeyValuePair<Request, ControlResult>>();
        private Request? inFlight;
        private bool draining;
        private bool closed;
        private ControlResult closedResult = ControlResult.Disconnected;

        /// <param name="clock">Time source for the timeout.</param>
        /// <param name="write">Writes one frame to the control point with a Write Request; its task may complete before or after the indication.</param>
        /// <param name="timeout">How long to wait for the matching indication (default 2 s).</param>
        public ControlWriteQueue(IClock clock, Func<byte[], Task> write, TimeSpan? timeout = null)
        {
            this.clock = clock ?? throw new ArgumentNullException(nameof(clock));
            this.write = write ?? throw new ArgumentNullException(nameof(write));
            Timeout = timeout ?? DefaultTimeout;
        }

        public TimeSpan Timeout { get; }

        /// <summary>True while a request waits for its indication.</summary>
        public bool IsBusy
        {
            get { return inFlight != null; }
        }

        /// <summary>Requests queued behind the one in flight.</summary>
        public int PendingCount
        {
            get { return pending.Count; }
        }

        /// <summary>Op code of the request in flight, or null.</summary>
        public FtmsOpCode? InFlightOpCode
        {
            get { return inFlight == null ? (FtmsOpCode?)null : (FtmsOpCode)inFlight.OpCode; }
        }

        /// <summary>True once <see cref="Close"/> was called; every later request completes at once with the closing result.</summary>
        public bool IsClosed
        {
            get { return closed; }
        }

        /// <summary>
        /// Queues a control point frame (op code first). The task completes with the mapped indication result,
        /// <see cref="ControlResult.Timeout"/>, <see cref="ControlResult.OperationFailed"/> when the write itself fails,
        /// or the result given to <see cref="Close"/>.
        /// </summary>
        public Task<ControlResult> EnqueueAsync(byte[] frame, bool coalesce = false)
        {
            if (frame == null || frame.Length == 0)
            {
                throw new ArgumentException("A control point frame starts with its op code.", nameof(frame));
            }

            if (closed)
            {
                return Task.FromResult(closedResult);
            }

            LinkedListNode<Request>? tail = pending.Last;
            if (coalesce && tail != null && tail.Value.Coalescable && tail.Value.OpCode == frame[0])
            {
                tail.Value.Frame = frame;
                return tail.Value.Completion.Task;
            }

            var request = new Request(frame, coalesce);
            pending.AddLast(request);
            Drain();
            return request.Completion.Task;
        }

        /// <summary>
        /// Offers a control point indication; true when it completed the request in flight. Malformed indications and
        /// indications for another op code are ignored.
        /// </summary>
        public bool HandleIndication(ReadOnlySpan<byte> indication)
        {
            if (!FtmsControlPointCodec.TryDecodeResponse(indication, out FtmsControlPointResponse response))
            {
                return false;
            }

            Request? request = inFlight;
            if (request == null || request.OpCode != (byte)response.RequestOpCode)
            {
                return false;
            }

            Complete(request, ControlResults.FromFtms(response.Result));
            return true;
        }

        /// <summary>Times out the request in flight once its deadline has passed.</summary>
        public void Tick()
        {
            Request? request = inFlight;
            if (request != null && clock.Now >= request.Deadline)
            {
                Complete(request, ControlResult.Timeout);
            }
        }

        /// <summary>Completes the queued requests (not the one in flight) with <paramref name="result"/>.</summary>
        public void CancelPending(ControlResult result)
        {
            while (pending.First != null)
            {
                Request request = pending.First.Value;
                pending.RemoveFirst();
                request.Done = true;
                completions.Enqueue(new KeyValuePair<Request, ControlResult>(request, result));
            }

            Drain();
        }

        /// <summary>Completes every request, the one in flight included, with <paramref name="result"/> and refuses later ones the same way.</summary>
        public void Close(ControlResult result)
        {
            closed = true;
            closedResult = result;
            Request? current = inFlight;
            if (current != null)
            {
                inFlight = null;
                current.Done = true;
                completions.Enqueue(new KeyValuePair<Request, ControlResult>(current, result));
            }

            CancelPending(result);
        }

        private void Complete(Request request, ControlResult result)
        {
            if (request.Done)
            {
                return;
            }

            request.Done = true;
            if (ReferenceEquals(inFlight, request))
            {
                inFlight = null;
            }

            completions.Enqueue(new KeyValuePair<Request, ControlResult>(request, result));
            Drain();
        }

        // Sends the next request before completing the previous one, so that a caller who enqueues from its continuation
        // lines up behind requests that were already waiting. Re-entrant calls just return: the outer loop finishes.
        private void Drain()
        {
            if (draining)
            {
                return;
            }

            draining = true;
            try
            {
                while (true)
                {
                    if (inFlight == null && !closed && pending.First != null)
                    {
                        Request next = pending.First.Value;
                        pending.RemoveFirst();
                        Send(next);
                        continue;
                    }

                    if (completions.Count > 0)
                    {
                        KeyValuePair<Request, ControlResult> completion = completions.Dequeue();
                        completion.Key.Completion.TrySetResult(completion.Value);
                        continue;
                    }

                    break;
                }
            }
            finally
            {
                draining = false;
            }
        }

        private void Send(Request request)
        {
            inFlight = request;
            request.Deadline = clock.Now + Timeout;
            Task sent;
            try
            {
                sent = write(request.Frame) ?? Task.CompletedTask;
            }
            catch (Exception)
            {
                Complete(request, ControlResult.OperationFailed);
                return;
            }

            sent.ContinueWith(
                finished =>
                {
                    if (finished.IsFaulted || finished.IsCanceled)
                    {
                        _ = finished.Exception;
                        Complete(request, ControlResult.OperationFailed);
                    }
                },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }

        private sealed class Request
        {
            public Request(byte[] frame, bool coalescable)
            {
                Frame = frame;
                Coalescable = coalescable;
                OpCode = frame[0];
            }

            public byte[] Frame { get; set; }

            public bool Coalescable { get; }

            public byte OpCode { get; }

            public TaskCompletionSource<ControlResult> Completion { get; } = new TaskCompletionSource<ControlResult>();

            public TimeSpan Deadline { get; set; }

            public bool Done { get; set; }
        }
    }
}
