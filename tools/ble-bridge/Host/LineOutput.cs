using System;
using System.Collections.Concurrent;
using System.IO;
using System.Text;
using System.Threading;

namespace ZSim.BleBridge.Host
{
    /// <summary>
    /// The single writer of a line stream: any thread enqueues, one thread writes, so lines never interleave and keep
    /// their order (Windows Runtime callbacks arrive on many threads). UTF-8 without BOM, LF endings, flushed whenever
    /// the queue runs empty. A broken pipe (the host went away) silently drops what follows.
    /// </summary>
    internal sealed class LineOutput : IDisposable
    {
        private readonly BlockingCollection<string> queue = new BlockingCollection<string>(new ConcurrentQueue<string>());
        private readonly TextWriter writer;
        private readonly Thread thread;
        private volatile bool broken;
        private int disposed;

        public LineOutput(Stream stream, string name)
        {
            writer = new StreamWriter(stream, new UTF8Encoding(false), 64 * 1024) { NewLine = "\n", AutoFlush = false };
            thread = new Thread(Run) { IsBackground = true, Name = name };
            thread.Start();
        }

        public void Enqueue(string line)
        {
            if (broken || Volatile.Read(ref disposed) != 0)
            {
                return;
            }

            try
            {
                queue.Add(line);
            }
            catch (Exception exception) when (exception is InvalidOperationException || exception is ObjectDisposedException)
            {
                // Completed or disposed: shutting down; a late Windows Runtime callback is dropped.
            }
        }

        /// <summary>Stops accepting lines and waits up to <paramref name="wait"/> for the queued ones to be written.</summary>
        public void Complete(TimeSpan wait)
        {
            if (Volatile.Read(ref disposed) != 0)
            {
                return;
            }

            queue.CompleteAdding();
            thread.Join(wait);
        }

        public void Dispose()
        {
            Complete(TimeSpan.FromSeconds(2));
            if (Interlocked.Exchange(ref disposed, 1) != 0)
            {
                return;
            }

            if (!thread.IsAlive)
            {
                queue.Dispose();
                try
                {
                    writer.Dispose();
                }
                catch (IOException)
                {
                    // The other end is gone.
                }
            }
        }

        private void Run()
        {
            try
            {
                foreach (string line in queue.GetConsumingEnumerable())
                {
                    writer.Write(line);
                    writer.Write('\n');
                    if (queue.Count == 0)
                    {
                        writer.Flush();
                    }
                }

                writer.Flush();
            }
            catch (IOException)
            {
                broken = true;
            }
            catch (ObjectDisposedException)
            {
                broken = true;
            }
        }
    }
}
