#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
#nullable enable
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using UnityEngine;
using ZSim.Core.Devices.Bridge;
using ZSim.Core.Diagnostics;
using ZSim.Core.Threading;

namespace ZSim.Unity.Devices.Windows
{
    /// <summary>
    /// <see cref="IBridgeLink"/> over a ZSim.BleBridge.exe child process (tools/ble-bridge/PROTOCOL.md): stdin and stdout
    /// redirected, one JSON line each way. Lines are read on a background thread and posted through
    /// <see cref="MainThreadQueue"/>, so <see cref="Opened"/>, <see cref="LineReceived"/> and <see cref="Closed"/> run on
    /// Unity's main thread, in order; give the <see cref="BridgeClient"/> an <c>ImmediateDispatcher</c> (see
    /// <see cref="WindowsBleBridge"/>). A bridge that dies is started again after 1, 2, 4, 8 s (cap 8 s, reset after
    /// 30 s of uptime); <see cref="Dispose"/>, application quit and an editor domain reload end it: stdin is closed (the
    /// bridge lets a request under way finish, closes its links and exits), and a bridge still running after 2 s is
    /// killed. The bridge also exits on its own when this process dies (end of stdin, and <c>--parent</c>). No sockets:
    /// no firewall prompt.
    /// </summary>
    public sealed class BridgeProcessLink : IBridgeLink, IDisposable
    {
        public const string ExecutableName = "ZSim.BleBridge.exe";

        private const string Category = "BleBridge";
        private static readonly TimeSpan[] RestartDelays =
        {
            TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(8),
        };

        private static readonly TimeSpan StableUptime = TimeSpan.FromSeconds(30);

        // The bridge lets an operation under way finish for up to 1 s on shutdown (BridgeServerOptions.ShutdownDrain).
        private static readonly TimeSpan ExitGrace = TimeSpan.FromSeconds(2);

        private readonly object gate = new object();
        private readonly MainThreadQueue mainThread;
        private readonly StructuredLogger? log;
        private readonly string? tracePath;
        private Bridge? current;
        private Timer? restartTimer;
        private int restarts;
        private bool started;
        private bool disposed;

        /// <param name="executable">Full path of ZSim.BleBridge.exe (<see cref="FindExecutable"/>).</param>
        /// <param name="mainThread">The queue drained on Unity's main thread (ZSimRuntime.MainThread).</param>
        /// <param name="log">Lifecycle and the bridge's stderr; thread-safe.</param>
        /// <param name="tracePath">When set, the bridge writes its BLE trace there (<c>--trace</c>).</param>
        public BridgeProcessLink(string executable, MainThreadQueue mainThread, StructuredLogger? log = null, string? tracePath = null)
        {
            if (string.IsNullOrEmpty(executable))
            {
                throw new ArgumentException("The bridge executable path is required.", nameof(executable));
            }

            Executable = executable;
            this.mainThread = mainThread ?? throw new ArgumentNullException(nameof(mainThread));
            this.log = log;
            this.tracePath = tracePath;
            Application.quitting += Dispose;
#if UNITY_EDITOR
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += Dispose;
#endif
        }

        public event Action? Opened;

        public event Action<string>? LineReceived;

        public event Action<string>? Closed;

        public string Executable { get; }

        /// <summary>True while a bridge process runs; lines sent now reach it.</summary>
        public bool IsOpen
        {
            get
            {
                lock (gate)
                {
                    return current != null && !disposed;
                }
            }
        }

        /// <summary>Process id of the running bridge, for diagnostics; 0 when none.</summary>
        public int ProcessId
        {
            get
            {
                lock (gate)
                {
                    return current?.ProcessId ?? 0;
                }
            }
        }

        /// <summary>
        /// Where the bridge is: <c>StreamingAssets/BleBridge/ZSim.BleBridge.exe</c> in a player (put there by
        /// tools/ble-bridge/publish.ps1); in the editor the newest <c>dotnet build</c> output under
        /// <c>tools/ble-bridge/bin</c>, else the published copy. The environment variable ZSIM_BLE_BRIDGE overrides both.
        /// Null when none exists. Main thread only (Unity paths).
        /// </summary>
        public static string? FindExecutable()
        {
            string? overridden = Environment.GetEnvironmentVariable("ZSIM_BLE_BRIDGE");
            if (!string.IsNullOrEmpty(overridden) && File.Exists(overridden))
            {
                return Path.GetFullPath(overridden);
            }

            string published = Path.Combine(Application.streamingAssetsPath, "BleBridge", ExecutableName);
#if UNITY_EDITOR
            // Application.dataPath is <repository>/UnityProject/Assets.
            string repository = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string bin = Path.Combine(repository, "tools", "ble-bridge", "bin");
            string? newest = null;
            DateTime newestTime = DateTime.MinValue;
            if (Directory.Exists(bin))
            {
                foreach (string candidate in Directory.GetFiles(bin, ExecutableName, SearchOption.AllDirectories))
                {
                    DateTime written = File.GetLastWriteTimeUtc(candidate);
                    if (written > newestTime)
                    {
                        newest = candidate;
                        newestTime = written;
                    }
                }
            }

            if (newest != null)
            {
                return newest;
            }
#endif
            return File.Exists(published) ? published : null;
        }

        /// <summary>Starts the bridge (idempotent). Opened follows on the main thread.</summary>
        public void Start()
        {
            lock (gate)
            {
                if (started || disposed)
                {
                    return;
                }

                started = true;
            }

            Launch();
        }

        public bool Send(string line)
        {
            Bridge? bridge;
            lock (gate)
            {
                bridge = disposed ? null : current;
            }

            return bridge != null && bridge.Send(line);
        }

        /// <summary>Stops restarting and ends the bridge: closes its stdin, waits up to a second, then kills it. Idempotent.</summary>
        public void Dispose()
        {
            Bridge? bridge;
            Timer? timer;
            lock (gate)
            {
                if (disposed)
                {
                    return;
                }

                disposed = true;
                bridge = current;
                current = null;
                timer = restartTimer;
                restartTimer = null;
            }

            Application.quitting -= Dispose;
#if UNITY_EDITOR
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload -= Dispose;
#endif
            timer?.Dispose();
            bridge?.Stop(ExitGrace);
        }

        private void Launch()
        {
            Bridge bridge;
            try
            {
                bridge = Bridge.Start(this);
            }
            catch (Exception exception)
            {
                log?.Error(Category, "Could not start " + Executable, exception);
                if (File.Exists(Executable))
                {
                    ScheduleRestart(TimeSpan.Zero);
                }

                return;
            }

            bool keep;
            lock (gate)
            {
                keep = !disposed;
                if (keep)
                {
                    current = bridge;
                }
            }

            if (!keep)
            {
                bridge.Stop(ExitGrace);
                return;
            }

            log?.Info(Category, "Started " + Executable + " (pid " + bridge.ProcessId + ").");
            bridge.BeginReading();
        }

        // Called on the bridge's stdout thread once its output ended; Closed is already posted.
        private void OnBridgeEnded(Bridge bridge, TimeSpan uptime)
        {
            bool restart;
            lock (gate)
            {
                if (ReferenceEquals(current, bridge))
                {
                    current = null;
                }

                restart = !disposed;
            }

            if (restart)
            {
                ScheduleRestart(uptime);
            }
        }

        private void ScheduleRestart(TimeSpan uptime)
        {
            TimeSpan delay;
            lock (gate)
            {
                if (disposed)
                {
                    return;
                }

                restarts = uptime >= StableUptime ? 0 : restarts + 1;
                delay = RestartDelays[Math.Min(Math.Max(restarts, 1), RestartDelays.Length) - 1];
                restartTimer?.Dispose();
                restartTimer = new Timer(_ => Launch(), null, delay, Timeout.InfiniteTimeSpan);
            }

            log?.Warning(Category, "The BLE bridge stopped; starting it again in " + delay.TotalSeconds + " s.");
        }

        private void Post(Action action)
        {
            mainThread.Post(action);
        }

        /// <summary>One bridge process: its stdin writer thread, stdout reader thread and stderr reader thread.</summary>
        private sealed class Bridge
        {
            private readonly BridgeProcessLink owner;
            private readonly Process process;
            private readonly BlockingCollection<string> outgoing = new BlockingCollection<string>(new ConcurrentQueue<string>());
            private readonly Stopwatch uptime = Stopwatch.StartNew();

            private Bridge(BridgeProcessLink owner, Process process)
            {
                this.owner = owner;
                this.process = process;
                ProcessId = process.Id;
            }

            public int ProcessId { get; }

            public static Bridge Start(BridgeProcessLink owner)
            {
                string arguments = "--parent " + Process.GetCurrentProcess().Id;
                if (!string.IsNullOrEmpty(owner.tracePath))
                {
                    arguments += " --trace \"" + owner.tracePath + "\"";
                }

                var info = new ProcessStartInfo(owner.Executable, arguments)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    WorkingDirectory = Path.GetDirectoryName(owner.Executable) ?? string.Empty,
                };
                Process process = Process.Start(info) ?? throw new InvalidOperationException("Process.Start returned no process.");
                return new Bridge(owner, process);
            }

            public void BeginReading()
            {
                StartThread(WriteInput, "ble-bridge-stdin");
                StartThread(ReadErrors, "ble-bridge-stderr");
                StartThread(ReadOutput, "ble-bridge-stdout");
            }

            public bool Send(string line)
            {
                try
                {
                    outgoing.Add(line);
                    return true;
                }
                catch (InvalidOperationException)
                {
                    return false;
                }
            }

            /// <summary>Closes stdin so the bridge shuts down cleanly; kills it after <paramref name="grace"/>.</summary>
            public void Stop(TimeSpan grace)
            {
                outgoing.CompleteAdding();
                try
                {
                    if (!process.WaitForExit((int)grace.TotalMilliseconds))
                    {
                        owner.log?.Warning(Category, "The BLE bridge (pid " + ProcessId + ") did not exit in time; killing it.");
                        process.Kill();
                    }
                }
                catch (Exception exception)
                {
                    owner.log?.Debug(Category, "Stopping the BLE bridge: " + exception.Message);
                }
            }

            private static void StartThread(ThreadStart body, string name)
            {
                new Thread(body) { IsBackground = true, Name = name }.Start();
            }

            // UTF-8 without BOM on the raw stream: the framework's writer may start with a BOM.
            private void WriteInput()
            {
                try
                {
                    using (var writer = new StreamWriter(process.StandardInput.BaseStream, new UTF8Encoding(false), 16 * 1024))
                    {
                        writer.NewLine = "\n";
                        foreach (string line in outgoing.GetConsumingEnumerable())
                        {
                            writer.Write(line);
                            writer.Write('\n');
                            if (outgoing.Count == 0)
                            {
                                writer.Flush();
                            }
                        }
                    }
                }
                catch (Exception exception) when (exception is IOException || exception is ObjectDisposedException || exception is InvalidOperationException)
                {
                    // The bridge is gone; the stdout reader reports it.
                }
            }

            private void ReadOutput()
            {
                owner.Post(() => owner.Opened?.Invoke());
                try
                {
                    using (var reader = new StreamReader(process.StandardOutput.BaseStream, new UTF8Encoding(false), true, 16 * 1024))
                    {
                        string? line;
                        while ((line = reader.ReadLine()) != null)
                        {
                            if (line.Length > 0)
                            {
                                string received = line;
                                owner.Post(() => owner.LineReceived?.Invoke(received));
                            }
                        }
                    }
                }
                catch (Exception exception) when (exception is IOException || exception is ObjectDisposedException || exception is InvalidOperationException)
                {
                    owner.log?.Debug(Category, "Reading the BLE bridge: " + exception.Message);
                }

                outgoing.CompleteAdding();
                string reason = ExitReason();
                owner.log?.Info(Category, "The BLE bridge (pid " + ProcessId + ") ended: " + reason + ".");
                owner.Post(() => owner.Closed?.Invoke(reason));
                TimeSpan lived = uptime.Elapsed;
                try
                {
                    process.Dispose();
                }
                catch (Exception)
                {
                }

                owner.OnBridgeEnded(this, lived);
            }

            private void ReadErrors()
            {
                try
                {
                    using (var reader = new StreamReader(process.StandardError.BaseStream, new UTF8Encoding(false), true))
                    {
                        string? line;
                        while ((line = reader.ReadLine()) != null)
                        {
                            owner.log?.Info(Category, line);
                        }
                    }
                }
                catch (Exception exception) when (exception is IOException || exception is ObjectDisposedException || exception is InvalidOperationException)
                {
                }
            }

            private string ExitReason()
            {
                try
                {
                    if (process.WaitForExit(2000))
                    {
                        return "exit code " + process.ExitCode;
                    }
                }
                catch (Exception)
                {
                }

                return "output closed";
            }
        }
    }
}
#endif
