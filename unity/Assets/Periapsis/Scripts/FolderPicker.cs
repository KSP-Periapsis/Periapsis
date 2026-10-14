// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;
using System;
using System.Runtime.InteropServices;
using System.Text;
#if UNITY_STANDALONE_OSX || UNITY_STANDALONE_LINUX
using System.Diagnostics;
using System.IO;
using Debug = UnityEngine.Debug;
#endif

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Native folder picker wrapper.
    /// Windows: uses SHBrowseForFolder via P/Invoke (no System.Windows.Forms dependency).
    /// Editor: uses EditorUtility.OpenFolderPanel.
    /// macOS: runs <c>osascript</c> with AppleScript <c>choose folder</c>.
    /// Linux: runs <c>zenity --file-selection --directory</c>, then <c>kdialog --getexistingdirectory</c>.
    /// If neither tool is installed it warns once and returns null; the path text field is the way in.
    /// Cancel returns null on every platform (ADR-015). Other platforms: returns null.
    /// </summary>
    public static class FolderPicker
    {
#if UNITY_EDITOR
        /// <summary>
        /// Open a native folder browser dialog (Editor only).
        /// </summary>
        public static string OpenFolderPanel(string title, string defaultPath = null)
        {
            return UnityEditor.EditorUtility.OpenFolderPanel(title, defaultPath ?? "", "");
        }
#elif UNITY_STANDALONE_WIN
        /// <summary>
        /// Open a native folder browser dialog (Windows standalone).
        /// Uses SHBrowseForFolder via P/Invoke.
        /// </summary>
        public static string OpenFolderPanel(string title, string defaultPath = null)
        {
            var bi = new BROWSEINFO();
            bi.hwndOwner = IntPtr.Zero;
            bi.pidlRoot = IntPtr.Zero;
            bi.pszDisplayName = new string('\0', 260);
            bi.lpszTitle = title;
            bi.ulFlags = BIF_RETURNONLYFSDIRS | BIF_NEWDIALOGSTYLE;
            bi.lpfn = IntPtr.Zero;
            bi.lParam = IntPtr.Zero;
            bi.iImage = 0;

            IntPtr pidl = SHBrowseForFolder(ref bi);
            if (pidl != IntPtr.Zero)
            {
                var sb = new StringBuilder(260);
                if (SHGetPathFromIDList(pidl, sb))
                {
                    Marshal.FreeCoTaskMem(pidl);
                    return sb.ToString();
                }
                Marshal.FreeCoTaskMem(pidl);
            }

            return null;
        }

        private const int BIF_RETURNONLYFSDIRS = 0x0001;
        private const int BIF_NEWDIALOGSTYLE = 0x0040;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct BROWSEINFO
        {
            public IntPtr hwndOwner;
            public IntPtr pidlRoot;
            public string pszDisplayName;
            [MarshalAs(UnmanagedType.LPTStr)]
            public string lpszTitle;
            public uint ulFlags;
            public IntPtr lpfn;
            public IntPtr lParam;
            public int iImage;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr SHBrowseForFolder(ref BROWSEINFO bi);

        [DllImport("shell32.dll", CharSet = CharSet.Auto)]
        private static extern bool SHGetPathFromIDList(IntPtr pidl, StringBuilder path);
#elif UNITY_STANDALONE_OSX || UNITY_STANDALONE_LINUX
        // The dialog is a child process; the user is choosing, so the timeout is generous. It only
        // exists so a wedged tool cannot hang the game for ever.
        private const int DialogTimeoutMs = 5 * 60 * 1000;
        private static bool _warnedNoTool;

        private enum RunStatus { Ok, Cancelled, ToolMissing }

        /// <summary>
        /// Open a native folder browser dialog (macOS: osascript, Linux: zenity then kdialog).
        /// Returns null on cancel, failure, timeout or when no dialog tool is installed.
        /// </summary>
        public static string OpenFolderPanel(string title, string defaultPath = null)
        {
            title = title ?? "";
            string startDir = !string.IsNullOrEmpty(defaultPath) && Directory.Exists(defaultPath) ? defaultPath : null;
            string result;
            RunStatus status;

#if UNITY_STANDALONE_OSX
            status = RunTool("osascript", BuildAppleScriptArgs(title, startDir), out result);
#else
            var zenityArgs = new[] { "--file-selection", "--directory", "--title=" + title };
            if (startDir != null)
            {
                // zenity treats a trailing slash as "open inside this folder".
                zenityArgs = new[] { "--file-selection", "--directory", "--title=" + title,
                                     "--filename=" + AddTrailingSeparator(startDir) };
            }
            status = RunTool("zenity", zenityArgs, out result);
            if (status == RunStatus.ToolMissing)
            {
                var kdialogArgs = startDir != null
                    ? new[] { "--title", title, "--getexistingdirectory", startDir }
                    : new[] { "--title", title, "--getexistingdirectory" };
                status = RunTool("kdialog", kdialogArgs, out result);
            }
#endif
            if (status == RunStatus.ToolMissing)
            {
                if (!_warnedNoTool)
                {
                    _warnedNoTool = true;
                    Debug.LogWarning("[Periapsis] FolderPicker: no folder dialog tool found "
#if UNITY_STANDALONE_OSX
                                     + "(osascript). "
#else
                                     + "(install zenity or kdialog). "
#endif
                                     + "Type the install path into the text field instead.");
                }
                return null;
            }
            if (status != RunStatus.Ok)
                return null;

            var path = TrimDialogOutput(result);
            return string.IsNullOrEmpty(path) ? null : path;
        }

#if UNITY_STANDALONE_OSX
        private static string[] BuildAppleScriptArgs(string title, string startDir)
        {
            var script = "POSIX path of (choose folder with prompt \"" + EscapeAppleScript(title) + "\"";
            if (startDir != null)
                script += " default location POSIX file \"" + EscapeAppleScript(startDir) + "\"";
            script += ")";
            return new[] { "-e", script };
        }
#endif

        /// <summary>Escapes a string for use inside an AppleScript double-quoted literal.</summary>
        internal static string EscapeAppleScript(string text)
        {
            return text.Replace("\\", "\\\\").Replace("\"", "\\\"");
        }

        private static string AddTrailingSeparator(string dir)
        {
            return dir.EndsWith("/") ? dir : dir + "/";
        }

        /// <summary>Strips the trailing newline and, except for the root, the trailing slash the tools print.</summary>
        private static string TrimDialogOutput(string output)
        {
            var path = (output ?? "").TrimEnd('\r', '\n');
            while (path.Length > 1 && path.EndsWith("/"))
                path = path.Substring(0, path.Length - 1);
            return path;
        }

        private static string QuoteArguments(string[] args)
        {
            var sb = new StringBuilder();
            foreach (var a in args)
            {
                if (sb.Length > 0)
                    sb.Append(' ');
                // Only a quote needs escaping here: these are macOS/Linux paths and prompts, where a backslash is
                // literal unless it precedes a quote.
                sb.Append('"').Append((a ?? "").Replace("\"", "\\\"")).Append('"');
            }
            return sb.ToString();
        }

        private static RunStatus RunTool(string fileName, string[] args, out string stdout)
        {
            stdout = null;
            try
            {
                var psi = new ProcessStartInfo(fileName)
                {
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                };
                // Plan 188: ProcessStartInfo.ArgumentList is not in Unity's .NET Standard 2.1 API, so the arguments go
                // into one string, each quoted (Mono splits it with the usual double-quote rules).
                psi.Arguments = QuoteArguments(args);

                using (var proc = Process.Start(psi))
                {
                    if (proc == null)
                        return RunStatus.ToolMissing;

                    var outTask = proc.StandardOutput.ReadToEndAsync();
                    proc.StandardError.ReadToEndAsync(); // drained so a full pipe cannot stall the tool
                    if (!proc.WaitForExit(DialogTimeoutMs))
                    {
                        try { proc.Kill(); } catch (Exception) { /* already gone */ }
                        Debug.LogWarning("[Periapsis] FolderPicker: " + fileName + " timed out; dialog closed.");
                        return RunStatus.Cancelled;
                    }
                    proc.WaitForExit(); // flush async output readers
                    stdout = outTask.Result;
                    return proc.ExitCode == 0 ? RunStatus.Ok : RunStatus.Cancelled;
                }
            }
            catch (System.ComponentModel.Win32Exception)
            {
                return RunStatus.ToolMissing; // executable not on PATH
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Periapsis] FolderPicker: " + fileName + " failed: " + ex.Message);
                return RunStatus.Cancelled;
            }
        }
#else
        /// <summary>
        /// Open a native folder browser dialog (unsupported platform).
        /// </summary>
        public static string OpenFolderPanel(string title, string defaultPath = null)
        {
            Debug.LogWarning("[Periapsis] FolderPicker has no dialog on this platform. " +
                             "Type the install path into the text field instead.");
            return null;
        }
#endif
    }
}
