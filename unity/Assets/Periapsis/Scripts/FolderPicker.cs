using UnityEngine;
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
using System.Windows.Forms;
#endif

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Native folder picker wrapper.
    /// Windows: uses System.Windows.Forms.FolderBrowserDialog.
    /// Other platforms: returns null (documented gap — future: native plugin or third-party package).
    /// </summary>
    public static class FolderPicker
    {
        /// <summary>
        /// Open a native folder browser dialog.
        /// </summary>
        /// <param name="title">Dialog title (e.g. "Select Reference Install")</param>
        /// <param name="defaultPath">Initial directory (null = system default)</param>
        /// <returns>Selected folder path, or null if cancelled / unsupported platform.</returns>
        public static string OpenFolderPanel(string title, string defaultPath = null)
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            try
            {
                using (var dialog = new FolderBrowserDialog())
                {
                    dialog.Description = title;
                    dialog.ShowNewFolderButton = false;
                    if (!string.IsNullOrEmpty(defaultPath) && System.IO.Directory.Exists(defaultPath))
                        dialog.SelectedPath = defaultPath;

                    var result = dialog.ShowDialog();
                    if (result == DialogResult.OK)
                        return dialog.SelectedPath;
                }
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[Periapsis] FolderPicker failed: {ex.Message}");
            }
            return null;
#else
            Debug.LogWarning($"[Periapsis] FolderPicker not implemented for this platform. " +
                             $"Windows-only in U3. Future: native plugin or third-party package.");
            return null;
#endif
        }
    }
}
