#nullable enable
using System;
using System.IO;
using UnityEngine;
using ZSim.Core.Ride;

namespace ZSim.Unity.App
{
    /// <summary>
    /// The riders' route ghosts: persistentDataPath/ghosts/&lt;rider&gt;/
    /// &lt;route&gt;-&lt;laps&gt;.ghost.json through the core <see cref="GhostFile"/>, written when a ride sets the route's best (never
    /// on the demo bike: the engine does not offer its times) and read before a time trial or route ride against it. A
    /// deleted rider's ghosts go with it; deleting a ride from History leaves them. A ghost keeps the shape version of its road:
    /// one ridden on a road that has changed since is deleted when it is read, and logged.
    /// </summary>
    public static class Ghosts
    {
        public const string FolderName = "ghosts";

        public static string FolderFor(string profileId)
        {
            return Path.Combine(Application.persistentDataPath, FolderName, Safe(profileId));
        }

        public static string PathFor(string profileId, string routeId, int laps)
        {
            return Path.Combine(FolderFor(profileId), GhostFile.FileName(routeId, laps));
        }

        /// <summary>The rider's ghost of a route over <paramref name="laps"/>, or null (none, or a damaged file).</summary>
        public static GhostFile? Load(string profileId, string routeId, int laps)
        {
            try
            {
                string path = PathFor(profileId, routeId, laps);
                GhostFile? ghost = File.Exists(path) ? GhostFile.Parse(File.ReadAllText(path)) : null;
                if (ghost != null && !PersonalBests.Shapes.IsCurrent(PersonalBestStore.RouteKey(routeId, laps), ghost.Shape))
                {
                    File.Delete(path);
                    ZSimRuntime.Log.Info("Ghosts", "ghost of " + routeId + " x" + laps + " dropped: ridden on a road that has changed since");
                    return null;
                }

                return ghost;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                ZSimRuntime.Log.Warning("Ghosts", "could not read the ghost of " + routeId + ": " + e.Message);
                return null;
            }
        }

        /// <summary>Writes the rider's ghost (through a temporary file); false when it could not.</summary>
        public static bool Save(string profileId, GhostFile ghost)
        {
            try
            {
                if (ghost.Shape == null)
                {
                    ghost = ghost.WithShape(PersonalBests.Shapes.ShapeOfRoute(ghost.RouteId));
                }

                string path = PathFor(profileId, ghost.RouteId, ghost.Laps);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                string temporary = path + ".tmp";
                File.WriteAllText(temporary, ghost.Write());
                if (File.Exists(path))
                {
                    File.Delete(path);
                }

                File.Move(temporary, path);
                ZSimRuntime.Log.Info("Ghosts", "ghost of " + ghost.RouteId + " x" + ghost.Laps + " saved (" + ghost.Trace.Count + " points, " + ghost.TimeS.ToString("0.0") + " s)");
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                ZSimRuntime.Log.Warning("Ghosts", "could not save the ghost of " + ghost.RouteId + ": " + e.Message);
                return false;
            }
        }

        /// <summary>Deletes one ghost (tests); true when a file went.</summary>
        public static bool Delete(string profileId, string routeId, int laps)
        {
            string path = PathFor(profileId, routeId, laps);
            if (!File.Exists(path))
            {
                return false;
            }

            File.Delete(path);
            return true;
        }

        /// <summary>Forgets a deleted rider's ghosts.</summary>
        public static void Forget(string profileId)
        {
            try
            {
                string folder = FolderFor(profileId);
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                ZSimRuntime.Log.Warning("Ghosts", "could not delete the ghosts of a rider: " + e.Message);
            }
        }

        private static string Safe(string id)
        {
            var name = new System.Text.StringBuilder(id.Length);
            foreach (char c in id)
            {
                name.Append(char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_');
            }

            return name.Length > 0 ? name.ToString() : "rider";
        }
    }
}
