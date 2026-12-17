#nullable enable
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

namespace ZSim.Unity.Editor
{
    /// <summary>
    /// Scripted builds for tools/build-*.ps1. Each method reads the output path from the
    /// -buildOutput argument that `unity build --execute-method` forwards, builds the scenes enabled in the
    /// build settings and exits non-zero on failure so the script stops.
    /// </summary>
    public static class Builds
    {
        /// <summary>Android development build: arm64 only, IL2CPP, minSdk 29, Vulkan with a GLES 3.2 fallback, APK.</summary>
        public static void AndroidDebug()
        {
            string output = ArgumentAfter("-buildOutput") ?? "builds/android/ZSim-debug.apk";
            ApplyAndroidSettings();
            Build(BuildTarget.Android, output, BuildOptions.Development | BuildOptions.AllowDebugging);
        }

        /// <summary>
        /// Android release APK: the settings of
        /// <see cref="AndroidDebug"/> without the Development flag and script debugging, so no watermark and optimised
        /// code. Signed with the keystore named by ZSIM_KEYSTORE and ZSIM_KEYALIAS, else with the debug key (sideloading
        /// only). The project never stores a keystore, so the repository names none and a fork builds with the debug key.
        /// </summary>
        public static void AndroidRelease()
        {
            string output = ArgumentAfter("-buildOutput") ?? "builds/android/ZSim-release.apk";
            ApplyAndroidSettings();
            // tools/build-android.ps1 -Release hands over the keystore, its alias and the passwords it asked for
            // They are set for this build only and taken back afterwards, so Player Settings,
            // which Unity saves into ProjectSettings.asset, never keeps them.
            string? keystore = Environment.GetEnvironmentVariable("ZSIM_KEYSTORE");
            string? alias = Environment.GetEnvironmentVariable("ZSIM_KEYALIAS");
            bool hadCustom = PlayerSettings.Android.useCustomKeystore;
            string hadKeystore = PlayerSettings.Android.keystoreName;
            string hadAlias = PlayerSettings.Android.keyaliasName;
            void Restore()
            {
                PlayerSettings.Android.keystorePass = string.Empty;
                PlayerSettings.Android.keyaliasPass = string.Empty;
                PlayerSettings.Android.useCustomKeystore = hadCustom;
                PlayerSettings.Android.keystoreName = hadKeystore;
                PlayerSettings.Android.keyaliasName = hadAlias;
            }

            // A failed build exits the editor from Fail, past this method's finally block.
            restoreBeforeExit = Restore;
            try
            {
                if (!string.IsNullOrEmpty(keystore))
                {
                    string? storePass = Environment.GetEnvironmentVariable("ZSIM_KEYSTORE_PASS");
                    string? aliasPass = Environment.GetEnvironmentVariable("ZSIM_KEYALIAS_PASS");
                    if (!File.Exists(keystore) || string.IsNullOrEmpty(alias) || string.IsNullOrEmpty(storePass))
                    {
                        Debug.LogError("ZSim build: ZSIM_KEYSTORE is set but the file is missing, or ZSIM_KEYALIAS or ZSIM_KEYSTORE_PASS is empty; run tools/build-android.ps1 -Release -Keystore <file> -KeyAlias <alias>, which asks for the passwords");
                        Fail(false, "Incomplete release keystore.");
                        return;
                    }

                    PlayerSettings.Android.useCustomKeystore = true;
                    PlayerSettings.Android.keystoreName = keystore;
                    PlayerSettings.Android.keyaliasName = alias;
                    PlayerSettings.Android.keystorePass = storePass;
                    PlayerSettings.Android.keyaliasPass = string.IsNullOrEmpty(aliasPass) ? storePass : aliasPass;
                    Debug.Log("ZSim build: signing with the release keystore " + Path.GetFileName(keystore) + ", alias " + alias);
                }
                else
                {
                    PlayerSettings.Android.useCustomKeystore = false;
                    Debug.LogWarning("ZSim build: no release keystore (ZSIM_KEYSTORE); the APK is signed with the debug key (sideloading only)");
                }

                Build(BuildTarget.Android, output, BuildOptions.None);
            }
            finally
            {
                restoreBeforeExit = null;
                Restore();
            }
        }

        /// <summary>Undoes settings a build set for itself only, before <see cref="Fail"/> exits the editor.</summary>
        private static Action? restoreBeforeExit;

        /// <summary>
        /// The same Android development APK from the editor menu, without the Unity CLI: written to
        /// Builds/android/ZSim-&lt;stamp&gt;.apk at the repository root, then shown in Explorer and, when a phone is
        /// attached with USB debugging on, optionally installed on it with the editor's own adb.
        /// </summary>
        [MenuItem("ZSim/Build/Android APK (development)")]
        public static void AndroidDebugFromMenu()
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android))
            {
                EditorUtility.DisplayDialog(
                    "Android Build Support missing",
                    "This editor has no Android Build Support. In Unity Hub: Installs > 6000.3.26f1 > Manage > Add modules > Android Build Support (with OpenJDK and Android SDK & NDK Tools), then restart the editor.",
                    "OK");
                return;
            }

            if (!EditorUtility.DisplayDialog(
                "Build Android APK",
                "Builds the development APK (arm64, IL2CPP) of the scenes in the build settings. The first build takes 10-20 minutes and the editor is busy meanwhile; later builds are faster.",
                "Build",
                "Cancel"))
            {
                return;
            }

            string repositoryRoot = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string output = Path.Combine(repositoryRoot, "Builds", "android", "ZSim-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".apk");
            Directory.CreateDirectory(Path.GetDirectoryName(output)!);
            ApplyAndroidSettings();
            if (!Build(BuildTarget.Android, output, BuildOptions.Development | BuildOptions.AllowDebugging, interactive: true))
            {
                return;
            }

            EditorUtility.RevealInFinder(output);
            OfferInstall(output);
        }

        /// <summary>
        /// Windows x64 development build on Mono (tools/build-windows.ps1 -Development): profiler and debugger
        /// connection, which opens a listener that the firewall asks about once per build folder. The shipping build is
        /// IL2CPP and needs the Windows SDK and the MSVC tools, which is a separate method later.
        /// </summary>
        public static void WindowsDebug()
        {
            string output = ArgumentAfter("-buildOutput") ?? "builds/windows/ZSim-debug/ZSim.exe";
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
            Build(BuildTarget.StandaloneWindows64, output, BuildOptions.Development | BuildOptions.AllowDebugging);
        }

        /// <summary>
        /// Windows x64 player on Mono without development flags: no player-connection listener (so Windows Defender
        /// Firewall never prompts for it) and no "Development Build" watermark. The default of tools/build-windows.ps1;
        /// the scripted screenshot driver and the smoke run only need command-line flags and the player log.
        /// </summary>
        public static void WindowsPlayer()
        {
            string output = ArgumentAfter("-buildOutput") ?? "builds/windows/ZSim-player/ZSim.exe";
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
            Build(BuildTarget.StandaloneWindows64, output, BuildOptions.None);
        }

        /// <summary>
        /// The Windows player from the editor menu, as tools/build-windows.ps1 makes it without the Unity CLI: republishes the
        /// Bluetooth bridge into StreamingAssets (tools/ble-bridge/publish.ps1), builds the non-development Mono player into
        /// Builds/windows/ZSim-&lt;stamp&gt;/ZSim.exe, mirrors it into Builds/windows/current and shows it in Explorer.
        /// </summary>
        [MenuItem("ZSim/Build/Windows Player")]
        public static void WindowsPlayerFromMenu()
        {
            if (!EditorUtility.DisplayDialog(
                "Build Windows player",
                "Publishes the Bluetooth bridge, then builds ZSim.exe (64-bit, Mono) from the scenes in the build settings. A few minutes; the editor is busy meanwhile.",
                "Build",
                "Cancel"))
            {
                return;
            }

            string repositoryRoot = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            if (!PublishBleBridge(repositoryRoot))
            {
                return;
            }

            string folder = Path.Combine(repositoryRoot, "Builds", "windows", "ZSim-" + DateTime.Now.ToString("yyyyMMdd-HHmm"));
            string output = Path.Combine(folder, "ZSim.exe");
            Directory.CreateDirectory(folder);
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
            if (!Build(BuildTarget.StandaloneWindows64, output, BuildOptions.None, interactive: true))
            {
                return;
            }

            string current = Path.Combine(repositoryRoot, "Builds", "windows", "current");
            try
            {
                FileUtil.DeleteFileOrDirectory(current);
                FileUtil.CopyFileOrDirectory(folder, current);
            }
            catch (Exception e)
            {
                Debug.LogWarning("ZSim build: could not mirror the build into " + current + ": " + e.Message);
            }

            EditorUtility.RevealInFinder(output);
        }

        /// <summary>Runs tools/ble-bridge/publish.ps1; on failure offers to build with the bridge already in StreamingAssets.</summary>
        private static bool PublishBleBridge(string repositoryRoot)
        {
            string script = Path.Combine(repositoryRoot, "tools", "ble-bridge", "publish.ps1");
            string existing = Path.Combine(Application.dataPath, "StreamingAssets", "BleBridge", "ZSim.BleBridge.exe");
            string log;
            int exitCode;
            EditorUtility.DisplayProgressBar("ZSim", "Publishing the Bluetooth bridge (dotnet publish)...", 0.3f);
            try
            {
                var start = new System.Diagnostics.ProcessStartInfo("powershell", "-NoProfile -ExecutionPolicy Bypass -File \"" + script + "\"")
                {
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                    WorkingDirectory = repositoryRoot,
                };
                using (System.Diagnostics.Process process = System.Diagnostics.Process.Start(start)!)
                {
                    var stderr = process.StandardError.ReadToEndAsync();
                    log = process.StandardOutput.ReadToEnd();
                    process.WaitForExit(600000);
                    log += stderr.Result;
                    exitCode = process.HasExited ? process.ExitCode : -1;
                }
            }
            catch (Exception e)
            {
                log = e.Message;
                exitCode = -1;
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            if (exitCode == 0)
            {
                Debug.Log("ZSim build: Bluetooth bridge published\n" + log.Trim());
                AssetDatabase.Refresh();
                return true;
            }

            Debug.LogWarning("ZSim build: bridge publish failed (" + exitCode + ")\n" + log.Trim());
            if (File.Exists(existing))
            {
                return EditorUtility.DisplayDialog(
                    "Bluetooth bridge not rebuilt",
                    "Publishing the bridge failed (details in the Console). Build with the bridge already in StreamingAssets? It works unless the bridge code changed.",
                    "Build anyway",
                    "Cancel");
            }

            EditorUtility.DisplayDialog("ZSim build failed", "Publishing the Bluetooth bridge failed and there is no earlier copy; the player would have no Bluetooth. Details in the Console.", "OK");
            return false;
        }

        private static void ApplyAndroidSettings()
        {
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel29;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan, GraphicsDeviceType.OpenGLES3 });
            EditorUserBuildSettings.buildAppBundle = false;
        }

        // Batch builds (the scripts) exit the editor with code 1 on failure; menu builds show a dialog instead.
        private static bool Build(BuildTarget target, string output, BuildOptions options, bool interactive = false)
        {
            string[] scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            if (scenes.Length == 0)
            {
                Debug.LogError("ZSim build: no scenes enabled in the build settings");
                Fail(interactive, "No scenes are enabled in the build settings.");
                return false;
            }

            // The Localization tables are Addressables content (LocalizationSetup turns the automatic build off).
            UnityEditor.AddressableAssets.Settings.AddressableAssetSettings.BuildPlayerContent(out UnityEditor.AddressableAssets.Build.AddressablesPlayerBuildResult content);
            if (!string.IsNullOrEmpty(content.Error))
            {
                Debug.LogError("ZSim build: Addressables content failed: " + content.Error);
                Fail(interactive, "The Addressables content (localisation tables) failed to build: " + content.Error);
                return false;
            }

            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = output,
                target = target,
                options = options,
            });
            BuildSummary summary = report.summary;
            Debug.Log("ZSim build " + target + ": " + summary.result + ", " + summary.totalSize / (1024 * 1024) + " MB, "
                + summary.totalTime.TotalSeconds.ToString("F0") + " s, " + summary.totalErrors + " errors, " + summary.totalWarnings
                + " warnings, output " + summary.outputPath);
            if (summary.result != BuildResult.Succeeded)
            {
                Fail(interactive, "The build ended with " + summary.result + " (" + summary.totalErrors + " errors). The Console has the details.");
                return false;
            }

            return true;
        }

        private static void Fail(bool interactive, string message)
        {
            if (interactive)
            {
                EditorUtility.DisplayDialog("ZSim build failed", message, "OK");
            }
            else
            {
                restoreBeforeExit?.Invoke();
                restoreBeforeExit = null;
                EditorApplication.Exit(1);
            }
        }

        /// <summary>Installs the APK with the editor's adb when exactly one phone is attached and the user agrees.</summary>
        private static void OfferInstall(string apk)
        {
            string adb = Path.Combine(EditorApplication.applicationContentsPath, "PlaybackEngines", "AndroidPlayer", "SDK", "platform-tools", "adb.exe");
            if (!File.Exists(adb))
            {
                return;
            }

            // Start the adb server without redirected output first: a server spawned by a redirected call inherits the
            // pipes and keeps ReadToEnd waiting for as long as it runs.
            var startServer = new System.Diagnostics.ProcessStartInfo(adb, "start-server") { UseShellExecute = false, CreateNoWindow = true };
            using (System.Diagnostics.Process? server = System.Diagnostics.Process.Start(startServer))
            {
                server?.WaitForExit(15000);
            }

            string devices = RunAdb(adb, "devices", 15000);
            string[] attached = devices.Split('\n').Select(l => l.Trim()).Where(l => l.EndsWith("\tdevice", StringComparison.Ordinal) || l.EndsWith(" device", StringComparison.Ordinal)).ToArray();
            if (attached.Length != 1)
            {
                Debug.Log("ZSim build: APK ready at " + apk + (attached.Length == 0 ? " (no phone attached over USB debugging; copy the APK to the phone to install it)" : " (several phones attached; install with adb -s)"));
                return;
            }

            if (!EditorUtility.DisplayDialog("Install on the phone?", "A phone is attached (" + attached[0].Split('\t', ' ')[0] + "). Install the new APK on it now?", "Install", "Not now"))
            {
                return;
            }

            EditorUtility.DisplayProgressBar("ZSim", "Installing the APK on the phone...", 0.5f);
            try
            {
                string result = RunAdb(adb, "install -r \"" + apk + "\"", 300000);
                Debug.Log("ZSim build: adb install: " + result.Trim());
                EditorUtility.DisplayDialog("ZSim", result.Contains("Success") ? "Installed. Open ZSim on the phone." : "adb install did not report success:\n" + result.Trim(), "OK");
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        private static string RunAdb(string adb, string arguments, int timeoutMs)
        {
            var start = new System.Diagnostics.ProcessStartInfo(adb, arguments)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            using (System.Diagnostics.Process process = System.Diagnostics.Process.Start(start)!)
            {
                string output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
                process.WaitForExit(timeoutMs);
                return output;
            }
        }

        private static string? ArgumentAfter(string flag)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                {
                    return args[i + 1];
                }
            }

            return null;
        }
    }
}
