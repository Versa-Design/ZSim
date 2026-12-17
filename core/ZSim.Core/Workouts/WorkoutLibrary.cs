#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace ZSim.Core.Workouts
{
    /// <summary>
    /// The built-in workouts, defined in code so they need no files: 30 training sessions on seven shelves
    /// (endurance, tempo, sweet spot, threshold, VO2max, sprint, recovery), the three FTP tests (ramp, 20 minutes, 8 minutes) and a
    /// free ride. Power is a fraction of FTP except in the ramp test, which starts at 100 W whatever the rider's FTP. All blocks are
    /// in ERG mode except the free ride, the sprints and the test efforts, which have no target. The first nine sessions are the
    /// original ones; the rest are in WorkoutLibrary.Training.cs.
    /// </summary>
    public static partial class WorkoutLibrary
    {
        private const string Author = "Zycle";

        private static readonly IReadOnlyList<Workout> Workouts = new[]
        {
            TempoIntro(),
            Pyramid(),
            Endurance(),
            SweetSpot(),
            Threshold(),
            Vo2Max(),
            Sprints(),
            Recovery(),
            OverUnders(),
            EnduranceCadence45(),
            Endurance90(),
            LongSteady120(),
            EnduranceTempo75(),
            Tempo2x20(),
            Tempo3x15(),
            SweetSpot3x10(),
            SweetSpot3x15(),
            SweetSpotProgression(),
            Threshold3x12(),
            Threshold2x20(),
            CruiseIntervals(),
            Vo2Max5x4(),
            Vo2Max3030(),
            Vo2Max4020(),
            Vo2MaxPyramid(),
            Anaerobic8x1(),
            SprintLadder(),
            Recovery30(),
            Openers30(),
            EasyCadence40(),
            RampTest(),
            TwentyMinuteTest(),
            EightMinuteTest(),
            FreeRide(),
        };

        /// <summary>The shelf of every built-in workout by id; a workout not listed here is <see cref="WorkoutCategory.Other"/>.</summary>
        private static readonly Dictionary<string, WorkoutCategory> Categories = new Dictionary<string, WorkoutCategory>(StringComparer.Ordinal)
        {
            ["endurance-60"] = WorkoutCategory.Endurance,
            ["endurance-45-cadence"] = WorkoutCategory.Endurance,
            ["endurance-90"] = WorkoutCategory.Endurance,
            ["long-steady-120"] = WorkoutCategory.Endurance,
            ["endurance-tempo-75"] = WorkoutCategory.Endurance,
            ["tempo-intro-30"] = WorkoutCategory.Tempo,
            ["pyramid-40"] = WorkoutCategory.Tempo,
            ["tempo-2x20"] = WorkoutCategory.Tempo,
            ["tempo-3x15"] = WorkoutCategory.Tempo,
            ["sweet-spot-2x20"] = WorkoutCategory.SweetSpot,
            ["sweet-spot-3x10"] = WorkoutCategory.SweetSpot,
            ["sweet-spot-3x15"] = WorkoutCategory.SweetSpot,
            ["sweet-spot-progression"] = WorkoutCategory.SweetSpot,
            ["threshold-3x10"] = WorkoutCategory.Threshold,
            ["over-unders-3x12"] = WorkoutCategory.Threshold,
            ["threshold-3x12"] = WorkoutCategory.Threshold,
            ["threshold-2x20"] = WorkoutCategory.Threshold,
            ["cruise-intervals-5x6"] = WorkoutCategory.Threshold,
            ["vo2max-5x3"] = WorkoutCategory.Vo2Max,
            ["vo2max-5x4"] = WorkoutCategory.Vo2Max,
            ["vo2max-30-30"] = WorkoutCategory.Vo2Max,
            ["vo2max-40-20"] = WorkoutCategory.Vo2Max,
            ["vo2max-pyramid"] = WorkoutCategory.Vo2Max,
            ["sprints-6x15s"] = WorkoutCategory.Sprint,
            ["anaerobic-8x1"] = WorkoutCategory.Sprint,
            ["sprint-ladder"] = WorkoutCategory.Sprint,
            ["recovery-45"] = WorkoutCategory.Recovery,
            ["recovery-30"] = WorkoutCategory.Recovery,
            ["openers-30"] = WorkoutCategory.Recovery,
            ["easy-cadence-40"] = WorkoutCategory.Recovery,
            ["ramp-test"] = WorkoutCategory.Tests,
            ["ftp-test-20min"] = WorkoutCategory.Tests,
            ["ftp-test-8min"] = WorkoutCategory.Tests,
        };

        /// <summary>The shelves the Workouts panel shows, in order (ALL comes first and <see cref="WorkoutCategory.Imported"/> last, from the app).</summary>
        public static IReadOnlyList<WorkoutCategory> Shelves { get; } = new[]
        {
            WorkoutCategory.Endurance,
            WorkoutCategory.Tempo,
            WorkoutCategory.SweetSpot,
            WorkoutCategory.Threshold,
            WorkoutCategory.Vo2Max,
            WorkoutCategory.Sprint,
            WorkoutCategory.Recovery,
            WorkoutCategory.Tests,
        };

        /// <summary>The shelf of a workout: built-in ones by id, imported ones (<see cref="Zwo.WorkoutFolderImporter.IdPrefix"/>) on <see cref="WorkoutCategory.Imported"/>, a test protocol on <see cref="WorkoutCategory.Tests"/>, anything else <see cref="WorkoutCategory.Other"/>.</summary>
        public static WorkoutCategory CategoryOf(Workout workout)
        {
            if (workout == null)
            {
                throw new ArgumentNullException(nameof(workout));
            }

            if (Categories.TryGetValue(workout.Id, out WorkoutCategory category))
            {
                return category;
            }

            if (Zwo.WorkoutFolderImporter.IsImportedId(workout.Id))
            {
                return WorkoutCategory.Imported;
            }

            return workout.TestProtocol != FtpTestKind.None ? WorkoutCategory.Tests : WorkoutCategory.Other;
        }

        /// <summary>The built-in workouts on one shelf, in library order.</summary>
        public static IReadOnlyList<Workout> InCategory(WorkoutCategory category)
        {
            var list = new List<Workout>();
            foreach (Workout workout in Workouts)
            {
                if (CategoryOf(workout) == category)
                {
                    list.Add(workout);
                }
            }

            return list;
        }

        /// <summary>The built-in workouts in a fixed order.</summary>
        public static IReadOnlyList<Workout> All
        {
            get { return Workouts; }
        }

        public static bool TryGet(string id, [NotNullWhen(true)] out Workout? workout)
        {
            foreach (Workout candidate in Workouts)
            {
                if (string.Equals(candidate.Id, id, StringComparison.Ordinal))
                {
                    workout = candidate;
                    return true;
                }
            }

            workout = null;
            return false;
        }

        public static Workout Get(string id)
        {
            if (!TryGet(id, out Workout? workout))
            {
                throw new KeyNotFoundException("No workout with id '" + id + "' in the library.");
            }

            return workout;
        }

        // ---- the workouts --------------------------------------------------------------------------------------------

        private static Workout TempoIntro()
        {
            return new Workout(
                "tempo-intro-30",
                "Tempo Intro 30",
                new[]
                {
                    WorkoutBlock.Warmup(Minutes(6), Frac(0.45), Frac(0.65), textEvents: new[] { Say(0, "Welcome. Six easy minutes to warm up.") }),
                    WorkoutBlock.IntervalsT(
                        3,
                        Minutes(4),
                        Frac(0.85),
                        Minutes(2),
                        Frac(0.55),
                        CadenceTarget.Range(85, 95),
                        null,
                        new[]
                        {
                            Say(0, "First tempo effort: 4 minutes at 85 % of FTP. Comfortably hard."),
                            Say(Minutes(4), "Easy for 2 minutes."),
                            Say(Minutes(6), "Second effort. Keep the cadence smooth."),
                            Say(Minutes(10), "Recover."),
                            Say(Minutes(12), "Last one. Four minutes."),
                            Say(Minutes(16), "Done. Spin easy."),
                        }),
                    WorkoutBlock.Cooldown(Minutes(6), Frac(0.60), Frac(0.40), textEvents: new[] { Say(0, "Cool down. Well ridden.") }),
                },
                Author,
                "A short first session: three 4-minute tempo efforts at 85 % of FTP with 2 minutes easy between them. A good way to get to know ERG mode.",
                tags: new[] { "TEMPO", "BEGINNER" });
        }

        private static Workout Pyramid()
        {
            return new Workout(
                "pyramid-40",
                "Pyramid 40",
                new[]
                {
                    WorkoutBlock.Warmup(Minutes(10), Frac(0.45), Frac(0.70), textEvents: new[] { Say(0, "Warm up. The pyramid climbs in 3-minute steps.") }),
                    WorkoutBlock.SteadyState(Minutes(3), Frac(0.75), CadenceTarget.Range(85, 95), new[] { Say(0, "Step 1: 75 %.") }),
                    WorkoutBlock.SteadyState(Minutes(3), Frac(0.85), CadenceTarget.Range(85, 95), new[] { Say(0, "Step 2: 85 %.") }),
                    WorkoutBlock.SteadyState(Minutes(3), Frac(0.95), CadenceTarget.Range(85, 95), new[] { Say(0, "Step 3: 95 %. Breathe steadily.") }),
                    WorkoutBlock.SteadyState(Minutes(3), Frac(1.05), CadenceTarget.Range(88, 98), new[] { Say(0, "The top: 105 % for 3 minutes."), Say(Minutes(2), "One minute left at the top.") }),
                    WorkoutBlock.SteadyState(Minutes(3), Frac(0.95), CadenceTarget.Range(85, 95), new[] { Say(0, "Over the top. Back down to 95 %.") }),
                    WorkoutBlock.SteadyState(Minutes(3), Frac(0.85), CadenceTarget.Range(85, 95)),
                    WorkoutBlock.SteadyState(Minutes(3), Frac(0.75), CadenceTarget.Range(85, 95), new[] { Say(0, "Last step.") }),
                    WorkoutBlock.Cooldown(Minutes(9), Frac(0.60), Frac(0.40), textEvents: new[] { Say(0, "Pyramid done. Cool down.") }),
                },
                Author,
                "Up and down a pyramid of 3-minute steps from 75 % to 105 % of FTP and back. Builds tempo and threshold endurance without long efforts.",
                tags: new[] { "PYRAMID", "THRESHOLD" });
        }

        private static Workout Endurance()
        {
            return new Workout(
                "endurance-60",
                "Endurance 60",
                new[]
                {
                    WorkoutBlock.Warmup(Minutes(10), Frac(0.40), Frac(0.65), textEvents: new[] { Say(0, "Welcome. Spin easily and let the legs warm up.") }),
                    WorkoutBlock.SteadyState(
                        Minutes(40),
                        Frac(0.65),
                        CadenceTarget.Range(85, 95),
                        new[] { Say(0, "Endurance: 65 % of FTP. You should be able to hold a conversation."), Say(Minutes(20), "Halfway. Drink and keep the cadence smooth.") }),
                    WorkoutBlock.Cooldown(Minutes(10), Frac(0.60), Frac(0.40), textEvents: new[] { Say(0, "Cool down. Spin easy until the time is up.") }),
                },
                Author,
                "One hour of steady endurance riding at 65 % of FTP, zone 2. Conversation pace: if you cannot talk, ease off.",
                tags: new[] { "ENDURANCE", "ZONE2" });
        }

        private static Workout SweetSpot()
        {
            return new Workout(
                "sweet-spot-2x20",
                "Sweet Spot 2x20",
                new[]
                {
                    WorkoutBlock.Warmup(Minutes(10), Frac(0.50), Frac(0.75), textEvents: new[] { Say(0, "Warm up gradually. Two long blocks are coming.") }),
                    WorkoutBlock.SteadyState(Minutes(3), Frac(0.60)),
                    WorkoutBlock.IntervalsT(
                        2,
                        Minutes(20),
                        Frac(0.90),
                        Minutes(5),
                        Frac(0.55),
                        CadenceTarget.Range(85, 95),
                        null,
                        new[]
                        {
                            Say(0, "First sweet spot block: 20 minutes at 90 % of FTP."),
                            Say(Minutes(10), "Halfway through the first block. Stay smooth."),
                            Say(Minutes(20), "Recover for 5 minutes."),
                            Say(Minutes(25), "Second block: 20 minutes at 90 %."),
                            Say(Minutes(35), "Halfway. Ten minutes to go."),
                            Say(Minutes(45), "Well done. Recover."),
                        }),
                    WorkoutBlock.Cooldown(Minutes(10), Frac(0.60), Frac(0.40)),
                },
                Author,
                "Two blocks of 20 minutes at 90 % of FTP with 5 minutes between them. Sweet spot builds sustained power at a lower cost than threshold work.",
                tags: new[] { "SWEET SPOT", "INTERVALS" });
        }

        private static Workout Threshold()
        {
            return new Workout(
                "threshold-3x10",
                "Threshold 3x10",
                new[]
                {
                    WorkoutBlock.Warmup(Minutes(10), Frac(0.50), Frac(0.75)),
                    WorkoutBlock.SteadyState(Minutes(3), Frac(0.55)),
                    WorkoutBlock.IntervalsT(
                        3,
                        Minutes(10),
                        Frac(1.00),
                        Minutes(5),
                        Frac(0.55),
                        CadenceTarget.Range(85, 95),
                        null,
                        new[]
                        {
                            Say(0, "Threshold: 10 minutes at 100 % of FTP."),
                            Say(Minutes(15), "Second interval. Same effort."),
                            Say(Minutes(30), "Last interval. Make it count."),
                        }),
                    WorkoutBlock.Cooldown(Minutes(10), Frac(0.60), Frac(0.40)),
                },
                Author,
                "Three 10-minute efforts at FTP with 5 minutes of recovery between them.",
                tags: new[] { "THRESHOLD", "INTERVALS" });
        }

        private static Workout Vo2Max()
        {
            return new Workout(
                "vo2max-5x3",
                "VO2max 5x3",
                new[]
                {
                    WorkoutBlock.Warmup(Minutes(12), Frac(0.45), Frac(0.75)),
                    WorkoutBlock.SteadyState(Minutes(2), Frac(0.55)),
                    WorkoutBlock.IntervalsT(
                        5,
                        Minutes(3),
                        Frac(1.15),
                        Minutes(3),
                        Frac(0.50),
                        CadenceTarget.Range(95, 105),
                        CadenceTarget.Range(80, 90),
                        new[]
                        {
                            Say(0, "VO2max: five times 3 minutes at 115 % of FTP. Breathe."),
                            Say(Minutes(24), "Last one. Empty the tank."),
                        }),
                    WorkoutBlock.Cooldown(Minutes(8), Frac(0.60), Frac(0.40)),
                },
                Author,
                "Five 3-minute efforts at 115 % of FTP, each followed by 3 minutes of easy spinning.",
                tags: new[] { "VO2MAX", "INTERVALS" });
        }

        private static Workout Sprints()
        {
            var blocks = new List<WorkoutBlock>
            {
                WorkoutBlock.Warmup(Minutes(15), Frac(0.40), Frac(0.70)),
                WorkoutBlock.SteadyState(Minutes(3), Frac(0.50), textEvents: new[] { Say(170, "First sprint in 10 seconds. Get ready.") }),
            };
            for (int i = 1; i <= 6; i++)
            {
                blocks.Add(WorkoutBlock.MaxEffort(15, new[] { Say(0, "Sprint! Everything you have.") }));
                var recovery = new List<WorkoutTextEvent> { Say(0, "Recover and breathe.") };
                if (i < 6)
                {
                    recovery.Add(Say(275, "Sprint " + (i + 1).ToString(CultureInfo.InvariantCulture) + " in 10 seconds. Get ready."));
                }

                blocks.Add(WorkoutBlock.SteadyState(285, Frac(0.50), CadenceTarget.Range(85, 95), recovery));
            }

            blocks.Add(WorkoutBlock.Cooldown(Minutes(10), Frac(0.55), Frac(0.35)));
            return new Workout(
                "sprints-6x15s",
                "Sprints 6x15s",
                blocks,
                Author,
                "Six all-out 15-second sprints, each followed by almost 5 minutes of easy spinning. The sprints have no power target: go as hard as you can.",
                tags: new[] { "SPRINT", "INTERVALS" });
        }

        private static Workout Recovery()
        {
            return new Workout(
                "recovery-45",
                "Recovery Spin 45",
                new[]
                {
                    WorkoutBlock.Warmup(Minutes(5), Frac(0.35), Frac(0.50)),
                    WorkoutBlock.SteadyState(
                        Minutes(35),
                        Frac(0.50),
                        CadenceTarget.Range(85, 95),
                        new[] { Say(0, "Recovery ride: very easy, 50 % of FTP."), Say(Minutes(17.5), "Halfway. Stay relaxed, no pushing.") }),
                    WorkoutBlock.Cooldown(Minutes(5), Frac(0.50), Frac(0.35)),
                },
                Author,
                "A gentle 45-minute spin at half of FTP to flush the legs between hard days.",
                tags: new[] { "RECOVERY" });
        }

        private static Workout OverUnders()
        {
            var blocks = new List<WorkoutBlock>
            {
                WorkoutBlock.Warmup(Minutes(10), Frac(0.50), Frac(0.75)),
                WorkoutBlock.SteadyState(Minutes(2), Frac(0.55)),
            };
            for (int set = 1; set <= 3; set++)
            {
                for (int k = 1; k <= 4; k++)
                {
                    blocks.Add(WorkoutBlock.SteadyState(Minutes(2), Frac(0.92), textEvents: new[] { Say(0, "Under: 92 % of FTP.") }));
                    blocks.Add(WorkoutBlock.SteadyState(Minutes(1), Frac(1.05), textEvents: new[] { Say(0, "Over: 105 %. Hold on.") }));
                }

                if (set < 3)
                {
                    blocks.Add(WorkoutBlock.SteadyState(Minutes(5), Frac(0.55), textEvents: new[] { Say(0, "Recover for 5 minutes.") }));
                }
            }

            blocks.Add(WorkoutBlock.Cooldown(Minutes(10), Frac(0.60), Frac(0.40)));
            return new Workout(
                "over-unders-3x12",
                "Over-Unders 3x12",
                blocks,
                Author,
                "Three sets of 12 minutes alternating 2 minutes just under FTP (92 %) with 1 minute just over it (105 %), with 5 minutes of recovery between sets. Teaches the legs to clear lactate while riding at threshold.",
                tags: new[] { "THRESHOLD", "OVER-UNDERS", "INTERVALS" });
        }

        private static Workout RampTest()
        {
            var blocks = new List<WorkoutBlock>
            {
                WorkoutBlock.Warmup(
                    Minutes(5),
                    PowerTarget.Absolute(60.0),
                    PowerTarget.Absolute(FtpTestProtocols.RampStartW),
                    textEvents: new[] { Say(0, "Ramp test. After this warm-up the target rises 20 W every minute from 100 W. Keep your cadence up and ride until you cannot hold the target.") }),
            };
            const int steps = 26;
            for (int i = 0; i < steps; i++)
            {
                double watts = FtpTestProtocols.RampStepTargetW(i);
                var messages = new List<WorkoutTextEvent>();
                if (i % 5 == 0)
                {
                    messages.Add(Say(0, "Step " + (i + 1).ToString(CultureInfo.InvariantCulture) + ": " + watts.ToString("0", CultureInfo.InvariantCulture) + " W."));
                }

                blocks.Add(WorkoutBlock.SteadyState(FtpTestProtocols.RampStepS, PowerTarget.Absolute(watts), textEvents: messages));
            }

            blocks.Add(WorkoutBlock.Cooldown(Minutes(5), PowerTarget.Absolute(100.0), PowerTarget.Absolute(50.0), textEvents: new[] { Say(0, "Cool down. Spin easy.") }));
            return new Workout(
                "ramp-test",
                "Ramp Test",
                blocks,
                Author,
                "The ramp test: after a 5-minute warm-up, 100 W for a minute and then 20 W more every minute until you cannot continue. Your FTP is 75 % of your best one-minute power.",
                tags: new[] { "FTP", "TEST" },
                testProtocol: FtpTestKind.Ramp);
        }

        private static Workout TwentyMinuteTest()
        {
            return new Workout(
                "ftp-test-20min",
                "FTP Test 20 min",
                new[]
                {
                    WorkoutBlock.Warmup(Minutes(10), Frac(0.40), Frac(0.65), textEvents: new[] { Say(0, "FTP test. Warm up first; the 20-minute effort comes after the openers.") }),
                    WorkoutBlock.IntervalsT(
                        3,
                        Minutes(1),
                        Frac(0.75),
                        Minutes(1),
                        Frac(0.50),
                        CadenceTarget.Range(100, 110),
                        null,
                        new[] { Say(0, "Three fast-pedalling minutes at 100 rpm or more.") }),
                    WorkoutBlock.SteadyState(Minutes(5), Frac(0.50), textEvents: new[] { Say(0, "Easy spin.") }),
                    WorkoutBlock.MaxEffort(Minutes(5), new[] { Say(0, "Five minutes all out to empty the anaerobic tank."), Say(Minutes(4), "One minute left.") }),
                    WorkoutBlock.SteadyState(
                        Minutes(10),
                        Frac(0.45),
                        textEvents: new[] { Say(0, "Recover for 10 minutes. Drink and relax."), Say(Minutes(9), "The test starts in one minute.") }),
                    WorkoutBlock.FreeRide(
                        Minutes(20),
                        textEvents: new[]
                        {
                            Say(0, "The test starts now: ride as hard as you can sustain for 20 minutes. Start steady, finish strong."),
                            Say(Minutes(5), "Five minutes done."),
                            Say(Minutes(10), "Halfway."),
                            Say(Minutes(15), "Five minutes to go."),
                            Say(Minutes(19), "One minute. Give everything."),
                        }),
                    WorkoutBlock.Cooldown(Minutes(10), Frac(0.55), Frac(0.30), textEvents: new[] { Say(0, "Done. Cool down and let the legs spin out.") }),
                },
                Author,
                "The 20-minute FTP test: warm-up, openers, a 5-minute effort to take the edge off, 10 minutes of recovery and then 20 minutes as hard as you can sustain. Your FTP is 95 % of the best 20-minute average power.",
                tags: new[] { "FTP", "TEST" },
                testProtocol: FtpTestKind.TwentyMinute);
        }

        private static Workout FreeRide()
        {
            return new Workout(
                "free-ride-60",
                "Free Ride 60",
                new[] { WorkoutBlock.FreeRide(Minutes(60), textEvents: new[] { Say(0, "Free ride: no targets. Ride as you like.") }) },
                Author,
                "An hour with no targets: the bike simulates the road and you decide the effort.",
                tags: new[] { "FREE RIDE" });
        }

        // ---- shorthand -----------------------------------------------------------------------------------------------

        private static double Minutes(double minutes)
        {
            return minutes * 60.0;
        }

        private static PowerTarget Frac(double fractionOfFtp)
        {
            return PowerTarget.Fraction(fractionOfFtp);
        }

        private static WorkoutTextEvent Say(double offsetS, string message)
        {
            return new WorkoutTextEvent(offsetS, message);
        }
    }
}
