#nullable enable
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ZSim.Unity.Editor
{
    /// <summary>The app's scenes in build order; every scene builder calls <see cref="ApplyBuildSettings"/> so the list stays complete whichever ran last.</summary>
    public static class ZSimScenes
    {
        public const string Home = "Assets/ZSim/Scenes/Home.unity";
        public const string Devices = "Assets/ZSim/Scenes/Devices.unity";
        public const string Routes = "Assets/ZSim/Scenes/Routes.unity";
        public const string Garage = "Assets/ZSim/Scenes/Garage.unity";
        public const string DemoRide = "Assets/ZSim/Scenes/DemoRide.unity";
        public const string Benchmark = "Assets/ZSim/Scenes/Benchmark.unity";

        public static readonly string[] Order = { Home, Devices, Routes, Garage, DemoRide, Benchmark };

        public static void ApplyBuildSettings()
        {
            var scenes = new List<EditorBuildSettingsScene>();
            foreach (string path in Order)
            {
                if (File.Exists(path))
                {
                    scenes.Add(new EditorBuildSettingsScene(path, true));
                }
            }

            EditorBuildSettings.scenes = scenes.ToArray();
            var names = new List<string>();
            foreach (EditorBuildSettingsScene scene in scenes)
            {
                names.Add(Path.GetFileNameWithoutExtension(scene.path));
            }

            Debug.Log("ZSim build settings: " + string.Join(", ", names));
        }
    }
}
