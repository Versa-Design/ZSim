#nullable enable
using System;
using TMPro;

namespace ZSim.Unity.App
{
    /// <summary>
    /// TextMeshPro's allocation-free <c>SetText(format, float...)</c> always writes a decimal point. HUD numbers with
    /// decimals go through here: with a decimal point language the call is passed on unchanged; with a decimal comma
    /// (Spanish) the same format is written into a reused char buffer with the comma, still without allocating.
    /// Formats as TextMeshPro reads them: {0}, {0:1} (one decimal), {0:00} (two digits), {0:0.0} and {0:0.00}; any
    /// other text, rich-text tags included, is copied as it is.
    /// </summary>
    public static class HudText
    {
        private static readonly char[] Buffer = new char[256];
        private static readonly float[] Args = new float[3];

        public static void Set(TMP_Text? text, string format, float a0, float a1 = 0f, float a2 = 0f)
        {
            if (text == null)
            {
                return;
            }

            string separator = Loc.Culture.NumberFormat.NumberDecimalSeparator;
            if (separator == ".")
            {
                text.SetText(format, a0, a1, a2);
                return;
            }

            Args[0] = a0;
            Args[1] = a1;
            Args[2] = a2;
            int length = Write(format, Args, separator.Length > 0 ? separator[0] : ',', Buffer);
            text.SetCharArray(Buffer, 0, length);
        }

        /// <summary>Writes the format with its arguments into <paramref name="output"/>; returns the length (public for tests).</summary>
        public static int Write(string format, float[] args, char separator, char[] output)
        {
            int n = 0;
            for (int i = 0; i < format.Length && n < output.Length; i++)
            {
                char c = format[i];
                int close = c == '{' ? format.IndexOf('}', i + 1) : -1;
                if (close < 0 || i + 1 >= format.Length || !char.IsDigit(format[i + 1]))
                {
                    output[n++] = c;
                    continue;
                }

                int index = format[i + 1] - '0';
                int colon = format.IndexOf(':', i + 1, close - i - 1);
                int decimals = 0;
                int pad = 0;
                if (colon > 0)
                {
                    int dot = format.IndexOf('.', colon + 1, close - colon - 1);
                    if (dot > 0)
                    {
                        pad = dot - colon - 1;
                        decimals = close - dot - 1;
                    }
                    else if (format[colon + 1] == '0')
                    {
                        pad = close - colon - 1;
                    }
                    else
                    {
                        for (int k = colon + 1; k < close; k++)
                        {
                            decimals = decimals * 10 + (format[k] - '0');
                        }
                    }
                }

                n = Number(index < args.Length ? args[index] : 0f, decimals, pad, separator, output, n);
                i = close;
            }

            return n;
        }

        private static int Number(float value, int decimals, int pad, char separator, char[] output, int n)
        {
            decimals = Math.Min(decimals, 6);
            long scale = 1;
            for (int k = 0; k < decimals; k++)
            {
                scale *= 10;
            }

            double magnitude = Math.Abs((double)value);
            long scaled = (long)Math.Round(magnitude * scale, MidpointRounding.AwayFromZero);
            if (value < 0f && scaled != 0 && n < output.Length)
            {
                output[n++] = '-';
            }

            long whole = scaled / scale;
            long fraction = scaled % scale;
            int digits = 1;
            for (long w = whole; w >= 10; w /= 10)
            {
                digits++;
            }

            for (int k = digits; k < pad && n < output.Length; k++)
            {
                output[n++] = '0';
            }

            for (int k = digits - 1; k >= 0 && n < output.Length; k--)
            {
                long p = 1;
                for (int j = 0; j < k; j++)
                {
                    p *= 10;
                }

                output[n++] = (char)('0' + (whole / p % 10));
            }

            if (decimals > 0 && n < output.Length)
            {
                output[n++] = separator;
                for (long p = scale / 10; p >= 1 && n < output.Length; p /= 10)
                {
                    output[n++] = (char)('0' + (fraction / p % 10));
                }
            }

            return n;
        }
    }
}
