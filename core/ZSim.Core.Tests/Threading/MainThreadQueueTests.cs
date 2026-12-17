#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using ZSim.Core.Threading;

namespace ZSim.Core.Tests.Threading
{
    [TestFixture]
    public class MainThreadQueueTests
    {
        [Test]
        public void ItemsRunInPostOrderOnTheDrainingThread()
        {
            var queue = new MainThreadQueue();
            var order = new List<int>();
            var threads = new List<int>();
            for (int i = 1; i <= 3; i++)
            {
                int n = i;
                queue.Post(() =>
                {
                    order.Add(n);
                    threads.Add(Environment.CurrentManagedThreadId);
                });
            }

            Assert.That(queue.PendingCount, Is.EqualTo(3));
            int executed = queue.Drain();

            Assert.Multiple(() =>
            {
                Assert.That(executed, Is.EqualTo(3));
                Assert.That(order, Is.EqualTo(new[] { 1, 2, 3 }));
                Assert.That(threads, Is.All.EqualTo(Environment.CurrentManagedThreadId));
                Assert.That(queue.PendingCount, Is.Zero);
                Assert.That(queue.Drain(), Is.Zero, "nothing left");
            });
        }

        [Test]
        public void AnItemPostedFromAnotherThreadRunsOnTheOwner()
        {
            // Blocking waits, not await: an awaited continuation may resume on another pool thread, and these
            // tests need to stay on the thread that created the queue.
            var queue = new MainThreadQueue();
            int ranOn = -1;
            int postedFrom = Task.Run(() =>
            {
                queue.Post(() => ranOn = Environment.CurrentManagedThreadId);
                return Environment.CurrentManagedThreadId;
            }).GetAwaiter().GetResult();

            queue.Drain();

            Assert.Multiple(() =>
            {
                Assert.That(postedFrom, Is.Not.EqualTo(Environment.CurrentManagedThreadId), "the test needs a second thread");
                Assert.That(ranOn, Is.EqualTo(Environment.CurrentManagedThreadId));
                Assert.That(queue.OwnerThreadId, Is.EqualTo(Environment.CurrentManagedThreadId));
            });
        }

        [Test]
        public void AnItemPostedDuringADrainWaitsForTheNextDrain()
        {
            var queue = new MainThreadQueue();
            int runs = 0;
            void SelfReposting()
            {
                runs++;
                queue.Post(SelfReposting);
            }

            queue.Post(SelfReposting);

            Assert.Multiple(() =>
            {
                Assert.That(queue.Drain(), Is.EqualTo(1), "first drain");
                Assert.That(runs, Is.EqualTo(1));
                Assert.That(queue.PendingCount, Is.EqualTo(1));
                Assert.That(queue.Drain(), Is.EqualTo(1), "second drain");
                Assert.That(runs, Is.EqualTo(2));
            });
        }

        [Test]
        public void DrainHonoursTheItemBudgetAndKeepsTheOrder()
        {
            var queue = new MainThreadQueue();
            var order = new List<int>();
            for (int i = 1; i <= 5; i++)
            {
                int n = i;
                queue.Post(() => order.Add(n));
            }

            Assert.Multiple(() =>
            {
                Assert.That(queue.Drain(2), Is.EqualTo(2));
                Assert.That(queue.PendingCount, Is.EqualTo(3));
            });

            queue.Post(() => order.Add(6));

            Assert.Multiple(() =>
            {
                Assert.That(queue.Drain(0), Is.Zero, "a zero budget runs nothing");
                Assert.That(queue.Drain(), Is.EqualTo(4), "leftovers, then the newly posted item");
                Assert.That(order, Is.EqualTo(new[] { 1, 2, 3, 4, 5, 6 }));
            });
        }

        [Test]
        public void AFailingItemIsReportedAndTheDrainContinues()
        {
            var failures = new List<Exception>();
            var queue = new MainThreadQueue(failures.Add);
            bool secondRan = false;
            queue.Post(() => throw new InvalidOperationException("boom"));
            queue.Post(() => secondRan = true);

            int executed = queue.Drain();

            Assert.Multiple(() =>
            {
                Assert.That(executed, Is.EqualTo(2));
                Assert.That(secondRan, Is.True);
                Assert.That(failures, Has.Count.EqualTo(1));
                Assert.That(failures[0], Is.TypeOf<InvalidOperationException>().With.Message.EqualTo("boom"));
            });
        }

        [Test]
        public void WithoutAHandlerTheExceptionPropagatesAndTheNextDrainContinues()
        {
            var queue = new MainThreadQueue();
            bool secondRan = false;
            queue.Post(() => throw new InvalidOperationException("boom"));
            queue.Post(() => secondRan = true);

            Assert.Throws<InvalidOperationException>(() => queue.Drain());
            Assert.Multiple(() =>
            {
                Assert.That(secondRan, Is.False, "the drain stopped at the failing item");
                Assert.That(queue.PendingCount, Is.EqualTo(1));
                Assert.That(queue.Drain(), Is.EqualTo(1));
                Assert.That(secondRan, Is.True);
            });
        }

        [Test]
        public void DrainingFromAnotherThreadIsAProgrammingError()
        {
            var queue = new MainThreadQueue();
            queue.Post(() => { });

            InvalidOperationException? error = Assert.ThrowsAsync<InvalidOperationException>(() => Task.Run(() => queue.Drain()));

            Assert.Multiple(() =>
            {
                Assert.That(error!.Message, Does.Contain("owner"));
                Assert.That(queue.PendingCount, Is.EqualTo(1), "nothing was consumed");
            });
        }

        [Test]
        public void BindToCurrentThreadMovesOwnership()
        {
            var queue = new MainThreadQueue();
            queue.Post(() => { });

            int executed = Task.Run(() =>
            {
                queue.BindToCurrentThread();
                return queue.Drain();
            }).GetAwaiter().GetResult();

            Assert.Multiple(() =>
            {
                Assert.That(executed, Is.EqualTo(1));
                Assert.That(queue.IsOwnerThread, Is.False, "the test thread is no longer the owner");
            });
        }

        [Test]
        public void ConcurrentProducersLoseNothing()
        {
            const int Producers = 4;
            const int ItemsPerProducer = 2000;
            var queue = new MainThreadQueue();
            int counter = 0;
            using var start = new ManualResetEventSlim(false);
            var tasks = new Task[Producers];
            for (int p = 0; p < Producers; p++)
            {
                tasks[p] = Task.Run(() =>
                {
                    start.Wait();
                    for (int i = 0; i < ItemsPerProducer; i++)
                    {
                        queue.Post(() => counter++);
                    }
                });
            }

            start.Set();
            int drained = 0;
            while (!Task.WaitAll(tasks, 0) || queue.PendingCount > 0)
            {
                drained += queue.Drain();
            }

            Assert.Multiple(() =>
            {
                Assert.That(drained, Is.EqualTo(Producers * ItemsPerProducer));
                Assert.That(counter, Is.EqualTo(Producers * ItemsPerProducer));
            });
        }

        [Test]
        public void ArgumentsAreValidated()
        {
            var queue = new MainThreadQueue();

            Assert.Multiple(() =>
            {
                Assert.Throws<ArgumentNullException>(() => queue.Post(null!));
                Assert.Throws<ArgumentOutOfRangeException>(() => queue.Drain(-1));
            });
        }
    }
}
