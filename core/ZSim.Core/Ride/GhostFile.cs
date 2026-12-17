#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json.Linq;

namespace ZSim.Core.Ride
{
    /// <summary>
    /// A route best kept as a ghost: one small JSON file per rider, route
    /// and laps, written when the rider sets the route's best and read into a <see cref="GhostTrace"/> before a ride against
    /// it. Its own file, so deleting a ride from History never deletes the ghost. One point per second of riding:
    /// <c>{"version": 1, "routeId": "...", "laps": 1, "timeS": 763.4, "t": [...], "d": [...], "v": [...], "p": [...], "c": [...]}</c>
    /// (time s, distance m from the start, speed m/s, power W, cadence rpm; older files have no "c", and that
    /// ghost rolls without pedalling), and "shape": the shape version of the road it was ridden on
    /// (<see cref="RouteShapes"/>; absent in older files). <see cref="Parse"/> never throws: a damaged file is no ghost.
    /// </summary>
    public sealed class GhostFile
    {
        public const int Version = 1;

        public GhostFile(string routeId, int laps, double timeS, GhostTrace trace, string? shape = null)
        {
            RouteId = routeId ?? throw new ArgumentNullException(nameof(routeId));
            Laps = Math.Max(1, laps);
            TimeS = timeS;
            Trace = trace ?? throw new ArgumentNullException(nameof(trace));
            Shape = shape;
        }

        public string RouteId { get; }

        public int Laps { get; }

        /// <summary>The route time of the best this ghost rode, s.</summary>
        public double TimeS { get; }

        public GhostTrace Trace { get; }

        /// <summary>The shape version of the road the ghost was ridden on, or null (a file written before routes had shape versions).</summary>
        public string? Shape { get; }

        /// <summary>The same ghost with <paramref name="shape"/> as its road's shape version.</summary>
        public GhostFile WithShape(string? shape)
        {
            return new GhostFile(RouteId, Laps, TimeS, Trace, shape);
        }

        /// <summary>The file name of a route's ghost: "w1_vila_criterium-3.ghost.json" (anything but letters, digits, _ and - becomes _).</summary>
        public static string FileName(string routeId, int laps)
        {
            var name = new System.Text.StringBuilder(routeId.Length + 16);
            foreach (char c in routeId)
            {
                name.Append(char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_');
            }

            return name + "-" + Math.Max(1, laps).ToString(CultureInfo.InvariantCulture) + ".ghost.json";
        }

        /// <summary>The ghost of a recorded ride that set a route's best.</summary>
        public static GhostFile FromRecording(string routeId, int laps, double timeS, RideSummary.RideRecording recording)
        {
            return new GhostFile(routeId, laps, timeS, GhostTrace.FromRecording(recording, "pb", "PB"));
        }

        public string Write()
        {
            int n = Trace.Count;
            var t = new JArray();
            var d = new JArray();
            var v = new JArray();
            var p = new JArray();
            var c = new JArray();
            for (int i = 0; i < n; i++)
            {
                Trace.Point(i, out double time, out double distance, out double speed, out int power, out int cadence);
                t.Add(Math.Round(time, 2));
                d.Add(Math.Round(distance, 1));
                v.Add(Math.Round(speed, 2));
                p.Add(power);
                c.Add(cadence);
            }

            var root = new JObject
            {
                ["version"] = Version,
                ["routeId"] = RouteId,
                ["laps"] = Laps,
                ["timeS"] = Math.Round(TimeS, 2),
                ["shape"] = Shape,
                ["t"] = t,
                ["d"] = d,
                ["v"] = v,
                ["p"] = p,
                ["c"] = c,
            };
            return root.ToString(Newtonsoft.Json.Formatting.None) + "\n";
        }

        /// <summary>The ghost in <paramref name="json"/>, or null for a damaged, empty or newer file.</summary>
        public static GhostFile? Parse(string? json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return null;
            }

            try
            {
                if (!(JToken.Parse(json!) is JObject root) || root.Value<int?>("version") != Version)
                {
                    return null;
                }

                string? routeId = root.Value<string>("routeId");
                if (string.IsNullOrEmpty(routeId) || !(root["t"] is JArray t) || !(root["d"] is JArray d) || t.Count == 0 || d.Count != t.Count)
                {
                    return null;
                }

                var times = new List<double>(t.Count);
                var distances = new List<double>(t.Count);
                var speeds = new List<double>(t.Count);
                var powers = new List<int>(t.Count);
                var cadences = new List<int>(t.Count);
                JArray? v = root["v"] as JArray;
                JArray? p = root["p"] as JArray;
                JArray? c = root["c"] as JArray;
                for (int i = 0; i < t.Count; i++)
                {
                    times.Add(t[i].Value<double>());
                    distances.Add(d[i].Value<double>());
                    speeds.Add(v != null && i < v.Count ? v[i].Value<double>() : 0.0);
                    powers.Add(p != null && i < p.Count ? p[i].Value<int>() : 0);
                    cadences.Add(c != null && i < c.Count ? c[i].Value<int>() : 0);
                }

                var trace = new GhostTrace("pb", "PB", times, distances, speeds, powers, cadences);
                string? shape = root["shape"]?.Type == JTokenType.String ? root.Value<string>("shape") : null;
                return new GhostFile(routeId!, root.Value<int?>("laps") ?? 1, root.Value<double?>("timeS") ?? trace.DurationS, trace, shape);
            }
            catch (Exception exception) when (exception is Newtonsoft.Json.JsonException || exception is FormatException || exception is InvalidCastException
                || exception is ArgumentException || exception is OverflowException)
            {
                return null;
            }
        }
    }
}
