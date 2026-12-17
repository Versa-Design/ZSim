#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Newtonsoft.Json;

namespace ZSim.Core.Routes
{
    /// <summary>
    /// Reads and writes <c>route.json</c>. The reader streams the document with
    /// <see cref="JsonTextReader"/> instead of binding it to classes by reflection, so it is cheap on a phone, safe
    /// under IL2CPP stripping and tolerant of unknown properties (a newer file still loads). The writer produces the
    /// same text for the same route: fixed property order, invariant culture, LF line ends, one sample per line.
    /// </summary>
    /// <remarks>
    /// Required: <c>id</c> and <c>samples</c>, and in each sample <c>s</c>, <c>x</c>, <c>y</c>, <c>z</c> and <c>grade</c>.
    /// Optional with defaults: <c>name</c> (the id), <c>world</c> (empty), <c>version</c> (1), <c>direction</c> (forward),
    /// <c>lengthM</c> and <c>ascentM</c> (derived from the samples), sample <c>surface</c> (asphalt), <c>width</c> (6),
    /// <c>bank</c> (0) and <c>laneCount</c> (2), and the arrays <c>segments</c>, <c>junctions</c>, <c>spawns</c>,
    /// <c>cameras</c> and the <c>defaults</c> object. Grade is in percent. A route.json that follows docs/route-format.md
    /// literally therefore loads.
    /// </remarks>
    public static class RouteJson
    {
        private const double DefaultWidthM = 6.0;
        private const int DefaultLaneCount = 2;

        /// <summary>
        /// Parses route.json text. With <paramref name="validate"/> (the default) the route must also pass
        /// <see cref="RouteValidator"/> without errors. Throws <see cref="RouteFormatException"/> otherwise.
        /// </summary>
        public static RouteTrack Parse(string json, bool validate = true)
        {
            if (json == null)
            {
                throw new ArgumentNullException(nameof(json));
            }

            RouteTrack route;
            try
            {
                route = ReadRoute(json);
            }
            catch (JsonReaderException ex)
            {
                throw new RouteFormatException("route.json is not valid JSON: " + ex.Message, ex);
            }

            if (validate)
            {
                RouteValidationResult result = RouteValidator.Validate(route);
                if (!result.IsValid)
                {
                    throw new RouteFormatException("route.json failed validation: " + result.DescribeErrors());
                }
            }

            return route;
        }

        public static RouteTrack LoadFile(string path, bool validate = true)
        {
            return Parse(File.ReadAllText(path, Encoding.UTF8), validate);
        }

        /// <summary>Writes the route as route.json text.</summary>
        public static string ToJson(RouteTrack route)
        {
            if (route == null)
            {
                throw new ArgumentNullException(nameof(route));
            }

            var text = new StringBuilder((route.SampleCount * 110) + 1024);
            using (var stringWriter = new StringWriter(text, CultureInfo.InvariantCulture))
            {
                stringWriter.NewLine = "\n";
                using (var writer = new JsonTextWriter(stringWriter))
                {
                    writer.Formatting = Formatting.Indented;
                    writer.Indentation = 2;
                    writer.IndentChar = ' ';
                    WriteRoute(writer, route);
                }
            }

            text.Append('\n');
            return text.ToString();
        }

        /// <summary>Saves the route as UTF-8 route.json (no byte order mark).</summary>
        public static void SaveFile(RouteTrack route, string path)
        {
            File.WriteAllText(path, ToJson(route), new UTF8Encoding(false));
        }

        // ---- writing -------------------------------------------------------------------------------------------------

        private static void WriteRoute(JsonTextWriter writer, RouteTrack route)
        {
            writer.WriteStartObject();
            writer.WritePropertyName("id");
            writer.WriteValue(route.Id);
            writer.WritePropertyName("name");
            writer.WriteValue(route.Name);
            writer.WritePropertyName("world");
            writer.WriteValue(route.World);
            writer.WritePropertyName("version");
            writer.WriteValue(route.Version);
            writer.WritePropertyName("direction");
            writer.WriteValue(RouteDirectionIds.ToId(route.Direction));
            writer.WritePropertyName("lengthM");
            writer.WriteValue(route.LengthM);
            writer.WritePropertyName("ascentM");
            writer.WriteValue(route.AscentM);

            writer.WritePropertyName("samples");
            writer.WriteStartArray();
            for (int i = 0; i < route.SampleCount; i++)
            {
                WriteSample(writer, route.GetSample(i));
            }

            writer.WriteEndArray();

            writer.WritePropertyName("segments");
            writer.WriteStartArray();
            foreach (RouteSegment segment in route.Segments)
            {
                WriteInline(writer, w =>
                {
                    w.WritePropertyName("id");
                    w.WriteValue(segment.Id);
                    w.WritePropertyName("type");
                    w.WriteValue(SegmentTypeIds.ToId(segment.Type));
                    w.WritePropertyName("startS");
                    w.WriteValue(segment.StartS);
                    w.WritePropertyName("endS");
                    w.WriteValue(segment.EndS);
                    w.WritePropertyName("name");
                    w.WriteValue(segment.Name);
                });
            }

            writer.WriteEndArray();

            writer.WritePropertyName("junctions");
            writer.WriteStartArray();
            foreach (RouteJunction junction in route.Junctions)
            {
                WriteInline(writer, w =>
                {
                    w.WritePropertyName("s");
                    w.WriteValue(junction.S);
                    w.WritePropertyName("branches");
                    w.WriteStartArray();
                    foreach (RouteBranch branch in junction.Branches)
                    {
                        w.WriteStartObject();
                        w.WritePropertyName("route");
                        w.WriteValue(branch.Route);
                        w.WritePropertyName("lane");
                        w.WriteValue(branch.Lane);
                        if (branch.ToS != 0.0)
                        {
                            w.WritePropertyName("toS");
                            w.WriteValue(branch.ToS);
                        }

                        string? turn = RouteTurnIds.ToId(branch.Turn);
                        if (turn != null)
                        {
                            w.WritePropertyName("turn");
                            w.WriteValue(turn);
                        }

                        if (branch.Label != null)
                        {
                            w.WritePropertyName("label");
                            w.WriteValue(branch.Label);
                        }

                        w.WriteEndObject();
                    }

                    w.WriteEndArray();
                    w.WritePropertyName("default");
                    w.WriteValue(junction.Default);
                    string? continueTurn = RouteTurnIds.ToId(junction.ContinueTurn);
                    if (continueTurn != null)
                    {
                        w.WritePropertyName("continueTurn");
                        w.WriteValue(continueTurn);
                    }

                    if (junction.ContinueLabel != null)
                    {
                        w.WritePropertyName("continueLabel");
                        w.WriteValue(junction.ContinueLabel);
                    }
                });
            }

            writer.WriteEndArray();

            writer.WritePropertyName("spawns");
            writer.WriteStartArray();
            writer.Formatting = Formatting.None;
            foreach (double spawn in route.Spawns)
            {
                writer.WriteValue(spawn);
            }

            writer.WriteEndArray();
            writer.Formatting = Formatting.Indented;

            writer.WritePropertyName("cameras");
            writer.WriteStartArray();
            foreach (RouteCamera camera in route.Cameras)
            {
                WriteInline(writer, w =>
                {
                    w.WritePropertyName("s");
                    w.WriteValue(camera.S);
                    w.WritePropertyName("type");
                    w.WriteValue(camera.Type);
                    w.WritePropertyName("pos");
                    w.WriteStartArray();
                    w.WriteValue(camera.X);
                    w.WriteValue(camera.Y);
                    w.WriteValue(camera.Z);
                    w.WriteEndArray();
                });
            }

            writer.WriteEndArray();

            writer.WritePropertyName("defaults");
            WriteInline(writer, w =>
            {
                w.WritePropertyName("timeOfDay");
                w.WriteValue(route.Defaults.TimeOfDayText);
                w.WritePropertyName("weather");
                w.WriteValue(route.Defaults.Weather);
            });

            writer.WriteEndObject();
        }

        private static void WriteSample(JsonTextWriter writer, RouteSample sample)
        {
            writer.WriteStartObject();
            writer.Formatting = Formatting.None;
            writer.WritePropertyName("s");
            writer.WriteValue(sample.S);
            writer.WritePropertyName("x");
            writer.WriteValue(sample.X);
            writer.WritePropertyName("y");
            writer.WriteValue(sample.Y);
            writer.WritePropertyName("z");
            writer.WriteValue(sample.Z);
            writer.WritePropertyName("grade");
            writer.WriteValue(sample.GradePercent);
            writer.WritePropertyName("surface");
            writer.WriteValue(RouteSurfaceIds.ToId(sample.Surface));
            writer.WritePropertyName("width");
            writer.WriteValue(sample.WidthM);
            writer.WritePropertyName("bank");
            writer.WriteValue(sample.BankDeg);
            writer.WritePropertyName("laneCount");
            writer.WriteValue(sample.LaneCount);
            writer.WriteEndObject();
            writer.Formatting = Formatting.Indented;
        }

        /// <summary>Writes one object on a single line: the start brace honours the indentation, the content does not.</summary>
        private static void WriteInline(JsonTextWriter writer, Action<JsonTextWriter> content)
        {
            writer.WriteStartObject();
            writer.Formatting = Formatting.None;
            content(writer);
            writer.WriteEndObject();
            writer.Formatting = Formatting.Indented;
        }

        // ---- reading -------------------------------------------------------------------------------------------------

        private static RouteTrack ReadRoute(string json)
        {
            using var stringReader = new StringReader(json);
            using var reader = new JsonTextReader(stringReader)
            {
                DateParseHandling = DateParseHandling.None,
                FloatParseHandling = FloatParseHandling.Double,
            };

            if (Next(reader) != JsonToken.StartObject)
            {
                throw Fail(reader, "the document must be a JSON object");
            }

            string? id = null;
            string? name = null;
            string? world = null;
            int version = 1;
            RouteDirection direction = RouteDirection.Forward;
            double? lengthM = null;
            double? ascentM = null;
            List<RouteSample>? samples = null;
            var segments = new List<RouteSegment>();
            var junctions = new List<RouteJunction>();
            var spawns = new List<double>();
            var cameras = new List<RouteCamera>();
            RouteDefaults? defaults = null;

            while (Next(reader) == JsonToken.PropertyName)
            {
                switch ((string)reader.Value!)
                {
                    case "id":
                        id = ReadString(reader);
                        break;
                    case "name":
                        name = ReadString(reader);
                        break;
                    case "world":
                        world = ReadString(reader);
                        break;
                    case "version":
                        version = ReadInt(reader);
                        break;
                    case "direction":
                        direction = ReadDirection(reader);
                        break;
                    case "lengthM":
                        lengthM = ReadNumber(reader);
                        break;
                    case "ascentM":
                        ascentM = ReadNumber(reader);
                        break;
                    case "samples":
                        samples = ReadSamples(reader);
                        break;
                    case "segments":
                        ReadSegments(reader, segments);
                        break;
                    case "junctions":
                        ReadJunctions(reader, junctions);
                        break;
                    case "spawns":
                        ReadSpawns(reader, spawns);
                        break;
                    case "cameras":
                        ReadCameras(reader, cameras);
                        break;
                    case "defaults":
                        defaults = ReadDefaults(reader);
                        break;
                    default:
                        reader.Skip();
                        break;
                }
            }

            if (reader.TokenType != JsonToken.EndObject)
            {
                throw Fail(reader, "expected a property name or the end of the object");
            }

            if (reader.Read())
            {
                throw Fail(reader, "unexpected content after the route object");
            }

            if (id == null)
            {
                throw new RouteFormatException("route.json: the required property 'id' is missing.");
            }

            if (samples == null)
            {
                throw new RouteFormatException("route.json: the required property 'samples' is missing.");
            }

            if (samples.Count < 2)
            {
                throw new RouteFormatException("route.json: 'samples' needs at least two entries, not " + samples.Count + ".");
            }

            return new RouteTrack(
                id,
                name ?? id,
                world ?? string.Empty,
                version,
                direction,
                samples,
                lengthM,
                ascentM,
                segments,
                junctions,
                spawns,
                cameras,
                defaults);
        }

        private static List<RouteSample> ReadSamples(JsonTextReader reader)
        {
            ExpectStartArray(reader);
            var samples = new List<RouteSample>();
            while (Next(reader) != JsonToken.EndArray)
            {
                if (reader.TokenType != JsonToken.StartObject)
                {
                    throw Fail(reader, "each sample must be an object");
                }

                samples.Add(ReadSample(reader));
            }

            return samples;
        }

        private static RouteSample ReadSample(JsonTextReader reader)
        {
            double s = 0.0;
            double x = 0.0;
            double y = 0.0;
            double z = 0.0;
            double grade = 0.0;
            double width = DefaultWidthM;
            double bank = 0.0;
            int laneCount = DefaultLaneCount;
            RouteSurface surface = RouteSurface.Asphalt;
            bool hasS = false;
            bool hasX = false;
            bool hasY = false;
            bool hasZ = false;
            bool hasGrade = false;
            while (Next(reader) == JsonToken.PropertyName)
            {
                switch ((string)reader.Value!)
                {
                    case "s":
                        s = ReadNumber(reader);
                        hasS = true;
                        break;
                    case "x":
                        x = ReadNumber(reader);
                        hasX = true;
                        break;
                    case "y":
                        y = ReadNumber(reader);
                        hasY = true;
                        break;
                    case "z":
                        z = ReadNumber(reader);
                        hasZ = true;
                        break;
                    case "grade":
                        grade = ReadNumber(reader);
                        hasGrade = true;
                        break;
                    case "surface":
                        string surfaceId = ReadString(reader);
                        if (!RouteSurfaceIds.TryParse(surfaceId, out surface))
                        {
                            throw Fail(reader, "unknown surface '" + surfaceId + "'");
                        }

                        break;
                    case "width":
                        width = ReadNumber(reader);
                        break;
                    case "bank":
                        bank = ReadNumber(reader);
                        break;
                    case "laneCount":
                        laneCount = ReadInt(reader);
                        break;
                    default:
                        reader.Skip();
                        break;
                }
            }

            ExpectEndObject(reader);
            if (!(hasS && hasX && hasY && hasZ && hasGrade))
            {
                throw Fail(reader, "a sample needs s, x, y, z and grade");
            }

            return new RouteSample(s, x, y, z, grade, surface, width, bank, laneCount);
        }

        private static void ReadSegments(JsonTextReader reader, List<RouteSegment> segments)
        {
            ExpectStartArray(reader);
            while (Next(reader) != JsonToken.EndArray)
            {
                if (reader.TokenType != JsonToken.StartObject)
                {
                    throw Fail(reader, "each segment must be an object");
                }

                string? id = null;
                string? name = null;
                SegmentType type = SegmentType.Sprint;
                bool hasType = false;
                double startS = 0.0;
                double endS = 0.0;
                bool hasStart = false;
                bool hasEnd = false;
                while (Next(reader) == JsonToken.PropertyName)
                {
                    switch ((string)reader.Value!)
                    {
                        case "id":
                            id = ReadString(reader);
                            break;
                        case "name":
                            name = ReadString(reader);
                            break;
                        case "type":
                            string typeId = ReadString(reader);
                            if (!SegmentTypeIds.TryParse(typeId, out type))
                            {
                                throw Fail(reader, "unknown segment type '" + typeId + "'");
                            }

                            hasType = true;
                            break;
                        case "startS":
                            startS = ReadNumber(reader);
                            hasStart = true;
                            break;
                        case "endS":
                            endS = ReadNumber(reader);
                            hasEnd = true;
                            break;
                        default:
                            reader.Skip();
                            break;
                    }
                }

                ExpectEndObject(reader);
                if (id == null || !hasType || !hasStart || !hasEnd)
                {
                    throw Fail(reader, "a segment needs id, type, startS and endS");
                }

                segments.Add(new RouteSegment(id, type, startS, endS, name ?? id));
            }
        }

        private static void ReadJunctions(JsonTextReader reader, List<RouteJunction> junctions)
        {
            ExpectStartArray(reader);
            while (Next(reader) != JsonToken.EndArray)
            {
                if (reader.TokenType != JsonToken.StartObject)
                {
                    throw Fail(reader, "each junction must be an object");
                }

                double s = 0.0;
                bool hasS = false;
                string defaultChoice = RouteJunction.ContinueId;
                var branches = new List<RouteBranch>();
                RouteTurn continueTurn = RouteTurn.None;
                string? continueLabel = null;
                while (Next(reader) == JsonToken.PropertyName)
                {
                    switch ((string)reader.Value!)
                    {
                        case "s":
                            s = ReadNumber(reader);
                            hasS = true;
                            break;
                        case "default":
                            defaultChoice = ReadString(reader);
                            break;
                        case "branches":
                            ReadBranches(reader, branches);
                            break;
                        case "continueTurn":
                            string turnId = ReadString(reader);
                            if (!RouteTurnIds.TryParse(turnId, out continueTurn))
                            {
                                throw Fail(reader, "unknown turn '" + turnId + "'");
                            }

                            break;
                        case "continueLabel":
                            continueLabel = ReadString(reader);
                            break;
                        default:
                            reader.Skip();
                            break;
                    }
                }

                ExpectEndObject(reader);
                if (!hasS)
                {
                    throw Fail(reader, "a junction needs s");
                }

                junctions.Add(new RouteJunction(s, branches, defaultChoice, continueTurn, continueLabel));
            }
        }

        private static void ReadBranches(JsonTextReader reader, List<RouteBranch> branches)
        {
            ExpectStartArray(reader);
            while (Next(reader) != JsonToken.EndArray)
            {
                if (reader.TokenType != JsonToken.StartObject)
                {
                    throw Fail(reader, "each branch must be an object");
                }

                string? route = null;
                int lane = 0;
                double toS = 0.0;
                RouteTurn turn = RouteTurn.None;
                string? label = null;
                while (Next(reader) == JsonToken.PropertyName)
                {
                    switch ((string)reader.Value!)
                    {
                        case "route":
                            route = ReadString(reader);
                            break;
                        case "lane":
                            lane = ReadInt(reader);
                            break;
                        case "toS":
                            toS = ReadNumber(reader);
                            break;
                        case "turn":
                            string turnId = ReadString(reader);
                            if (!RouteTurnIds.TryParse(turnId, out turn))
                            {
                                throw Fail(reader, "unknown turn '" + turnId + "'");
                            }

                            break;
                        case "label":
                            label = ReadString(reader);
                            break;
                        default:
                            reader.Skip();
                            break;
                    }
                }

                ExpectEndObject(reader);
                if (route == null)
                {
                    throw Fail(reader, "a branch needs route");
                }

                branches.Add(new RouteBranch(route, lane, toS, turn, label));
            }
        }

        private static void ReadSpawns(JsonTextReader reader, List<double> spawns)
        {
            ExpectStartArray(reader);
            while (Next(reader) != JsonToken.EndArray)
            {
                spawns.Add(NumberValue(reader));
            }
        }

        private static void ReadCameras(JsonTextReader reader, List<RouteCamera> cameras)
        {
            ExpectStartArray(reader);
            while (Next(reader) != JsonToken.EndArray)
            {
                if (reader.TokenType != JsonToken.StartObject)
                {
                    throw Fail(reader, "each camera must be an object");
                }

                double s = 0.0;
                bool hasS = false;
                string type = RouteCamera.LandmarkType;
                double[]? position = null;
                while (Next(reader) == JsonToken.PropertyName)
                {
                    switch ((string)reader.Value!)
                    {
                        case "s":
                            s = ReadNumber(reader);
                            hasS = true;
                            break;
                        case "type":
                            type = ReadString(reader);
                            break;
                        case "pos":
                            position = ReadVector3(reader);
                            break;
                        default:
                            reader.Skip();
                            break;
                    }
                }

                ExpectEndObject(reader);
                if (!hasS || position == null)
                {
                    throw Fail(reader, "a camera needs s and pos");
                }

                cameras.Add(new RouteCamera(s, type, position[0], position[1], position[2]));
            }
        }

        private static double[] ReadVector3(JsonTextReader reader)
        {
            ExpectStartArray(reader);
            var values = new List<double>(3);
            while (Next(reader) != JsonToken.EndArray)
            {
                values.Add(NumberValue(reader));
            }

            if (values.Count != 3)
            {
                throw Fail(reader, "a position needs exactly three numbers [x, y, z], found " + values.Count);
            }

            return values.ToArray();
        }

        private static RouteDefaults ReadDefaults(JsonTextReader reader)
        {
            if (Next(reader) != JsonToken.StartObject)
            {
                throw Fail(reader, "defaults must be an object");
            }

            int minutes = RouteDefaults.Standard.TimeOfDayMinutes;
            string weather = RouteDefaults.Standard.Weather;
            while (Next(reader) == JsonToken.PropertyName)
            {
                switch ((string)reader.Value!)
                {
                    case "timeOfDay":
                        string text = ReadString(reader);
                        if (!RouteDefaults.TryParseTimeOfDay(text, out minutes))
                        {
                            throw Fail(reader, "timeOfDay '" + text + "' is not HH:mm");
                        }

                        break;
                    case "weather":
                        weather = ReadString(reader);
                        break;
                    default:
                        reader.Skip();
                        break;
                }
            }

            ExpectEndObject(reader);
            return new RouteDefaults(minutes, weather);
        }

        private static RouteDirection ReadDirection(JsonTextReader reader)
        {
            string id = ReadString(reader);
            if (!RouteDirectionIds.TryParse(id, out RouteDirection direction))
            {
                throw Fail(reader, "unknown direction '" + id + "'");
            }

            return direction;
        }

        private static void ExpectStartArray(JsonTextReader reader)
        {
            if (Next(reader) != JsonToken.StartArray)
            {
                throw Fail(reader, "expected an array");
            }
        }

        /// <summary>
        /// Reads the next token. Inside the document, running out of text means it was cut off, which is reported as a JSON
        /// error instead of letting the loops see a stale token.
        /// </summary>
        private static JsonToken Next(JsonTextReader reader)
        {
            if (!reader.Read())
            {
                throw new RouteFormatException("route.json is not valid JSON: the text ends unexpectedly" + Location(reader) + ".");
            }

            return reader.TokenType;
        }

        /// <summary>After a property loop: the reader must stand on the closing brace, not on a comment or other stray token.</summary>
        private static void ExpectEndObject(JsonTextReader reader)
        {
            if (reader.TokenType != JsonToken.EndObject)
            {
                throw Fail(reader, "expected a property name or the end of the object");
            }
        }

        private static string ReadString(JsonTextReader reader)
        {
            if (Next(reader) != JsonToken.String)
            {
                throw Fail(reader, "expected a string");
            }

            return (string)reader.Value!;
        }

        private static double ReadNumber(JsonTextReader reader)
        {
            Next(reader);
            return NumberValue(reader);
        }

        private static double NumberValue(JsonTextReader reader)
        {
            if (reader.TokenType != JsonToken.Integer && reader.TokenType != JsonToken.Float)
            {
                throw Fail(reader, "expected a number");
            }

            return Convert.ToDouble(reader.Value, CultureInfo.InvariantCulture);
        }

        private static int ReadInt(JsonTextReader reader)
        {
            double value = ReadNumber(reader);
            if (value != Math.Floor(value) || value < int.MinValue || value > int.MaxValue)
            {
                throw Fail(reader, "expected an integer");
            }

            return (int)value;
        }

        private static RouteFormatException Fail(JsonTextReader reader, string message)
        {
            return new RouteFormatException("route.json: " + message + " at '" + reader.Path + "'" + Location(reader) + ".");
        }

        private static string Location(JsonTextReader reader)
        {
            return reader.HasLineInfo()
                ? " (line " + reader.LineNumber.ToString(CultureInfo.InvariantCulture) + ", position " + reader.LinePosition.ToString(CultureInfo.InvariantCulture) + ")"
                : string.Empty;
        }
    }
}
