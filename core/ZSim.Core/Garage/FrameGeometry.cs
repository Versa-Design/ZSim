#nullable enable
using System;

namespace ZSim.Core.Garage
{
    /// <summary>The five frame sizes; the rider's height picks one (<see cref="FrameGeometry.SizeFor"/>).</summary>
    public enum FrameSize
    {
        XS = 0,
        S = 1,
        M = 2,
        L = 3,
        XL = 4,
    }

    /// <summary>The handlebar a frame comes with, and so where the hands go.</summary>
    public enum BarKind
    {
        /// <summary>A round drop bar; hands on the hoods.</summary>
        Drop = 0,

        /// <summary>An integrated aero bar with a flat top; hands on the hoods.</summary>
        AeroDrop = 1,

        /// <summary>A base bar with aero extensions; forearms on the pads, hands at the extensions' ends.</summary>
        Extensions = 2,

        /// <summary>A drop bar whose drops flare out; hands on the hoods.</summary>
        FlaredDrop = 3,

        /// <summary>A wide flat bar; hands on the grips.</summary>
        Flat = 4,

        /// <summary>A shallow round drop bar on a quill stem; hands on the hoods.</summary>
        ClassicDrop = 5,
    }

    /// <summary>A point of the bike seen from the side: height over the ground and distance ahead of the bottom bracket, m.</summary>
    public readonly struct BikePoint : IEquatable<BikePoint>
    {
        public BikePoint(double y, double z)
        {
            Y = y;
            Z = z;
        }

        public double Y { get; }

        public double Z { get; }

        public static BikePoint operator +(BikePoint a, BikePoint b) => new BikePoint(a.Y + b.Y, a.Z + b.Z);

        public static BikePoint operator -(BikePoint a, BikePoint b) => new BikePoint(a.Y - b.Y, a.Z - b.Z);

        public static BikePoint operator *(BikePoint a, double s) => new BikePoint(a.Y * s, a.Z * s);

        public double Length => Math.Sqrt((Y * Y) + (Z * Z));

        public double DistanceTo(BikePoint other) => (this - other).Length;

        public bool Equals(BikePoint other) => Y.Equals(other.Y) && Z.Equals(other.Z);

        public override bool Equals(object? obj) => obj is BikePoint other && Equals(other);

        public override int GetHashCode() => (Y.GetHashCode() * 397) ^ Z.GetHashCode();

        public override string ToString() => "(y " + Y.ToString("0.000") + ", z " + Z.ToString("0.000") + ")";
    }

    /// <summary>
    /// A bike frame of a family and size in the rider's space: the ground at y = 0, the bottom bracket at
    /// z = 0, +z forward; the bike is symmetric about x = 0. Built from the usual figures of a frame (stack and reach, head
    /// and seat tube angles, chainstay, bottom-bracket drop, fork offset and length) for the family's nominal wheel, plus the
    /// bar, the stem and where the hands go. The figures are those of typical bikes of each kind, none a copy of a real
    /// model. Sizes step the stack by 2 cm, the reach by 1 cm and the seat tube by 3 cm.
    /// </summary>
    public sealed class FrameGeometry
    {
        /// <summary>The 622 mm bead seat of 700c and 29-inch rims, as a radius, m.</summary>
        public const double RimBeadRadiusM = 0.311;

        /// <summary>The lower headset cup between the head tube and the fork's crown, m.</summary>
        public const double LowerHeadsetM = 0.012;

        /// <summary>How far up the head tube the down tube's centre line meets it, m.</summary>
        public const double DownTubeJoinM = 0.035;

        private static readonly FrameGeometry[,] Cache = new FrameGeometry[6, 5];

        private readonly BottleLayout?[] layouts = new BottleLayout?[3];

        private FrameGeometry()
        {
        }

        public FrameFamily Family { get; private set; }

        public FrameSize Size { get; private set; }

        /// <summary>The wheel radius the frame is drawn round (the family's usual tyre), m.</summary>
        public double WheelRadiusM { get; private set; }

        public double StackM { get; private set; }

        public double ReachM { get; private set; }

        /// <summary>Head tube angle from the horizontal, degrees.</summary>
        public double HeadAngleDeg { get; private set; }

        /// <summary>Seat tube angle from the horizontal, degrees.</summary>
        public double SeatAngleDeg { get; private set; }

        public double ChainstayM { get; private set; }

        public double BottomBracketDropM { get; private set; }

        public double ForkOffsetM { get; private set; }

        /// <summary>Fork length, axle to crown along the steering axis, m.</summary>
        public double ForkLengthM { get; private set; }

        public double HeadTubeLengthM { get; private set; }

        public double SeatTubeLengthM { get; private set; }

        public BikePoint BottomBracket { get; private set; }

        public BikePoint RearAxle { get; private set; }

        public BikePoint FrontAxle { get; private set; }

        public BikePoint HeadTubeTop { get; private set; }

        public BikePoint HeadTubeBottom { get; private set; }

        /// <summary>Where the down tube's centre line meets the head tube.</summary>
        public BikePoint DownTubeTop { get; private set; }

        public BikePoint SeatTubeTop { get; private set; }

        /// <summary>Where the top tube meets the seat tube (the seat stays join a little below).</summary>
        public BikePoint SeatCluster { get; private set; }

        /// <summary>The top of the steerer with its spacers and cap, where the stem clamps.</summary>
        public BikePoint SteererTop { get; private set; }

        /// <summary>The stem's front end, the bar's centre.</summary>
        public BikePoint BarClamp { get; private set; }

        public BarKind Bar { get; private set; }

        /// <summary>Half the bar's width (centre to centre of the hoods, or grip to grip), m.</summary>
        public double BarHalfWidthM { get; private set; }

        /// <summary>Where the hands hold the bar: the hoods, the extensions' ends or the grips.</summary>
        public BikePoint Grip { get; private set; }

        /// <summary>Half the distance between the hands, m.</summary>
        public double GripHalfWidthM { get; private set; }

        /// <summary>The extensions' arm pads (elbows rest on them); only with <see cref="BarKind.Extensions"/>.</summary>
        public BikePoint? ElbowPad { get; private set; }

        /// <summary>Half the distance between the pads, m.</summary>
        public double PadHalfWidthM { get; private set; }

        /// <summary>The bottle cages on the frame (0 to 2), each a point on its tube.</summary>
        public int Cages { get; private set; }

        /// <summary>The middle of the down tube's cage before any slide for a second bottle (<see cref="Bottles"/> has where it ends up).</summary>
        public BikePoint DownTubeCage { get; private set; }

        /// <summary>The middle of the seat tube's cage (when <see cref="Cages"/> is 2), before any slide (<see cref="Bottles"/>).</summary>
        public BikePoint SeatTubeCage { get; private set; }

        /// <summary>Unit vector up the seat tube's line (y, z).</summary>
        public BikePoint SeatAxis { get; private set; }

        /// <summary>Unit vector down the steering axis (y, z).</summary>
        public BikePoint SteeringAxis { get; private set; }

        /// <summary>Distance between the axles, m.</summary>
        public double WheelbaseM => FrontAxle.Z - RearAxle.Z;

        /// <summary>Mechanical trail, m: how far behind the steering axis' ground point the front tyre touches.</summary>
        public double TrailM
        {
            get
            {
                double a = HeadAngleDeg * Math.PI / 180.0;
                return ((WheelRadiusM * Math.Cos(a)) - ForkOffsetM) / Math.Sin(a);
            }
        }

        /// <summary>The frame size for a rider's height: XS to 1.62 m, S to 1.70, M to 1.78, L to 1.86, XL above.</summary>
        public static FrameSize SizeFor(double heightM)
        {
            if (heightM < 1.62)
            {
                return FrameSize.XS;
            }

            if (heightM < 1.70)
            {
                return FrameSize.S;
            }

            if (heightM < 1.78)
            {
                return FrameSize.M;
            }

            return heightM < 1.86 ? FrameSize.L : FrameSize.XL;
        }

        /// <summary>The usual wheel radius of a family (its stock tyre on a 622 mm rim), m.</summary>
        public static double NominalWheelRadiusM(FrameFamily family)
        {
            switch (family)
            {
                case FrameFamily.Gravel: return 0.348;
                case FrameFamily.Mountain: return 0.355;
                default: return 0.337;
            }
        }

        /// <summary>The frame of a family and size (made once and shared).</summary>
        public static FrameGeometry For(FrameFamily family, FrameSize size)
        {
            int f = Math.Max(0, Math.Min(5, (int)family));
            int s = Math.Max(0, Math.Min(4, (int)size));
            lock (Cache)
            {
                return Cache[f, s] ??= Make((FrameFamily)f, (FrameSize)s);
            }
        }

        /// <summary>
        /// Half the depth of the down tube and of the seat tube seen from the side, as the bike is drawn (BikeBuilder's
        /// frame styles; keep the two in step), m. The cages sit on the tubes' surface.
        /// </summary>
        public static (double Down, double Seat) TubeHalfDepthM(FrameFamily family)
        {
            switch (family)
            {
                case FrameFamily.Aero: return (0.032, 0.028);
                case FrameFamily.TimeTrial: return (0.04, 0.034);
                case FrameFamily.Gravel: return (0.024, 0.015);
                case FrameFamily.Mountain: return (0.029, 0.016);
                case FrameFamily.Classic: return (0.0143, 0.0143);
                default: return (0.024, 0.016);
            }
        }

        /// <summary>
        /// Where the cages and the bottles go with this many cages in use: the down-tube cage a third of the
        /// way up and the seat-tube cage low on its tube; where two bottles would come closer than
        /// <see cref="BottleLayout.ClearanceM"/>, the down-tube cage slides up its tube, then the seat-tube one, each within
        /// its tube. Made once per frame and count.
        /// </summary>
        public BottleLayout Bottles(int cages)
        {
            int n = Math.Max(0, Math.Min(Cages, cages));
            lock (layouts)
            {
                return layouts[n] ??= BottleLayout.For(this, n);
            }
        }

        /// <summary>The saddle's clamp on the seat tube's line at this height over the bottom bracket's centre, m.</summary>
        public BikePoint SaddleAt(double heightOverBracketM)
        {
            double along = heightOverBracketM / SeatAxis.Y;
            return BottomBracket + (SeatAxis * along);
        }

        // Per family at size M: stack, reach, head angle, seat angle, chainstay, BB drop, fork offset, fork length,
        // seat tube top below the head tube's top, stem length and angle, spacers, bar half width.
        private readonly struct Figures
        {
            public Figures(double stack, double reach, double head, double seat, double chainstay, double drop, double offset, double fork, double topTubeDrop, double stem, double stemDeg, double spacers, double barHalf, BarKind bar)
            {
                Stack = stack;
                Reach = reach;
                Head = head;
                Seat = seat;
                Chainstay = chainstay;
                Drop = drop;
                Offset = offset;
                Fork = fork;
                TopTubeDrop = topTubeDrop;
                Stem = stem;
                StemDeg = stemDeg;
                Spacers = spacers;
                BarHalf = barHalf;
                Bar = bar;
            }

            public double Stack { get; }

            public double Reach { get; }

            public double Head { get; }

            public double Seat { get; }

            public double Chainstay { get; }

            public double Drop { get; }

            public double Offset { get; }

            public double Fork { get; }

            public double TopTubeDrop { get; }

            public double Stem { get; }

            public double StemDeg { get; }

            public double Spacers { get; }

            public double BarHalf { get; }

            public BarKind Bar { get; }
        }

        private static Figures FiguresOf(FrameFamily family)
        {
            switch (family)
            {
                case FrameFamily.Aero:
                    return new Figures(0.550, 0.390, 73.0, 73.5, 0.405, 0.070, 0.045, 0.368, 0.075, 0.110, -6.0, 0.010, 0.200, BarKind.AeroDrop);
                case FrameFamily.TimeTrial:
                    return new Figures(0.510, 0.420, 73.0, 78.0, 0.405, 0.070, 0.045, 0.368, 0.035, 0.090, -10.0, 0.010, 0.200, BarKind.Extensions);
                case FrameFamily.Gravel:
                    return new Figures(0.600, 0.380, 71.0, 73.5, 0.425, 0.075, 0.050, 0.395, 0.095, 0.090, -6.0, 0.030, 0.220, BarKind.FlaredDrop);
                case FrameFamily.Mountain:
                    return new Figures(0.615, 0.430, 67.5, 75.0, 0.435, 0.055, 0.044, 0.510, 0.170, 0.070, -6.0, 0.020, 0.380, BarKind.Flat);
                case FrameFamily.Classic:
                    return new Figures(0.575, 0.385, 73.0, 73.0, 0.420, 0.070, 0.045, 0.370, 0.025, 0.100, -17.0, 0.050, 0.200, BarKind.ClassicDrop);
                default:
                    return new Figures(0.585, 0.380, 72.5, 73.5, 0.415, 0.072, 0.050, 0.372, 0.075, 0.100, -6.0, 0.025, 0.210, BarKind.Drop);
            }
        }

        private static FrameGeometry Make(FrameFamily family, FrameSize size)
        {
            Figures f = FiguresOf(family);
            int step = (int)size - (int)FrameSize.M;
            double radius = NominalWheelRadiusM(family);
            var g = new FrameGeometry
            {
                Family = family,
                Size = size,
                WheelRadiusM = radius,
                StackM = f.Stack + (0.02 * step),
                ReachM = f.Reach + (0.01 * step),
                HeadAngleDeg = f.Head,
                SeatAngleDeg = f.Seat,
                ChainstayM = f.Chainstay,
                BottomBracketDropM = f.Drop,
                ForkOffsetM = f.Offset,
                ForkLengthM = f.Fork,
                Bar = f.Bar,
                BarHalfWidthM = f.BarHalf + (0.01 * Math.Max(-1, Math.Min(1, step))),
            };

            double head = f.Head * Math.PI / 180.0;
            double seat = f.Seat * Math.PI / 180.0;
            g.SteeringAxis = new BikePoint(-Math.Sin(head), Math.Cos(head));
            g.SeatAxis = new BikePoint(Math.Sin(seat), -Math.Cos(seat));
            var forward = new BikePoint(Math.Cos(head), Math.Sin(head));

            g.BottomBracket = new BikePoint(radius - f.Drop, 0.0);
            g.RearAxle = new BikePoint(radius, -Math.Sqrt((f.Chainstay * f.Chainstay) - (f.Drop * f.Drop)));
            g.HeadTubeTop = new BikePoint(g.BottomBracket.Y + g.StackM, g.ReachM);

            // The head tube is as long as puts the front axle at the wheel's radius over the ground, below the lower headset.
            double down = ((g.HeadTubeTop.Y + (f.Offset * forward.Y) - radius) / Math.Sin(head)) - f.Fork - LowerHeadsetM;
            g.HeadTubeLengthM = down;
            g.HeadTubeBottom = g.HeadTubeTop + (g.SteeringAxis * down);
            g.DownTubeTop = g.HeadTubeBottom - (g.SteeringAxis * DownTubeJoinM);
            g.FrontAxle = g.HeadTubeBottom + (g.SteeringAxis * (f.Fork + LowerHeadsetM)) + (forward * f.Offset);

            double seatTopY = g.HeadTubeTop.Y - f.TopTubeDrop;
            g.SeatTubeLengthM = ((seatTopY - g.BottomBracket.Y) / g.SeatAxis.Y) + (0.015 * step);
            g.SeatTubeTop = g.BottomBracket + (g.SeatAxis * g.SeatTubeLengthM);
            g.SeatCluster = g.BottomBracket + (g.SeatAxis * (g.SeatTubeLengthM - 0.025));

            // The stem: on the steerer's spacers and top cap, at its angle to the perpendicular of the steerer.
            BikePoint up = g.SteeringAxis * -1.0;
            g.SteererTop = g.HeadTubeTop + (up * (f.Spacers + 0.02));
            double stemAngle = Math.Atan2(forward.Y, forward.Z) + (f.StemDeg * Math.PI / 180.0);
            g.BarClamp = g.SteererTop + (new BikePoint(Math.Sin(stemAngle), Math.Cos(stemAngle)) * f.Stem);

            switch (f.Bar)
            {
                case BarKind.Extensions:
                    g.ElbowPad = g.BarClamp + new BikePoint(0.075, -0.025);
                    g.PadHalfWidthM = 0.085;
                    g.Grip = g.BarClamp + new BikePoint(0.105, 0.31);
                    g.GripHalfWidthM = 0.06;
                    break;
                case BarKind.Flat:
                    g.Grip = g.BarClamp + new BikePoint(0.02, -0.025);
                    g.GripHalfWidthM = g.BarHalfWidthM - 0.05;
                    break;
                case BarKind.ClassicDrop:
                    g.Grip = g.BarClamp + new BikePoint(0.015, 0.075);
                    g.GripHalfWidthM = g.BarHalfWidthM;
                    break;
                default:
                    g.Grip = g.BarClamp + new BikePoint(0.03, 0.085);
                    g.GripHalfWidthM = g.BarHalfWidthM;
                    break;
            }

            // Bottle cages: on the down tube a third of the way up, and on the seat tube (road frames and gravel).
            g.Cages = family == FrameFamily.TimeTrial || family == FrameFamily.Mountain ? 1 : 2;
            BikePoint downTube = g.DownTubeTop - g.BottomBracket;
            g.DownTubeCage = g.BottomBracket + (downTube * (0.38 + (0.01 * step)));
            g.SeatTubeCage = g.BottomBracket + (g.SeatAxis * Math.Min(0.3, g.SeatTubeLengthM * 0.55));
            return g;
        }
    }

    /// <summary>
    /// The cages and bottles of a frame, from <see cref="FrameGeometry.Bottles"/>: each cage's middle on its
    /// tube, and each bottle's middle and the unit vector up its axis (the bottle mesh runs from
    /// <see cref="BottomM"/> to <see cref="TopM"/> along it). Seen from the side, in the frame's space.
    /// </summary>
    public sealed class BottleLayout
    {
        /// <summary>The bottle's radius (the body; it narrows to the cap from <see cref="ShoulderM"/>), m.</summary>
        public const double RadiusM = 0.036;

        /// <summary>The least gap between two bottles: two radii apart plus 4 mm between their axes where they are widest, m.</summary>
        public const double ClearanceM = 0.004;

        /// <summary>The bottle's ends and the start of its shoulder, along its axis from its middle, m.</summary>
        public const double BottomM = -0.09;

        public const double ShoulderM = 0.07;

        public const double TopM = 0.125;

        /// <summary>How far the bottle's axis stands off the tube's surface, and how far its middle sits below the cage's, m.</summary>
        public const double StandOffM = 0.042;

        public const double BelowCageM = 0.0175;

        /// <summary>The step of a slide, m.</summary>
        private const double StepM = 0.002;

        /// <summary>The bottle's outline from its middle: along the axis, the radius there.</summary>
        private static readonly double[,] Profile = { { BottomM, RadiusM }, { ShoulderM, RadiusM }, { 0.1, 0.02 }, { TopM, 0.016 } };

        private BottleLayout()
        {
        }

        /// <summary>Cages in use: 0, 1 (the down tube) or 2 (and the seat tube).</summary>
        public int Cages { get; private set; }

        public BikePoint DownTubeCage { get; private set; }

        public BikePoint SeatTubeCage { get; private set; }

        public BikePoint DownBottle { get; private set; }

        public BikePoint SeatBottle { get; private set; }

        /// <summary>Unit vector up the down tube (its bottle points this way).</summary>
        public BikePoint DownAxis { get; private set; }

        /// <summary>Unit vector up the seat tube.</summary>
        public BikePoint SeatAxis { get; private set; }

        /// <summary>How far each cage slid up its tube from the frame's own cage point, m.</summary>
        public double DownSlideM { get; private set; }

        public double SeatSlideM { get; private set; }

        /// <summary>The least distance between the two bottles' outlines (negative where they overlap), m; infinity with fewer than two.</summary>
        public double GapM { get; private set; }

        /// <summary>The gap with both cages where the frame puts them, before any slide, m.</summary>
        public double GapBeforeSlideM { get; private set; }

        internal static BottleLayout For(FrameGeometry g, int cages)
        {
            (double downDepth, double seatDepth) = FrameGeometry.TubeHalfDepthM(g.Family);
            BikePoint downTube = g.DownTubeTop - g.BottomBracket;
            double downLength = downTube.Length;
            BikePoint downAxis = downTube * (1.0 / downLength);
            BikePoint seatAxis = g.SeatAxis;
            var layout = new BottleLayout { Cages = cages, DownAxis = downAxis, SeatAxis = seatAxis, GapM = double.PositiveInfinity };

            // The cages' places along their tubes from the bottom bracket, and how far up each may go: the bottle's top stays
            // 6 cm short of the head tube and 5 cm under the top tube's joint.
            double down = (g.DownTubeCage - g.BottomBracket).Length;
            double seat = (g.SeatTubeCage - g.BottomBracket).Length;
            double half = TopM - BelowCageM;
            double downLimit = Math.Max(down, downLength - 0.06 - half);
            double seatLimit = Math.Max(seat, g.SeatTubeLengthM - 0.025 - 0.05 - half);
            double gap = cages < 2 ? double.PositiveInfinity : Gap(g, downAxis, seatAxis, downDepth, seatDepth, down, seat);
            layout.GapBeforeSlideM = gap;
            while (gap < ClearanceM && down + StepM <= downLimit)
            {
                down += StepM;
                gap = Gap(g, downAxis, seatAxis, downDepth, seatDepth, down, seat);
            }

            while (gap < ClearanceM && seat + StepM <= seatLimit)
            {
                seat += StepM;
                gap = Gap(g, downAxis, seatAxis, downDepth, seatDepth, down, seat);
            }

            layout.DownTubeCage = g.BottomBracket + (downAxis * down);
            layout.SeatTubeCage = g.BottomBracket + (seatAxis * seat);
            layout.DownSlideM = down - (g.DownTubeCage - g.BottomBracket).Length;
            layout.SeatSlideM = seat - (g.SeatTubeCage - g.BottomBracket).Length;
            layout.DownBottle = BottleMiddle(layout.DownTubeCage, downAxis, DownSide(downAxis), downDepth);
            layout.SeatBottle = BottleMiddle(layout.SeatTubeCage, seatAxis, SeatSide(seatAxis), seatDepth);
            layout.GapM = gap;
            return layout;
        }

        /// <summary>The down tube's upper side: from the axis up and back, into the frame's triangle.</summary>
        public static BikePoint DownSide(BikePoint axis) => new BikePoint(axis.Z, -axis.Y);

        /// <summary>The seat tube's front side.</summary>
        public static BikePoint SeatSide(BikePoint axis) => new BikePoint(-axis.Z, axis.Y);

        private static BikePoint BottleMiddle(BikePoint cage, BikePoint axis, BikePoint side, double depth)
        {
            return cage + (side * (depth + StandOffM)) - (axis * BelowCageM);
        }

        private static double Gap(FrameGeometry g, BikePoint downAxis, BikePoint seatAxis, double downDepth, double seatDepth, double down, double seat)
        {
            BikePoint a = BottleMiddle(g.BottomBracket + (downAxis * down), downAxis, DownSide(downAxis), downDepth);
            BikePoint b = BottleMiddle(g.BottomBracket + (seatAxis * seat), seatAxis, SeatSide(seatAxis), seatDepth);
            return Distance(Outline(a, downAxis), Outline(b, seatAxis));
        }

        /// <summary>The bottle's side outline round its middle: up one side, down the other.</summary>
        private static BikePoint[] Outline(BikePoint middle, BikePoint axis)
        {
            var across = new BikePoint(-axis.Z, axis.Y);
            int n = Profile.GetLength(0);
            var points = new BikePoint[n * 2];
            for (int i = 0; i < n; i++)
            {
                BikePoint at = middle + (axis * Profile[i, 0]);
                points[i] = at + (across * Profile[i, 1]);
                points[(2 * n) - 1 - i] = at - (across * Profile[i, 1]);
            }

            return points;
        }

        /// <summary>The least distance between two closed outlines; negative (minus the deepest vertex) where they cross.</summary>
        private static double Distance(BikePoint[] a, BikePoint[] b)
        {
            double least = double.PositiveInfinity;
            bool crossing = false;
            for (int i = 0; i < a.Length; i++)
            {
                BikePoint a0 = a[i];
                BikePoint a1 = a[(i + 1) % a.Length];
                for (int j = 0; j < b.Length; j++)
                {
                    BikePoint b0 = b[j];
                    BikePoint b1 = b[(j + 1) % b.Length];
                    crossing |= Cross(a0, a1, b0, b1);
                    least = Math.Min(least, Math.Min(ToSegment(a0, b0, b1), ToSegment(b0, a0, a1)));
                }
            }

            return crossing || Inside(a[0], b) || Inside(b[0], a) ? -least : least;
        }

        private static double ToSegment(BikePoint p, BikePoint s0, BikePoint s1)
        {
            BikePoint d = s1 - s0;
            double length2 = (d.Y * d.Y) + (d.Z * d.Z);
            double t = length2 <= 0.0 ? 0.0 : Math.Max(0.0, Math.Min(1.0, (((p.Y - s0.Y) * d.Y) + ((p.Z - s0.Z) * d.Z)) / length2));
            return p.DistanceTo(s0 + (d * t));
        }

        private static double Side(BikePoint o, BikePoint a, BikePoint b) => ((a.Y - o.Y) * (b.Z - o.Z)) - ((a.Z - o.Z) * (b.Y - o.Y));

        private static bool Cross(BikePoint a0, BikePoint a1, BikePoint b0, BikePoint b1)
        {
            return Side(a0, a1, b0) * Side(a0, a1, b1) < 0.0 && Side(b0, b1, a0) * Side(b0, b1, a1) < 0.0;
        }

        private static bool Inside(BikePoint p, BikePoint[] polygon)
        {
            bool inside = false;
            for (int i = 0, j = polygon.Length - 1; i < polygon.Length; j = i++)
            {
                if ((polygon[i].Z > p.Z) != (polygon[j].Z > p.Z)
                    && p.Y < ((polygon[j].Y - polygon[i].Y) * (p.Z - polygon[i].Z) / (polygon[j].Z - polygon[i].Z)) + polygon[i].Y)
                {
                    inside = !inside;
                }
            }

            return inside;
        }
    }
}
