#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;

namespace ZSim.Core.Threading
{
    /// <summary>
    /// Hands work from device callback threads to the thread that owns the simulation. Any thread may <see cref="Post"/> an item;
    /// the owner thread calls
    /// <see cref="Drain"/> once per frame (in Unity, from a MonoBehaviour's Update) and the items run there,
    /// in the order they were posted.
    /// </summary>
    /// <remarks>
    /// A drain swaps the pending buffer at most once, so a call always terminates even when items post new
    /// items: an item posted after the swap waits for the next drain. An item that throws does not stop the
    /// drain; its exception goes to the handler given to the constructor, or propagates out of <see cref="Drain"/>
    /// when there is none, in both cases after the item has been removed. Posting allocates only when the
    /// buffers grow; draining never allocates.
    /// </remarks>
    public sealed class MainThreadQueue
    {
        private readonly object gate = new object();
        private readonly Action<Exception>? onItemFailed;
        private Queue<Action> pending = new Queue<Action>();
        private Queue<Action> draining = new Queue<Action>();
        private int ownerThreadId;

        /// <param name="onItemFailed">
        /// Receives the exception of an item that throws. When null, the exception propagates out of <see cref="Drain"/>.
        /// </param>
        public MainThreadQueue(Action<Exception>? onItemFailed = null)
        {
            this.onItemFailed = onItemFailed;
            ownerThreadId = Environment.CurrentManagedThreadId;
        }

        /// <summary>Managed id of the only thread allowed to drain: the creating thread, until <see cref="BindToCurrentThread"/> is called.</summary>
        public int OwnerThreadId => Volatile.Read(ref ownerThreadId);

        public bool IsOwnerThread => Environment.CurrentManagedThreadId == OwnerThreadId;

        /// <summary>Items waiting to run, including those left over by a budgeted drain. Exact on the owner thread, approximate elsewhere.</summary>
        public int PendingCount
        {
            get
            {
                int waiting;
                lock (gate)
                {
                    waiting = pending.Count;
                }

                return waiting + draining.Count;
            }
        }

        /// <summary>Makes the calling thread the owner. Call once, from the thread that will drain.</summary>
        public void BindToCurrentThread()
        {
            Volatile.Write(ref ownerThreadId, Environment.CurrentManagedThreadId);
        }

        /// <summary>Queues an item to run on the owner thread. Safe to call from any thread.</summary>
        public void Post(Action item)
        {
            if (item is null)
            {
                throw new ArgumentNullException(nameof(item));
            }

            lock (gate)
            {
                pending.Enqueue(item);
            }
        }

        /// <summary>
        /// Runs queued items on the calling thread, which must be the owner, and returns how many ran.
        /// Items left over by a previous budgeted drain run first.
        /// </summary>
        /// <param name="maxItems">Upper bound on the items run by this call; the rest stay queued in order.</param>
        public int Drain(int maxItems = int.MaxValue)
        {
            if (!IsOwnerThread)
            {
                throw new InvalidOperationException(
                    "MainThreadQueue.Drain called on thread " + Environment.CurrentManagedThreadId
                    + "; the owner is thread " + OwnerThreadId + ".");
            }

            if (maxItems < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxItems));
            }

            int executed = 0;
            bool swapped = false;
            while (executed < maxItems)
            {
                if (draining.Count == 0)
                {
                    if (swapped)
                    {
                        break;
                    }

                    lock (gate)
                    {
                        if (pending.Count == 0)
                        {
                            break;
                        }

                        Queue<Action> full = pending;
                        pending = draining;
                        draining = full;
                    }

                    swapped = true;
                }

                Action item = draining.Dequeue();
                executed++;
                try
                {
                    item();
                }
                catch (Exception e) when (onItemFailed != null)
                {
                    onItemFailed(e);
                }
            }

            return executed;
        }
    }
}
