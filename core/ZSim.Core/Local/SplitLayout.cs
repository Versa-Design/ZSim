#nullable enable
using System;

namespace ZSim.Core.Local
{
    /// <summary>One pane of the split screen in normalised screen coordinates, origin bottom-left (as a camera viewport).</summary>
    public readonly struct PaneRect : IEquatable<PaneRect>
    {
        public PaneRect(double x, double y, double width, double height)
        {
            X = x;
            Y = y;
            Width = width;
            Height = height;
        }

        public double X { get; }

        public double Y { get; }

        public double Width { get; }

        public double Height { get; }

        public bool Equals(PaneRect other)
        {
            return X.Equals(other.X) && Y.Equals(other.Y) && Width.Equals(other.Width) && Height.Equals(other.Height);
        }

        public override bool Equals(object? obj)
        {
            return obj is PaneRect other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                return (((X.GetHashCode() * 397) ^ Y.GetHashCode()) * 397 ^ Width.GetHashCode()) * 397 ^ Height.GetHashCode();
            }
        }

        public override string ToString()
        {
            return FormattableString.Invariant($"({X:0.###}, {Y:0.###}) {Width:0.###} x {Height:0.###}");
        }
    }

    /// <summary>
    /// How the screen is divided between the riders of a local split-screen ride: one rider has it all, two
    /// share it left and right, three and four take a quarter each in reading order (first rider top-left). With three
    /// riders the bottom-right quarter is free for the standings (<see cref="SparePane"/>).
    /// </summary>
    public static class SplitLayout
    {
        public const int MaxPanes = 4;

        /// <summary>The pane of rider <paramref name="index"/> (0-based) of <paramref name="count"/>.</summary>
        public static PaneRect Pane(int index, int count)
        {
            if (count < 1 || count > MaxPanes)
            {
                throw new ArgumentOutOfRangeException(nameof(count), count, "1 to 4 panes");
            }

            if (index < 0 || index >= count)
            {
                throw new ArgumentOutOfRangeException(nameof(index), index, "0 to count - 1");
            }

            switch (count)
            {
                case 1:
                    return new PaneRect(0.0, 0.0, 1.0, 1.0);
                case 2:
                    return new PaneRect(index * 0.5, 0.0, 0.5, 1.0);
                default:
                    return Quarter(index);
            }
        }

        /// <summary>The quarter no rider uses (three riders: bottom-right); false when every part of the screen is taken.</summary>
        public static bool SparePane(int count, out PaneRect pane)
        {
            if (count == 3)
            {
                pane = Quarter(3);
                return true;
            }

            pane = default;
            return false;
        }

        private static PaneRect Quarter(int index)
        {
            return new PaneRect((index % 2) * 0.5, index < 2 ? 0.5 : 0.0, 0.5, 0.5);
        }
    }
}
