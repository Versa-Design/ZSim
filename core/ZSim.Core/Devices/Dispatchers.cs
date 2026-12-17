#nullable enable
using System;
using System.Collections.Generic;

namespace ZSim.Core.Devices
{
    /// <summary>
    /// Where device callbacks run. Platform plugins call back on their own threads; everything the core does with those
    /// callbacks is posted here and runs on the single thread that pumps the dispatcher (Unity's main thread, through MainThreadQueue).
    /// </summary>
    public interface IDispatcher
    {
        /// <summary>Queues <paramref name="action"/>; safe to call from any thread.</summary>
        void Post(Action action);
    }

    /// <summary>
    /// Runs every action at once on the posting thread. Only for tests and for sources that already call back on the
    /// main thread (the demo bike); never for a platform plugin.
    /// </summary>
    public sealed class ImmediateDispatcher : IDispatcher
    {
        public static readonly ImmediateDispatcher Instance = new ImmediateDispatcher();

        public void Post(Action action)
        {
            if (action == null)
            {
                throw new ArgumentNullException(nameof(action));
            }

            action();
        }
    }

    /// <summary>
    /// A first-in first-out queue that any thread may post to and one thread drains with <see cref="Pump"/>, typically
    /// once per frame. Actions run in the order they were posted; an action posted while pumping runs in the same pump
    /// (after the ones already queued) unless the budget is used up.
    /// </summary>
    public sealed class QueuedDispatcher : IDispatcher
    {
        private readonly object gate = new object();
        private readonly Queue<Action> queue = new Queue<Action>();

        /// <summary>Actions waiting for the next <see cref="Pump"/>.</summary>
        public int PendingCount
        {
            get
            {
                lock (gate)
                {
                    return queue.Count;
                }
            }
        }

        public void Post(Action action)
        {
            if (action == null)
            {
                throw new ArgumentNullException(nameof(action));
            }

            lock (gate)
            {
                queue.Enqueue(action);
            }
        }

        /// <summary>
        /// Runs queued actions on the calling thread until the queue is empty or <paramref name="maxActions"/> have run,
        /// and returns how many ran. An exception thrown by an action propagates; the actions after it stay queued.
        /// </summary>
        public int Pump(int maxActions = int.MaxValue)
        {
            int executed = 0;
            while (executed < maxActions)
            {
                Action next;
                lock (gate)
                {
                    if (queue.Count == 0)
                    {
                        break;
                    }

                    next = queue.Dequeue();
                }

                executed++;
                next();
            }

            return executed;
        }
    }
}
