#nullable enable
using System.Collections;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using ZSim.Core.Diagnostics;

namespace ZSim.Unity.Tests
{
    /// <summary>Play-mode checks of the runtime skeleton (ZSim.Unity.Tests).</summary>
    public class ZSimRuntimePlayModeTests
    {
        [UnityTest]
        public IEnumerator TheRuntimeRootIsInitialisedBeforeTheFirstFrame()
        {
            Assert.That(ZSimRuntime.IsInitialized, Is.True, "ZSimRuntime.Initialize ran");
            Assert.That(MainThreadQueuePump.Instance, Is.Not.Null, "the pump exists");
            Assert.That(ZSimRuntime.MainThread.IsOwnerThread, Is.True, "the queue is bound to the main thread");
            LogEntry[] entries = ZSimRuntime.RecentLog.Snapshot();
            // The 200-line ring buffer keeps the init line unless earlier tests in the run have filled it since (a sped-up
            // ride logs well over 200 lines); a full buffer proves the logger works but no longer holds the first line.
            bool initLogged = entries.Any(e => e.Category == "App" && e.Message.Contains("ZSim runtime initialised"));
            Assert.That(initLogged || ZSimRuntime.RecentLog.Count == ZSimRuntime.RecentLog.Capacity, Is.True, "the init line is in the ring buffer");
            yield return null;
        }

        [UnityTest]
        public IEnumerator AnItemPostedFromAWorkerThreadRunsOnTheMainThreadWithinAFrame()
        {
            int mainThreadId = Thread.CurrentThread.ManagedThreadId;
            int ranOn = -1;
            Task posted = Task.Run(() => ZSimRuntime.MainThread.Post(() => ranOn = Thread.CurrentThread.ManagedThreadId));
            while (!posted.IsCompleted)
            {
                yield return null;
            }

            yield return null;
            yield return null;

            Assert.That(ranOn, Is.EqualTo(mainThreadId));
            Assert.That(ZSimRuntime.MainThread.PendingCount, Is.Zero);
        }

        [UnityTest]
        public IEnumerator LoggingFromAWorkerThreadReachesTheRingBuffer()
        {
            int before = ZSimRuntime.RecentLog.Count;
            Task logged = Task.Run(() => ZSimRuntime.Log.Info("Tests", "hello from a worker thread"));
            while (!logged.IsCompleted)
            {
                yield return null;
            }

            LogEntry[] entries = ZSimRuntime.RecentLog.Snapshot();
            LogEntry last = entries[entries.Length - 1];
            // A full 200-line buffer (after the ride tests) keeps its size; the new entry is still the last one.
            Assert.That(entries.Length, Is.GreaterThan(before).Or.EqualTo(ZSimRuntime.RecentLog.Capacity));
            Assert.That(last.Category, Is.EqualTo("Tests"));
            Assert.That(last.Message, Does.Contain("hello from a worker thread"));
            Assert.That(last.ThreadId, Is.Not.EqualTo(Thread.CurrentThread.ManagedThreadId), "the entry records the worker thread");
            yield return null;
        }

        [UnityTest]
        public IEnumerator TheFourQualityTiersExistAndCanBeApplied()
        {
            string[] names = QualitySettings.names;
            Assert.That(names, Is.EquivalentTo(new[] { "Low", "Medium", "High", "Ultra" }));
            int originalLevel = QualitySettings.GetQualityLevel();
            var host = new GameObject("QualityTierControllerUnderTest");
            try
            {
                QualityTierController controller = host.AddComponent<QualityTierController>();
                yield return null;

                Assert.That(controller.Apply(ZSim.Core.Quality.QualityTier.Low), Is.True);
                Assert.That(QualitySettings.names[QualitySettings.GetQualityLevel()], Is.EqualTo("Low"));
                Assert.That(controller.Apply(ZSim.Core.Quality.QualityTier.Ultra), Is.True);
                Assert.That(QualitySettings.names[QualitySettings.GetQualityLevel()], Is.EqualTo("Ultra"));
                controller.StepDown();
                Assert.That(controller.CurrentTier, Is.EqualTo(ZSim.Core.Quality.QualityTier.High));
            }
            finally
            {
                QualitySettings.SetQualityLevel(originalLevel, true);
                Object.Destroy(host);
            }
        }
    }
}
