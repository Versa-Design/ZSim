#nullable enable
using System.Collections.Generic;

namespace ZSim.Core.Fit
{
    /// <summary>One decoded data message: its global message number, local type, native fields and developer fields.</summary>
    public sealed class FitMessage
    {
        internal FitMessage(int globalMessageNumber, int localMessageType, IReadOnlyList<FitField> fields, IReadOnlyList<FitField> developerFields)
        {
            GlobalMessageNumber = globalMessageNumber;
            LocalMessageType = localMessageType;
            Fields = fields;
            DeveloperFields = developerFields;
        }

        /// <summary>The global message number (<see cref="FitProfile.MesgNum"/>).</summary>
        public int GlobalMessageNumber { get; }

        /// <summary>The local message type (0-15) the message was written with.</summary>
        public int LocalMessageType { get; }

        public IReadOnlyList<FitField> Fields { get; }

        public IReadOnlyList<FitField> DeveloperFields { get; }

        /// <summary>The native field with the given definition number, or null when the message does not contain it.</summary>
        public FitField? GetField(int fieldNumber)
        {
            foreach (FitField field in Fields)
            {
                if (field.Number == fieldNumber)
                {
                    return field;
                }
            }

            return null;
        }

        /// <summary>The developer field with the given developer data index and field number, or null.</summary>
        public FitField? GetDeveloperField(int developerDataIndex, int fieldNumber)
        {
            foreach (FitField field in DeveloperFields)
            {
                if (field.DeveloperDataIndex == developerDataIndex && field.Number == fieldNumber)
                {
                    return field;
                }
            }

            return null;
        }

        /// <summary>The developer field whose <c>field_description</c> gave it this name, or null.</summary>
        public FitField? GetDeveloperField(string name)
        {
            foreach (FitField field in DeveloperFields)
            {
                if (field.Name == name)
                {
                    return field;
                }
            }

            return null;
        }

        /// <summary>The integer value of a native field; null when the field is absent or holds the invalid value.</summary>
        public long? GetInteger(int fieldNumber)
        {
            FitField? field = GetField(fieldNumber);
            return field != null && field.IsValid ? field.GetInt64() : (long?)null;
        }

        /// <summary>The numeric value of a native field as a double; null when the field is absent or holds the invalid value.</summary>
        public double? GetNumber(int fieldNumber)
        {
            FitField? field = GetField(fieldNumber);
            return field != null && field.IsValid ? field.GetDouble() : (double?)null;
        }

        /// <summary>The string value of a native string field; null when the field is absent or empty.</summary>
        public string? GetString(int fieldNumber)
        {
            FitField? field = GetField(fieldNumber);
            return field != null && field.IsValid ? field.GetString() : null;
        }
    }
}
