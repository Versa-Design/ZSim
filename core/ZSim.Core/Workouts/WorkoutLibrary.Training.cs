#nullable enable
using System.Collections.Generic;

namespace ZSim.Core.Workouts
{
    /// <summary>
    /// Thirty training sessions: four more endurance rides, two tempo, three sweet
    /// spot, three threshold, four VO2max, two anaerobic and sprint sessions, three recovery rides, and the 8-minute FTP test. Power
    /// is a fraction of FTP; every block is ERG except the sprints and the test efforts, which have no target.
    /// </summary>
    public static partial class WorkoutLibrary
    {
        // ---- endurance --------------------------------------------------------------------------------------------------

        private static Workout EnduranceCadence45()
        {
            return new Workout(
                "endurance-45-cadence",
                "Endurance 45 Cadence Drills",
                new[]
                {
                    WorkoutBlock.Warmup(Minutes(8), Frac(0.45), Frac(0.65), textEvents: new[] { Say(0, "Warm up gradually.") }),
                    WorkoutBlock.IntervalsT(
                        5,
                        Minutes(3),
                        Frac(0.65),
                        Minutes(3),
                        Frac(0.65),
                        CadenceTarget.Range(100, 110),
                        CadenceTarget.Range(85, 95),
                        new[]
                        {
                            Say(0, "Five times 3 minutes at a high cadence, 100 to 110 rpm, then 3 minutes at your usual cadence. The power stays the same."),
                            Say(Minutes(15), "Halfway. Keep the upper body still while you spin."),
                        }),
                    WorkoutBlock.Cooldown(Minutes(7), Frac(0.60), Frac(0.40), textEvents: new[] { Say(0, "Cool down. Well ridden.") }),
                },
                Author,
                "Endurance at 65 % of FTP with five 3-minute spells at a high cadence. Smooth pedalling at speed makes every other session easier.",
                tags: new[] { "ENDURANCE", "CADENCE" });
        }

        private static Workout Endurance90()
        {
            return new Workout(
                "endurance-90",
                "Endurance 90",
                new[]
                {
                    WorkoutBlock.Warmup(Minutes(10), Frac(0.40), Frac(0.65), textEvents: new[] { Say(0, "Welcome. Spin easily and let the legs warm up.") }),
                    WorkoutBlock.SteadyState(
                        Minutes(70),
                        Frac(0.65),
                        CadenceTarget.Range(85, 95),
                        new[] { Say(0, "Endurance: 65 % of FTP. You should be able to hold a conversation."), Say(Minutes(35), "Halfway. Drink and keep the cadence smooth.") }),
                    WorkoutBlock.Cooldown(Minutes(10), Frac(0.60), Frac(0.40), textEvents: new[] { Say(0, "Cool down. Spin easy until the time is up.") }),
                },
                Author,
                "An hour and a half of steady zone 2 at 65 % of FTP. The backbone of base training: easy enough to talk, long enough to count.",
                tags: new[] { "ENDURANCE", "ZONE2" });
        }

        private static Workout LongSteady120()
        {
            return new Workout(
                "long-steady-120",
                "Long Steady 120",
                new[]
                {
                    WorkoutBlock.Warmup(Minutes(10), Frac(0.40), Frac(0.62), textEvents: new[] { Say(0, "Welcome. Spin easily and let the legs warm up.") }),
                    WorkoutBlock.SteadyState(
                        Minutes(100),
                        Frac(0.62),
                        CadenceTarget.Range(85, 95),
                        new[]
                        {
                            Say(0, "Two hours at a steady 62 % of FTP. Eat and drink a little every 20 minutes."),
                            Say(Minutes(50), "Halfway. Drink and keep the cadence smooth."),
                            Say(Minutes(90), "Ten minutes of the steady part left."),
                        }),
                    WorkoutBlock.Cooldown(Minutes(10), Frac(0.58), Frac(0.40), textEvents: new[] { Say(0, "Cool down. Spin easy until the time is up.") }),
                },
                Author,
                "Two hours of steady riding at 62 % of FTP for long-distance endurance. Take food and drink with you.",
                tags: new[] { "ENDURANCE", "LONG" });
        }

        private static Workout EnduranceTempo75()
        {
            return new Workout(
                "endurance-tempo-75",
                "Endurance Tempo Bursts 75",
                new[]
                {
                    WorkoutBlock.Warmup(Minutes(10), Frac(0.45), Frac(0.65), textEvents: new[] { Say(0, "Warm up gradually.") }),
                    WorkoutBlock.IntervalsT(
                        5,
                        Minutes(8),
                        Frac(0.65),
                        Minutes(3),
                        Frac(0.82),
                        CadenceTarget.Range(85, 95),
                        CadenceTarget.Range(85, 95),
                        new[]
                        {
                            Say(0, "Endurance at 65 % of FTP with a 3-minute tempo burst at 82 % every 11 minutes."),
                            Say(Minutes(8), "Tempo burst: 3 minutes at 82 %."),
                        }),
                    WorkoutBlock.Cooldown(Minutes(10), Frac(0.60), Frac(0.40), textEvents: new[] { Say(0, "Cool down. Well ridden.") }),
                },
                Author,
                "Seventy-five minutes of endurance with five 3-minute tempo bursts at 82 % of FTP to keep the ride lively.",
                tags: new[] { "ENDURANCE", "TEMPO" });
        }

        // ---- tempo ------------------------------------------------------------------------------------------------------

        private static Workout Tempo2x20()
        {
            return new Workout(
                "tempo-2x20",
                "Tempo 2x20",
                new[]
                {
                    WorkoutBlock.Warmup(Minutes(10), Frac(0.45), Frac(0.70), textEvents: new[] { Say(0, "Warm up gradually.") }),
                    WorkoutBlock.SteadyState(Minutes(3), Frac(0.60)),
                    WorkoutBlock.IntervalsT(
                        2,
                        Minutes(20),
                        Frac(0.80),
                        Minutes(5),
                        Frac(0.55),
                        CadenceTarget.Range(85, 95),
                        null,
                        new[]
                        {
                            Say(0, "Twenty minutes of tempo at 80 % of FTP. Comfortably hard."),
                            Say(Minutes(20), "Recover for 5 minutes."),
                            Say(Minutes(25), "Second tempo block. Same effort."),
                        }),
                    WorkoutBlock.Cooldown(Minutes(10), Frac(0.60), Frac(0.40), textEvents: new[] { Say(0, "Cool down. Well ridden.") }),
                },
                Author,
                "Two 20-minute tempo blocks at 80 % of FTP with 5 minutes easy between them. Builds the engine for long steady efforts.",
                tags: new[] { "TEMPO", "INTERVALS" });
        }

        private static Workout Tempo3x15()
        {
            return new Workout(
                "tempo-3x15",
                "Tempo Blocks 3x15",
                new[]
                {
                    WorkoutBlock.Warmup(Minutes(10), Frac(0.45), Frac(0.70), textEvents: new[] { Say(0, "Warm up gradually.") }),
                    WorkoutBlock.IntervalsT(
                        3,
                        Minutes(15),
                        Frac(0.83),
                        Minutes(4),
                        Frac(0.55),
                        CadenceTarget.Range(85, 95),
                        null,
                        new[] { Say(0, "Three 15-minute blocks at 83 % of FTP with 4 minutes easy between them."), Say(Minutes(38), "Last block. Stay smooth.") }),
                    WorkoutBlock.Cooldown(Minutes(8), Frac(0.60), Frac(0.40), textEvents: new[] { Say(0, "Cool down. Well ridden.") }),
                },
                Author,
                "Three 15-minute blocks at the top of the tempo zone, 83 % of FTP, with 4 minutes of easy spinning between them.",
                tags: new[] { "TEMPO", "INTERVALS" });
        }

        // ---- sweet spot -------------------------------------------------------------------------------------------------

        private static Workout SweetSpot3x10()
        {
            return new Workout(
                "sweet-spot-3x10",
                "Sweet Spot 3x10",
                new[]
                {
                    WorkoutBlock.Warmup(Minutes(10), Frac(0.50), Frac(0.75), textEvents: new[] { Say(0, "Warm up gradually.") }),
                    WorkoutBlock.IntervalsT(
                        3,
                        Minutes(10),
                        Frac(0.90),
                        Minutes(4),
                        Frac(0.55),
                        CadenceTarget.Range(85, 95),
                        null,
                        new[] { Say(0, "Three 10-minute sweet spot efforts at 90 % of FTP."), Say(Minutes(28), "Last effort. Make it count.") }),
                    WorkoutBlock.Cooldown(Minutes(8), Frac(0.60), Frac(0.40), textEvents: new[] { Say(0, "Cool down. Well ridden.") }),
                },
                Author,
                "Three 10-minute efforts at 90 % of FTP with 4 minutes between them: a first step into sweet spot training.",
                tags: new[] { "SWEET SPOT", "INTERVALS" });
        }

        private static Workout SweetSpot3x15()
        {
            return new Workout(
                "sweet-spot-3x15",
                "Sweet Spot 3x15",
                new[]
                {
                    WorkoutBlock.Warmup(Minutes(10), Frac(0.50), Frac(0.75), textEvents: new[] { Say(0, "Warm up gradually.") }),
                    WorkoutBlock.IntervalsT(
                        3,
                        Minutes(15),
                        Frac(0.89),
                        Minutes(5),
                        Frac(0.55),
                        CadenceTarget.Range(85, 95),
                        null,
                        new[] { Say(0, "Three 15-minute efforts at 89 % of FTP with 5 minutes easy between them."), Say(Minutes(40), "Last effort. Make it count.") }),
                    WorkoutBlock.Cooldown(Minutes(10), Frac(0.60), Frac(0.40), textEvents: new[] { Say(0, "Cool down. Well ridden.") }),
                },
                Author,
                "Three 15-minute sweet spot efforts at 89 % of FTP. Forty-five minutes of quality work in a ride of an hour and twenty.",
                tags: new[] { "SWEET SPOT", "INTERVALS" });
        }

        private static Workout SweetSpotProgression()
        {
            var blocks = new List<WorkoutBlock>
            {
                WorkoutBlock.Warmup(Minutes(10), Frac(0.50), Frac(0.75), textEvents: new[] { Say(0, "Warm up gradually.") }),
            };
            double[] steps = { 0.86, 0.88, 0.90, 0.92 };
            for (int i = 0; i < steps.Length; i++)
            {
                blocks.Add(WorkoutBlock.SteadyState(
                    Minutes(12),
                    Frac(steps[i]),
                    CadenceTarget.Range(85, 95),
                    new[] { Say(0, i == 0 ? "Four 12-minute efforts, each a little harder: 86, 88, 90 and 92 % of FTP." : i == steps.Length - 1 ? "Last effort: 92 %. Make it count." : "A little harder this time.") }));
                if (i < steps.Length - 1)
                {
                    blocks.Add(WorkoutBlock.SteadyState(Minutes(4), Frac(0.55), textEvents: new[] { Say(0, "Recover for 4 minutes.") }));
                }
            }

            blocks.Add(WorkoutBlock.Cooldown(Minutes(8), Frac(0.60), Frac(0.40), textEvents: new[] { Say(0, "Cool down. Well ridden.") }));
            return new Workout(
                "sweet-spot-progression",
                "Sweet Spot Progression 4x12",
                blocks,
                Author,
                "Four 12-minute efforts that climb through the sweet spot, from 86 % to 92 % of FTP, with 4 minutes of recovery between them.",
                tags: new[] { "SWEET SPOT", "INTERVALS" });
        }

        // ---- threshold --------------------------------------------------------------------------------------------------

        private static Workout Threshold3x12()
        {
            return new Workout(
                "threshold-3x12",
                "Threshold 3x12",
                new[]
                {
                    WorkoutBlock.Warmup(Minutes(10), Frac(0.50), Frac(0.75), textEvents: new[] { Say(0, "Warm up gradually.") }),
                    WorkoutBlock.SteadyState(Minutes(3), Frac(0.55)),
                    WorkoutBlock.IntervalsT(
                        3,
                        Minutes(12),
                        Frac(0.98),
                        Minutes(5),
                        Frac(0.55),
                        CadenceTarget.Range(85, 95),
                        null,
                        new[] { Say(0, "Three 12-minute efforts at 98 % of FTP. Settle in and breathe steadily."), Say(Minutes(34), "Last effort. Make it count.") }),
                    WorkoutBlock.Cooldown(Minutes(10), Frac(0.60), Frac(0.40), textEvents: new[] { Say(0, "Cool down. Well ridden.") }),
                },
                Author,
                "Three 12-minute efforts just under FTP, at 98 %, with 5 minutes of recovery between them.",
                tags: new[] { "THRESHOLD", "INTERVALS" });
        }

        private static Workout Threshold2x20()
        {
            return new Workout(
                "threshold-2x20",
                "Threshold 2x20",
                new[]
                {
                    WorkoutBlock.Warmup(Minutes(12), Frac(0.50), Frac(0.75), textEvents: new[] { Say(0, "Warm up gradually.") }),
                    WorkoutBlock.IntervalsT(
                        2,
                        Minutes(20),
                        Frac(0.95),
                        Minutes(8),
                        Frac(0.55),
                        CadenceTarget.Range(85, 95),
                        null,
                        new[]
                        {
                            Say(0, "Twenty minutes at 95 % of FTP. Start steady; the second half is the hard part."),
                            Say(Minutes(20), "Recover for 8 minutes."),
                            Say(Minutes(28), "Second block. Same effort."),
                        }),
                    WorkoutBlock.Cooldown(Minutes(10), Frac(0.60), Frac(0.40), textEvents: new[] { Say(0, "Cool down. Well ridden.") }),
                },
                Author,
                "The classic: two 20-minute efforts at 95 % of FTP with 8 minutes between them.",
                tags: new[] { "THRESHOLD", "INTERVALS" });
        }

        private static Workout CruiseIntervals()
        {
            return new Workout(
                "cruise-intervals-5x6",
                "Cruise Intervals 5x6",
                new[]
                {
                    WorkoutBlock.Warmup(Minutes(10), Frac(0.50), Frac(0.75), textEvents: new[] { Say(0, "Warm up gradually.") }),
                    WorkoutBlock.IntervalsT(
                        5,
                        Minutes(6),
                        Frac(1.00),
                        Minutes(2),
                        Frac(0.60),
                        CadenceTarget.Range(88, 98),
                        null,
                        new[] { Say(0, "Five 6-minute efforts at FTP with only 2 minutes between them."), Say(Minutes(32), "Last effort. Make it count.") }),
                    WorkoutBlock.Cooldown(Minutes(10), Frac(0.60), Frac(0.40), textEvents: new[] { Say(0, "Cool down. Well ridden.") }),
                },
                Author,
                "Five 6-minute efforts at 100 % of FTP with short 2-minute recoveries: thirty minutes at threshold in manageable pieces.",
                tags: new[] { "THRESHOLD", "INTERVALS" });
        }

        // ---- VO2max -----------------------------------------------------------------------------------------------------

        private static Workout Vo2Max5x4()
        {
            return new Workout(
                "vo2max-5x4",
                "VO2max 5x4",
                new[]
                {
                    WorkoutBlock.Warmup(Minutes(12), Frac(0.45), Frac(0.75), textEvents: new[] { Say(0, "Warm up gradually.") }),
                    WorkoutBlock.SteadyState(Minutes(2), Frac(0.55)),
                    WorkoutBlock.IntervalsT(
                        5,
                        Minutes(4),
                        Frac(1.12),
                        Minutes(4),
                        Frac(0.50),
                        CadenceTarget.Range(95, 105),
                        CadenceTarget.Range(80, 90),
                        new[] { Say(0, "Five 4-minute efforts at 112 % of FTP. Breathe deeply."), Say(Minutes(32), "Last one. Empty the tank.") }),
                    WorkoutBlock.Cooldown(Minutes(8), Frac(0.60), Frac(0.40), textEvents: new[] { Say(0, "Cool down. Well ridden.") }),
                },
                Author,
                "Five 4-minute efforts at 112 % of FTP with 4 minutes of easy spinning after each one.",
                tags: new[] { "VO2MAX", "INTERVALS" });
        }

        private static Workout Vo2Max3030()
        {
            var blocks = new List<WorkoutBlock>
            {
                WorkoutBlock.Warmup(Minutes(12), Frac(0.45), Frac(0.75), textEvents: new[] { Say(0, "Warm up gradually.") }),
            };
            for (int set = 0; set < 2; set++)
            {
                blocks.Add(WorkoutBlock.IntervalsT(
                    10,
                    30,
                    Frac(1.25),
                    30,
                    Frac(0.50),
                    CadenceTarget.Range(95, 110),
                    null,
                    new[] { Say(0, set == 0 ? "Ten times 30 seconds hard at 125 % of FTP, 30 seconds easy." : "Second set. Same again.") }));
                if (set == 0)
                {
                    blocks.Add(WorkoutBlock.SteadyState(Minutes(6), Frac(0.50), textEvents: new[] { Say(0, "Recover for 6 minutes.") }));
                }
            }

            blocks.Add(WorkoutBlock.Cooldown(Minutes(8), Frac(0.60), Frac(0.40), textEvents: new[] { Say(0, "Cool down. Well ridden.") }));
            return new Workout(
                "vo2max-30-30",
                "VO2max 30/30",
                blocks,
                Author,
                "Two sets of ten 30-second efforts at 125 % of FTP with 30 seconds easy between them. Short pieces, a lot of time near VO2max.",
                tags: new[] { "VO2MAX", "INTERVALS" });
        }

        private static Workout Vo2Max4020()
        {
            var blocks = new List<WorkoutBlock>
            {
                WorkoutBlock.Warmup(Minutes(12), Frac(0.45), Frac(0.75), textEvents: new[] { Say(0, "Warm up gradually.") }),
            };
            for (int set = 0; set < 3; set++)
            {
                blocks.Add(WorkoutBlock.IntervalsT(
                    8,
                    40,
                    Frac(1.20),
                    20,
                    Frac(0.45),
                    CadenceTarget.Range(95, 110),
                    null,
                    new[] { Say(0, set == 0 ? "Eight times 40 seconds at 120 % of FTP with 20 seconds easy." : set == 2 ? "Last set. Empty the tank." : "Second set. Same again.") }));
                if (set < 2)
                {
                    blocks.Add(WorkoutBlock.SteadyState(Minutes(5), Frac(0.50), textEvents: new[] { Say(0, "Recover for 5 minutes.") }));
                }
            }

            blocks.Add(WorkoutBlock.Cooldown(Minutes(8), Frac(0.60), Frac(0.40), textEvents: new[] { Say(0, "Cool down. Well ridden.") }));
            return new Workout(
                "vo2max-40-20",
                "VO2max 40/20",
                blocks,
                Author,
                "Three sets of eight 40-second efforts at 120 % of FTP with only 20 seconds between them. Hard, and over quickly.",
                tags: new[] { "VO2MAX", "INTERVALS" });
        }

        private static Workout Vo2MaxPyramid()
        {
            var blocks = new List<WorkoutBlock>
            {
                WorkoutBlock.Warmup(Minutes(12), Frac(0.45), Frac(0.75), textEvents: new[] { Say(0, "Warm up gradually.") }),
            };
            int[] minutes = { 2, 3, 4, 3, 2 };
            for (int i = 0; i < minutes.Length; i++)
            {
                string cue = i == 0 ? "A pyramid of efforts at 112 % of FTP: 2, 3, 4, 3 and 2 minutes." : i == 2 ? "The top: 4 minutes. Breathe deeply." : i == minutes.Length - 1 ? "Last one. Empty the tank." : "Next effort.";
                blocks.Add(WorkoutBlock.SteadyState(Minutes(minutes[i]), Frac(1.12), CadenceTarget.Range(95, 105), new[] { Say(0, cue) }));
                blocks.Add(WorkoutBlock.SteadyState(Minutes(minutes[i]), Frac(0.50), CadenceTarget.Range(80, 90), new[] { Say(0, "Recover and breathe.") }));
            }

            blocks.Add(WorkoutBlock.Cooldown(Minutes(8), Frac(0.60), Frac(0.40), textEvents: new[] { Say(0, "Cool down. Well ridden.") }));
            return new Workout(
                "vo2max-pyramid",
                "VO2max Pyramid 2-3-4-3-2",
                blocks,
                Author,
                "Efforts of 2, 3, 4, 3 and 2 minutes at 112 % of FTP, each followed by as long again of easy spinning.",
                tags: new[] { "VO2MAX", "PYRAMID" });
        }

        // ---- anaerobic and sprints --------------------------------------------------------------------------------------

        private static Workout Anaerobic8x1()
        {
            return new Workout(
                "anaerobic-8x1",
                "Anaerobic 8x1 min",
                new[]
                {
                    WorkoutBlock.Warmup(Minutes(15), Frac(0.40), Frac(0.75), textEvents: new[] { Say(0, "Warm up gradually.") }),
                    WorkoutBlock.IntervalsT(
                        8,
                        Minutes(1),
                        Frac(1.40),
                        Minutes(3),
                        Frac(0.45),
                        CadenceTarget.Range(95, 115),
                        CadenceTarget.Range(80, 90),
                        new[] { Say(0, "Eight 1-minute efforts at 140 % of FTP with 3 minutes to recover after each."), Say(Minutes(28), "Last one. Empty the tank.") }),
                    WorkoutBlock.Cooldown(Minutes(8), Frac(0.55), Frac(0.35), textEvents: new[] { Say(0, "Cool down. Well ridden.") }),
                },
                Author,
                "Eight 1-minute efforts at 140 % of FTP with 3 minutes of recovery after each: power for attacks and short climbs.",
                tags: new[] { "SPRINT", "ANAEROBIC" });
        }

        private static Workout SprintLadder()
        {
            var blocks = new List<WorkoutBlock>
            {
                WorkoutBlock.Warmup(Minutes(15), Frac(0.40), Frac(0.70), textEvents: new[] { Say(0, "Warm up gradually.") }),
            };
            int[] seconds = { 10, 15, 20, 30, 20, 15, 10 };
            for (int i = 0; i < seconds.Length; i++)
            {
                blocks.Add(WorkoutBlock.MaxEffort(seconds[i], new[] { Say(0, "Sprint! Everything you have.") }));
                if (i < seconds.Length - 1)
                {
                    blocks.Add(WorkoutBlock.SteadyState(Minutes(5) - seconds[i], Frac(0.50), CadenceTarget.Range(85, 95), new[] { Say(0, "Recover and breathe."), Say(Minutes(5) - seconds[i] - 10, "Next sprint in 10 seconds. Get ready.") }));
                }
            }

            blocks.Add(WorkoutBlock.Cooldown(Minutes(10), Frac(0.55), Frac(0.35), textEvents: new[] { Say(0, "Cool down. Well ridden.") }));
            return new Workout(
                "sprint-ladder",
                "Sprint Ladder",
                blocks,
                Author,
                "Seven all-out sprints that climb from 10 to 30 seconds and come back down, each with about 5 minutes of easy spinning. The sprints have no power target: go as hard as you can.",
                tags: new[] { "SPRINT", "INTERVALS" });
        }

        // ---- recovery ---------------------------------------------------------------------------------------------------

        private static Workout Recovery30()
        {
            return new Workout(
                "recovery-30",
                "Recovery Spin 30",
                new[]
                {
                    WorkoutBlock.Warmup(Minutes(5), Frac(0.35), Frac(0.48)),
                    WorkoutBlock.SteadyState(Minutes(20), Frac(0.48), CadenceTarget.Range(85, 95), new[] { Say(0, "Recovery ride: very easy. Spin and let the legs loosen.") }),
                    WorkoutBlock.Cooldown(Minutes(5), Frac(0.48), Frac(0.35)),
                },
                Author,
                "Half an hour of very easy spinning, under half of FTP, for the day after a hard session.",
                tags: new[] { "RECOVERY" });
        }

        private static Workout Openers30()
        {
            var blocks = new List<WorkoutBlock>
            {
                WorkoutBlock.Warmup(Minutes(10), Frac(0.45), Frac(0.65), textEvents: new[] { Say(0, "Openers: a short ride to wake the legs up the day before a race.") }),
                WorkoutBlock.SteadyState(Minutes(5), Frac(0.55)),
                WorkoutBlock.IntervalsT(3, Minutes(1), Frac(1.05), Minutes(2), Frac(0.50), CadenceTarget.Range(90, 100), null, new[] { Say(0, "Three 1-minute efforts at 105 % of FTP.") }),
            };
            for (int i = 0; i < 3; i++)
            {
                blocks.Add(WorkoutBlock.MaxEffort(10, new[] { Say(0, "Sprint! Everything you have.") }));
                blocks.Add(WorkoutBlock.SteadyState(50, Frac(0.45), textEvents: new[] { Say(0, "Recover and breathe.") }));
            }

            blocks.Add(WorkoutBlock.Cooldown(Minutes(3), Frac(0.50), Frac(0.35), textEvents: new[] { Say(0, "Cool down. Well ridden.") }));
            return new Workout(
                "openers-30",
                "Openers 30",
                blocks,
                Author,
                "Thirty minutes to get ready for a race or a hard day: easy riding with three 1-minute efforts and three short sprints.",
                tags: new[] { "RECOVERY", "OPENERS" });
        }

        private static Workout EasyCadence40()
        {
            return new Workout(
                "easy-cadence-40",
                "Easy Cadence 40",
                new[]
                {
                    WorkoutBlock.Warmup(Minutes(5), Frac(0.35), Frac(0.55)),
                    WorkoutBlock.IntervalsT(
                        5,
                        Minutes(3),
                        Frac(0.55),
                        Minutes(3),
                        Frac(0.55),
                        CadenceTarget.Range(95, 105),
                        CadenceTarget.Range(80, 90),
                        new[] { Say(0, "Easy power throughout: 3 minutes at a quick cadence, 95 to 105 rpm, then 3 minutes slower.") }),
                    WorkoutBlock.Cooldown(Minutes(5), Frac(0.50), Frac(0.35), textEvents: new[] { Say(0, "Cool down. Well ridden.") }),
                },
                Author,
                "Forty easy minutes at 55 % of FTP, changing the cadence every 3 minutes. Recovery that also works on your pedalling.",
                tags: new[] { "RECOVERY", "CADENCE" });
        }

        // ---- the 8-minute test ------------------------------------------------------------------------------------------

        private static Workout EightMinuteTest()
        {
            return new Workout(
                "ftp-test-8min",
                "FTP Test 8 min",
                new[]
                {
                    WorkoutBlock.Warmup(Minutes(7), Frac(0.40), Frac(0.65), textEvents: new[] { Say(0, "FTP test: two 8-minute efforts. Warm up first; the openers come next.") }),
                    WorkoutBlock.IntervalsT(3, Minutes(1), Frac(0.75), Minutes(1), Frac(0.50), CadenceTarget.Range(100, 110), null, new[] { Say(0, "Three fast-pedalling minutes at 100 rpm or more.") }),
                    WorkoutBlock.SteadyState(Minutes(3), Frac(0.50), textEvents: new[] { Say(0, "Easy spin."), Say(Minutes(2), "The first effort starts in one minute.") }),
                    WorkoutBlock.FreeRide(
                        Minutes(8),
                        textEvents: new[]
                        {
                            Say(0, "First effort: ride as hard as you can sustain for 8 minutes."),
                            Say(Minutes(4), "Halfway."),
                            Say(Minutes(7), "One minute. Give everything."),
                        }),
                    WorkoutBlock.SteadyState(
                        Minutes(10),
                        Frac(0.45),
                        textEvents: new[] { Say(0, "Recover for 10 minutes. Drink and relax."), Say(Minutes(9), "The second effort starts in one minute.") }),
                    WorkoutBlock.FreeRide(
                        Minutes(8),
                        textEvents: new[]
                        {
                            Say(0, "Second effort: 8 minutes as hard as you can sustain."),
                            Say(Minutes(4), "Halfway."),
                            Say(Minutes(7), "One minute. Give everything."),
                        }),
                    WorkoutBlock.Cooldown(Minutes(5), Frac(0.55), Frac(0.30), textEvents: new[] { Say(0, "Done. Cool down and let the legs spin out.") }),
                },
                Author,
                "The 8-minute FTP test: warm-up, openers and two 8-minute efforts as hard as you can sustain, with 10 minutes of recovery between them. Your FTP is 90 % of the average of the two efforts.",
                tags: new[] { "FTP", "TEST" },
                testProtocol: FtpTestKind.EightMinute);
        }
    }
}
