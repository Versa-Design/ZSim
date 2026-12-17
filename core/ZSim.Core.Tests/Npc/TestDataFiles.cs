#nullable enable
using System.IO;
using NUnit.Framework;

namespace ZSim.Core.Tests.Npc
{
    /// <summary>
    /// Finds a file of the repository's testdata/ folder by walking up from the test assembly, so fixtures that the
    /// project file does not copy next to the assembly (testdata/npc) are read where they are.
    /// </summary>
    internal static class TestDataFiles
    {
        public static string Find(string relativePath)
        {
            string start = TestContext.CurrentContext.TestDirectory;
            string? directory = start;
            string normalised = relativePath.Replace('/', Path.DirectorySeparatorChar);
            while (!string.IsNullOrEmpty(directory))
            {
                string candidate = Path.Combine(directory, normalised);
                if (File.Exists(candidate))
                {
                    return candidate;
                }

                directory = Path.GetDirectoryName(directory);
            }

            throw new FileNotFoundException("'" + relativePath + "' was not found in any folder above " + start + ".", relativePath);
        }
    }
}
