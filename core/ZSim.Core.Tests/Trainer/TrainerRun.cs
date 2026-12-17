#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using ZSim.Core.Trainer;

namespace ZSim.Core.Tests.Trainer
{
    /// <summary>One command the controller returned, with the tick time.</summary>
    internal readonly struct SentCommand
    {
        public SentCommand(double timeS, TrainerCommand command)
        {
            TimeS = timeS;
            Command = command;
        }

        public double TimeS { get; }

        public TrainerCommand Command { get; }

        public override string ToString()
        {
            return TimeS.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " s: " + Command;
        }
    }

    /// <summary>Drives a controller at the 50 Hz ride rate on a synthetic clock (t = tick x 0.02 s, no accumulation).</summary>
    internal static class TrainerRun
    {
        public const double Tick = 0.02;

        public static TrainerInputs Road(double gradePercent, double speedMps = 10.0)
        {
            return new TrainerInputs
            {
                RouteGradePercent = gradePercent,
                LookaheadGradePercent = gradePercent,
                SpeedMps = speedMps,
                Crr = 0.004,
                CdaM2 = 0.32,
                AirDensityKgM3 = 1.225,
                CadenceRpm = 90.0,
            };
        }

        public static TrainerController Controller(BikeGeneration generation = BikeGeneration.Infinity)
        {
            return new TrainerController(TrainerPolicyConfig.Default, generation);
        }

        /// <summary>Ticks <paramref name="firstTick"/>..<paramref name="lastTick"/> inclusive; <paramref name="beforeTick"/> runs first on each tick.</summary>
        public static List<SentCommand> Run(
            TrainerController controller,
            int firstTick,
            int lastTick,
            Func<double, TrainerInputs> inputs,
            Action<int>? beforeTick = null)
        {
            var sent = new List<SentCommand>();
            for (int i = firstTick; i <= lastTick; i++)
            {
                double t = i * Tick;
                beforeTick?.Invoke(i);
                TrainerInputs now = inputs(t);
                TrainerCommand command = controller.Update(t, now);
                if (!command.IsNone)
                {
                    sent.Add(new SentCommand(t, command));
                }
            }

            return sent;
        }

        public static int Ticks(double seconds)
        {
            return (int)Math.Round(seconds / Tick);
        }

        public static double[] Intervals(IReadOnlyList<SentCommand> sent)
        {
            return sent.Zip(sent.Skip(1), (a, b) => b.TimeS - a.TimeS).ToArray();
        }

        /// <summary>Commands per whole second [k, k + 1), for k = 0 .. seconds - 1.</summary>
        public static int[] PerSecond(IReadOnlyList<SentCommand> sent, int seconds)
        {
            var counts = new int[seconds];
            foreach (SentCommand s in sent)
            {
                int bin = (int)Math.Floor(s.TimeS + 1e-9);
                if (bin >= 0 && bin < seconds)
                {
                    counts[bin]++;
                }
            }

            return counts;
        }
    }
}
