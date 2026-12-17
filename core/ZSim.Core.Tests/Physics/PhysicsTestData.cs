#nullable enable
using System;
using System.IO;
using System.Text.Json;
using ZSim.Core.Physics;

namespace ZSim.Core.Tests.Physics
{
    /// <summary>
    /// Locates testdata/physics in the source tree (the files are produced by tools/physics-reference and committed;
    /// they are read in place, not copied next to the test assembly) and holds the JSON options shared with the tool.
    /// </summary>
    internal static class PhysicsTestData
    {
        /// <summary>Same options as tools/physics-reference: public fields, indented; unknown members are an error.</summary>
        public static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            IncludeFields = true,
            WriteIndented = true,
            UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
        };

        private static readonly Lazy<string> Root = new Lazy<string>(FindRepositoryRoot);

        public static string DirectoryPath
        {
            get { return Path.Combine(Root.Value, "testdata", "physics"); }
        }

        public static string ReferenceCsvPath
        {
            get { return Path.Combine(DirectoryPath, PhysicsReferenceTable.FileName); }
        }

        public static string ConfigJsonPath
        {
            get { return Path.Combine(DirectoryPath, PhysicsReferenceTable.ConfigFileName); }
        }

        public static string RegenerateHint
        {
            get { return "Run `dotnet run --project tools/physics-reference` from the repository root and commit testdata/physics with the model change."; }
        }

        private static string FindRepositoryRoot()
        {
            DirectoryInfo? directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null)
            {
                if (File.Exists(Path.Combine(directory.FullName, "core", "ZSim.sln"))
                    && Directory.Exists(Path.Combine(directory.FullName, "testdata")))
                {
                    return directory.FullName;
                }

                directory = directory.Parent;
            }

            throw new DirectoryNotFoundException("No repository root (core/ZSim.sln + testdata/) above " + AppContext.BaseDirectory);
        }
    }
}
