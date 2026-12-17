#nullable enable
using System;
using System.IO;
using UnityEngine;
using ZSim.Core.Ride;

namespace ZSim.Unity.App
{
    /// <summary>
    /// The riders' personal bests per route and segment, kept in persistentDataPath/personal-bests.json
    /// through the core <see cref="PersonalBestFile"/>. A ride gets a copy for its rider (<see cref="StoreFor"/>), and the
    /// ride hands it back on every new best and at the end (<see cref="Save"/>). Demo-bike rides never change it (the
    /// engine does not offer their times). Each best keeps the shape version of its road; on load,
    /// bests set on a road that has changed since are dropped, logged once, and the file is written without them.
    /// </summary>
    public static class PersonalBests
    {
        public const string FileName = "personal-bests.json";

        private static PersonalBestFile? file;
        private static RouteShapes? shapes;

        public static string FilePath => Path.Combine(Application.persistentDataPath, FileName);

        private static PersonalBestFile File => file ??= Load();

        /// <summary>The shape versions of the app's routes (also used by <see cref="Ghosts"/>).</summary>
        public static RouteShapes Shapes => shapes ??= new RouteShapes(AppRoutes.Catalog);

        /// <summary>A copy of the rider's bests for a ride.</summary>
        public static PersonalBestStore StoreFor(string profileId)
        {
            return File.StoreFor(profileId);
        }

        /// <summary>The bests of the active rider (read-only use: the Routes card).</summary>
        public static PersonalBestStore Active => File.StoreFor(Riders.Active.Id);

        /// <summary>Takes the ride's store back for its rider and writes the file.</summary>
        public static void Save(string profileId, PersonalBestStore store)
        {
            File.Update(profileId, store, Shapes.ShapeOfKey);
            Write(File);
        }

        /// <summary>Forgets a deleted rider's bests.</summary>
        public static void Forget(string profileId)
        {
            if (File.Remove(profileId))
            {
                Write(File);
            }
        }

        private static void Write(PersonalBestFile bests)
        {
            try
            {
                string path = FilePath;
                string temporary = path + ".tmp";
                System.IO.File.WriteAllText(temporary, bests.ToJson());
                if (System.IO.File.Exists(path))
                {
                    System.IO.File.Replace(temporary, path, null);
                }
                else
                {
                    System.IO.File.Move(temporary, path);
                }
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                ZSimRuntime.Log.Warning("App", "personal bests not saved: " + exception.Message);
            }
        }

        private static PersonalBestFile Load()
        {
            try
            {
                string path = FilePath;
                if (!System.IO.File.Exists(path))
                {
                    return new PersonalBestFile();
                }

                PersonalBestFile read = PersonalBestFile.Parse(System.IO.File.ReadAllText(path));
                int dropped = read.DropStale(Shapes.IsCurrent);
                if (dropped > 0)
                {
                    ZSimRuntime.Log.Info("App", dropped + " personal best(s) dropped: set on a road that has changed since");
                    Write(read);
                }

                return read;
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                ZSimRuntime.Log.Warning("App", "personal bests not read: " + exception.Message);
                return new PersonalBestFile();
            }
        }
    }
}
