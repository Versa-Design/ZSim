#nullable enable
using System;
using ZSim.Core.Gears;

namespace ZSim.Core.Tests.Gears
{
    /// <summary>
    /// Cog answers and gear tables for the tests. The app holds no drivetrain of a ZBike Infinity: it builds the table
    /// from what the bike answers to Get Cogs, so the tests bring their own answers.
    /// </summary>
    internal static class TestGears
    {
        private static readonly int[] OneRing = { 52 };
        private static readonly int[] TwentySprockets = { 85, 73, 61, 52, 44, 38, 33, 29, 26, 23, 21, 19, 17, 15, 14, 13, 12, 11, 10, 9 };

        /// <summary>The table of <see cref="Infinity1x20Cogs"/>: 20 gears, 0.61 to 5.78.</summary>
        public static GearTable Infinity1x20 { get; } = Table(Infinity1x20Cogs());

        /// <summary>
        /// The answer of an Infinity with one 52-tooth chainring and twenty sprockets from 85 to 9 (the vector
        /// zycle_command_cogs_default_notification). A new array on every call.
        /// </summary>
        public static byte[] Infinity1x20Cogs()
        {
            return Cogs(OneRing, TwentySprockets);
        }

        /// <summary>Tooth counts in the 26-octet layout of Get Cogs: chainrings from the smallest, sprockets from the largest, the rest zero.</summary>
        public static byte[] Cogs(ReadOnlySpan<int> chainrings, ReadOnlySpan<int> sprocketsLargestFirst)
        {
            if (chainrings.Length > GearTable.ChainringSlots || sprocketsLargestFirst.Length > GearTable.CogsLength - GearTable.ChainringSlots)
            {
                throw new ArgumentException("Too many chainrings or sprockets for the layout.");
            }

            byte[] cogs = new byte[GearTable.CogsLength];
            for (int i = 0; i < chainrings.Length; i++)
            {
                cogs[i] = checked((byte)chainrings[i]);
            }

            for (int j = 0; j < sprocketsLargestFirst.Length; j++)
            {
                cogs[GearTable.ChainringSlots + j] = checked((byte)sprocketsLargestFirst[j]);
            }

            return cogs;
        }

        /// <summary>The table of a cog answer; throws when it names no chainring or no sprocket.</summary>
        public static GearTable Table(ReadOnlySpan<byte> cogs)
        {
            return GearTable.TryCreate(cogs, out GearTable? table) ? table : throw new ArgumentException("The cogs name no chainring or no sprocket.");
        }
    }
}
