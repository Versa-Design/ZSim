#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace ZSim.Core.Workouts.Zwo
{
    /// <summary>A workout read from a .zwo file and the things the parser repaired or left out.</summary>
    public sealed class ZwoParseResult
    {
        internal ZwoParseResult(Workout workout, IReadOnlyList<string> warnings)
        {
            Workout = workout;
            Warnings = warnings;
        }

        public Workout Workout { get; }

        /// <summary>Things that were ignored or defaulted, in plain words, for the import dialog and the log.</summary>
        public IReadOnlyList<string> Warnings { get; }
    }

    /// <summary>
    /// Parses workout files in the <c>.zwo</c> format. The schema: a <c>workout_file</c> root with <c>author</c>,
    /// <c>name</c>, <c>description</c>, <c>sportType</c>, <c>tags</c> and a <c>workout</c> element whose children are the blocks:
    /// <c>Warmup</c>, <c>Cooldown</c> and <c>Ramp</c> (<c>Duration</c>, <c>PowerLow</c> to <c>PowerHigh</c>), <c>SteadyState</c>
    /// (<c>Duration</c>, <c>Power</c>), <c>IntervalsT</c> (<c>Repeat</c>, <c>OnDuration</c>, <c>OffDuration</c>, <c>OnPower</c>,
    /// <c>OffPower</c>), <c>FreeRide</c> and <c>MaxEffort</c> (<c>Duration</c>), each optionally with <c>Cadence</c> (or
    /// <c>CadenceLow</c> and <c>CadenceHigh</c>; <c>CadenceResting</c> for the "off" part of intervals) and <c>textevent</c> children
    /// (<c>timeoffset</c>, <c>message</c>, optional <c>duration</c>).
    /// </summary>
    /// <remarks>
    /// Power attributes are fractions of FTP (0.75 is 75 %), as the training apps that export the format write them. Ramps run from <c>PowerLow</c> to
    /// <c>PowerHigh</c> in that order whatever their names say, so a cooldown (<c>PowerLow="0.75" PowerHigh="0.25"</c>) falls.
    /// A <c>workout_file</c> with an <c>ftpOverride</c> child (the format's way of making a fixed-power workout) has its fractions taken of
    /// that FTP instead of the rider's, so its targets become absolute watts. Element and attribute names are matched ignoring case.
    /// Unknown attributes (<c>pace</c>, <c>show_avg</c>, <c>FlatRoad</c>, <c>ftptest</c> ...) are ignored; an unknown block element is an
    /// error, because skipping it would silently change the workout. A <c>Cadence</c> of 0 means no cadence target. A <c>textevent</c>
    /// placed by distance (<c>distoffset</c>) is dropped with a warning. The <c>timeoffset</c> of a text event counts from the start of
    /// its block (for an intervals block, of the whole set). The ZSim-only attribute <c>zsim_mode="erg|sim"</c> sets the control mode
    /// of a block. The flags that mark an app's own FTP tests (<c>ftptest</c>, <c>ramptest</c>) are ignored: a parsed workout has no
    /// <see cref="Workout.TestProtocol"/>. DTDs are refused. Mistakes raise <see cref="WorkoutFormatException"/> naming the element
    /// and line.
    /// </remarks>
    public static class ZwoParser
    {
        /// <summary>Largest fixed FTP an <c>ftpOverride</c> may name, in watts.</summary>
        private const double MaxFixedFtpW = 3000.0;

        /// <summary>Largest power a fixed-FTP workout may ask for, in watts (the limit of <see cref="WorkoutBlock"/>).</summary>
        private const double MaxFixedPowerW = 3000.0;

        public static Workout Parse(string zwoXml, string? id = null)
        {
            return ParseWithWarnings(zwoXml, id).Workout;
        }

        /// <summary>Reads a file; the workout id is the file name without its extension.</summary>
        public static ZwoParseResult ParseFile(string path)
        {
            return ParseWithWarnings(File.ReadAllText(path, Encoding.UTF8), Path.GetFileNameWithoutExtension(path));
        }

        public static ZwoParseResult ParseWithWarnings(string zwoXml, string? id = null)
        {
            if (zwoXml == null)
            {
                throw new ArgumentNullException(nameof(zwoXml));
            }

            XDocument document = Load(zwoXml);
            XElement root = document.Root!;
            if (!Is(root, "workout_file"))
            {
                throw new WorkoutFormatException("The file is not a .zwo workout: the root element must be 'workout_file', not '" + root.Name.LocalName + "'.");
            }

            var warnings = new List<string>();
            string? name = ChildText(root, "name");
            if (string.IsNullOrEmpty(name))
            {
                name = "Untitled workout";
                warnings.Add("The workout has no name; it is called 'Untitled workout'.");
            }

            string sportType = ChildText(root, "sportType") ?? "bike";
            if (!string.Equals(sportType, "bike", StringComparison.OrdinalIgnoreCase))
            {
                warnings.Add("The workout's sport is '" + sportType + "', not bike; pace targets are ignored.");
            }

            XElement? workoutElement = root.Elements().FirstOrDefault(e => Is(e, "workout"));
            if (workoutElement == null)
            {
                throw new WorkoutFormatException("The workout file has no <workout> element.");
            }

            // A fixed-power workout: the targets are fractions of this FTP instead of the rider's.
            double? fixedFtpW = null;
            string? overrideText = ChildText(root, "ftpOverride");
            if (!string.IsNullOrEmpty(overrideText))
            {
                if (!TryNumber(overrideText!, out double fixedFtp) || !(fixedFtp > 0.0) || fixedFtp > MaxFixedFtpW)
                {
                    throw new WorkoutFormatException("<ftpOverride>: the fixed FTP must be a number of watts above 0 and at most " + MaxFixedFtpW + ", not '" + overrideText + "'.");
                }

                fixedFtpW = fixedFtp;
            }

            if (!string.IsNullOrEmpty(ChildText(root, "ftpMaleOverride")) || !string.IsNullOrEmpty(ChildText(root, "ftpFemaleOverride")))
            {
                warnings.Add("ftpMaleOverride and ftpFemaleOverride are ignored; the targets follow the rider's own FTP.");
            }

            var context = new ParseContext(warnings, fixedFtpW);
            var blocks = new List<WorkoutBlock>();
            foreach (XElement element in workoutElement.Elements())
            {
                switch (element.Name.LocalName.ToLowerInvariant())
                {
                    case "warmup":
                        blocks.Add(ParseRamped(element, WorkoutBlockType.Warmup, context));
                        break;
                    case "cooldown":
                        blocks.Add(ParseRamped(element, WorkoutBlockType.Cooldown, context));
                        break;
                    case "ramp":
                        blocks.Add(ParseRamped(element, WorkoutBlockType.Ramp, context));
                        break;
                    case "steadystate":
                        blocks.Add(ParseSteadyState(element, context));
                        break;
                    case "intervalst":
                        blocks.Add(ParseIntervals(element, context));
                        break;
                    case "freeride":
                        blocks.Add(ParseFreeRide(element, context));
                        break;
                    case "maxeffort":
                        blocks.Add(ParseMaxEffort(element, context));
                        break;
                    case "textevent":
                        warnings.Add("The textevent " + Where(element) + " is directly under <workout> and was ignored; text events belong inside a block.");
                        break;
                    default:
                        throw Fail(element, "unknown block <" + element.Name.LocalName + ">");
                }
            }

            if (blocks.Count == 0)
            {
                throw new WorkoutFormatException("The workout has no blocks.");
            }

            var tags = new List<string>();
            XElement? tagsElement = root.Elements().FirstOrDefault(e => Is(e, "tags"));
            if (tagsElement != null)
            {
                foreach (XElement tag in tagsElement.Elements().Where(e => Is(e, "tag")))
                {
                    string? tagName = Attribute(tag, "name");
                    if (!string.IsNullOrWhiteSpace(tagName))
                    {
                        tags.Add(tagName!.Trim());
                    }
                }
            }

            var workout = new Workout(
                id ?? Slug(name!),
                name!,
                blocks,
                ChildText(root, "author") ?? string.Empty,
                ChildText(root, "description") ?? string.Empty,
                sportType,
                tags);
            return new ZwoParseResult(workout, warnings);
        }

        // ---- blocks --------------------------------------------------------------------------------------------------

        private static WorkoutBlock ParseRamped(XElement element, WorkoutBlockType type, ParseContext context)
        {
            double duration = RequireDuration(element);
            PowerTarget start = RequirePower(element, "PowerLow", context);
            PowerTarget end = RequirePower(element, "PowerHigh", context);
            CadenceTarget? cadence = ReadCadence(element, "Cadence", true);
            WorkoutControlMode mode = ReadMode(element, WorkoutControlMode.Erg);
            List<WorkoutTextEvent> events = ReadTextEvents(element, duration, context);
            switch (type)
            {
                case WorkoutBlockType.Warmup:
                    return WorkoutBlock.Warmup(duration, start, end, cadence, events, mode);
                case WorkoutBlockType.Cooldown:
                    return WorkoutBlock.Cooldown(duration, start, end, cadence, events, mode);
                default:
                    return WorkoutBlock.Ramp(duration, start, end, cadence, events, mode);
            }
        }

        private static WorkoutBlock ParseSteadyState(XElement element, ParseContext context)
        {
            double duration = RequireDuration(element);
            PowerTarget power = RequirePower(element, "Power", context);
            CadenceTarget? cadence = ReadCadence(element, "Cadence", true);
            WorkoutControlMode mode = ReadMode(element, WorkoutControlMode.Erg);
            return WorkoutBlock.SteadyState(duration, power, cadence, ReadTextEvents(element, duration, context), mode);
        }

        private static WorkoutBlock ParseIntervals(XElement element, ParseContext context)
        {
            double repeatValue = RequireNumber(element, "Repeat");
            if (repeatValue != Math.Floor(repeatValue) || repeatValue < 1.0 || repeatValue > WorkoutBlock.MaxRepeat)
            {
                throw Fail(element, "Repeat must be a whole number from 1 to " + WorkoutBlock.MaxRepeat + ", not '" + Attribute(element, "Repeat") + "'");
            }

            double on = RequireNumber(element, "OnDuration");
            double off = RequireNumber(element, "OffDuration");
            if (!(on > 0.0))
            {
                throw Fail(element, "OnDuration must be more than 0 s, not '" + Attribute(element, "OnDuration") + "'");
            }

            if (off < 0.0)
            {
                throw Fail(element, "OffDuration must be 0 s or more, not '" + Attribute(element, "OffDuration") + "'");
            }

            PowerTarget onPower = RequirePower(element, "OnPower", context);
            PowerTarget offPower = RequirePower(element, "OffPower", context);
            CadenceTarget? onCadence = ReadCadence(element, "Cadence", true);
            CadenceTarget? offCadence = ReadCadence(element, "CadenceResting", false);
            WorkoutControlMode mode = ReadMode(element, WorkoutControlMode.Erg);
            int repeat = (int)repeatValue;
            double total = repeat * (on + off);
            if (total > WorkoutBlock.MaxDurationS)
            {
                throw Fail(element, "the block would last " + total.ToString("0", CultureInfo.InvariantCulture) + " s, more than 24 hours");
            }

            return WorkoutBlock.IntervalsT(repeat, on, onPower, off, offPower, onCadence, offCadence, ReadTextEvents(element, total, context), mode);
        }

        private static WorkoutBlock ParseFreeRide(XElement element, ParseContext context)
        {
            double duration = RequireDuration(element);
            RejectErg(element);
            return WorkoutBlock.FreeRide(duration, ReadCadence(element, "Cadence", true), ReadTextEvents(element, duration, context));
        }

        private static WorkoutBlock ParseMaxEffort(XElement element, ParseContext context)
        {
            double duration = RequireDuration(element);
            RejectErg(element);
            return WorkoutBlock.MaxEffort(duration, ReadTextEvents(element, duration, context));
        }

        // ---- attributes ----------------------------------------------------------------------------------------------

        private static double RequireDuration(XElement element)
        {
            double duration = RequireNumber(element, "Duration");
            if (!(duration > 0.0) || duration > WorkoutBlock.MaxDurationS)
            {
                throw Fail(element, "Duration must be more than 0 s and at most 24 hours, not '" + Attribute(element, "Duration") + "'");
            }

            return duration;
        }

        private static PowerTarget RequirePower(XElement element, string attribute, ParseContext context)
        {
            double fraction = RequireNumber(element, attribute);
            if (fraction < 0.0 || fraction > 10.0)
            {
                throw Fail(element, attribute + " is a fraction of FTP between 0 and 10, not '" + Attribute(element, attribute) + "'");
            }

            if (!context.FixedFtpW.HasValue)
            {
                return PowerTarget.Fraction(fraction);
            }

            double watts = Math.Round(fraction * context.FixedFtpW.Value, 6);
            if (watts > MaxFixedPowerW)
            {
                throw Fail(element, attribute + " asks for " + watts.ToString("0.##", CultureInfo.InvariantCulture) + " W with the fixed FTP, more than the " + MaxFixedPowerW + " W limit");
            }

            return PowerTarget.Absolute(watts);
        }

        private static double RequireNumber(XElement element, string attribute)
        {
            string? text = Attribute(element, attribute);
            if (text == null)
            {
                throw Fail(element, "the attribute " + attribute + " is missing");
            }

            if (!TryNumber(text, out double value))
            {
                throw Fail(element, attribute + " is not a number ('" + text + "')");
            }

            return value;
        }

        /// <summary>The cadence target: <c>Cadence</c> alone, or <c>CadenceLow</c> and <c>CadenceHigh</c> as a range. 0 or absent means none.</summary>
        private static CadenceTarget? ReadCadence(XElement element, string attribute, bool allowRange)
        {
            if (allowRange)
            {
                string? low = Attribute(element, "CadenceLow");
                string? high = Attribute(element, "CadenceHigh");
                if (low != null && high != null)
                {
                    int lowRpm = CadenceValue(element, "CadenceLow", low);
                    int highRpm = CadenceValue(element, "CadenceHigh", high);
                    if (lowRpm > 0 && highRpm > 0)
                    {
                        if (lowRpm > highRpm)
                        {
                            throw Fail(element, "CadenceLow (" + lowRpm + ") is above CadenceHigh (" + highRpm + ")");
                        }

                        return CadenceTarget.Range(lowRpm, highRpm);
                    }
                }
            }

            string? text = Attribute(element, attribute);
            if (text == null)
            {
                return null;
            }

            int rpm = CadenceValue(element, attribute, text);
            return rpm > 0 ? CadenceTarget.Exact(rpm) : (CadenceTarget?)null;
        }

        private static int CadenceValue(XElement element, string attribute, string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return 0;
            }

            if (!TryNumber(text, out double value) || value < 0.0 || value > CadenceTarget.MaxRpm)
            {
                throw Fail(element, attribute + " must be a cadence from 0 to " + CadenceTarget.MaxRpm + " rpm, not '" + text + "'");
            }

            return (int)Math.Round(value);
        }

        private static WorkoutControlMode ReadMode(XElement element, WorkoutControlMode fallback)
        {
            string? text = Attribute(element, "zsim_mode");
            if (text == null)
            {
                return fallback;
            }

            switch (text.Trim().ToLowerInvariant())
            {
                case "erg":
                    return WorkoutControlMode.Erg;
                case "sim":
                    return WorkoutControlMode.Sim;
                default:
                    throw Fail(element, "zsim_mode must be 'erg' or 'sim', not '" + text + "'");
            }
        }

        private static void RejectErg(XElement element)
        {
            string? text = Attribute(element, "zsim_mode");
            if (text != null && string.Equals(text.Trim(), "erg", StringComparison.OrdinalIgnoreCase))
            {
                throw Fail(element, "a " + element.Name.LocalName + " has no target power, so it cannot run in ERG mode");
            }
        }

        private static List<WorkoutTextEvent> ReadTextEvents(XElement block, double blockDurationS, ParseContext context)
        {
            List<string> warnings = context.Warnings;
            var events = new List<WorkoutTextEvent>();
            foreach (XElement element in block.Elements().Where(e => Is(e, "textevent")))
            {
                string? message = Attribute(element, "message");
                if (string.IsNullOrWhiteSpace(message))
                {
                    warnings.Add("The textevent " + Where(element) + " has no message and was ignored.");
                    continue;
                }

                double offset = 0.0;
                string? offsetText = Attribute(element, "timeoffset");
                if (offsetText == null && Attribute(element, "distoffset") != null)
                {
                    warnings.Add("The textevent " + Where(element) + " is placed by distance (distoffset), which workouts do not support, and was ignored.");
                    continue;
                }

                if (offsetText != null && (!TryNumber(offsetText, out offset) || offset < 0.0))
                {
                    throw Fail(element, "timeoffset must be a number of seconds, 0 or more, not '" + offsetText + "'");
                }

                double display = WorkoutTextEvent.DefaultDisplayS;
                string? displayText = Attribute(element, "duration");
                if (displayText != null && (!TryNumber(displayText, out display) || !(display > 0.0)))
                {
                    throw Fail(element, "duration must be a positive number of seconds, not '" + displayText + "'");
                }

                if (offset > blockDurationS)
                {
                    warnings.Add("The textevent " + Where(element) + " is at " + offset.ToString("0.##", CultureInfo.InvariantCulture)
                        + " s, after the end of its " + block.Name.LocalName + " block (" + blockDurationS.ToString("0.##", CultureInfo.InvariantCulture) + " s), and was ignored.");
                    continue;
                }

                events.Add(new WorkoutTextEvent(offset, message!.Trim(), display));
            }

            return events;
        }

        // ---- plumbing ------------------------------------------------------------------------------------------------

        private static XDocument Load(string zwoXml)
        {
            try
            {
                var settings = new XmlReaderSettings
                {
                    DtdProcessing = DtdProcessing.Prohibit,
                    XmlResolver = null,
                    IgnoreComments = true,
                    IgnoreProcessingInstructions = true,
                };
                using (var text = new StringReader(zwoXml))
                using (XmlReader reader = XmlReader.Create(text, settings))
                {
                    return XDocument.Load(reader, LoadOptions.SetLineInfo);
                }
            }
            catch (XmlException ex)
            {
                throw new WorkoutFormatException("The workout file is not well-formed XML: " + ex.Message, ex);
            }
        }

        private static bool Is(XElement element, string localName)
        {
            return string.Equals(element.Name.LocalName, localName, StringComparison.OrdinalIgnoreCase);
        }

        private static string? Attribute(XElement element, string name)
        {
            foreach (XAttribute attribute in element.Attributes())
            {
                if (string.Equals(attribute.Name.LocalName, name, StringComparison.OrdinalIgnoreCase))
                {
                    return attribute.Value;
                }
            }

            return null;
        }

        private static string? ChildText(XElement parent, string localName)
        {
            XElement? child = parent.Elements().FirstOrDefault(e => Is(e, localName));
            return child?.Value.Trim();
        }

        private static bool TryNumber(string text, out double value)
        {
            return double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                && !double.IsNaN(value)
                && !double.IsInfinity(value);
        }

        private static string Where(XElement element)
        {
            var info = (IXmlLineInfo)element;
            return info.HasLineInfo() ? "at line " + info.LineNumber.ToString(CultureInfo.InvariantCulture) : "(position unknown)";
        }

        private static WorkoutFormatException Fail(XElement element, string problem)
        {
            return new WorkoutFormatException("<" + element.Name.LocalName + "> " + Where(element) + ": " + problem + ".");
        }

        /// <summary>What the block parsers share: the warning list and the fixed FTP of a fixed-power workout, if the file has one.</summary>
        private sealed class ParseContext
        {
            public ParseContext(List<string> warnings, double? fixedFtpW)
            {
                Warnings = warnings;
                FixedFtpW = fixedFtpW;
            }

            public List<string> Warnings { get; }

            public double? FixedFtpW { get; }
        }

        /// <summary>A workout id from a name: lower case letters and digits, other runs replaced by one hyphen.</summary>
        private static string Slug(string name)
        {
            var text = new StringBuilder(name.Length);
            bool pendingSeparator = false;
            foreach (char c in name)
            {
                if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))
                {
                    if (pendingSeparator && text.Length > 0)
                    {
                        text.Append('-');
                    }

                    text.Append(char.ToLowerInvariant(c));
                    pendingSeparator = false;
                }
                else
                {
                    pendingSeparator = true;
                }
            }

            return text.Length == 0 ? "workout" : text.ToString();
        }
    }
}
