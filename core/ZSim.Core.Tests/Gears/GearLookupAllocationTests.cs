#nullable enable
using System;
using NUnit.Framework;
using ZSim.Core.Gears;

namespace ZSim.Core.Tests.Gears
{
    /// <summary>The lookups the HUD and the device layer make on every Zycle Information and BTP notification must not allocate.</summary>
    [TestFixture]
    public class GearLookupAllocationTests
    {
        [Test]
        public void LookingUpGearsLikeTheHudDoesNotAllocate()
        {
            GearTable table = TestGears.Table(TestGears.Infinity1x20Cogs());
            int sink = 0;
            Action lookup = () =>
            {
                table.TryGetGearIndex(1, 7, out int index);
                sink += index + table.SnapToGear(1.38) + (int)table.GetRatio(index) + table.GetGear(3).Sprocket;
            };

            for (int i = 0; i < 50; i++)
            {
                lookup();
            }

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 5000; i++)
            {
                lookup();
            }

            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            Assert.Multiple(() =>
            {
                Assert.That(allocated, Is.EqualTo(0), "bytes allocated over 5000 lookups");
                Assert.That(sink, Is.GreaterThan(0));
            });
        }
    }
}
