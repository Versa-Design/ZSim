#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace ZSim.Core.Workouts
{
    /// <summary>Which FTP test protocol, if any, a workout is (tests; see <see cref="FtpTestProtocols"/>).</summary>
    public enum FtpTestKind
    {
        None = 0,

        /// <summary>The 20-minute test: FTP = 0.95 x the best 20-minute average power.</summary>
        TwentyMinute = 1,

        /// <summary>The ramp test, +20 W per minute from 100 W: FTP = 0.75 x the best 1-minute power.</summary>
        Ramp = 2,

        /// <summary>The 8-minute test, two efforts: FTP = 0.90 x the average of the two best 8-minute powers that do not overlap.</summary>
        EightMinute = 3,
    }

    /// <summary>
    /// A structured workout: a named, ordered list of <see cref="WorkoutBlock"/>s. The same model serves the built-in
    /// library (<see cref="WorkoutLibrary"/>), .zwo import and export (<c>ZwoParser</c>, <c>ZwoWriter</c>) and the builder.
    /// </summary>
    public sealed class Workout
    {
        public Workout(
            string id,
            string name,
            IEnumerable<WorkoutBlock> blocks,
            string author = "",
            string description = "",
            string sportType = "bike",
            IEnumerable<string>? tags = null,
            FtpTestKind testProtocol = FtpTestKind.None)
        {
            Id = id ?? throw new ArgumentNullException(nameof(id));
            Name = name ?? throw new ArgumentNullException(nameof(name));
            if (blocks == null)
            {
                throw new ArgumentNullException(nameof(blocks));
            }

            Blocks = blocks.ToList().AsReadOnly();
            if (Blocks.Count == 0)
            {
                throw new ArgumentException("A workout needs at least one block.", nameof(blocks));
            }

            if (Blocks.Any(b => b == null))
            {
                throw new ArgumentException("A workout cannot contain a null block.", nameof(blocks));
            }

            Author = author ?? string.Empty;
            Description = description ?? string.Empty;
            SportType = sportType ?? "bike";
            Tags = (tags ?? Enumerable.Empty<string>()).ToList().AsReadOnly();
            TestProtocol = testProtocol;
            TotalDurationS = Blocks.Sum(b => b.DurationS);
        }

        /// <summary>Stable id (a file name or a library id); not shown to the rider.</summary>
        public string Id { get; }

        public string Name { get; }

        public string Author { get; }

        public string Description { get; }

        /// <summary>"bike" for cycling workouts (the .zwo <c>sportType</c>).</summary>
        public string SportType { get; }

        /// <summary>Tags such as "INTERVALS" or "FTP" (the .zwo <c>tags</c>).</summary>
        public IReadOnlyList<string> Tags { get; }

        public IReadOnlyList<WorkoutBlock> Blocks { get; }

        /// <summary>The FTP test protocol this workout runs, or <see cref="FtpTestKind.None"/>.</summary>
        public FtpTestKind TestProtocol { get; }

        /// <summary>The length of the whole workout in seconds.</summary>
        public double TotalDurationS { get; }

        /// <summary>True when any block asks for watts rather than a fraction of FTP.</summary>
        public bool UsesAbsolutePower
        {
            get { return Blocks.Any(b => b.UsesAbsolutePower); }
        }
    }
}
