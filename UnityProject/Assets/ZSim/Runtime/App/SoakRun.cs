#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;
using ZSim.Core.Routes.Library;
using ZSim.Unity.Demo;
using ZSim.Unity.Devices;

namespace ZSim.Unity.App
{
    /// <summary>
    /// Long-session soak: with -zsimSoak &lt;dir&gt; the player walks Home and its panels, Devices, the
    /// Garage and Routes, rides a route on the demo bike (W1 free ride, W2 free ride, W1 race in turn), leaves through
    /// EXIT TO MENU, and repeats -zsimSoakLoops times (default 20). After each loop it appends a line to soak.csv:
    /// memory, live object counts, the Home load time and the frame times on Home and in the ride. The rides it saved are
    /// deleted at the end, then it quits. Created by <see cref="AppFlow"/> from the command line; survives scene loads.
    /// </summary>
    public sealed class SoakRun : MonoBehaviour
    {
        private const float HomeSampleS = 3f;

        private static readonly string Header =
            "loop,elapsed_s,route,style,home_load_ms,history_ms,home_frame_mean_ms,home_frame_max_ms,ride_build_s,ride_frame_mean_ms,ride_frame_max_ms,"
            + "mono_used_mb,mono_heap_mb,unity_allocated_mb,unity_reserved_mb,gfx_driver_mb,private_mb,gc_count,"
            + "meshes,materials,textures,render_textures,game_objects,saved_rides,mono_live_mb";

        private readonly List<string> savedStems = new List<string>();
        private readonly List<(Type Owner, FieldInfo Field)> statics = new List<(Type, FieldInfo)>();
        private string directory = string.Empty;
        private int loops = 20;
        private float rideSeconds = 45f;
        private float started;

        public static void Start(string directory)
        {
            var go = new GameObject("SoakRun");
            DontDestroyOnLoad(go);
            SoakRun soak = go.AddComponent<SoakRun>();
            soak.directory = directory;
            Directory.CreateDirectory(directory);
            if (int.TryParse(AppFlow.ArgumentAfter("-zsimSoakLoops"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) && n > 0)
            {
                soak.loops = n;
            }

            if (float.TryParse(AppFlow.ArgumentAfter("-zsimSoakRideS"), NumberStyles.Float, CultureInfo.InvariantCulture, out float s) && s >= 35f)
            {
                soak.rideSeconds = s;
            }

            soak.StartCoroutine(soak.Run());
        }

        private IEnumerator Run()
        {
            started = Time.realtimeSinceStartup;
            string csv = Path.Combine(directory, "soak.csv");
            File.WriteAllText(csv, Header + "\n");
            string staticsCsv = Path.Combine(directory, "statics.csv");
            File.WriteAllText(staticsCsv, "loop,field,count\n");
            FindStatics();
            yield return new WaitForSeconds(1f);
            while (SplashOverlay.IsShowing)
            {
                yield return null;
            }

            ZSimRuntime.Log.Info("Soak", "soak of " + loops + " loops, rides of " + rideSeconds + " s, into " + directory);
            for (int loop = 1; loop <= loops; loop++)
            {
                var row = new Row { Loop = loop };
                DemoRideController? lastRide = null;

                // Home: its load time, the history read on its own, then the frame time with nothing else going on.
                float t0 = Time.realtimeSinceStartup;
                SceneManager.LoadScene(AppFlow.HomeScene);
                yield return null;
                yield return null;
                row.HomeLoadMs = (Time.realtimeSinceStartup - t0) * 1000f;
                var watch = System.Diagnostics.Stopwatch.StartNew();
                RideFiles.History();
                row.HistoryMs = watch.Elapsed.TotalMilliseconds;
                yield return Sample(HomeSampleS, r => { row.HomeMean = r.Mean; row.HomeMax = r.Max; });

                HomeMenu? home = FindFirstObjectByType<HomeMenu>();
                foreach (string panel in new[] { "history", "workouts", "settings", "hero" })
                {
                    home?.Show(panel);
                    yield return new WaitForSeconds(0.8f);
                }

                yield return Load(AppFlow.DevicesScene, 2f);
                yield return Load(AppFlow.GarageScene, 1f);
                GarageScreen? garage = FindFirstObjectByType<GarageScreen>();
                if (garage != null)
                {
                    foreach (GarageScreen.Category tab in new[] { GarageScreen.Category.Kit, GarageScreen.Category.Head, GarageScreen.Category.Bike })
                    {
                        garage.ShowCategory(tab, 0);
                        float until = Time.realtimeSinceStartup + 8f;
                        while (garage.PicturesPending > 0 && Time.realtimeSinceStartup < until)
                        {
                            yield return null;
                        }

                        yield return new WaitForSeconds(0.5f);
                    }
                }

                Garages.Reload();

                // The ride: W1 free ride, W2 free ride and a W1 race in turn, chosen on the Routes screen as a rider would.
                (RouteCategory category, RideStyle style) = (loop % 3) switch
                {
                    1 => (RouteCategory.CostaAzahar, RideStyle.FreeRide),
                    2 => (RouteCategory.AltaMontana, RideStyle.FreeRide),
                    _ => (RouteCategory.CostaAzahar, RideStyle.Race),
                };
                row.Style = style.ToString();
                yield return Load(AppFlow.RoutesScene, 1f);
                RoutesScreen? routes = FindFirstObjectByType<RoutesScreen>();
                DeviceManager.Instance.UseDemoBike();
                if (routes != null)
                {
                    routes.SelectCategory(category);
                    yield return null;
                    if (routes.SelectIndex(0))
                    {
                        routes.ChooseStyle(style);
                        row.Route = RideSession.SelectedRoute?.Id ?? category.ToString();
                        float rideStart = Time.realtimeSinceStartup;
                        routes.Ride();
                        yield return null;
                        DemoRideController? ride = null;
                        while (ride == null && Time.realtimeSinceStartup - rideStart < 30f)
                        {
                            ride = FindFirstObjectByType<DemoRideController>();
                            yield return null;
                        }

                        // World build: until the frames are short again (the build stalls the first frames).
                        float buildUntil = Time.realtimeSinceStartup + 20f;
                        int quiet = 0;
                        while (quiet < 10 && Time.realtimeSinceStartup < buildUntil)
                        {
                            quiet = Time.unscaledDeltaTime < 0.05f ? quiet + 1 : 0;
                            yield return null;
                        }

                        row.RideBuildS = Time.realtimeSinceStartup - rideStart;
                        yield return new WaitForSeconds(Mathf.Max(0f, rideSeconds - 20f - row.RideBuildS));
                        yield return Sample(20f, r => { row.RideMean = r.Mean; row.RideMax = r.Max; });

                        FindFirstObjectByType<DemoRideOverlay>()?.Exit();
                        yield return new WaitForSeconds(1.5f);
                        lastRide = ride;
                    }
                }

                RideSession.SelectedRoute = null;
                RideSession.Style = RideStyle.FreeRide;

                // Back Home, the way a rider ends a ride (LISTO), and the snapshot once Home has settled.
                SceneManager.LoadScene(AppFlow.HomeScene);
                yield return null;
                yield return new WaitForSeconds(2f);

                // A race is saved only when its scene closes, so its file is known after the Home load (the destroyed
                // controller still holds the path: `is` skips Unity's destroyed-object null check).
                if (lastRide is { SavedPath: { } saved })
                {
                    savedStems.Add(RideFiles.StemOf(saved));
                }

                lastRide = null;
                Snapshot(row);
                File.AppendAllText(staticsCsv, CountStatics(loop));
                row.Elapsed = Time.realtimeSinceStartup - started;
                File.AppendAllText(csv, row.ToCsv() + "\n");
                ZSimRuntime.Log.Info("Soak", "loop " + row.ToCsv());
            }

            foreach (string stem in savedStems)
            {
                RideFiles.Delete(stem);
            }

            ZSimRuntime.Log.Info("Soak", "finished; deleted " + savedStems.Count + " soak rides");
            yield return new WaitForSeconds(0.5f);
            Application.Quit();
        }

        private void Snapshot(Row row)
        {
            row.MonoUsedMb = Mb(Profiler.GetMonoUsedSizeLong());
            row.MonoHeapMb = Mb(Profiler.GetMonoHeapSizeLong());
            row.AllocatedMb = Mb(Profiler.GetTotalAllocatedMemoryLong());
            row.ReservedMb = Mb(Profiler.GetTotalReservedMemoryLong());
            row.GfxMb = Mb(Profiler.GetAllocatedMemoryForGraphicsDriver());
            try
            {
                row.PrivateMb = Mb(System.Diagnostics.Process.GetCurrentProcess().PrivateMemorySize64);
            }
            catch (Exception)
            {
                row.PrivateMb = -1;
            }

            // What is still referenced, apart from garbage not yet collected.
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            row.MonoLiveMb = Mb(Profiler.GetMonoUsedSizeLong());
            row.GcCount = GC.CollectionCount(0);
            row.Meshes = Resources.FindObjectsOfTypeAll<Mesh>().Length;
            row.Materials = Resources.FindObjectsOfTypeAll<Material>().Length;
            row.Textures = Resources.FindObjectsOfTypeAll<Texture2D>().Length;
            row.RenderTextures = Resources.FindObjectsOfTypeAll<RenderTexture>().Length;
            row.GameObjects = Resources.FindObjectsOfTypeAll<GameObject>().Length;
            row.SavedRides = savedStems.Count;
        }

        private static double Mb(long bytes) => bytes / (1024.0 * 1024.0);

        private static IEnumerator Load(string scene, float settleS)
        {
            SceneManager.LoadScene(scene);
            yield return null;
            yield return new WaitForSeconds(settleS);
        }

        private static IEnumerator Sample(float seconds, Action<(double Mean, double Max)> done)
        {
            double sum = 0;
            double max = 0;
            int n = 0;
            float until = Time.realtimeSinceStartup + seconds;
            yield return null;
            while (Time.realtimeSinceStartup < until)
            {
                double ms = Time.unscaledDeltaTime * 1000.0;
                sum += ms;
                max = Math.Max(max, ms);
                n++;
                yield return null;
            }

            done((n > 0 ? sum / n : 0, max));
        }

        // Every static collection and static event in ZSim's own assemblies: one that grows loop after loop
        // holds on to something. Reflection, in the soak only.
        private void FindStatics()
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                string name = assembly.GetName().Name ?? string.Empty;
                if (!name.StartsWith("ZSim", StringComparison.Ordinal))
                {
                    continue;
                }

                Type[] types;
                try
                {
                    types = assembly.GetTypes();
                }
                catch (ReflectionTypeLoadException e)
                {
                    types = Array.FindAll(e.Types, t => t != null)!;
                }

                foreach (Type type in types)
                {
                    if (type.IsGenericTypeDefinition)
                    {
                        continue;
                    }

                    foreach (FieldInfo field in type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    {
                        if (field.IsLiteral || field.FieldType.IsArray || field.FieldType.IsPrimitive)
                        {
                            continue;
                        }

                        if (typeof(ICollection).IsAssignableFrom(field.FieldType) || typeof(Delegate).IsAssignableFrom(field.FieldType))
                        {
                            statics.Add((type, field));
                        }
                    }
                }
            }

            ZSimRuntime.Log.Info("Soak", statics.Count + " static collections and events watched");
        }

        private string CountStatics(int loop)
        {
            var b = new StringBuilder();
            foreach ((Type owner, FieldInfo field) in statics)
            {
                int count;
                try
                {
                    object? value = field.GetValue(null);
                    count = value is ICollection collection ? collection.Count : value is Delegate d ? d.GetInvocationList().Length : 0;
                }
                catch (Exception)
                {
                    count = -1;
                }

                if (count != 0)
                {
                    b.Append(loop).Append(',').Append(owner.FullName).Append('.').Append(field.Name).Append(',').Append(count).Append('\n');
                }
            }

            return b.ToString();
        }

        private sealed class Row
        {
            public int Loop;
            public float Elapsed;
            public string Route = string.Empty;
            public string Style = string.Empty;
            public float HomeLoadMs;
            public double HistoryMs;
            public double HomeMean;
            public double HomeMax;
            public float RideBuildS;
            public double RideMean;
            public double RideMax;
            public double MonoUsedMb;
            public double MonoHeapMb;
            public double AllocatedMb;
            public double ReservedMb;
            public double GfxMb;
            public double PrivateMb;
            public int GcCount;
            public int Meshes;
            public int Materials;
            public int Textures;
            public int RenderTextures;
            public int GameObjects;
            public int SavedRides;
            public double MonoLiveMb;

            public string ToCsv()
            {
                CultureInfo c = CultureInfo.InvariantCulture;
                var b = new StringBuilder();
                b.Append(Loop).Append(',').Append(Elapsed.ToString("0", c)).Append(',').Append(Route).Append(',').Append(Style).Append(',')
                    .Append(HomeLoadMs.ToString("0", c)).Append(',').Append(HistoryMs.ToString("0.0", c)).Append(',')
                    .Append(HomeMean.ToString("0.00", c)).Append(',').Append(HomeMax.ToString("0.0", c)).Append(',')
                    .Append(RideBuildS.ToString("0.0", c)).Append(',').Append(RideMean.ToString("0.00", c)).Append(',').Append(RideMax.ToString("0.0", c)).Append(',')
                    .Append(MonoUsedMb.ToString("0.0", c)).Append(',').Append(MonoHeapMb.ToString("0.0", c)).Append(',')
                    .Append(AllocatedMb.ToString("0.0", c)).Append(',').Append(ReservedMb.ToString("0.0", c)).Append(',')
                    .Append(GfxMb.ToString("0.0", c)).Append(',').Append(PrivateMb.ToString("0.0", c)).Append(',').Append(GcCount).Append(',')
                    .Append(Meshes).Append(',').Append(Materials).Append(',').Append(Textures).Append(',').Append(RenderTextures).Append(',')
                    .Append(GameObjects).Append(',').Append(SavedRides).Append(',').Append(MonoLiveMb.ToString("0.0", c));
                return b.ToString();
            }
        }
    }
}
