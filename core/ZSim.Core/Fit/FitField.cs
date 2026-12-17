#nullable enable
using System;
using System.Text;

namespace ZSim.Core.Fit
{
    /// <summary>
    /// One decoded field of a message: its number, base type and raw bytes. Values are not scaled; use
    /// <see cref="FitScaling"/> for the Profile's scales. A field whose elements all hold the base type's invalid pattern
    /// is "not present" (<see cref="IsValid"/> is false).
    /// </summary>
    public sealed class FitField
    {
        private readonly byte[] raw;
        private readonly bool bigEndian;

        internal FitField(
            int number,
            FitBaseType baseType,
            byte[] raw,
            bool bigEndian,
            bool isDeveloper,
            int developerDataIndex,
            string? name,
            string? units)
        {
            Number = number;
            BaseType = baseType;
            this.raw = raw;
            this.bigEndian = bigEndian;
            IsDeveloper = isDeveloper;
            DeveloperDataIndex = developerDataIndex;
            Name = name;
            Units = units;
        }

        /// <summary>The field definition number (a developer field's own number for a developer field).</summary>
        public int Number { get; }

        public FitBaseType BaseType { get; }

        public bool IsDeveloper { get; }

        /// <summary>For a developer field, the developer data index it belongs to; otherwise 0.</summary>
        public int DeveloperDataIndex { get; }

        /// <summary>For a developer field, the name from its <c>field_description</c> message, when one was seen; otherwise null.</summary>
        public string? Name { get; }

        /// <summary>For a developer field, the units from its <c>field_description</c> message, when one was seen; otherwise null.</summary>
        public string? Units { get; }

        /// <summary>Size of the field in bytes, as declared by the definition.</summary>
        public int Size
        {
            get { return raw.Length; }
        }

        /// <summary>Number of elements (an array has more than one; a string counts its bytes).</summary>
        public int Count
        {
            get { return raw.Length / FitBaseTypes.SizeOf(BaseType); }
        }

        /// <summary>True when at least one element is not the base type's invalid pattern.</summary>
        public bool IsValid
        {
            get
            {
                ulong invalid = FitBaseTypes.InvalidPattern(BaseType);
                for (int i = 0; i < Count; i++)
                {
                    if (ReadElement(i) != invalid)
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        /// <summary>An unsigned integer element (also valid for enum, byte and the "z" types).</summary>
        public ulong GetUInt64(int index = 0)
        {
            RequireInteger();
            return ReadElement(index);
        }

        /// <summary>A signed or unsigned integer element, sign-extended for the signed types (a uint64 above long.MaxValue wraps).</summary>
        public long GetInt64(int index = 0)
        {
            RequireInteger();
            ulong value = ReadElement(index);
            switch (BaseType)
            {
                case FitBaseType.SInt8:
                    return unchecked((sbyte)value);
                case FitBaseType.SInt16:
                    return unchecked((short)value);
                case FitBaseType.SInt32:
                    return unchecked((int)value);
                default:
                    return unchecked((long)value);
            }
        }

        /// <summary>Any numeric element as a double (integers are converted, floats are read as is).</summary>
        public double GetDouble(int index = 0)
        {
            if (BaseType == FitBaseType.Float32)
            {
                return BitConverter.Int32BitsToSingle(unchecked((int)(uint)ReadElement(index)));
            }

            if (BaseType == FitBaseType.Float64)
            {
                return BitConverter.Int64BitsToDouble(unchecked((long)ReadElement(index)));
            }

            if (BaseType == FitBaseType.String)
            {
                throw new InvalidOperationException("A string field has no numeric value.");
            }

            return FitBaseTypes.IsSigned(BaseType) ? (double)GetInt64(index) : (double)GetUInt64(index);
        }

        /// <summary>The UTF-8 string up to the first NUL; empty when the field is not a string.</summary>
        public string GetString()
        {
            int length = 0;
            while (length < raw.Length && raw[length] != 0)
            {
                length++;
            }

            return Encoding.UTF8.GetString(raw, 0, length);
        }

        /// <summary>A copy of the raw bytes of the field, in the order they appear in the file.</summary>
        public byte[] GetBytes()
        {
            return (byte[])raw.Clone();
        }

        private void RequireInteger()
        {
            if (BaseType == FitBaseType.String || FitBaseTypes.IsFloat(BaseType))
            {
                throw new InvalidOperationException("The field is not an integer field (" + BaseType + ").");
            }
        }

        private ulong ReadElement(int index)
        {
            int size = FitBaseTypes.SizeOf(BaseType);
            int offset = index * size;
            if (index < 0 || offset + size > raw.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            ulong value = 0;
            if (bigEndian)
            {
                for (int i = 0; i < size; i++)
                {
                    value = (value << 8) | raw[offset + i];
                }
            }
            else
            {
                for (int i = size - 1; i >= 0; i--)
                {
                    value = (value << 8) | raw[offset + i];
                }
            }

            return value;
        }
    }
}
