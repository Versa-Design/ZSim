#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace ZSim.Unity.App
{
    /// <summary>
    /// The Windows open-file dialog (comdlg32 GetOpenFileNameW, no package) for IMPORT .ZWO, and the Save As
    /// dialog (GetSaveFileNameW) for SAVE. Modal: the app waits until the rider closes it. Not available on
    /// other platforms.
    /// </summary>
    public static class WindowsFileDialog
    {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        public static bool IsAvailable => true;

        private const int OfnOverwritePrompt = 0x2;
        private const int OfnHideReadOnly = 0x4;
        private const int OfnNoChangeDir = 0x8;
        private const int OfnAllowMultiSelect = 0x200;
        private const int OfnPathMustExist = 0x800;
        private const int OfnFileMustExist = 0x1000;
        private const int OfnExplorer = 0x80000;
        private const int BufferChars = 32768;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct OpenFileName
        {
            public int lStructSize;
            public IntPtr hwndOwner;
            public IntPtr hInstance;
            public string lpstrFilter;
            public IntPtr lpstrCustomFilter;
            public int nMaxCustFilter;
            public int nFilterIndex;
            public IntPtr lpstrFile;
            public int nMaxFile;
            public IntPtr lpstrFileTitle;
            public int nMaxFileTitle;
            public string? lpstrInitialDir;
            public string lpstrTitle;
            public int Flags;
            public short nFileOffset;
            public short nFileExtension;
            public string? lpstrDefExt;
            public IntPtr lCustData;
            public IntPtr lpfnHook;
            public IntPtr lpTemplateName;
            public IntPtr pvReserved;
            public int dwReserved;
            public int FlagsEx;
        }

        [DllImport("comdlg32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool GetOpenFileNameW(ref OpenFileName ofn);

        [DllImport("comdlg32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool GetSaveFileNameW(ref OpenFileName ofn);

        [DllImport("user32.dll")]
        private static extern IntPtr GetActiveWindow();

        /// <summary>
        /// Lets the rider pick one or more files; returns their full paths, or nothing when the dialog was cancelled.
        /// <paramref name="filter"/> is "Label|pattern" pairs, e.g. "Workout files (*.zwo)|*.zwo".
        /// </summary>
        public static IReadOnlyList<string> PickFiles(string title, string filter)
        {
            IntPtr buffer = Marshal.AllocHGlobal(BufferChars * 2);
            try
            {
                Marshal.WriteInt64(buffer, 0L);
                var ofn = new OpenFileName
                {
                    lStructSize = Marshal.SizeOf<OpenFileName>(),
                    hwndOwner = GetActiveWindow(),
                    lpstrFilter = filter.Replace('|', '\0') + "\0",
                    nFilterIndex = 1,
                    lpstrFile = buffer,
                    nMaxFile = BufferChars,
                    lpstrTitle = title,
                    Flags = OfnExplorer | OfnAllowMultiSelect | OfnFileMustExist | OfnPathMustExist | OfnNoChangeDir | OfnHideReadOnly,
                };

                if (!GetOpenFileNameW(ref ofn))
                {
                    return Array.Empty<string>();
                }

                // One file: its full path. Several: the folder, then each name, separated by nulls and ended by two.
                var parts = new List<string>();
                int offset = 0;
                while (offset < BufferChars)
                {
                    string? part = Marshal.PtrToStringUni(IntPtr.Add(buffer, offset * 2));
                    if (string.IsNullOrEmpty(part))
                    {
                        break;
                    }

                    parts.Add(part!);
                    offset += part!.Length + 1;
                }

                if (parts.Count <= 1)
                {
                    return parts;
                }

                var files = new List<string>();
                for (int i = 1; i < parts.Count; i++)
                {
                    files.Add(Path.Combine(parts[0], parts[i]));
                }

                return files;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        /// <summary>
        /// The Save As window, starting on <paramref name="defaultName"/> (Windows adds <paramref name="defaultExtension"/>
        /// when the rider types a name without one, and asks before overwriting); the chosen path, or null when cancelled.
        /// </summary>
        public static string? SaveFile(string title, string filter, string defaultName, string defaultExtension)
        {
            IntPtr buffer = Marshal.AllocHGlobal(BufferChars * 2);
            try
            {
                Marshal.WriteInt64(buffer, 0L);
                char[] name = (defaultName.Length < BufferChars - 1 ? defaultName : defaultName.Substring(0, BufferChars - 2)).ToCharArray();
                Marshal.Copy(name, 0, buffer, name.Length);
                Marshal.WriteInt16(buffer, name.Length * 2, 0);
                var ofn = new OpenFileName
                {
                    lStructSize = Marshal.SizeOf<OpenFileName>(),
                    hwndOwner = GetActiveWindow(),
                    lpstrFilter = filter.Replace('|', '\0') + "\0",
                    nFilterIndex = 1,
                    lpstrFile = buffer,
                    nMaxFile = BufferChars,
                    lpstrTitle = title,
                    lpstrDefExt = defaultExtension,
                    Flags = OfnExplorer | OfnOverwritePrompt | OfnPathMustExist | OfnNoChangeDir | OfnHideReadOnly,
                };

                if (!GetSaveFileNameW(ref ofn))
                {
                    return null;
                }

                string? path = Marshal.PtrToStringUni(buffer);
                return string.IsNullOrEmpty(path) ? null : path;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
#else
        public static bool IsAvailable => false;

        public static string? SaveFile(string title, string filter, string defaultName, string defaultExtension)
        {
            return null;
        }

        public static IReadOnlyList<string> PickFiles(string title, string filter)
        {
            return Array.Empty<string>();
        }
#endif
    }
}
