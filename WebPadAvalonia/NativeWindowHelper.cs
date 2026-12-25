using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace WebPadAvalonia
{
    /// <summary>
    /// Bridge helpers between the nac.Forms <c>Form</c> shell and the raw Avalonia
    /// primitives nac.Forms does not expose.
    ///
    /// nac.Forms keeps its hosting <see cref="Window"/> in a private field and offers
    /// no public accessor, so window-level concerns (icon, bounds/state, and the
    /// <see cref="IStorageProvider"/> file dialogs) are reached through reflection.
    /// Everything reflection-related is isolated here so the rest of the app talks to
    /// a clean API.  The nac.Forms package is pinned to 12.2.2.2 so the private field
    /// name ("win") is stable.
    /// </summary>
    public static class NativeWindowHelper
    {
        /// <summary>
        /// Returns the Avalonia <see cref="Window"/> that nac.Forms is hosting, via the
        /// private <c>win</c> field.  Used for the icon, window bounds/state and the
        /// storage-provider file dialogs.
        /// </summary>
        public static Window GetWindow(nac.Forms.Form form)
        {
            var field = typeof(nac.Forms.Form).GetField("win",
                BindingFlags.NonPublic | BindingFlags.Instance);

            if (field == null)
            {
                throw new InvalidOperationException(
                    "Could not find the private 'win' field on nac.Forms.Form. " +
                    "The nac.Forms package version may have changed.");
            }

            return field.GetValue(form) as Window;
        }

        /// <summary>
        /// One-shot "open file" dialog.  Returns the chosen path, or null when the user
        /// cancels.  <paramref name="fileFilters"/> map a display name to the patterns it
        /// matches (e.g. "WebPad Snippet (*.web)" -> "*.web").
        /// </summary>
        public static async Task<string> OpenFileDialogAsync(Window win,
            IEnumerable<(string name, string[] patterns)> fileFilters,
            string initialDirectory = null,
            string title = "Open")
        {
            var options = new FilePickerOpenOptions
            {
                Title = title,
                AllowMultiple = false,
                FileTypeFilter = fileFilters
                    .Select(f => new FilePickerFileType(f.name) { Patterns = f.patterns })
                    .ToList()
            };

            if (!string.IsNullOrWhiteSpace(initialDirectory))
            {
                var folder = await win.StorageProvider.TryGetFolderFromPathAsync(
                    new Uri(initialDirectory));
                if (folder != null)
                {
                    options.SuggestedStartLocation = folder;
                }
            }

            var files = await win.StorageProvider.OpenFilePickerAsync(options);
            var chosen = files.FirstOrDefault();
            return chosen?.Path?.LocalPath;
        }

        /// <summary>
        /// One-shot "save file" dialog.  Returns the chosen path, or null when the user
        /// cancels.
        /// </summary>
        public static async Task<string> SaveFileDialogAsync(Window win,
            IEnumerable<(string name, string[] patterns)> fileFilters,
            string defaultExtension = "html",
            string initialDirectory = null,
            string title = "Save As")
        {
            var options = new FilePickerSaveOptions
            {
                Title = title,
                DefaultExtension = defaultExtension,
                ShowOverwritePrompt = true,
                FileTypeChoices = fileFilters
                    .Select(f => new FilePickerFileType(f.name) { Patterns = f.patterns })
                    .ToList()
            };

            if (!string.IsNullOrWhiteSpace(initialDirectory))
            {
                var folder = await win.StorageProvider.TryGetFolderFromPathAsync(
                    new Uri(initialDirectory));
                if (folder != null)
                {
                    options.SuggestedStartLocation = folder;
                }
            }

            var file = await win.StorageProvider.SaveFilePickerAsync(options);
            return file?.Path?.LocalPath;
        }

        /// <summary>
        /// One-shot "open folder" dialog.  Returns the chosen path, or null when the
        /// user cancels.
        /// </summary>
        public static async Task<string> OpenFolderDialogAsync(Window win, string title = "Select Folder")
        {
            var folders = await win.StorageProvider.OpenFolderPickerAsync(
                new FolderPickerOpenOptions { Title = title, AllowMultiple = false });

            return folders.FirstOrDefault()?.Path?.LocalPath;
        }
    }

    /// <summary>
    /// System message boxes.  The WPF shell used <c>System.Windows.MessageBox</c> /
    /// <c>System.Windows.Forms.MessageBox</c> for confirmations and error/info notices;
    /// Avalonia ships no built-in message box, so we P/Invoke the Win32 <c>MessageBox</c>
    /// to keep the same behavior (and to work from inside the window's Closing event,
    /// where hosting a nac.Forms child dialog would be unreliable).
    /// </summary>
    public static class NativeMessageBox
    {
        private const int MB_OK = 0x00000000;
        private const int MB_OKCANCEL = 0x00000001;
        private const int MB_YESNO = 0x00000004;
        private const int MB_YESNOCANCEL = 0x00000003;
        private const int MB_ICONINFORMATION = 0x00000040;
        private const int MB_ICONWARNING = 0x00000030;
        private const int MB_ICONERROR = 0x00000010;
        private const int MB_ICONQUESTION = 0x00000020;

        private const int IDOK = 1;
        private const int IDCANCEL = 2;
        private const int IDYES = 6;
        private const int IDNO = 7;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int MessageBoxW(IntPtr hWnd, string text, string caption, int type);

        /// <summary>Shows an OK-only message.</summary>
        public static void Show(string text, string caption = "WebPad")
        {
            MessageBoxW(IntPtr.Zero, text, caption, MB_OK | MB_ICONINFORMATION);
        }

        /// <summary>Shows an error message.</summary>
        public static void ShowError(string text, string caption = "Error")
        {
            MessageBoxW(IntPtr.Zero, text, caption, MB_OK | MB_ICONERROR);
        }

        /// <summary>
        /// Shows an OK/Cancel confirmation.  Returns true for OK, false for Cancel.
        /// </summary>
        public static bool ShowOkCancel(string text, string caption = "Confirm", bool warning = true)
        {
            var icon = warning ? MB_ICONWARNING : MB_ICONQUESTION;
            var result = MessageBoxW(IntPtr.Zero, text, caption, MB_OKCANCEL | icon);
            return result == IDOK;
        }

        /// <summary>
        /// Shows a Yes/No confirmation.  Returns true for Yes, false for No.
        /// </summary>
        public static bool ShowYesNo(string text, string caption = "Confirm", bool warning = false)
        {
            var icon = warning ? MB_ICONWARNING : MB_ICONQUESTION;
            var result = MessageBoxW(IntPtr.Zero, text, caption, MB_YESNO | icon);
            return result == IDYES;
        }

        /// <summary>
        /// Shows a Yes/No/Cancel confirmation.  Returns true for Yes, false for No or Cancel.
        /// </summary>
        public static bool ShowYesNoCancel(string text, string caption = "Confirm", bool warning = false)
        {
            var icon = warning ? MB_ICONWARNING : MB_ICONQUESTION;
            var result = MessageBoxW(IntPtr.Zero, text, caption, MB_YESNOCANCEL | icon);
            return result == IDYES;
        }
    }
}