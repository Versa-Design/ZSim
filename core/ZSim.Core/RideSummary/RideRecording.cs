#nullable enable
namespace ZSim.Core.RideSummary
{
    /// <summary>What <see cref="RideRecorder.Stop"/> returns: the ride file and its summary.</summary>
    public sealed class RideRecording
    {
        internal RideRecording(byte[] fitBytes, RideSummaryDto summary, string summaryJson)
        {
            FitBytes = fitBytes;
            Summary = summary;
            SummaryJson = summaryJson;
        }

        /// <summary>The complete FIT activity file, ready to be written to disk or shared.</summary>
        public byte[] FitBytes { get; }

        /// <summary>The computed summary.</summary>
        public RideSummaryDto Summary { get; }

        /// <summary>The content of <c>summary.json</c> (UTF-8, LF line ends, ends with a newline).</summary>
        public string SummaryJson { get; private set; }

        /// <summary>Writes <see cref="SummaryJson"/> again after <see cref="Summary"/> gained the ride's description.</summary>
        internal void RewriteSummaryJson()
        {
            SummaryJson = RideSummaryJson.Write(Summary);
        }
    }
}
