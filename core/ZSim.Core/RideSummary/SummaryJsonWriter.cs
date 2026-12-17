#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace ZSim.Core.RideSummary
{
    /// <summary>
    /// A minimal JSON writer (RFC 8259) for <c>summary.json</c>: two-space indentation, LF line ends, strings escaped,
    /// numbers in the invariant culture and not-a-number or infinite doubles written as <c>null</c>. Arrays of numbers are
    /// written on one line. It writes what it is told in order and does not validate the structure.
    /// </summary>
    internal sealed class SummaryJsonWriter
    {
        private readonly StringBuilder text = new StringBuilder();
        private readonly List<bool> containerHasItems = new List<bool>();
        private bool afterName;

        public override string ToString()
        {
            return text.ToString();
        }

        public void BeginObject()
        {
            BeforeValue();
            text.Append('{');
            containerHasItems.Add(false);
        }

        public void EndObject()
        {
            EndContainer('}');
        }

        public void BeginArray()
        {
            BeforeValue();
            text.Append('[');
            containerHasItems.Add(false);
        }

        public void EndArray()
        {
            EndContainer(']');
        }

        /// <summary>Starts an object member; the next call writes its value.</summary>
        public void Name(string name)
        {
            BeforeElement();
            AppendString(name);
            text.Append(": ");
            afterName = true;
        }

        public void Value(string? value)
        {
            if (value == null)
            {
                Null();
                return;
            }

            BeforeValue();
            AppendString(value);
        }

        public void Value(long value)
        {
            BeforeValue();
            text.Append(value.ToString(CultureInfo.InvariantCulture));
        }

        public void Value(bool value)
        {
            BeforeValue();
            text.Append(value ? "true" : "false");
        }

        /// <summary>A number rounded to three decimals ("200", "0.8", "64.125"); not a number and infinities become null.</summary>
        public void Value(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                Null();
                return;
            }

            BeforeValue();
            double rounded = Math.Round(value, 3, MidpointRounding.AwayFromZero);
            if (rounded == 0)
            {
                rounded = 0; // turns -0 into 0
            }

            text.Append(rounded.ToString("0.###", CultureInfo.InvariantCulture));
        }

        public void Null()
        {
            BeforeValue();
            text.Append("null");
        }

        /// <summary>An array of integers on one line: <c>[1, 2, 3]</c>.</summary>
        public void InlineArray(IReadOnlyList<int> values)
        {
            BeforeValue();
            text.Append('[');
            for (int i = 0; i < values.Count; i++)
            {
                if (i > 0)
                {
                    text.Append(", ");
                }

                text.Append(values[i].ToString(CultureInfo.InvariantCulture));
            }

            text.Append(']');
        }

        private void BeforeValue()
        {
            if (afterName)
            {
                afterName = false;
            }
            else
            {
                BeforeElement();
            }
        }

        private void BeforeElement()
        {
            if (containerHasItems.Count == 0)
            {
                return;
            }

            int top = containerHasItems.Count - 1;
            if (containerHasItems[top])
            {
                text.Append(',');
            }

            containerHasItems[top] = true;
            text.Append('\n');
            text.Append(' ', containerHasItems.Count * 2);
        }

        private void EndContainer(char close)
        {
            int top = containerHasItems.Count - 1;
            bool hadItems = containerHasItems[top];
            containerHasItems.RemoveAt(top);
            if (hadItems)
            {
                text.Append('\n');
                text.Append(' ', containerHasItems.Count * 2);
            }

            text.Append(close);
        }

        private void AppendString(string value)
        {
            text.Append('"');
            foreach (char c in value)
            {
                switch (c)
                {
                    case '"':
                        text.Append("\\\"");
                        break;
                    case '\\':
                        text.Append("\\\\");
                        break;
                    case '\n':
                        text.Append("\\n");
                        break;
                    case '\r':
                        text.Append("\\r");
                        break;
                    case '\t':
                        text.Append("\\t");
                        break;
                    case '\b':
                        text.Append("\\b");
                        break;
                    case '\f':
                        text.Append("\\f");
                        break;
                    default:
                        if (c < 0x20 || c == 0x2028 || c == 0x2029)
                        {
                            text.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            text.Append(c);
                        }

                        break;
                }
            }

            text.Append('"');
        }
    }
}
