using System;
using System.Collections.ObjectModel;

namespace WebPadAvalonia.FolderBrowser
{
    /// <summary>
    /// A node in the local folder tree (a folder or a file).  Avalonia counterpart of
    /// the WPF <c>WebPad.Dependencies.General.WPFUserControls.LocalFolderBrowser</c>
    /// models; kept as plain POCOs because the Avalonia tree is built imperatively
    /// (the WPF versions relied on WPF data binding).
    /// </summary>
    public class FileSystemNodeModel
    {
        public string Name { get; set; }

        public string Path { get; set; }
    }

    /// <summary>A folder node; its <see cref="Children"/> are populated lazily on expand.</summary>
    public class FolderModel : FileSystemNodeModel
    {
        public bool Busy { get; set; }

        public ObservableCollection<FileSystemNodeModel> Children { get; } = new();
    }

    /// <summary>A file node.</summary>
    public class FileModel : FileSystemNodeModel
    {
    }

    /// <summary>Raised when a folder in the tree is selected.</summary>
    public class FolderSelectedEventArgs : EventArgs
    {
        public FolderModel SelectedFolder { get; set; }
    }

    /// <summary>Raised when a file in the tree is selected or double-clicked.</summary>
    public class FileSelectedEventArgs : EventArgs
    {
        public FileModel SelectedFile { get; set; }
    }
}