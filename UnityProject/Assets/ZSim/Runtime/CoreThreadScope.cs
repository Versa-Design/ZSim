#nullable enable
using System;
using System.Threading;

namespace ZSim.Unity
{
    /// <summary>
    /// Runs core code on the main thread without Unity's <see cref="SynchronizationContext"/>. The core's async device
    /// code awaits with ConfigureAwait(false) and relies on the continuation running inline on the thread that completes
    /// the task, which is the dispatcher pump on the main thread. .NET never inlines such a
    /// continuation on a thread whose synchronisation context is not the default one, and Unity's main thread carries
    /// UnitySynchronizationContext, so without this scope the continuations hop to the thread pool and the controllers
    /// change state and raise their events off the main thread ("can only be called from the main thread").
    /// Use around every pump, tick and call into the device controllers: <c>using (CoreThreadScope.Enter()) { ... }</c>.
    /// </summary>
    public readonly struct CoreThreadScope : IDisposable
    {
        private readonly SynchronizationContext? previous;
        private readonly bool entered;

        private CoreThreadScope(SynchronizationContext? previous)
        {
            this.previous = previous;
            entered = true;
        }

        public static CoreThreadScope Enter()
        {
            SynchronizationContext? previous = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(null);
            return new CoreThreadScope(previous);
        }

        public void Dispose()
        {
            if (entered)
            {
                SynchronizationContext.SetSynchronizationContext(previous);
            }
        }
    }
}
