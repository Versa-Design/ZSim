#nullable enable
using System.Collections.Generic;
using UnityEngine;
using ZSim.Core.Ride;
using ZSim.Unity.App;
using ZSim.Unity.Devices;

namespace ZSim.Unity.Split
{
    /// <summary>One rider of a split-screen ride: the bike it pedals, its name, its colour (jersey, HUD tag) and its weight.</summary>
    public sealed class LocalSeat
    {
        public LocalSeat(IBikeDevice bike, string name, Color colour, double weightKg, bool autoBoost = false, string? label = null)
        {
            Bike = bike;
            Name = name;
            Label = label ?? name;
            Colour = colour;
            WeightKg = weightKg;
            AutoBoost = autoBoost;
        }

        /// <summary>
        /// The bike has no boost button and the lobby's AUTO-USE is on: each boost starts as soon as the rider gets it.
        /// Scripted rides set it for demo riders with -zsimAutoBoost.
        /// </summary>
        public bool AutoBoost { get; set; }

        /// <summary>The rider's weight as set in the lobby, kg: the avatar's physics, not the bike's resistance.</summary>
        public double WeightKg { get; }

        public IBikeDevice Bike { get; }

        /// <summary>The seat's id ("P1"): object names, logs and tests.</summary>
        public string Name { get; }

        /// <summary>The seat's tag on screen, in the app language ("P1", "J1").</summary>
        public string Label { get; }

        public Color Colour { get; }
    }

    /// <summary>
    /// Who rides the next split-screen ride: the seats the lobby filled, in pane order. Empty for the
    /// ordinary single-rider ride; the ride scene reads it once when it starts and clears it when it closes.
    /// </summary>
    public static class LocalRide
    {
        public const int MaxSeats = 4;

        /// <summary>The weight a rider has until somebody types another one, kg.</summary>
        public const int DefaultWeightKg = 75;

        public const int MinWeightKg = 30;

        public const int MaxWeightKg = 200;

        /// <summary>The race of the next ride: a distance, a time or none (ride as long as you like).</summary>
        public static RaceGoal Race { get; set; } = RaceGoal.None;

        /// <summary>Whether the next ride has boost gates.</summary>
        public static bool Boosts { get; set; }

        /// <summary>Zycle red, then blue, yellow and green: jersey and HUD tag of seats 1 to 4.</summary>
        public static readonly Color[] SeatColours =
        {
            Color.white, new Color(0.12f, 0.42f, 0.86f), new Color(0.96f, 0.78f, 0.1f), new Color(0.1f, 0.62f, 0.34f),
        };

        public static readonly string[] SeatNames = { "P1", "P2", "P3", "P4" };

        /// <summary>The tag of a seat (0 to 3) on screen, in the app language.</summary>
        public static string SeatLabel(int seatIndex)
        {
            return Loc.T("split.seat", seatIndex + 1);
        }

        /// <summary>What the demo riders hold, W: close enough to trade places on a rolling road.</summary>
        private static readonly float[] DemoPowerW = { 200f, 212f, 190f, 224f };

        private static readonly List<LocalSeat> SeatList = new List<LocalSeat>(MaxSeats);

        public static IReadOnlyList<LocalSeat> Seats => SeatList;

        /// <summary>True when the next ride is a split-screen ride (two riders or more).</summary>
        public static bool IsActive => SeatList.Count >= 2;

        public static void Clear()
        {
            SeatList.Clear();
            Race = RaceGoal.None;
            Boosts = false;
        }

        /// <summary>Gives the next seat to a bike and its rider's weight; false when all four are taken.</summary>
        public static bool Add(IBikeDevice bike, double weightKg = DefaultWeightKg, bool autoBoost = false)
        {
            if (SeatList.Count >= MaxSeats)
            {
                return false;
            }

            int index = SeatList.Count;
            SeatList.Add(new LocalSeat(bike, SeatNames[index], SeatColours[index], Mathf.Clamp((float)weightKg, MinWeightKg, MaxWeightKg), autoBoost, SeatLabel(index)));
            return true;
        }

        /// <summary>A simulated bike with a steady virtual rider for a seat (the lobby's demo riders, the scripted captures).</summary>
        public static SimulatedBikeDevice DemoBike(int seatIndex)
        {
            int index = Mathf.Clamp(seatIndex, 0, MaxSeats - 1);
            return new SimulatedBikeDevice(DeviceManager.DemoSeed + 101 * index, DemoPowerW[index], DeviceManager.DemoFtpW, DeviceManager.DemoInitialGearIndex);
        }

        /// <summary>Fills the seats with <paramref name="count"/> demo riders (-zsimSplit, captures and frame-rate runs).</summary>
        public static void SeatDemoRiders(int count)
        {
            Clear();
            for (int i = 0; i < Mathf.Clamp(count, 1, MaxSeats); i++)
            {
                Add(DemoBike(i));
            }
        }
    }
}
