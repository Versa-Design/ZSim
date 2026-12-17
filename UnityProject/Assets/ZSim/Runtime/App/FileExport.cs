#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEngine;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif
using UnityEngine.Scripting;
using UnityEngine.UI;

namespace ZSim.Unity.App
{
    /// <summary>What a file is, for its type and where SAVE puts it.</summary>
    public enum FileKind
    {
        /// <summary>A ride's FIT activity file.</summary>
        Ride,

        /// <summary>A .zwo workout.</summary>
        Workout,

        /// <summary>A PNG picture (the ride summary).</summary>
        Image,
    }

    /// <summary>The outcome of SAVE or SHARE: whether it worked and the one-line message to show (empty when there is nothing to say).</summary>
    public readonly struct FileOutcome
    {
        public FileOutcome(bool ok, string message)
        {
            Ok = ok;
            Message = message;
        }

        public bool Ok { get; }

        public string Message { get; }
    }

    /// <summary>
    /// Getting files in and out of the app ("export via the OS share sheet or a folder"). The app keeps its rides and workouts in
    /// persistentDataPath, which Android hides from
    /// file managers. On Android, SAVE copies a file into Download/ZSim (a picture into Pictures/ZSim, where the Gallery
    /// shows it), SHARE opens Android's share menu, and PICK opens the system file picker, all through the zsim-files
    /// plugin (Assets/Plugins/Android/zsim-files). On Windows, SAVE opens a Save As window, PICK the open window, and there
    /// is no SHARE.
    /// </summary>
    public static class FileExport
    {
        private const string PluginClass = "eu.zycle.zsim.files.ZsimFiles";
        private const char Sep = '\u001f';

        private static bool picking;

        private static bool IsAndroid => Application.platform == RuntimePlatform.Android;

        /// <summary>SHARE exists (Android only).</summary>
        public static bool CanShare => IsAndroid;

        /// <summary>SAVE exists (Android, and Windows with its Save As window).</summary>
        public static bool CanSave => IsAndroid || WindowsFileDialog.IsAvailable;

        /// <summary>A file can be picked to import (Android's picker, Windows' open window).</summary>
        public static bool CanPick => IsAndroid || WindowsFileDialog.IsAvailable;

        /// <summary>Where SAVE puts a file of this kind, for the line under the buttons ("Download/ZSim").</summary>
        public static string SaveFolder(FileKind kind) => kind == FileKind.Image ? "Pictures/ZSim" : "Download/ZSim";

        /// <summary>Copies <paramref name="path"/> out of the app: into shared storage on Android, where the rider chooses on Windows.</summary>
        public static FileOutcome Save(string path, FileKind kind)
        {
            if (!File.Exists(path))
            {
                return Fail("files.save_failed", "missing " + Path.GetFileName(path));
            }

            string name = Path.GetFileName(path);
            if (IsAndroid)
            {
                string line = CallPlugin(kind == FileKind.Image ? "saveToPictures" : "saveToDownloads", path, name);
                if (TrySplit(line, out bool ok, out string detail) && ok)
                {
                    ZSimRuntime.Log.Info("Files", "saved " + name + " to " + detail);
                    return new FileOutcome(true, Loc.T("files.saved", detail));
                }

                return Fail("files.save_failed", detail);
            }

            if (WindowsFileDialog.IsAvailable)
            {
                string extension = Path.GetExtension(path);
                string? target = WindowsFileDialog.SaveFile(Loc.T("files.dialog.save"), Filter(kind) + "|*" + extension, name, extension.TrimStart('.'));
                if (target == null)
                {
                    return new FileOutcome(false, string.Empty);
                }

                try
                {
                    File.Copy(path, target, true);
                    ZSimRuntime.Log.Info("Files", "saved " + name + " as " + target);
                    return new FileOutcome(true, Loc.T("files.saved", target));
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    return Fail("files.save_failed", e.Message);
                }
            }

            return Fail("files.save_failed", "not on this platform");
        }

        /// <summary>Opens Android's share menu for <paramref name="path"/> (a file under persistentDataPath or temporaryCachePath).</summary>
        public static FileOutcome Share(string path, FileKind kind)
        {
            if (!IsAndroid)
            {
                return Fail("files.share_failed", "not on this platform");
            }

            string line = CallPlugin("share", path, null, kind);
            if (TrySplit(line, out bool ok, out string detail) && ok)
            {
                ZSimRuntime.Log.Info("Files", "share menu for " + Path.GetFileName(path));
                return new FileOutcome(true, string.Empty);
            }

            return Fail("files.share_failed", detail);
        }

        /// <summary>
        /// Lets the rider pick files to import: Android's picker (the files are copied into the app's cache first) or the
        /// Windows open window. <paramref name="done"/> gets, on the main thread, the paths to read and the files that could
        /// not be copied ("name: reason"); both empty when the rider cancelled.
        /// </summary>
        public static void Pick(string title, string windowsFilter, bool multiple, Action<IReadOnlyList<string>, IReadOnlyList<string>> done)
        {
            if (IsAndroid)
            {
                if (picking)
                {
                    return;
                }

                string staging = Path.Combine(Application.temporaryCachePath, "picked");
                try
                {
                    if (Directory.Exists(staging))
                    {
                        Directory.Delete(staging, true);
                    }

                    Directory.CreateDirectory(staging);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    ZSimRuntime.Log.Warning("Files", "could not clear the picker's folder: " + e.Message);
                }

                picking = true;
                var listener = new PickListener(line => ZSimRuntime.MainThread.Post(() =>
                {
                    picking = false;
                    Finish(line, done);
                }));
                try
                {
#if UNITY_ANDROID && !UNITY_EDITOR
                    using (var plugin = new AndroidJavaClass(PluginClass))
                    {
                        plugin.CallStatic<string>("pick", AndroidApplication.currentActivity, staging, multiple, listener);
                    }
#else
                    throw new InvalidOperationException("the file picker is Android only");
#endif
                }
                catch (Exception e)
                {
                    picking = false;
                    ZSimRuntime.Log.Error("Files", "could not open the file picker", e);
                    done(Array.Empty<string>(), new[] { Loc.T("files.pick_failed", e.Message) });
                }

                return;
            }

            IReadOnlyList<string> picked = WindowsFileDialog.PickFiles(title, windowsFilter);
            done(picked, Array.Empty<string>());
        }

        /// <summary>
        /// An EXPORT button's action: on Windows, Save As at once; on Android, a small SAVE / SHARE choice above
        /// <paramref name="anchor"/> (a tap anywhere else closes it). <paramref name="prepare"/> gives the file to export
        /// (null when it could not be made, with the reason already reported); <paramref name="report"/> gets the outcome.
        /// </summary>
        public static void Offer(RectTransform anchor, FileKind kind, Func<string?> prepare, Action<FileOutcome> report)
        {
            if (!CanShare)
            {
                string? path = prepare();
                if (path != null)
                {
                    report(Save(path, kind));
                }

                return;
            }

            Canvas? canvas = anchor.GetComponentInParent<Canvas>();
            if (canvas == null)
            {
                return;
            }

            Transform root = canvas.rootCanvas.transform;
            RectTransform blocker = UiRuntime.Fill(root, "ExportChoice", 0f, 0f, 0f, 0f);
            Image shade = blocker.gameObject.AddComponent<Image>();
            shade.color = new Color(0f, 0f, 0f, 0.35f);
            Button close = blocker.gameObject.AddComponent<Button>();
            close.transition = Selectable.Transition.None;
            close.onClick.AddListener(() => UnityEngine.Object.Destroy(blocker.gameObject));

            // The choice sits just above the button, inside the screen.
            RectTransform card = UiRuntime.Panel(blocker, "Card", UiRuntime.BottomLeft, Vector2.zero, new Vector2(372f, 128f));
            if (card.TryGetComponent(out Image cardImage))
            {
                cardImage.sprite = UiRuntime.Solid ?? cardImage.sprite;
                cardImage.color = new Color(0.09f, 0.09f, 0.11f, 1f);
                cardImage.raycastTarget = true;
            }

            Vector3[] corners = new Vector3[4];
            anchor.GetWorldCorners(corners);
            Vector2 topLeft = blocker.InverseTransformPoint(corners[1]);
            Rect area = blocker.rect;
            float x = Mathf.Clamp(topLeft.x - area.xMin, 8f, area.width - card.sizeDelta.x - 8f);
            float y = Mathf.Clamp(topLeft.y - area.yMin + 8f, 8f, area.height - card.sizeDelta.y - 8f);
            card.anchoredPosition = new Vector2(x, y);
            TMP_Text where = UiRuntime.Text(card, "Where", Loc.T("files.choice.where", SaveFolder(kind)), UiType.Caption, UiRuntime.TextFaint, FontStyles.Normal, TextAlignmentOptions.Left, UiRuntime.TopLeft, new Vector2(16f, -10f), new Vector2(340f, 24f));
            ZSim.Unity.Demo.DemoHud.ShrinkToFit(where, UiType.Floor);
            where.raycastTarget = false;
            Button save = UiRuntime.Secondary(card, "Save", Loc.T("files.choice.save"), UiRuntime.BottomLeft, new Vector2(16f, 16f), new Vector2(164f, 52f), UiType.Label);
            Button share = UiRuntime.Primary(card, "Share", Loc.T("files.choice.share"), UiRuntime.BottomRight, new Vector2(-16f, 16f), new Vector2(164f, 52f), UiType.Label);
            save.onClick.AddListener(() =>
            {
                UnityEngine.Object.Destroy(blocker.gameObject);
                string? path = prepare();
                if (path != null)
                {
                    report(Save(path, kind));
                }
            });
            share.onClick.AddListener(() =>
            {
                UnityEngine.Object.Destroy(blocker.gameObject);
                string? path = prepare();
                if (path != null)
                {
                    report(Share(path, kind));
                }
            });
        }

        private static void Finish(string line, Action<IReadOnlyList<string>, IReadOnlyList<string>> done)
        {
            var files = new List<string>();
            var failures = new List<string>();
            string[] parts = line.Split(Sep);
            if (parts[0] == "ok")
            {
                for (int i = 1; i < parts.Length; i++)
                {
                    if (parts[i].StartsWith("!", StringComparison.Ordinal))
                    {
                        failures.Add(parts[i].Substring(1));
                    }
                    else if (parts[i].Length > 0)
                    {
                        files.Add(parts[i]);
                    }
                }
            }
            else if (parts[0] == "error")
            {
                failures.Add(Loc.T("files.pick_failed", parts.Length > 1 ? parts[1] : string.Empty));
            }

            ZSimRuntime.Log.Info("Files", "picked " + files.Count + " file(s)" + (failures.Count > 0 ? "; failed: " + string.Join("; ", failures) : string.Empty));
            done(files, failures);
        }

        private static string Filter(FileKind kind)
        {
            switch (kind)
            {
                case FileKind.Image: return Loc.T("files.filter.png");
                case FileKind.Workout: return Loc.T("workouts.import.filter");
                default: return Loc.T("files.filter.fit");
            }
        }

        private static string Mime(FileKind kind) => kind == FileKind.Image ? "image/png" : "application/octet-stream";

        private static string CallPlugin(string method, string path, string? name, FileKind kind = FileKind.Ride)
        {
            try
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                using (var plugin = new AndroidJavaClass(PluginClass))
                {
                    switch (method)
                    {
                        case "saveToPictures": return plugin.CallStatic<string>(method, AndroidApplication.currentContext, path, name);
                        case "share": return plugin.CallStatic<string>(method, AndroidApplication.currentActivity, path, Mime(kind), Loc.T("files.share_title"));
                        default: return plugin.CallStatic<string>(method, AndroidApplication.currentContext, path, name, Mime(kind));
                    }
                }
#else
                _ = name;
                _ = kind;
                return "error" + Sep + "the files plugin is Android only";
#endif
            }
            catch (Exception e)
            {
                return "error" + Sep + e.Message;
            }
        }

        private static bool TrySplit(string? line, out bool ok, out string detail)
        {
            ok = false;
            detail = string.Empty;
            if (string.IsNullOrEmpty(line))
            {
                return false;
            }

            int at = line!.IndexOf(Sep);
            string head = at < 0 ? line : line.Substring(0, at);
            detail = at < 0 ? string.Empty : line.Substring(at + 1);
            ok = head == "ok";
            return true;
        }

        private static FileOutcome Fail(string key, string detail)
        {
            ZSimRuntime.Log.Warning("Files", key + ": " + detail);
            return new FileOutcome(false, Loc.T(key, detail));
        }

        /// <summary>Implements eu.zycle.zsim.files.ZsimFilesListener; called once on Android's UI thread.</summary>
        [Preserve]
        private sealed class PickListener : AndroidJavaProxy
        {
            private readonly Action<string> sink;

            public PickListener(Action<string> sink)
                : base("eu.zycle.zsim.files.ZsimFilesListener")
            {
                this.sink = sink;
            }

            [Preserve]
            public void onResult(string line)
            {
                try
                {
                    sink(line ?? "cancel");
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                }
            }
        }
    }
}
