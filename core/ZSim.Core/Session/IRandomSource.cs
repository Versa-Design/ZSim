#nullable enable
namespace ZSim.Core.Session
{
    /// <summary>
    /// Injectable source of uniformly distributed bits. Everything random in the core (NPC brains, race fields,
    /// the virtual rider, simulated network conditions) draws from one of these, so a seed replays a session
    /// exactly. The derived draws (doubles, ranges, Gaussians) are in <see cref="RandomExtensions"/>.
    /// </summary>
    public interface IRandomSource
    {
        /// <summary>The next 64 uniformly distributed bits.</summary>
        ulong NextUInt64();
    }
}
