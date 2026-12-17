#nullable enable
using System;
using ZSim.Core.Trainer;

namespace ZSim.Core.Ride
{
    /// <summary>
    /// The trainer commands the ride engine produced, in order, waiting for the device layer to drain them.
    /// A fixed ring buffer: enqueueing never allocates; when it is full the oldest command is dropped (the
    /// device layer keeps only the newest anyway, "latest wins"). Single-threaded: drain it on the main thread.
    /// </summary>
    public sealed class TrainerCommandQueue
    {
        public const int DefaultCapacity = 64;

        private readonly TrainerCommand[] items;
        private int head;
        private int count;

        public TrainerCommandQueue(int capacity = DefaultCapacity)
        {
            if (capacity < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(capacity), capacity, "The queue needs room for at least one command.");
            }

            items = new TrainerCommand[capacity];
        }

        public int Capacity
        {
            get { return items.Length; }
        }

        public int Count
        {
            get { return count; }
        }

        /// <summary>Commands enqueued since construction.</summary>
        public long EnqueuedCount { get; private set; }

        /// <summary>Commands dropped because the queue was full when a newer one arrived.</summary>
        public long DroppedCount { get; private set; }

        /// <summary>Adds a command; a None command is ignored.</summary>
        public void Enqueue(in TrainerCommand command)
        {
            if (command.IsNone)
            {
                return;
            }

            if (count == items.Length)
            {
                head = (head + 1) % items.Length;
                count--;
                DroppedCount++;
            }

            items[(head + count) % items.Length] = command;
            count++;
            EnqueuedCount++;
        }

        /// <summary>Takes the oldest command.</summary>
        public bool TryDequeue(out TrainerCommand command)
        {
            if (count == 0)
            {
                command = TrainerCommand.None;
                return false;
            }

            command = items[head];
            items[head] = TrainerCommand.None;
            head = (head + 1) % items.Length;
            count--;
            return true;
        }

        /// <summary>The oldest command without taking it.</summary>
        public bool TryPeek(out TrainerCommand command)
        {
            command = count == 0 ? TrainerCommand.None : items[head];
            return count > 0;
        }

        public void Clear()
        {
            while (TryDequeue(out _))
            {
            }
        }
    }
}
