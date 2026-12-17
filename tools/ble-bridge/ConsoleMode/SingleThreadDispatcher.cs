using System;
using System.Collections.Concurrent;
using System.Threading;
using ZSim.Core.Devices;

namespace ZSim.BleBridge.ConsoleMode
{
    /// <summary>The console mode's <see cref="IDispatcher"/>: one thread runs the posted actions in order (the role Unity's main thread plays).</summary>
    internal sealed class SingleThreadDispatcher : IDispatcher, IDisposable
    {
        private readonly BlockingCollection<Action> queue = new BlockingCollection<Action>(new ConcurrentQueue<Action>());
        private readonly Thread thread;

        public SingleThreadDispatcher(string name)
        {
            thread = new Thread(Run) { IsBackground = true, Name = name };
            thread.Start();
        }

        public void Post(Action action)
        {
            if (action == null)
            {
                throw new ArgumentNullException(nameof(action));
            }

            try
            {
                queue.Add(action);
            }
            catch (InvalidOperationException)
            {
                // Disposed: the session is over.
            }
        }

        public void Dispose()
        {
            queue.CompleteAdding();
            thread.Join(TimeSpan.FromSeconds(2));
        }

        private void Run()
        {
            foreach (Action action in queue.GetConsumingEnumerable())
            {
                try
                {
                    action();
                }
                catch (Exception exception)
                {
                    Console.Error.WriteLine("[console] callback failed: " + exception);
                }
            }
        }
    }
}
