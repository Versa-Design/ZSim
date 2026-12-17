#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;

namespace ZSim.Core.Workouts.Zwo
{
    /// <summary>
    /// Writes a <see cref="Workout"/> as a workout file in the <c>.zwo</c> format, the inverse of <see cref="ZwoParser"/>. A .zwo holds
    /// fractions of FTP, so absolute watts (the ramp test) are written one of two ways: with the rider's FTP given, as fractions of
    /// it; without it, and only if every target of the workout is in watts, as a fixed-power workout, with
    /// <c>&lt;ftpOverride&gt;100&lt;/ftpOverride&gt;</c> and each target as watts / 100. A workout that mixes watts and fractions
    /// needs the FTP. Ramps are written as <c>PowerLow</c> (the start) and <c>PowerHigh</c> (the end). The ZSim-only attribute
    /// <c>zsim_mode</c> is written only on a block whose control mode differs from the default for its type, so ordinary files stay
    /// plain .zwo.
    /// </summary>
    public static class ZwoWriter
    {
        /// <summary>The FTP, in watts, a fixed-power file declares with <c>ftpOverride</c>: its fractions are then watts / 100.</summary>
        public const double FixedPowerFtpW = 100.0;

        /// <param name="workout">The workout to write.</param>
        /// <param name="ftpW">
        /// The FTP in watts used to turn absolute targets into fractions of it. Optional when every target of the workout is in watts
        /// (the file is then a fixed-power workout), required when watts and fractions are mixed.
        /// </param>
        public static string Write(Workout workout, double? ftpW = null)
        {
            if (workout == null)
            {
                throw new ArgumentNullException(nameof(workout));
            }

            double wattsPerUnit = 1.0;
            bool fixedPower = false;
            if (workout.UsesAbsolutePower)
            {
                if (ftpW.HasValue && ftpW.Value > 0.0)
                {
                    wattsPerUnit = ftpW.Value;
                }
                else if (OnlyAbsoluteTargets(workout))
                {
                    fixedPower = true;
                    wattsPerUnit = FixedPowerFtpW;
                }
                else
                {
                    throw new InvalidOperationException(
                        "The workout '" + workout.Name + "' mixes targets in watts with fractions of FTP; a .zwo file holds fractions of one FTP, so the FTP is needed to write it.");
                }
            }

            var text = new StringBuilder(2048);
            var settings = new XmlWriterSettings
            {
                Indent = true,
                IndentChars = "  ",
                NewLineChars = "\n",
                NewLineHandling = NewLineHandling.Replace,
                OmitXmlDeclaration = true,
            };

            using (XmlWriter writer = XmlWriter.Create(text, settings))
            {
                writer.WriteStartElement("workout_file");
                writer.WriteElementString("author", workout.Author);
                writer.WriteElementString("name", workout.Name);
                writer.WriteElementString("description", workout.Description);
                writer.WriteElementString("sportType", workout.SportType);
                if (fixedPower)
                {
                    writer.WriteElementString("ftpOverride", FixedPowerFtpW.ToString("0", CultureInfo.InvariantCulture));
                }

                writer.WriteStartElement("tags");
                foreach (string tag in workout.Tags)
                {
                    writer.WriteStartElement("tag");
                    writer.WriteAttributeString("name", tag);
                    writer.WriteEndElement();
                }

                writer.WriteEndElement();

                writer.WriteStartElement("workout");
                foreach (WorkoutBlock block in workout.Blocks)
                {
                    WriteBlock(writer, block, wattsPerUnit);
                }

                writer.WriteEndElement();
                writer.WriteEndElement();
            }

            text.Append('\n');
            return text.ToString();
        }

        /// <summary>Saves the workout as UTF-8 (no byte order mark).</summary>
        public static void WriteFile(Workout workout, string path, double? ftpW = null)
        {
            File.WriteAllText(path, Write(workout, ftpW), new UTF8Encoding(false));
        }

        /// <summary>True when the workout has power targets and every one of them is in watts.</summary>
        private static bool OnlyAbsoluteTargets(Workout workout)
        {
            foreach (WorkoutBlock block in workout.Blocks)
            {
                foreach (PowerTarget? target in new[] { block.PowerStart, block.PowerEnd, block.OnPower, block.OffPower })
                {
                    if (target.HasValue && !target.Value.IsAbsolute)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        /// <param name="wattsPerUnit">How many watts one unit of the written fraction stands for: the FTP, or 100 in a fixed-power file.</param>
        private static void WriteBlock(XmlWriter writer, WorkoutBlock block, double wattsPerUnit)
        {
            writer.WriteStartElement(block.Type.ToString());
            switch (block.Type)
            {
                case WorkoutBlockType.Warmup:
                case WorkoutBlockType.Cooldown:
                case WorkoutBlockType.Ramp:
                    Attribute(writer, "Duration", block.DurationS);
                    Attribute(writer, "PowerLow", Fraction(block.PowerStart!.Value, wattsPerUnit));
                    Attribute(writer, "PowerHigh", Fraction(block.PowerEnd!.Value, wattsPerUnit));
                    WriteCadence(writer, block.Cadence, "Cadence");
                    break;
                case WorkoutBlockType.SteadyState:
                    Attribute(writer, "Duration", block.DurationS);
                    Attribute(writer, "Power", Fraction(block.PowerStart!.Value, wattsPerUnit));
                    WriteCadence(writer, block.Cadence, "Cadence");
                    break;
                case WorkoutBlockType.IntervalsT:
                    Attribute(writer, "Repeat", block.Repeat);
                    Attribute(writer, "OnDuration", block.OnDurationS);
                    Attribute(writer, "OffDuration", block.OffDurationS);
                    Attribute(writer, "OnPower", Fraction(block.OnPower!.Value, wattsPerUnit));
                    Attribute(writer, "OffPower", Fraction(block.OffPower!.Value, wattsPerUnit));
                    WriteCadence(writer, block.Cadence, "Cadence");
                    if (block.OffCadence.HasValue)
                    {
                        Attribute(writer, "CadenceResting", Math.Round(block.OffCadence.Value.MidRpm));
                    }

                    break;
                default:
                    Attribute(writer, "Duration", block.DurationS);
                    WriteCadence(writer, block.Cadence, "Cadence");
                    break;
            }

            if (block.Mode != DefaultMode(block.Type))
            {
                writer.WriteAttributeString("zsim_mode", block.Mode == WorkoutControlMode.Erg ? "erg" : "sim");
            }

            foreach (WorkoutTextEvent textEvent in block.TextEvents)
            {
                writer.WriteStartElement("textevent");
                Attribute(writer, "timeoffset", textEvent.OffsetS);
                writer.WriteAttributeString("message", textEvent.Message);
                if (textEvent.DisplayDurationS != WorkoutTextEvent.DefaultDisplayS)
                {
                    Attribute(writer, "duration", textEvent.DisplayDurationS);
                }

                writer.WriteEndElement();
            }

            writer.WriteEndElement();
        }

        private static WorkoutControlMode DefaultMode(WorkoutBlockType type)
        {
            return type == WorkoutBlockType.FreeRide || type == WorkoutBlockType.MaxEffort ? WorkoutControlMode.Sim : WorkoutControlMode.Erg;
        }

        private static void WriteCadence(XmlWriter writer, CadenceTarget? cadence, string attribute)
        {
            if (!cadence.HasValue)
            {
                return;
            }

            if (cadence.Value.IsRange)
            {
                Attribute(writer, "CadenceLow", cadence.Value.LowRpm);
                Attribute(writer, "CadenceHigh", cadence.Value.HighRpm);
            }
            else
            {
                Attribute(writer, attribute, cadence.Value.LowRpm);
            }
        }

        private static double Fraction(PowerTarget target, double wattsPerUnit)
        {
            return target.IsAbsolute ? target.ToFraction(wattsPerUnit) : target.Value;
        }

        private static void Attribute(XmlWriter writer, string name, double value)
        {
            writer.WriteAttributeString(name, value.ToString("0.######", CultureInfo.InvariantCulture));
        }
    }
}
