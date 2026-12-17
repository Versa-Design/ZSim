#nullable enable
using System.Collections.Generic;

namespace ZSim.Core.Fit
{
    /// <summary>A decoded FIT file: the header and every data message in file order.</summary>
    public sealed class FitFile
    {
        internal FitFile(FitFileHeader header, IReadOnlyList<FitMessage> messages, ushort fileCrc, int trailingBytes)
        {
            Header = header;
            Messages = messages;
            FileCrc = fileCrc;
            TrailingBytes = trailingBytes;
        }

        public FitFileHeader Header { get; }

        /// <summary>Data messages in file order; definition messages are not listed.</summary>
        public IReadOnlyList<FitMessage> Messages { get; }

        /// <summary>The file CRC as stored (the decoder has already verified it).</summary>
        public ushort FileCrc { get; }

        /// <summary>Bytes found after the CRC (a chained file or garbage); the decoder reads the first file only.</summary>
        public int TrailingBytes { get; }

        /// <summary>The messages with the given global message number, in file order.</summary>
        public IEnumerable<FitMessage> Of(int globalMessageNumber)
        {
            foreach (FitMessage message in Messages)
            {
                if (message.GlobalMessageNumber == globalMessageNumber)
                {
                    yield return message;
                }
            }
        }

        public int CountOf(int globalMessageNumber)
        {
            int count = 0;
            foreach (FitMessage message in Messages)
            {
                if (message.GlobalMessageNumber == globalMessageNumber)
                {
                    count++;
                }
            }

            return count;
        }
    }
}
