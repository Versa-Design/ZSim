using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using ZSim.Core.Devices.Bridge;

namespace ZSim.BleBridge.ConsoleMode
{
    /// <summary>
    /// An in-process pipe between a <see cref="BridgeClient"/> and a <see cref="BridgeServer"/>, so the console mode runs
    /// the same protocol code as Unity does over stdin/stdout. Requests go to the server one at a time on a pool task;
    /// the server's lines (from any Windows Runtime thread) reach the client through one pump thread, in order, never
    /// concurrently, as <see cref="IBridgeLink"/> requires.
    /// </summary>
    internal sealed class LoopbackLink : IBridgeLink
    {
        private readonly BlockingCollection<Action> toClient = new BlockingCollection<Action>(new ConcurrentQueue<Action>());
        private readonly BlockingCollection<string> toServer = new BlockingCollection<string>(new ConcurrentQueue<string>());
        private readonly Thread clientPump;
        private BridgeServer? server;
        private Task? serverLoop;
        private volatile bool open;

        public LoopbackLink()
        {
            clientPump = new Thread(PumpToClient) { IsBackground = true, Name = "loopback-to-client" };
            clientPump.Start();
        }

        public event Action? Opened;

        public event Action<string>? LineReceived;

        public event Action<string>? Closed;

        public bool IsOpen
        {
            get { return open; }
        }

        /// <summary>The server's send delegate.</summary>
        public void FromServer(string line)
        {
            Post(() => LineReceived?.Invoke(line));
        }

        public void Start(BridgeServer bridge)
        {
            server = bridge;
            open = true;
            Post(() => Opened?.Invoke());
            serverLoop = Task.Run(() => ServeAsync(bridge));
        }

        public bool Send(string line)
        {
            if (!open)
            {
                return false;
            }

            try
            {
                toServer.Add(line);
                return true;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }

        /// <summary>Stops the server (closing every link) and delivers Closed.</summary>
        public async Task StopAsync(TimeSpan budget)
        {
            open = false;
            toServer.CompleteAdding();
            if (serverLoop != null)
            {
                await Task.WhenAny(serverLoop, Task.Delay(budget)).ConfigureAwait(false);
            }

            if (server != null)
            {
                await Task.WhenAny(server.ShutdownAsync(), Task.Delay(budget)).ConfigureAwait(false);
            }

            Post(() => Closed?.Invoke("console session ended"));
            toClient.CompleteAdding();
            clientPump.Join(budget);
        }

        private async Task ServeAsync(BridgeServer bridge)
        {
            foreach (string line in toServer.GetConsumingEnumerable())
            {
                await bridge.HandleLineAsync(line).ConfigureAwait(false);
                if (bridge.IsQuitRequested)
                {
                    return;
                }
            }
        }

        private void Post(Action action)
        {
            try
            {
                toClient.Add(action);
            }
            catch (InvalidOperationException)
            {
                // Stopped.
            }
        }

        private void PumpToClient()
        {
            foreach (Action action in toClient.GetConsumingEnumerable())
            {
                try
                {
                    action();
                }
                catch (Exception exception)
                {
                    Console.Error.WriteLine("[console] link handler failed: " + exception);
                }
            }
        }
    }
}
