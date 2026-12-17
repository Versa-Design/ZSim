#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ZSim.Core.Physics;

namespace ZSim.Core.Tests.Physics
{
    /// <summary>
    /// Reference anchors and testdata/physics/reference.csv (written by tools/physics-reference; this fixture fails when the
    /// model changes and the file was not regenerated).
    /// </summary>
    [TestFixture]
    public class PhysicsReferenceTests
    {
        public static IEnumerable<TestCaseData> AnchorCases
        {
            get
            {
                return PhysicsReferenceTable.Anchors.Select(a => new TestCaseData(a).SetArgDisplayNames(a.ToString()));
            }
        }

        [TestCaseSource(nameof(AnchorCases))]
        public void TheSteadyStateSpeedMatchesAppendixBWithinTwoPercent(PhysicsReferenceAnchor anchor)
        {
            double kmh = PhysicsReferenceTable.SteadyStateSpeedMps(RidePhysicsConfig.Default, anchor.PowerW, anchor.GradePercent, anchor.TotalMassKg) * 3.6;
            TestContext.Out.WriteLine(anchor + ": model " + kmh.ToString("0.00", CultureInfo.InvariantCulture) + " km/h");

            Assert.That(kmh, Is.EqualTo(anchor.ExpectedSpeedKmh).Within(anchor.ExpectedSpeedKmh * 0.02));
        }

        [Test]
        public void TheReferenceConditionsAreThoseOfAppendixB()
        {
            RidePhysicsConfig config = RidePhysicsConfig.Default;

            Assert.Multiple(() =>
            {
                Assert.That(PhysicsReferenceTable.ReferenceCdaM2(config), Is.EqualTo(0.320));
                Assert.That(PhysicsReferenceTable.ReferenceCrr(config), Is.EqualTo(0.0040));
                Assert.That(config.RiderCda(RiderSetup.Reference), Is.EqualTo(PhysicsReferenceTable.ReferenceCdaM2(config)));
                Assert.That(RiderSetup.Reference.TotalMassKg, Is.EqualTo(83.0));
                Assert.That(PhysicsReferenceTable.RowCount, Is.EqualTo(5 * 26 * 7));
            });
        }

        [Test]
        public void TheCommittedTableStillMatchesTheModel()
        {
            RidePhysicsConfig config = RidePhysicsConfig.Default;
            string[] lines = ReadLines();

            Assert.That(lines[0], Is.EqualTo(PhysicsReferenceTable.Header));
            Assert.That(lines.Length - 1, Is.EqualTo(PhysicsReferenceTable.RowCount), PhysicsTestData.RegenerateHint);

            int row = 1;
            for (int mass = PhysicsReferenceTable.MinMassKg; mass <= PhysicsReferenceTable.MaxMassKg; mass += PhysicsReferenceTable.MassStepKg)
            {
                for (int grade = PhysicsReferenceTable.MinGradePercent; grade <= PhysicsReferenceTable.MaxGradePercent; grade += PhysicsReferenceTable.GradeStepPercent)
                {
                    for (int power = PhysicsReferenceTable.MinPowerW; power <= PhysicsReferenceTable.MaxPowerW; power += PhysicsReferenceTable.PowerStepW)
                    {
                        double[] v = Parse(lines[row]);
                        string where = "line " + (row + 1) + ": " + lines[row] + ". " + PhysicsTestData.RegenerateHint;
                        Assert.That(v[0], Is.EqualTo(power), where);
                        Assert.That(v[1], Is.EqualTo(grade), where);
                        Assert.That(v[2], Is.EqualTo(mass), where);
                        Assert.That(v[3], Is.EqualTo(0.320).Within(5e-4), where);
                        Assert.That(v[4], Is.EqualTo(0.0040).Within(5e-5), where);
                        Assert.That(v[5], Is.EqualTo(0.0), where);
                        Assert.That(v[6], Is.EqualTo(0.0), where);

                        double speed = PhysicsReferenceTable.SteadyStateSpeedMps(config, power, grade, mass);
                        Assert.That(v[7], Is.EqualTo(speed).Within(5.1e-5), where);
                        Assert.That(v[8], Is.EqualTo(speed * 3.6).Within(5.1e-4), where);
                        row++;
                    }
                }
            }
        }

        [Test]
        public void TheTableIsPlainAsciiWithUnixLineEndings()
        {
            byte[] bytes = File.ReadAllBytes(PhysicsTestData.ReferenceCsvPath);

            Assert.Multiple(() =>
            {
                Assert.That(bytes, Has.None.EqualTo((byte)'\r'));
                Assert.That(bytes.All(b => b < 0x80), Is.True);
                Assert.That(bytes[bytes.Length - 1], Is.EqualTo((byte)'\n'));
            });
        }

        [Test]
        public void SpeedRisesWithPowerAndFallsWithGradeAndMassOnClimbs()
        {
            var speed = new Dictionary<(int Power, int Grade, int Mass), double>();
            foreach (string line in ReadLines().Skip(1))
            {
                double[] v = Parse(line);
                speed[((int)v[0], (int)v[1], (int)v[2])] = v[8];
            }

            Assert.Multiple(() =>
            {
                foreach (KeyValuePair<(int Power, int Grade, int Mass), double> entry in speed)
                {
                    (int power, int grade, int mass) = entry.Key;
                    if (speed.TryGetValue((power + PhysicsReferenceTable.PowerStepW, grade, mass), out double faster))
                    {
                        Assert.That(faster, Is.GreaterThan(entry.Value), "more power at " + entry.Key);
                    }

                    if (speed.TryGetValue((power, grade + PhysicsReferenceTable.GradeStepPercent, mass), out double steeper))
                    {
                        Assert.That(steeper, Is.LessThan(entry.Value), "steeper at " + entry.Key);
                    }

                    if (grade > 0 && speed.TryGetValue((power, grade, mass + PhysicsReferenceTable.MassStepKg), out double heavier))
                    {
                        Assert.That(heavier, Is.LessThan(entry.Value), "heavier on a climb at " + entry.Key);
                    }
                }
            });
        }

        [Test]
        public void TheGeneratorIsDeterministic()
        {
            Assert.That(PhysicsReferenceTable.BuildCsv(RidePhysicsConfig.Default), Is.EqualTo(PhysicsReferenceTable.BuildCsv(RidePhysicsConfig.Default)));
        }

        private static string[] ReadLines()
        {
            string text = File.ReadAllText(PhysicsTestData.ReferenceCsvPath);
            return text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        }

        private static double[] Parse(string line)
        {
            return line.Split(',').Select(s => double.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture)).ToArray();
        }
    }
}
