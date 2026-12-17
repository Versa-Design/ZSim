#nullable enable
using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using ZSim.Core.Physics;

namespace ZSim.Tools.PhysicsReference
{
    /// <summary>
    /// Writes testdata/physics/reference.csv (<see cref="PhysicsReferenceTable.BuildCsv"/>) and
    /// testdata/physics/ride-physics-config.json (<see cref="RidePhysicsConfig.Default"/> as JSON), then prints the
    /// reference anchors next to the model's values. From the repository root:
    /// <c>dotnet run --project tools/physics-reference [-- &lt;repository root&gt;]</c>.
    /// </summary>
    internal static class Program
    {
        private static int Main(string[] args)
        {
            string? root = args.Length > 0
                ? Path.GetFullPath(args[0])
                : FindRepositoryRoot(Directory.GetCurrentDirectory()) ?? FindRepositoryRoot(AppContext.BaseDirectory);
            if (root == null || !File.Exists(Path.Combine(root, "core", "ZSim.sln")))
            {
                Console.Error.WriteLine("physics-reference: run it inside the ZSim repository or pass the repository root as the first argument.");
                return 2;
            }

            RidePhysicsConfig config = RidePhysicsConfig.Default;
            config.Validate();

            string directory = Path.Combine(root, "testdata", "physics");
            Directory.CreateDirectory(directory);
            var utf8 = new UTF8Encoding(false);

            string csvPath = Path.Combine(directory, PhysicsReferenceTable.FileName);
            File.WriteAllText(csvPath, PhysicsReferenceTable.BuildCsv(config), utf8);

            string jsonPath = Path.Combine(directory, PhysicsReferenceTable.ConfigFileName);
            var options = new JsonSerializerOptions { IncludeFields = true, WriteIndented = true };
            string json = JsonSerializer.Serialize(config, options).Replace("\r\n", "\n") + "\n";
            File.WriteAllText(jsonPath, json, utf8);

            Console.WriteLine("wrote " + csvPath + " (" + PhysicsReferenceTable.RowCount.ToString(CultureInfo.InvariantCulture) + " rows)");
            Console.WriteLine("wrote " + jsonPath);
            foreach (PhysicsReferenceAnchor anchor in PhysicsReferenceTable.Anchors)
            {
                double kmh = PhysicsReferenceTable.SteadyStateSpeedMps(config, anchor.PowerW, anchor.GradePercent, anchor.TotalMassKg) * 3.6;
                double errorPercent = ((kmh / anchor.ExpectedSpeedKmh) - 1.0) * 100.0;
                Console.WriteLine(string.Format(
                    CultureInfo.InvariantCulture,
                    "Reference {0}: model {1:0.00} km/h ({2:+0.00;-0.00} %)",
                    anchor,
                    kmh,
                    errorPercent));
            }

            return 0;
        }

        /// <summary>The nearest directory, from <paramref name="start"/> upwards, that holds core/ZSim.sln and testdata/.</summary>
        private static string? FindRepositoryRoot(string start)
        {
            DirectoryInfo? directory = new DirectoryInfo(start);
            while (directory != null)
            {
                if (File.Exists(Path.Combine(directory.FullName, "core", "ZSim.sln"))
                    && Directory.Exists(Path.Combine(directory.FullName, "testdata")))
                {
                    return directory.FullName;
                }

                directory = directory.Parent;
            }

            return null;
        }
    }
}
