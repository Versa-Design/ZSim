#nullable enable
using System;

namespace ZSim.Core.Routes
{
    /// <summary>Kind of route segment: green-jersey sprint, KOM climb or the lap of a circuit.</summary>
    public enum SegmentType
    {
        Sprint = 0,
        Kom = 1,
        Lap = 2,
    }

    /// <summary>The segment type ids used in route.json (<c>"type": "sprint"</c>).</summary>
    public static class SegmentTypeIds
    {
        public static string ToId(SegmentType type)
        {
            switch (type)
            {
                case SegmentType.Sprint:
                    return "sprint";
                case SegmentType.Kom:
                    return "kom";
                case SegmentType.Lap:
                    return "lap";
                default:
                    throw new ArgumentOutOfRangeException(nameof(type), type, "Unknown segment type.");
            }
        }

        /// <summary>Parses a segment type id, ignoring case; false for null, empty or unknown ids.</summary>
        public static bool TryParse(string? id, out SegmentType type)
        {
            switch (id == null ? string.Empty : id.Trim().ToLowerInvariant())
            {
                case "sprint":
                    type = SegmentType.Sprint;
                    return true;
                case "kom":
                    type = SegmentType.Kom;
                    return true;
                case "lap":
                    type = SegmentType.Lap;
                    return true;
                default:
                    type = SegmentType.Sprint;
                    return false;
            }
        }
    }

    /// <summary>
    /// A stretch of the route with a name: a sprint, a KOM climb or the lap of a circuit. The lap segment of a
    /// circuit is the part that repeats; whatever precedes it is the lead-in (see <see cref="RouteTrack.LapAt"/>).
    /// </summary>
    public sealed class RouteSegment
    {
        public RouteSegment(string id, SegmentType type, double startS, double endS, string name)
        {
            Id = id ?? throw new ArgumentNullException(nameof(id));
            Type = type;
            StartS = startS;
            EndS = endS;
            Name = name ?? throw new ArgumentNullException(nameof(name));
        }

        public string Id { get; }

        public SegmentType Type { get; }

        /// <summary>Route distance where the segment starts, in metres.</summary>
        public double StartS { get; }

        /// <summary>Route distance where the segment ends, in metres.</summary>
        public double EndS { get; }

        public string Name { get; }

        public double LengthM
        {
            get { return EndS - StartS; }
        }

        /// <summary>True when <paramref name="s"/> lies on the segment, both ends included.</summary>
        public bool Contains(double s)
        {
            return s >= StartS && s <= EndS;
        }
    }
}
