#nullable enable
using System;
using System.Globalization;

namespace ZSim.Core.Protocol.Dis
{
    /// <summary>
    /// The Firmware Revision String of a ZBike, parsed: <c>"V1.39 - Aug 24 2026 - 14:17:32"</c> is version 1.39 built
    /// "Aug 24 2026 - 14:17:32". The firmware writes <c>FW_VERSION_STR " - " __DATE__ " - " __TIME__</c>
    /// (same code in the ZBike 2.0), so the day of a date before the 10th is space-padded
    /// (<c>"Oct  5 2026"</c>); the build text is kept as sent.
    /// </summary>
    public readonly struct FirmwareRevision : IEquatable<FirmwareRevision>, IComparable<FirmwareRevision>
    {
        private const int MaxDigits = 5;

        public FirmwareRevision(int major, int minor, string buildText)
        {
            if (major < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(major), major, "The major version cannot be negative.");
            }

            if (minor < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(minor), minor, "The minor version cannot be negative.");
            }

            Major = major;
            Minor = minor;
            BuildText = buildText ?? string.Empty;
        }

        public int Major { get; }

        /// <summary>The minor version as a plain integer: 39 in "V1.39" (the same number as the Zycle Version command's second octet).</summary>
        public int Minor { get; }

        /// <summary>Build date and time as sent after the version, without the separating hyphen; empty when absent.</summary>
        public string BuildText { get; }

        /// <summary>Parses a firmware revision string or throws <see cref="ProtocolFormatException"/>.</summary>
        public static FirmwareRevision Parse(string text)
        {
            if (!TryParse(text, out FirmwareRevision revision))
            {
                throw new ProtocolFormatException("Firmware Revision: '" + text + "' is not of the form V<major>.<minor>[ - <build>].");
            }

            return revision;
        }

        /// <summary>
        /// Parses <c>[V|v]major.minor</c>, optionally followed by whitespace or a hyphen and the build text. False for
        /// anything else (for example a three-part "1.2.3" of another vendor's trainer). Never throws.
        /// </summary>
        public static bool TryParse(string? text, out FirmwareRevision revision)
        {
            revision = default;
            if (text == null)
            {
                return false;
            }

            string trimmed = text.Trim().TrimEnd('\0').Trim();
            int position = 0;
            if (position < trimmed.Length && (trimmed[position] == 'V' || trimmed[position] == 'v'))
            {
                position++;
            }

            if (!TryReadNumber(trimmed, ref position, out int major))
            {
                return false;
            }

            if (position >= trimmed.Length || trimmed[position] != '.')
            {
                return false;
            }

            position++;
            if (!TryReadNumber(trimmed, ref position, out int minor))
            {
                return false;
            }

            string rest = trimmed.Substring(position);
            if (rest.Length > 0 && !char.IsWhiteSpace(rest[0]) && rest[0] != '-')
            {
                return false;
            }

            rest = rest.TrimStart();
            if (rest.StartsWith("-", StringComparison.Ordinal))
            {
                rest = rest.Substring(1).TrimStart();
            }

            revision = new FirmwareRevision(major, minor, rest);
            return true;
        }

        /// <summary>True when this version is <paramref name="major"/>.<paramref name="minor"/> or later.</summary>
        public bool IsAtLeast(int major, int minor)
        {
            return Major > major || (Major == major && Minor >= minor);
        }

        /// <summary>Orders by major, then minor; the build text does not take part.</summary>
        public int CompareTo(FirmwareRevision other)
        {
            int byMajor = Major.CompareTo(other.Major);
            return byMajor != 0 ? byMajor : Minor.CompareTo(other.Minor);
        }

        public bool Equals(FirmwareRevision other)
        {
            return Major == other.Major && Minor == other.Minor && string.Equals(BuildText, other.BuildText, StringComparison.Ordinal);
        }

        public override bool Equals(object? obj)
        {
            return obj is FirmwareRevision other && Equals(other);
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(Major, Minor, BuildText);
        }

        /// <summary>"1.39", the version alone.</summary>
        public override string ToString()
        {
            return Major.ToString(CultureInfo.InvariantCulture) + "." + Minor.ToString(CultureInfo.InvariantCulture);
        }

        private static bool TryReadNumber(string text, ref int position, out int value)
        {
            value = 0;
            int start = position;
            while (position < text.Length && text[position] >= '0' && text[position] <= '9')
            {
                if (position - start == MaxDigits)
                {
                    return false;
                }

                value = (value * 10) + (text[position] - '0');
                position++;
            }

            return position > start;
        }
    }
}
