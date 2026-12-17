#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using NUnit.Framework;
using ZSim.Core.Protocol.Btp;
using ZSim.Core.Protocol.CyclingPower;
using ZSim.Core.Protocol.Ftms;
using ZSim.Core.Protocol.Zycle;

namespace ZSim.Core.Tests.Protocol
{
    /// <summary>
    /// Loads every fixture file in testdata/protocol (copied next to the test assembly by the project file)
    /// and exposes them as NUnit test-case sources, one case per vector, named "fixture:id".
    /// </summary>
    public static class ProtocolVectors
    {
        /// <summary>The fixtures that must exist: Zycle's published vectors (firmware 1.39), the firmware 1.40+ counterparts and the synthetic frames for what neither covers.</summary>
        public static readonly IReadOnlyList<string> ExpectedFixtures = new[]
        {
            "zbike-infinity-test-vectors",
            "zbike-infinity-fw140-vectors",
            "zbike-extra-vectors",
            "zycle-button-event-synthetic",
            "zycle-v115-synthetic",
        };

        private static readonly Lazy<IReadOnlyList<ProtocolVector>> Loaded = new Lazy<IReadOnlyList<ProtocolVector>>(Load);

        public static string FixtureDirectory
        {
            get { return Path.Combine(AppContext.BaseDirectory, "testdata", "protocol"); }
        }

        public static IReadOnlyList<ProtocolVector> All
        {
            get { return Loaded.Value; }
        }

        public static IEnumerable<TestCaseData> IndoorBikeDataVectors
        {
            get { return Cases(v => v.IsCharacteristic(FtmsUuids.IndoorBikeData)); }
        }

        public static IEnumerable<TestCaseData> SupportedRangeVectors
        {
            get { return Cases(v => v.IsCharacteristic(FtmsUuids.SupportedResistanceLevelRange) || v.IsCharacteristic(FtmsUuids.SupportedPowerRange)); }
        }

        public static IEnumerable<TestCaseData> ControlPointWriteVectors
        {
            get { return Cases(v => v.IsCharacteristic(FtmsUuids.FitnessMachineControlPoint) && v.IsDirection("write")); }
        }

        public static IEnumerable<TestCaseData> ControlPointIndicationVectors
        {
            get { return Cases(v => v.IsCharacteristic(FtmsUuids.FitnessMachineControlPoint) && v.IsDirection("indication")); }
        }

        public static IEnumerable<TestCaseData> StatusVectors
        {
            get { return Cases(v => v.IsCharacteristic(FtmsUuids.FitnessMachineStatus)); }
        }

        public static IEnumerable<TestCaseData> ZycleInformationVectors
        {
            get { return Cases(v => v.IsCharacteristic(ZycleUuids.Information)); }
        }

        public static IEnumerable<TestCaseData> FitnessMachineFeatureVectors
        {
            get { return Cases(v => v.IsCharacteristic(FtmsUuids.FitnessMachineFeature)); }
        }

        public static IEnumerable<TestCaseData> CyclingPowerFeatureVectors
        {
            get { return Cases(v => v.IsCharacteristic(CyclingPowerUuids.Feature)); }
        }

        public static IEnumerable<TestCaseData> CyclingPowerMeasurementVectors
        {
            get { return Cases(v => v.IsCharacteristic(CyclingPowerUuids.Measurement)); }
        }

        public static IEnumerable<TestCaseData> ZycleCommandWriteVectors
        {
            get { return Cases(v => v.IsCharacteristic(ZycleUuids.Command) && v.IsDirection("write")); }
        }

        public static IEnumerable<TestCaseData> ZycleCommandNotificationVectors
        {
            get { return Cases(v => v.IsCharacteristic(ZycleUuids.Command) && v.IsDirection("notification")); }
        }

        public static IEnumerable<TestCaseData> ZycleButtonEventVectors
        {
            get { return Cases(v => v.IsCharacteristic(ZycleUuids.ButtonEvent)); }
        }

        public static IEnumerable<TestCaseData> ZyclePowerDiagramVectors
        {
            get { return Cases(v => v.IsCharacteristic(ZycleUuids.Rose)); }
        }

        public static IEnumerable<TestCaseData> BtpCommandWriteVectors
        {
            get { return Cases(v => v.IsCharacteristic(BtpUuids.Command) && v.IsDirection("write")); }
        }

        public static IEnumerable<TestCaseData> BtpCommandNotificationVectors
        {
            get { return Cases(v => v.IsCharacteristic(BtpUuids.Command) && v.IsDirection("notification")); }
        }

        /// <summary>The BTP frames that carry a gear ratio and say which gear of the Infinity default table the firmware ends up in.</summary>
        public static IEnumerable<TestCaseData> BtpGearVectors
        {
            get { return Cases(v => v.IsCharacteristic(BtpUuids.Command) && v.Has("infinity_default_gear")); }
        }

        /// <summary>The vector with this id in this fixture, for tests that need one particular frame (the two Cycling Power Measurements, say).</summary>
        public static ProtocolVector Get(string fixture, string id)
        {
            return All.Single(v => v.Fixture == fixture && v.Id == id);
        }

        private static IEnumerable<TestCaseData> Cases(Func<ProtocolVector, bool> predicate)
        {
            return All.Where(predicate).Select(v => new TestCaseData(v).SetArgDisplayNames(v.ToString()));
        }

        private static IReadOnlyList<ProtocolVector> Load()
        {
            var vectors = new List<ProtocolVector>();
            foreach (string file in Directory.GetFiles(FixtureDirectory, "*.json").OrderBy(f => f, StringComparer.Ordinal))
            {
                using JsonDocument document = JsonDocument.Parse(File.ReadAllText(file));
                string fixture = Path.GetFileNameWithoutExtension(file);
                foreach (JsonElement element in document.RootElement.GetProperty("vectors").EnumerateArray())
                {
                    vectors.Add(new ProtocolVector(fixture, element));
                }
            }

            return vectors;
        }
    }
}
