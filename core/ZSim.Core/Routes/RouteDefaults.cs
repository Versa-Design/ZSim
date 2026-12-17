#nullable enable
using System;
using System.Globalization;

namespace ZSim.Core.Routes
{
    /// <summary>Default time of day and weather a ride on the route starts with (route.json <c>defaults</c>).</summary>
    public sealed class RouteDefaults
    {
        /// <summary>Used when route.json has no <c>defaults</c>: noon, clear sky.</summary>
        public static readonly RouteDefaults Standard = new RouteDefaults(12 * 60, "clear");

        public RouteDefaults(int timeOfDayMinutes, string weather)
        {
            TimeOfDayMinutes = timeOfDayMinutes;
            Weather = weather ?? throw new ArgumentNullException(nameof(weather));
        }

        /// <summary>Local time of day as minutes after midnight (0 to 1439 for a valid route).</summary>
        public int TimeOfDayMinutes { get; }

        /// <summary>Weather preset id understood by the world's weather system (for example "clear").</summary>
        public string Weather { get; }

        /// <summary>The time of day as <c>HH:mm</c>, the form route.json uses.</summary>
        public string TimeOfDayText
        {
            get
            {
                return string.Format(
                    CultureInfo.InvariantCulture,
                    "{0:00}:{1:00}",
                    TimeOfDayMinutes / 60,
                    TimeOfDayMinutes % 60);
            }
        }

        /// <summary>Parses <c>HH:mm</c> (00:00 to 23:59); false for anything else.</summary>
        public static bool TryParseTimeOfDay(string? text, out int minutes)
        {
            minutes = 0;
            if (text == null)
            {
                return false;
            }

            string[] parts = text.Trim().Split(':');
            if (parts.Length != 2
                || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int hours)
                || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int mins)
                || hours > 23
                || mins > 59)
            {
                return false;
            }

            minutes = (hours * 60) + mins;
            return true;
        }
    }
}
