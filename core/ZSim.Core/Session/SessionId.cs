#nullable enable
using System;

namespace ZSim.Core.Session
{
    /// <summary>Identity of a shared session (one ride that several devices join).</summary>
    public readonly struct SessionId : IEquatable<SessionId>
    {
        private readonly string? _value;

        public SessionId(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                throw new ArgumentException("A session id cannot be empty.", nameof(value));
            }

            _value = value;
        }

        public string Value
        {
            get { return _value ?? string.Empty; }
        }

        public static bool operator ==(SessionId left, SessionId right)
        {
            return left.Equals(right);
        }

        public static bool operator !=(SessionId left, SessionId right)
        {
            return !left.Equals(right);
        }

        public bool Equals(SessionId other)
        {
            return string.Equals(Value, other.Value, StringComparison.Ordinal);
        }

        public override bool Equals(object? obj)
        {
            return obj is SessionId other && Equals(other);
        }

        public override int GetHashCode()
        {
            return StringComparer.Ordinal.GetHashCode(Value);
        }

        public override string ToString()
        {
            return Value;
        }
    }
}
