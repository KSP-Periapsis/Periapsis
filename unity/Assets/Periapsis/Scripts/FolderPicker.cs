using UnityEngine;
using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Native folder picker wrapper.
    /// Windows: uses SHBrowseForFolder via P/Invoke (no System.Windows.Forms dependency).
    /// Editor: uses EditorUtility.OpenFolderPanel.
    /// Other platforms: returns null (documented gap).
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
#else
        /// <summary>
        /// Open a native folder browser dialog (unsupported platform).
        /// </summary>
        public static string OpenFolderPanel(string title, string defaultPath = null)
        {
            Debug.LogWarning($"[Periapsis] FolderPicker not implemented for this platform. " +
                             $"Windows-only in U3. Future: native plugin or third-party package.");
            return null;
        }
#endif
    }
}
