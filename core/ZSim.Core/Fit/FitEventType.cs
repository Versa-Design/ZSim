#nullable enable
namespace ZSim.Core.Fit
{
    /// <summary>Profile type <c>event_type</c>: what happened to the event of an <c>event</c>, <c>lap</c>, <c>session</c> or <c>activity</c> message.</summary>
    public enum FitEventType : byte
    {
        Start = 0,
        Stop = 1,
        StopAll = 4,
    }
}
